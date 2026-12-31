using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Services;
using GameAtlas.Core.Stores;
using Microsoft.UI.Xaml;

namespace GameAtlas.App;

/// <summary>
/// #281: installing a Steam game without Steam's install window. Game Atlas's install screen picks the library, and Steam,
/// running hidden, is asked to install it there (see <see cref="SteamInstaller"/>). Steam is started hidden when it isn't
/// running and is never closed or restarted (#271). #291: if Steam hasn't taken the install after 30 s it's asked once
/// more; if it still doesn't, Game Atlas says so, with Steam's reason when it gives one, and Try again. Steam's own
/// install window opens only when the player chooses Open in Steam.
/// </summary>
public sealed partial class MainWindow
{
    private const string SteamKey = @"Software\Valve\Steam\ActiveProcess";

    private void InitSteamInstall()
    {
        SteamInstall.Sound += sound => _services.Sounds.Play(sound);
        SteamInstall.Hidden += () => Shell.Focus(FocusState.Programmatic);
        SteamInstall.RetryRequested += OnSteamInstallRetry;
        SteamInstall.OpenInSteamRequested += game => _ = HandInstallToStoreAsync(game, null); // the player's choice (#291)
    }

    /// <summary>Steam's signed-in account while it runs (0 or missing: nobody, or Steam isn't up yet).</summary>
    private static bool SteamSignedIn() =>
        uint.TryParse(Registries.Default.GetValue(RegistryRoot.CurrentUser, SteamKey, "ActiveUser"), out var user) && user != 0;

    private async Task InstallSteamAsync(Game game)
    {
        var appId = game.StoreGameId;
        var root = GameUninstaller.SteamRoot();
        if (root is null || string.IsNullOrEmpty(appId)) { await HandInstallToStoreAsync(game, null); return; }

        // Not signed in: nothing is written; Steam's window is where to sign in.
        var running = GameUninstaller.SteamRunning();
        if (running ? !SteamSignedIn() : SteamAccount.CurrentUser(root) is null)
        {
            ShowToast(new Toast("Sign in to Steam to install", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
            return;
        }

        var folders = await Task.Run(() => SteamDownloads.Folders(root));
        if (await Task.Run(() => SteamInstaller.RemoveLeftovers(folders, appId)))
            CrashLog.Note("Install", $"{game.Title}: removed a request Steam never read, from an earlier version");
        if (SteamInstaller.ExistingManifest(folders, appId) is { } existing)
        {
            // Already installed or mid-install: its progress shows in the bottom bar. Steam is asked to go on with it, in
            // case it's waiting or paused.
            ShowToast($"{game.Title} is already installing", StoreId.Steam);
            if (running) AskSteam(game, root, null);
            StartActivityPolling();
            _ = WatchDownloadAsync(game, root, Path.GetDirectoryName(existing)!, appId, await Task.Run(() => FolderBytes(game, Path.GetDirectoryName(existing)!, appId)) ?? 0);
            return;
        }

        var (libraries, info) = await Task.Run(() =>
        {
            var libs = SteamInstaller.Libraries(root, folders.Select(f => Path.GetDirectoryName(f) ?? f), DriveOf);
            SteamAppInfoEntry? entry = null;
            try
            {
                if (uint.TryParse(appId, out var id)) entry = SteamAppInfo.ReadFromSteam(root, new HashSet<uint> { id }).GetValueOrDefault(id);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException) { }
            return (libs, entry);
        });
        if (libraries.Count == 0) { await HandInstallToStoreAsync(game, null); return; }

        CloseGameOptions();
        var model = new SteamInstallModel(game.Title, appId, info?.DownloadBytes, info?.DiskBytes, libraries);
        var library = await SteamInstall.AskAsync(game, model);
        if (library is null) { Shell.Focus(FocusState.Programmatic); return; }
        await StartSteamInstallAsync(game, root, library, model);
    }

    /// <summary>A library's drive: "Internal SSD (C:)" with its size and free space; null when it isn't there now.</summary>
    private static (string Drive, long Total, long Free)? DriveOf(string root)
    {
        try
        {
            var path = Path.GetPathRoot(Path.GetFullPath(root));
            if (string.IsNullOrEmpty(path) || !Directory.Exists(root)) return null;
            var drive = new DriveInfo(path);
            if (!drive.IsReady) return null;
            var letter = path.TrimEnd('\\');
            var name = drive.VolumeLabel is { Length: > 0 } label ? label
                : drive.DriveType == DriveType.Removable ? "Removable drive" : "Local disk";
            return ($"{name} ({letter})", drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>
    /// Hands Steam the install (see <see cref="SteamInstaller.Command"/>). Steam can bring its main window up as it takes a
    /// command, whatever -silent says, so Game Atlas comes back in front if it had the front. False when it couldn't be asked.
    /// </summary>
    private bool AskSteam(Game game, string root, int? library)
    {
        var exe = Path.Combine(root, "steam.exe");
        if (SteamInstaller.Command(game.StoreGameId, library) is not { } args || !File.Exists(exe)) return false;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = false, WorkingDirectory = root, WindowStyle = System.Diagnostics.ProcessWindowStyle.Minimized,
            };
            foreach (var a in args) start.ArgumentList.Add(a);
            using var _ = System.Diagnostics.Process.Start(start);
        }
        catch (Exception ex) { CrashLog.Write("Install", ex); return false; }
        CrashLog.Note("Install", $"{game.Title}: asked Steam ({string.Join(' ', args)})");
        if (_windowActive) _ = StayInFrontOfSteamAsync();
        return true;
    }

    /// <summary>For 8 s after asking Steam: when Steam takes the front, Game Atlas takes it back. No other app is touched.</summary>
    private async Task StayInFrontOfSteamAsync()
    {
        for (var i = 0; i < 32; i++)
        {
            await Task.Delay(250);
            var front = GetForegroundWindow();
            if (front == _hwnd || ProcessTools.NameOf(front) is not { } name || !name.StartsWith("steam", StringComparison.OrdinalIgnoreCase)) continue;
            CrashLog.Note("Install", $"{name} came to the front; Game Atlas takes it back");
            BringToFront();
        }
    }

    private async Task StartSteamInstallAsync(Game game, string root, SteamLibrary library, SteamInstallModel model)
    {
        var appId = game.StoreGameId!;
        _steamRetry = (root, library);
        SteamDownloads.Waiting.TryRemove(appId, out _);
        string? reason = null;
        try
        {
            var before = await Task.Run(() => FolderBytes(game, library.Steamapps, appId)) ?? 0; // #296: left from an earlier try
            if (!GameUninstaller.SteamRunning())
            {
                if (!await StartSteamHiddenAsync(root))
                {
                    SteamInstall.Close();
                    CrashLog.Note("Install", $"{game.Title}: Steam didn't sign in");
                    ShowToast(new Toast("Sign in to Steam to install", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
                    return;
                }
                await Task.Delay(3000); // just signed in: it still reads the account's games
            }
            var number = await Task.Run(() => LibraryNumber(root, library));
            if (number is null) reason = "Steam doesn’t list this drive as a library any more.";
            // #291: watched for up to 30 s, then asked once more. Steam's own install window is never opened from here:
            // only if the player chooses Open in Steam.
            for (var attempt = 1; number is not null && attempt <= SteamInstaller.Attempts; attempt++)
            {
                await Task.Run(() => _steamLog.Read(root)); // up to now, so an earlier try's lines are left behind
                _steamLog.Forget(appId);
                if (!AskSteam(game, root, number)) break;

                // Steam takes it when it writes the game's manifest (usually 2–5 s), or its log says it's at work on it.
                string? refused = null;
                var until = DateTime.UtcNow + SteamInstaller.PickupWait;
                while (DateTime.UtcNow < until && refused is null)
                {
                    await Task.Delay(500);
                    var (manifest, log) = await Task.Run(() =>
                    {
                        _steamLog.Read(root);
                        return (SteamInstaller.ExistingManifest(SteamDownloads.Folders(root), appId), _steamLog.Get(appId, DateTime.Now));
                    });
                    refused = log?.Refused;
                    if (manifest is null && log is null or { Phase: SteamPhase.None }) continue;
                    var steamapps = manifest is null ? library.Steamapps : Path.GetDirectoryName(manifest)!;
                    CrashLog.Note("Install", $"{game.Title}: Steam took the install ({await Task.Run(() => ManifestState(steamapps, appId))}; library {number})");
                    SteamInstall.Close();
                    Shell.Focus(FocusState.Programmatic);
                    if (!Path.GetFullPath(steamapps).Equals(Path.GetFullPath(library.Steamapps), StringComparison.OrdinalIgnoreCase))
                    {
                        // Never silently on a drive the player didn't choose.
                        CrashLog.Note("Install", $"{game.Title}: Steam used another library than {number}");
                        ShowToast(new Toast($"Steam is installing it on {Path.GetPathRoot(steamapps)?.TrimEnd('\\')} instead", ToastKind.Attention, Detail: game.Title, Store: StoreId.Steam, HasAction: true),
                            ShowSteamDownloads);
                    }
                    StartActivityPolling();
                    if (!_syncing) _ = SyncAsync(announce: false); // the tile shows as installing
                    _ = WatchDownloadAsync(game, root, steamapps, appId, before);
                    return;
                }
                CrashLog.Note("Install", $"{game.Title}: {(refused is null ? $"Steam didn't take it in {SteamInstaller.PickupWait.TotalSeconds:0} s" : $"Steam refused it: {refused}")} (try {attempt} of {SteamInstaller.Attempts})");
                reason = null;
                if (refused is not null)
                {
                    (reason, var again) = SteamInstaller.Refusal(refused);
                    if (!again) break;
                }
                if (attempt < SteamInstaller.Attempts) await Task.Delay(refused is null ? 1000 : 10_000); // time for Steam to fetch the details
            }
        }
        catch (Exception ex) { CrashLog.Write("Install", ex); }
        InstallFailed(game, model, reason);
    }

    private static int? LibraryNumber(string root, SteamLibrary library)
    {
        string? vdf = null;
        try { vdf = File.ReadAllText(Path.Combine(root, "steamapps", "libraryfolders.vdf")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return SteamInstaller.LibraryNumber(vdf, library.Root, library.IsDefault);
    }

    /// <summary>Starts Steam hidden (-silent: no window over Game Atlas) and gives it up to a minute to sign in.</summary>
    private static async Task<bool> StartSteamHiddenAsync(string root)
    {
        GameUninstaller.StartSteam(root);
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(1000);
            if (GameUninstaller.SteamRunning() && SteamSignedIn()) return true;
        }
        return false;
    }

    private static long? FolderBytes(Game game, string steamapps, string appId) =>
        SteamDownloads.DownloadingBytes(new SteamDownload(appId, game.Title, InstallState.Installing, false, 0, 0, Library: steamapps));

    private static string ManifestState(string steamapps, string appId)
    {
        try { return SteamInstaller.Describe(File.ReadAllText(SteamInstaller.ManifestPath(steamapps, appId))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "manifest busy"; }
    }

    /// <summary>
    /// #296: Steam taking the install isn't the download starting (it can queue it and wait). For two minutes this
    /// looks for bytes moving, noting the manifest's state in the log every 30 s. If nothing moves, the bottom bar says
    /// "Waiting for Steam to start" and a toast offers Steam's Downloads page, as the player's choice (#291).
    /// Steam's log counts too: reserving space or checking files is Steam at work, and behind another download the two
    /// minutes start when that one is done. <paramref name="before"/>: what an earlier try left in the download folder.
    /// </summary>
    private async Task WatchDownloadAsync(Game game, string root, string steamapps, string appId, long before)
    {
        var started = DateTime.UtcNow;
        var lastNote = DateTime.MinValue;
        while (DateTime.UtcNow - started < TimeSpan.FromMinutes(2))
        {
            await Task.Delay(5000);
            var (manifest, folder) = await Task.Run(() =>
            {
                string? text = null;
                try { text = File.ReadAllText(SteamInstaller.ManifestPath(steamapps, appId)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                _steamLog.Read(root);
                return (text, FolderBytes(game, steamapps, appId));
            });
            if (manifest is null && !Directory.Exists(SteamInstaller.DownloadFolder(steamapps, appId)) &&
                SteamInstaller.ExistingManifest([steamapps], appId) is null)
            {
                CrashLog.Note("Install", $"{game.Title}: the manifest is gone (cancelled in Steam?)");
                return;
            }
            var log = _steamLog.Get(appId, DateTime.Now);
            if (log?.Stopped is { } why)
            {
                CrashLog.Note("Install", $"{game.Title}: Steam stopped it: {why}"); // the bottom bar says so
                return;
            }
            if (log is null or { Phase: SteamPhase.None } && _steamLog.BusyWithAnother(appId) && GameUninstaller.SteamRunning()) started = DateTime.UtcNow; // its turn comes after
            if (log is { Phase: not SteamPhase.None } || SteamInstaller.Moving(manifest, folder - before))
            {
                CrashLog.Note("Install", $"{game.Title}: {log?.Phase.ToString() ?? "moving"} ({SteamInstaller.Describe(manifest)}; folder {folder ?? 0} bytes)");
                SteamDownloads.Waiting.TryRemove(appId, out _);
                return;
            }
            if (DateTime.UtcNow - lastNote >= TimeSpan.FromSeconds(30))
            {
                lastNote = DateTime.UtcNow;
                CrashLog.Note("Install", $"{game.Title}: not moving yet ({SteamInstaller.Describe(manifest)}; Steam {(GameUninstaller.SteamRunning() ? "running" : "not running")})");
            }
        }
        CrashLog.Note("Install", $"{game.Title}: nothing downloaded in 2 minutes; Waiting for Steam shown");
        SteamDownloads.Waiting[appId] = true;
        StartActivityPolling();
        ShowToast(new Toast("Steam hasn’t started the download", ToastKind.Attention, Detail: game.Title, Store: StoreId.Steam, HasAction: true),
            ShowSteamDownloads);
    }

    /// <summary>#296: Steam's Downloads page, where a queued download can be started. Only when the player asks.</summary>
    private void ShowSteamDownloads()
    {
        try { _ = Windows.System.Launcher.LaunchUriAsync(new Uri("steam://open/downloads")); }
        catch (Exception ex) { CrashLog.Write("Install", ex); }
    }

    /// <summary>#291: "Steam didn't start the download", with Try again; Steam's window only if the player picks it.</summary>
    private void InstallFailed(Game game, SteamInstallModel model, string? reason)
    {
        CrashLog.Note("Install", $"{game.Title}: Steam didn't start the download; Try again shown");
        if (!_windowActive)
        {
            // Never over a game or another app: a toast that opens the message when the player holds View.
            ShowToast(new Toast("Steam didn’t start the download", ToastKind.Attention, Detail: game.Title, Store: StoreId.Steam, HasAction: true),
                () => SteamInstall.ShowFailed(game, model, reason));
            return;
        }
        SteamInstall.ShowFailed(game, model, reason);
    }

    private (string Root, SteamLibrary Library)? _steamRetry;

    private void OnSteamInstallRetry(Game game, SteamInstallModel model)
    {
        if (_steamRetry is not { } r) { SteamInstall.Close(); return; }
        CrashLog.Note("Install", $"{game.Title}: Try again");
        _ = StartSteamInstallAsync(game, r.Root, r.Library, model);
    }

    /// <summary>The store's own installer (#27): steam://install for Steam, the store's page for the others.</summary>
    private async Task HandInstallToStoreAsync(Game game, string? steamToast)
    {
        try
        {
            await Task.Run(() => GameLauncher.Launch(game.Launch));
            _installHandedOff = true;
            if (steamToast is not null)
                ShowToast(new Toast(steamToast, ToastKind.Attention, Store: game.Store, HasAction: true), ShowSteam);
            else ShowToast($"Opening the store to install {game.Title}…", game.Store);
        }
        catch (Exception ex) { ShowToast(LaunchErrors.Describe(game, ex)); }
    }

    /// <summary>Brings Steam's window to the front.</summary>
    private void ShowSteam()
    {
        try { _ = Windows.System.Launcher.LaunchUriAsync(new Uri("steam://open/main")); }
        catch (Exception ex) { CrashLog.Write("Install", ex); }
    }
}
