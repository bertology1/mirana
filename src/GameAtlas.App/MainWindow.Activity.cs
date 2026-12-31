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
    private readonly SteamContentLog _steamLog = new();
    private DateTimeOffset _steamLogRead;
    private bool _steamUp = true;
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
            // A game an earlier version asked for that Steam never read would look as if it's installing for ever.
            if (await Task.Run(() => SteamInstaller.RemoveLeftovers(_steamFolders))) CrashLog.Note("Install", "Removed a request Steam never read, from an earlier version");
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
            // #282: Steam leaves the manifest's counts alone until it pauses or finishes, and reserves a big game's whole
            // size first. Its log says what it's doing and how fast (read every 5 s while one runs); without a log, the
            // download folder's size (every 2 s) fills the gap.
            if (downloads.Count > 0 && _steamRoot is { } steamRoot && now - _steamLogRead >= TimeSpan.FromSeconds(5))
            {
                _steamLogRead = now;
                _steamUp = await Task.Run(() => { _steamLog.Read(steamRoot); return GameUninstaller.SteamRunning(); });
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
                var log = _steamLog.Get(d.AppId, now.LocalDateTime);
                var start = log?.Start;
                var phase = _steamUp ? log?.Phase ?? SteamPhase.None : SteamPhase.None;
                if (phase != SteamPhase.None) SteamDownloads.Waiting.TryRemove(d.AppId, out _); // it started after all (#296)
                if (!_folderGauges.TryGetValue(d.AppId, out var gauge)) _folderGauges[d.AppId] = gauge = new FolderGauge();
                var folder = _folderBytes.TryGetValue(d.AppId, out var fb) ? fb.Bytes : null;
                // The folder counts only when the log says nothing: it's full size once Steam has reserved the space.
                var ratio = start is { DownloadTotal: > 0 } known && log?.Downloaded is { } done ? done / (double)known.DownloadTotal
                    : log is null ? gauge.Ratio(folder, SteamDownloads.DiskTotal(d, start)) : null;
                var (progress, total) = SteamDownloads.Measure(d, start, ratio);
                if (!_downloadRates.TryGetValue(d.AppId, out var rate)) _downloadRates[d.AppId] = rate = new DownloadRate();
                if (!d.Paused && progress is { } p && total > 0) rate.Add(now, (long)Math.Round(p * total));
                // Log Steam's own counts when they change, to see on a device which ones move during a download.
                var raw = $"{d.Raw}, log {phase} {start?.DownloadTotal}/{start?.StageTotal}{(log?.Stopped is { } why ? $" stopped: {why}" : "")}{(_steamUp ? "" : ", Steam closed")}, folder {folder}";
                if (_steamRaw.GetValueOrDefault(d.AppId) != raw)
                {
                    _steamRaw[d.AppId] = raw;
                    CrashLog.Note("Activity", $"Steam {d.AppId} {d.State}: {raw}");
                }
                var left = d.Paused ? null
                    : log is { BytesPerSecond: > 1 } && progress is { } at && total > 0 ? TimeSpan.FromSeconds((1 - at) * total / log.BytesPerSecond)
                    : phase == SteamPhase.Downloading ? null : rate.Left(total);
                items.Add(SteamDownloads.Describe(d, progress, total, left,
                    new SteamStatus(phase, log?.Stopped, _steamLog.BusyWithAnother(d.AppId), !_steamUp)));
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
    /// #267: asks first (focus on Cancel, hold A), then uninstalls inside Game Atlas: Steam games by deleting what Steam's
    /// own records name (#265). Xbox games open in Windows Settings,
    /// where the player confirms (#373). Anything that can't be done safely here, is handed to the store.
    /// </summary>
    private async Task UninstallAsync(Game game)
    {
        if (UninstallConfirm.IsOpen) return;
        var bytes = _installSizes.GetValueOrDefault(game.Id);
        var inApp = GameUninstaller.CanDoInApp(game);
        string? steamRoot = null;
        var storeOpen = false;
        switch (game.Store)
        {
            case StoreId.Steam:
                steamRoot = GameUninstaller.SteamRoot();
                if (steamRoot is null) inApp = false;
                else storeOpen = GameUninstaller.SteamRunning();
                break;
        }

        var choice = await UninstallConfirm.AskAsync(UninstallConfirmModel.For(game, bytes, inApp, storeOpen && inApp));
        Shell.Focus(FocusState.Programmatic);
        if (choice == UninstallChoice.Cancel) return;
        CloseGameOptions();
        if (!inApp || choice == UninstallChoice.UseStoreDialog)
        {
            await HandUninstallToStoreAsync(game);
            return;
        }

        switch (game.Store)
        {
            case StoreId.Steam:
                // #298: Steam is never closed or restarted. The manifest goes first, so a running Steam drops the game
                // from its installed list; then the folder.
                var manifest = GameAtlas.Core.Stores.SteamUninstall.Resolve(steamRoot!, game.StoreGameId)?.Manifest;
                await RunUninstallAsync(game, p => GameUninstaller.RemoveSteamAsync(game, steamRoot!, p));
                if (storeOpen && manifest is not null) _ = CheckSteamManifestGoneAsync(game, manifest);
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
    private async Task RunUninstallAsync(Game game, Func<IProgress<double>, Task<UninstallOutcome>> run)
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
            if (await ConfirmAsync($"Uninstall {game.Title} in the store?", outcome.Message + ".", "Open the store", "Not now"))
                await HandUninstallToStoreAsync(game);
        }
    }

    /// <summary>The store's own uninstall (#238); for an Xbox game, its page in Windows Settings (#373), never Game Atlas's own (#263).</summary>
    private async Task HandUninstallToStoreAsync(Game game)
    {
        var plan = GameManage.Uninstall(game, GameUninstaller.OwnFamily);
        CrashLog.Note("Uninstall", $"{game.Title}: handed to {game.Store}{(plan.Uri == GameManage.InstalledApps ? $", no package family in {game.StoreGameId}" : "")}");
        if (!await OpenStoreAsync(plan.Uri, plan.Toast)) return;
        _uninstalling[game.Id] = (game, DateTimeOffset.Now);
        SetUninstallActivity(game, game.Store == StoreId.Xbox ? "Waiting for Windows Settings" : "Waiting for the store", null);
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
