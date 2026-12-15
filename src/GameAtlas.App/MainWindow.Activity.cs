using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace GameAtlas.App;

/// <summary>
/// #237: what the stores are doing, on the left of the bottom bar and on the tiles. Steam's installs and updates are read
/// from its appmanifest files once a second while one is running; a file watcher on Steam's libraries wakes the polling
/// when a download starts, so nothing is read while nothing runs, and nothing while a game is in front.
/// </summary>
public sealed partial class MainWindow
{
    private DispatcherQueueTimer? _activityTimer;
    private IReadOnlyList<string> _steamFolders = [];
    private string? _steamRoot;
    private IReadOnlyDictionary<string, SteamContentLog.Start> _steamStarts = new Dictionary<string, SteamContentLog.Start>();
    private DateTimeOffset _steamStartsRead;
    private readonly Dictionary<string, FolderGauge> _folderGauges = [];
    private readonly Dictionary<string, (DateTimeOffset At, long? Bytes)> _folderBytes = [];
    private readonly List<FileSystemWatcher> _steamWatchers = [];
    private readonly Dictionary<string, DownloadRate> _downloadRates = [];
    private HashSet<string> _downloading = [];
    private bool _activityPolling;

    /// <summary>At start (not in --demo): finds Steam's libraries, watches them, and reads once.</summary>
    private async Task InitActivityAsync()
    {
        try
        {
            _steamRoot = await Task.Run(() => new SteamScanner(Registries.Default).FindSteamRoot());
            _steamFolders = _steamRoot is { } root ? await Task.Run(() => SteamDownloads.Folders(root)) : [];
        }
        catch (Exception ex) { CrashLog.Write("Activity", ex); }
        _activityTimer = _dispatcher.CreateTimer();
        _activityTimer.Interval = TimeSpan.FromSeconds(1); // never more often (#237)
        _activityTimer.Tick += (_, _) => _ = PollActivityAsync();
        foreach (var folder in _steamFolders)
        {
            try
            {
                var watcher = new FileSystemWatcher(folder, "appmanifest_*.acf")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                watcher.Changed += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Created += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Deleted += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Renamed += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.EnableRaisingEvents = true;
                _steamWatchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { CrashLog.Note("Activity", $"Can't watch {folder}: {ex.Message}"); }
        }
        Closed += (_, _) => { foreach (var w in _steamWatchers) w.Dispose(); };
        StartActivityPolling();
    }

    /// <summary>Polls once a second until nothing runs. Not while a game (or anything else) is in front.</summary>
    private void StartActivityPolling()
    {
        if (_activityTimer is null || !_windowActive || _activityTimer.IsRunning) return;
        _activityTimer.Start();
        _ = PollActivityAsync();
    }

    private readonly Dictionary<string, string> _steamRaw = [];

    private async Task PollActivityAsync()
    {
        if (_activityPolling) return;
        _activityPolling = true;
        try
        {
            var downloads = _steamFolders.Count == 0 ? [] : await Task.Run(() => SteamDownloads.Read(_steamFolders));
            var now = DateTimeOffset.Now;
            // #282: Steam often leaves the manifest's counts at 0 until it pauses or finishes. The totals it logs when a
            // download starts (read every 5 s while one runs) and the download folder's size (every 2 s) fill the gap.
            if (downloads.Count > 0 && _steamRoot is { } steamRoot && now - _steamStartsRead >= TimeSpan.FromSeconds(5))
            {
                _steamStartsRead = now;
                _steamStarts = await Task.Run(() => SteamContentLog.Read(steamRoot));
            }
            var due = downloads.Where(d => !d.Paused && (!_folderBytes.TryGetValue(d.AppId, out var f) || now - f.At >= TimeSpan.FromSeconds(2))).ToList();
            if (due.Count > 0)
            {
                var measured = await Task.Run(() => due.Select(d => (d.AppId, Bytes: SteamDownloads.DownloadingBytes(d))).ToList());
                foreach (var (appId, bytes) in measured) _folderBytes[appId] = (now, bytes);
            }
            var items = new List<ActivityItem>();
            foreach (var d in downloads)
            {
                var start = _steamStarts.GetValueOrDefault(d.AppId);
                if (!_folderGauges.TryGetValue(d.AppId, out var gauge)) _folderGauges[d.AppId] = gauge = new FolderGauge();
                var folder = _folderBytes.TryGetValue(d.AppId, out var fb) ? fb.Bytes : null;
                var (progress, total) = SteamDownloads.Measure(d, start, gauge.Ratio(folder, SteamDownloads.DiskTotal(d, start)));
                if (!_downloadRates.TryGetValue(d.AppId, out var rate)) _downloadRates[d.AppId] = rate = new DownloadRate();
                if (!d.Paused && progress is { } p && total > 0) rate.Add(now, (long)Math.Round(p * total));
                // Log Steam's own counts when they change, to see on a device which ones move during a download.
                var raw = $"{d.Raw}, log {start?.DownloadTotal}/{start?.StoreTotal}, folder {folder}";
                if (_steamRaw.GetValueOrDefault(d.AppId) != raw)
                {
                    _steamRaw[d.AppId] = raw;
                    CrashLog.Note("Activity", $"Steam {d.AppId} {d.State}: {raw}");
                }
                items.Add(SteamDownloads.Describe(d, progress, total, d.Paused ? null : rate.Left(total)));
                GameTile.SetLive(d.GameId, d.State, progress);
            }
            HintsBar.SetActivities("steam:", items);
            var ids = downloads.Select(d => d.GameId).ToHashSet();
            foreach (var id in GameTile.LiveIds.Where(i => i.StartsWith("steam:", StringComparison.Ordinal) && !ids.Contains(i)).ToList())
                GameTile.SetLive(id, null, null);
            foreach (var appId in _downloadRates.Keys.Where(a => !ids.Contains($"steam:{a}")).ToList()) _downloadRates.Remove(appId);
            foreach (var appId in _steamRaw.Keys.Where(a => !ids.Contains($"steam:{a}")).ToList()) _steamRaw.Remove(appId);
            foreach (var appId in _folderGauges.Keys.Where(a => !ids.Contains($"steam:{a}")).ToList()) { _folderGauges.Remove(appId); _folderBytes.Remove(appId); }

            // A new install the library doesn't have yet, or one that finished: a quiet sync puts it on Home and in the
            // Library (marked as installing) or makes it a normal installed tile.
            var started = ids.Except(_downloading).Any(id => AllGames.All(g => g.Id != id));
            NoteUpdatesFinished(ids, downloads); // #310: "is up to date", or why it stopped
            var finished = _downloading.Except(ids).Any();
            _downloading = ids;
            if ((started || finished) && !_syncing) _ = SyncAsync(announce: false);

            var more = PollUninstalls();
            if (downloads.Count == 0 && !more || !_windowActive) _activityTimer?.Stop();
        }
        catch (Exception ex) { CrashLog.Write("Activity", ex); _activityTimer?.Stop(); }
        finally { _activityPolling = false; }
    }

    // ---- #238: Manage › Uninstall and Check for updates ----

    /// <summary>Uninstalls handed to a store and not finished yet, with when they started.</summary>
    private readonly Dictionary<string, (Game Game, DateTimeOffset Started)> _uninstalling = [];
    private readonly Dictionary<string, long?> _installSizes = [];

    private void InitManage()
    {
        GameOptions.InstallSizeOf = game => _installSizes.GetValueOrDefault(game.Id);
        GameOptions.UninstallRequested += game => _ = UninstallAsync(game);
        UninstallConfirm.Sound += sound => _services.Sounds.Play(sound);
        GameOptions.StoreUpdatesRequested += game =>
        {
            var plan = GameManage.Updates(game);
            CloseGameOptions();
            _ = OpenStoreAsync(plan.Uri, plan.Toast);
        };
    }

    /// <summary>Measures the game's folder once, in the background, for "Frees 38.4 GB".</summary>
    private void MeasureInstallSize(Game game)
    {
        if (IsDemo || !game.IsInstalled || _installSizes.ContainsKey(game.Id)) return;
        _installSizes[game.Id] = null;
        _ = Task.Run(() =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return GameManage.FolderSize(game.InstallDir, cts.Token);
        }).ContinueWith(t => _dispatcher.TryEnqueue(() =>
        {
            _installSizes[game.Id] = t.IsCompletedSuccessfully ? t.Result : null;
            if (GameOptions.IsOpen && GameOptions.Game?.Id == game.Id) GameOptions.Refresh(null);
        }));
    }

    /// <summary>
    /// #267: asks first (focus on Cancel, hold A), then uninstalls inside Game Atlas: Xbox games through Windows' package
    /// manager (#264), Steam games by deleting what Steam's own records name (#265), GOG games with their own silent
    /// uninstaller (#266). Epic, and anything that can't be done safely here, is handed to the store.
    /// </summary>
    private async Task UninstallAsync(Game game)
    {
        if (UninstallConfirm.IsOpen) return;
        var bytes = _installSizes.GetValueOrDefault(game.Id);
        var inApp = GameUninstaller.CanDoInApp(game);
        string? steamRoot = null;
        var storeOpen = false;
        PackageInfo? package = null;
        switch (game.Store)
        {
            case StoreId.Steam:
                steamRoot = GameUninstaller.SteamRoot();
                if (steamRoot is null) inApp = false;
                else storeOpen = GameUninstaller.SteamRunning();
                break;
            case StoreId.Xbox:
                // #263: only the game's own, verified package; never Game Atlas's page in Windows Settings.
                package = await GameUninstaller.FindXboxPackageAsync(game);
                if (package is null)
                {
                    CrashLog.Note("Uninstall", $"{game.Title}: no package found for {game.StoreGameId}");
                    ShowToast("Couldn't find this game in Windows' apps", game.Store);
                    return;
                }
                break;
        }

        var choice = await UninstallConfirm.AskAsync(UninstallConfirmModel.For(game, bytes, inApp, storeOpen && inApp));
        Shell.Focus(FocusState.Programmatic);
        if (choice == UninstallChoice.Cancel) return;
        CloseGameOptions();
        if (!inApp || choice == UninstallChoice.UseStoreDialog)
        {
            await HandUninstallToStoreAsync(game, package);
            return;
        }

        switch (game.Store)
        {
            case StoreId.Xbox:
                await RunUninstallAsync(game, p => GameUninstaller.RemoveXboxAsync(game, package!, p), package);
                break;
            case StoreId.Steam:
                // #298: Steam is never closed or restarted. The manifest goes first, so a running Steam drops the game
                // from its installed list; then the folder.
                var manifest = GameAtlas.Core.Stores.SteamUninstall.Resolve(steamRoot!, game.StoreGameId)?.Manifest;
                await RunUninstallAsync(game, p => GameUninstaller.RemoveSteamAsync(game, steamRoot!, p), null);
                if (storeOpen && manifest is not null) _ = CheckSteamManifestGoneAsync(game, manifest);
                break;
            case StoreId.Gog:
                if (!GameUninstaller.StartGogUninstaller(game))
                {
                    ShowToast("This game has no uninstaller: finish in the store", game.Store);
                    await HandUninstallToStoreAsync(game, null);
                    return;
                }
                // The uninstaller runs on its own; the poll below sees its folder go.
                _uninstalling[game.Id] = (game, DateTimeOffset.Now);
                SetUninstallActivity(game, "The game's uninstaller is running", null);
                StartActivityPolling();
                break;
        }
    }

    /// <summary>
    /// #298: Steam stayed open during the uninstall. If it wrote the game's manifest back, it still lists the game as
    /// installed: the manifest is removed once more, and the log says so. Steam itself is never closed.
    /// </summary>
    private async Task CheckSteamManifestGoneAsync(Game game, string manifest)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (!File.Exists(manifest)) { CrashLog.Note("Uninstall", $"{game.Title}: the store dropped it while open"); return; }
        CrashLog.Note("Uninstall", $"{game.Title}: the store wrote its manifest back; removing it again");
        try { File.Delete(manifest); }
        catch (Exception ex) { CrashLog.Write("Uninstall", ex); }
    }

    private void SetUninstallActivity(Game game, string detail, double? progress) =>
        HintsBar.SetActivity($"uninstall:{game.Id}", new ActivityItem($"uninstall:{game.Id}", ActivityKind.Uninstall,
            $"Uninstalling {game.Title}…", detail, progress, game.Id));

    /// <summary>An uninstall Game Atlas does itself, with progress in the bottom bar; on failure, the reason and the store.</summary>
    private async Task RunUninstallAsync(Game game, Func<IProgress<double>, Task<UninstallOutcome>> run, PackageInfo? package)
    {
        SetUninstallActivity(game, "Removing files", 0);
        var progress = new Progress<double>(p => SetUninstallActivity(game, "Removing files", p));
        var outcome = await run(progress);
        HintsBar.SetActivity($"uninstall:{game.Id}", null);
        _installSizes.Remove(game.Id);
        ShowToast(outcome.Message, game.Store);
        if (outcome.Done)
        {
            // The tile becomes not installed; artwork and play time stay (they're kept by game id).
            if (!_syncing) _ = SyncAsync(announce: false);
        }
        else if (outcome.OfferStore)
        {
            var store = GameManage.Uninstall(game, GameUninstaller.OwnFamily) is not null;
            if (store && await ConfirmAsync($"Uninstall {game.Title} in the store?", outcome.Message + ".", "Open the store", "Not now"))
                await HandUninstallToStoreAsync(game, package);
        }
    }

    /// <summary>The store's own uninstall (#238), with the verified package for Xbox (#263).</summary>
    private async Task HandUninstallToStoreAsync(Game game, PackageInfo? package)
    {
        var plan = game.Store == StoreId.Xbox && package is not null
            ? XboxUninstall.SettingsLink(package.FamilyName, GameUninstaller.OwnFamily) is { } link ? new ManagePlan(link, "Finish in Windows Settings: choose Uninstall") : null
            : GameManage.Uninstall(game, GameUninstaller.OwnFamily);
        if (plan is null)
        {
            ShowToast("Couldn't find this game in Windows' apps", game.Store);
            return;
        }
        CrashLog.Note("Uninstall", $"{game.Title}: handed to {game.Store}");
        if (!await OpenStoreAsync(plan.Uri, plan.Toast)) return;
        _uninstalling[game.Id] = (game, DateTimeOffset.Now);
        SetUninstallActivity(game, "Waiting for the store", null);
        StartActivityPolling();
    }

    /// <summary>Opens a store link, then a toast says where to finish.</summary>
    private async Task<bool> OpenStoreAsync(string uri, string toast)
    {
        try
        {
            if (!await Windows.System.Launcher.LaunchUriAsync(new Uri(uri))) { ShowToast("The store didn't open. Is it installed?"); return false; }
            ShowToast(toast);
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Open store", ex);
            ShowToast("The store didn't open. Is it installed?");
            return false;
        }
    }

    /// <summary>
    /// Uninstalls still running; true while any is. One is done when the game's folder is gone: its tile becomes not
    /// installed (a quiet sync), artwork and play time stay. Given up on after 15 minutes (the player cancelled in the
    /// store).
    /// </summary>
    private bool PollUninstalls()
    {
        foreach (var (id, (game, started)) in _uninstalling.ToList())
        {
            var gone = GameManage.IsGone(game);
            if (!gone && DateTimeOffset.Now - started < TimeSpan.FromMinutes(15)) continue;
            _uninstalling.Remove(id);
            _installSizes.Remove(id);
            HintsBar.SetActivity($"uninstall:{id}", null);
            if (gone)
            {
                CrashLog.Note("Uninstall", $"{game.Title}: removed");
                ShowToast($"{game.Title} was uninstalled");
                if (!_syncing) _ = SyncAsync(announce: false);
            }
        }
        return _uninstalling.Count > 0;
    }
}
