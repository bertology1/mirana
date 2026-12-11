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
                using var stream = new FileStream(Path.Combine(root, "appcache", "appinfo.vdf"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                if (uint.TryParse(appId, out var id)) entry = SteamAppInfo.Read(stream, new HashSet<uint> { id }).GetValueOrDefault(id);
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
        try
        {
            if (!GameUninstaller.SteamRunning())
            {
                // Started hidden (-silent: no window over Game Atlas), and given up to a minute to sign in.
                GameUninstaller.StartSteam(root);
                var up = false;
                for (var i = 0; i < 60 && !up; i++)
                {
                    await Task.Delay(1000);
                    up = GameUninstaller.SteamRunning() && SteamSignedIn();
                }
                if (!up)
                {
                    SteamInstall.Close();
                    CrashLog.Note("Install", $"{game.Title}: Steam didn't sign in");
                    ShowToast(new Toast("Sign in to Steam to install", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
                    return;
                }
                await Task.Delay(3000); // Steam reads its libraries once it's signed in
            }

            // #291: watched for up to 30 s, then written once more (Steam may still have been starting). Steam's own
            // install window is never opened from here: only if the player chooses Open in Steam.
            for (var attempt = 1; attempt <= SteamInstaller.Attempts; attempt++)
            {
                var written = await Task.Run(() => SteamInstaller.Write(library.Steamapps, appId, game.Title, installDir));
                if (written is null)
                {
                    var existing = SteamInstaller.ExistingManifest([library.Steamapps], appId) is not null;
                    CrashLog.Note("Install", $"{game.Title}: manifest not written ({(existing ? "one exists" : "folder not writable")})");
                    if (existing) { SteamInstall.Close(); StartActivityPolling(); return; }
                    break;
                }
                CrashLog.Note("Install", $"{game.Title}: manifest written to {library.Root} (try {attempt} of {SteamInstaller.Attempts})");
                StartActivityPolling();

                // Steam takes it when it rewrites the manifest or starts the download folder (usually 2–5 s).
                var until = DateTime.UtcNow + SteamInstaller.PickupWait;
                while (DateTime.UtcNow < until)
                {
                    await Task.Delay(500);
                    if (await Task.Run(() => SteamInstaller.Pickup(library.Steamapps, appId, written)) == InstallPickup.Started)
                    {
                        CrashLog.Note("Install", $"{game.Title}: Steam started the download");
                        SteamInstall.Close();
                        Shell.Focus(FocusState.Programmatic);
                        StartActivityPolling();
                        if (!_syncing) _ = SyncAsync(announce: false); // the tile shows as installing
                        return;
                    }
                }
                var removed = await Task.Run(() => SteamInstaller.RemoveIfUntouched(library.Steamapps, appId, written));
                CrashLog.Note("Install", $"{game.Title}: Steam didn't pick it up in {SteamInstaller.PickupWait.TotalSeconds:0} s; manifest {(removed ? "removed" : "kept (Steam changed it)")}");
                if (!removed) { SteamInstall.Close(); StartActivityPolling(); return; } // Steam has it after all
                if (attempt < SteamInstaller.Attempts) await Task.Delay(1000);
            }
        }
        catch (Exception ex) { CrashLog.Write("Install", ex); }
        InstallFailed(game, model);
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
