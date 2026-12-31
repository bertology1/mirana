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
/// #281: installing a Steam game without Steam's window. Game Atlas's install screen picks the library; Game Atlas
/// writes a minimal app manifest there and Steam, running hidden, queues the download. Steam is started hidden when it
/// isn't running and is never closed or restarted (#271). #291: if Steam hasn't taken the install after 30 s, the manifest
/// Game Atlas wrote is removed (only if Steam never touched it) and written once more; if Steam still doesn't take it,
/// Game Atlas says so, with Try again. Steam's own install window opens only when the player chooses Open in Steam.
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
        if (SteamInstaller.ExistingManifest(folders, appId) is not null)
        {
            // Already installed or mid-install: never overwritten; its progress shows in the bottom bar.
            ShowToast($"{game.Title} is already installing", StoreId.Steam);
            StartActivityPolling();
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
        await StartSteamInstallAsync(game, root, library, SteamInstaller.InstallDir(game.Title, info?.InstallDir), model);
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

    private async Task StartSteamInstallAsync(Game game, string root, SteamLibrary library, string installDir, SteamInstallModel model)
    {
        var appId = game.StoreGameId!;
        _steamRetry = (root, library, installDir);
        SteamDownloads.Waiting.TryRemove(appId, out _);
        await Task.Run(() => _steamLog.Read(root)); // up to now, so an earlier try's lines are left behind
        _steamLog.Forget(appId);
        try
        {
            // #296: Steam reads new manifests most reliably as it starts, so when it isn't running the manifest is
            // written first and Steam started (hidden) after.
            var startSteam = !GameUninstaller.SteamRunning();
            var wait = SteamInstaller.PickupWaitFor(model.NeedBytes);
            // #291: watched for up to 30 s, then written once more. Steam's own install window is never opened from
            // here: only if the player chooses Open in Steam.
            for (var attempt = 1; attempt <= SteamInstaller.Attempts; attempt++)
            {
                // #296: a download folder left from an earlier try says nothing about this one.
                var folderWasThere = Directory.Exists(SteamInstaller.DownloadFolder(library.Steamapps, appId));
                var before = folderWasThere ? await Task.Run(() => FolderBytes(game, library.Steamapps, appId)) ?? 0 : 0;
                var written = await Task.Run(() => SteamInstaller.Write(library.Steamapps, appId, game.Title, installDir));
                if (written is null)
                {
                    var existing = SteamInstaller.ExistingManifest([library.Steamapps], appId) is not null;
                    CrashLog.Note("Install", $"{game.Title}: manifest not written ({(existing ? "one exists" : "folder not writable")})");
                    if (existing) { SteamInstall.Close(); StartActivityPolling(); _ = WatchDownloadAsync(game, root, library.Steamapps, appId, before); return; }
                    break;
                }
                CrashLog.Note("Install", $"{game.Title}: manifest written to {library.Root} (try {attempt} of {SteamInstaller.Attempts}; Steam {(startSteam ? "not running" : "running")}{(folderWasThere ? "; an old download folder is there" : "")})");
                if (startSteam && attempt == 1 && !await StartSteamHiddenAsync(root))
                {
                    await Task.Run(() => SteamInstaller.RemoveIfUntouched(library.Steamapps, appId, written));
                    SteamInstall.Close();
                    CrashLog.Note("Install", $"{game.Title}: Steam didn't sign in");
                    ShowToast(new Toast("Sign in to Steam to install", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
                    return;
                }
                StartActivityPolling();

                // Steam takes it when it rewrites the manifest or starts the download folder (usually 2–5 s).
                var until = DateTime.UtcNow + wait;
                while (DateTime.UtcNow < until)
                {
                    await Task.Delay(500);
                    if (await Task.Run(() => SteamInstaller.Pickup(library.Steamapps, appId, written, folderWasThere)) == InstallPickup.Started)
                    {
                        CrashLog.Note("Install", $"{game.Title}: Steam took the install ({await Task.Run(() => ManifestState(library.Steamapps, appId))})");
                        SteamInstall.Close();
                        Shell.Focus(FocusState.Programmatic);
                        StartActivityPolling();
                        if (!_syncing) _ = SyncAsync(announce: false); // the tile shows as installing
                        _ = WatchDownloadAsync(game, root, library.Steamapps, appId, before);
                        return;
                    }
                }
                var removed = await Task.Run(() => SteamInstaller.RemoveIfUntouched(library.Steamapps, appId, written));
                CrashLog.Note("Install", $"{game.Title}: Steam didn't pick it up in {wait.TotalSeconds:0} s; manifest {(removed ? "removed" : "kept (Steam changed it)")}");
                if (!removed) { SteamInstall.Close(); StartActivityPolling(); _ = WatchDownloadAsync(game, root, library.Steamapps, appId, before); return; } // Steam has it after all
                if (attempt < SteamInstaller.Attempts) await Task.Delay(1000);
            }
        }
        catch (Exception ex) { CrashLog.Write("Install", ex); }
        InstallFailed(game, model);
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
    private void InstallFailed(Game game, SteamInstallModel model)
    {
        CrashLog.Note("Install", $"{game.Title}: Steam didn't start the download; Try again shown");
        if (!_windowActive)
        {
            // Never over a game or another app: a toast that opens the message when the player holds View.
            ShowToast(new Toast("Steam didn’t start the download", ToastKind.Attention, Detail: game.Title, Store: StoreId.Steam, HasAction: true),
                () => SteamInstall.ShowFailed(game, model));
            return;
        }
        SteamInstall.ShowFailed(game, model);
    }

    private (string Root, SteamLibrary Library, string InstallDir)? _steamRetry;

    private void OnSteamInstallRetry(Game game, SteamInstallModel model)
    {
        if (_steamRetry is not { } r) { SteamInstall.Close(); return; }
        CrashLog.Note("Install", $"{game.Title}: Try again");
        _ = StartSteamInstallAsync(game, r.Root, r.Library, r.InstallDir, model);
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
