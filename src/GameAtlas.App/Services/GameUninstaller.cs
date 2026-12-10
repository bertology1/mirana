using System.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace GameAtlas.App.Services;

/// <summary>How an uninstall Game Atlas does itself ended.</summary>
public sealed record UninstallOutcome(bool Done, string Message, bool OfferStore = false);

/// <summary>
/// #264-#267: uninstalls Xbox, Steam and GOG games inside Game Atlas. Every path goes through
/// <see cref="UninstallSafety"/> first, and everything removed is written to the crash log (no telemetry).
/// </summary>
public static class GameUninstaller
{
    /// <summary>Game Atlas's own package family name; never uninstalled, never opened in Settings (#263).</summary>
    public static string OwnFamily { get; } = ReadOwnFamily();

    private static string ReadOwnFamily()
    {
        try { return Package.Current.Id.FamilyName; } catch (Exception) { return ""; }
    }

    public static bool CanDoInApp(Game game) => game.Store is StoreId.Xbox or StoreId.Steam or StoreId.Gog;

    private static IReadOnlyList<string> Protected() => UninstallSafety.ProtectedFolders(
    [
        CrashLog.Folder,
        App.Services.DataDir,
        ReadOwnLocation(),
    ]);

    private static string? ReadOwnLocation()
    {
        try { return Package.Current.InstalledLocation.Path; } catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- Xbox (#263, #264)

    /// <summary>The game's installed package, verified (#263): its family or its folder, never Game Atlas's own.</summary>
    public static Task<PackageInfo?> FindXboxPackageAsync(Game game) => Task.Run(() =>
    {
        try
        {
            var pm = new PackageManager();
            IEnumerable<Package> found = XboxUninstall.IsFamilyName(game.StoreGameId)
                ? pm.FindPackagesForUser("", game.StoreGameId)
                : [];
            var list = found.Select(Info).Where(p => p is not null).Select(p => p!).ToList();
            if (XboxUninstall.Pick(list, game, OwnFamily) is { } byFamily) return byFamily;
            // The computed family name was wrong: look for the package installed in the game's folder.
            return XboxUninstall.Pick(pm.FindPackagesForUser("").Select(Info).Where(p => p is not null).Select(p => p!), game, OwnFamily);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Uninstall", ex);
            return null;
        }
    });

    private static PackageInfo? Info(Package p)
    {
        try
        {
            string? path = null;
            try { path = p.InstalledLocation?.Path; } catch (Exception) { }
            return new PackageInfo(p.Id.FamilyName, p.Id.FullName, path, p.IsFramework, p.IsResourcePackage, p.IsBundle);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Removes the package for this user, with progress (0-1).</summary>
    public static async Task<UninstallOutcome> RemoveXboxAsync(Game game, PackageInfo package, IProgress<double> progress)
    {
        if (string.Equals(package.FamilyName, OwnFamily, StringComparison.OrdinalIgnoreCase))
            return new(false, "That's Game Atlas, not the game: nothing was removed");
        CrashLog.Note("Uninstall", $"{game.Title}: removing package {package.FullName}");
        try
        {
            var op = new PackageManager().RemovePackageAsync(package.FullName);
            op.Progress = (_, p) => progress.Report(Math.Clamp(p.percentage / 100.0, 0, 1));
            var result = await op;
            if (result.IsRegistered || result.ExtendedErrorCode is { } e && e.HResult != 0)
            {
                CrashLog.Note("Uninstall", $"{game.Title}: Windows refused (0x{result.ExtendedErrorCode?.HResult:X8}) {result.ErrorText}");
                return new(false, WindowsReason(result.ExtendedErrorCode?.HResult ?? 0), OfferStore: true);
            }
            CrashLog.Note("Uninstall", $"{game.Title}: package removed");
            return new(true, $"{game.Title} was uninstalled");
        }
        catch (Exception ex)
        {
            CrashLog.Write("Uninstall", ex);
            return new(false, WindowsReason(ex.HResult), OfferStore: true);
        }
    }

    private static string WindowsReason(int hr) => (uint)hr switch
    {
        0x80073D02 => "The game is still running. Close it and try again",
        0x80073D19 or 0x80070005 => "Windows didn't allow Game Atlas to remove it",
        0x80073CFA => "Windows couldn't remove it",
        _ => $"Windows couldn't remove it (0x{hr:X8})",
    };

    // ---------------------------------------------------------------- Steam (#265)

    public static string? SteamRoot() => new SteamScanner(Registries.Default).FindSteamRoot();

    public static bool SteamRunning()
    {
        try { return Process.GetProcessesByName("steam").Length > 0; } catch (Exception) { return false; }
    }

    /// <summary>Asks Steam to shut down and waits (up to a minute) until steam.exe has exited.</summary>
    public static async Task<bool> CloseSteamAsync(string root)
    {
        try
        {
            var exe = Path.Combine(root, "steam.exe");
            if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe, "-shutdown") { UseShellExecute = false, WorkingDirectory = root });
            else await Windows.System.Launcher.LaunchUriAsync(new Uri("steam://exit"));
        }
        catch (Exception ex) { CrashLog.Write("Uninstall", ex); }
        for (var i = 0; i < 60; i++)
        {
            if (!SteamRunning()) return true;
            await Task.Delay(1000);
        }
        return !SteamRunning();
    }

    /// <summary>
    /// Starts Steam again after an uninstall closed it, in the background (-silent: no window over Game Atlas), so the
    /// store is left running as it was (reported on 0.20: Steam stayed closed).
    /// </summary>
    public static void StartSteam(string root)
    {
        try
        {
            if (SteamRunning()) return;
            var exe = Path.Combine(root, "steam.exe");
            if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe, "-silent") { UseShellExecute = false, WorkingDirectory = root });
        }
        catch (Exception ex) { CrashLog.Write("Uninstall", ex); }
    }

    /// <summary>
    /// Deletes the game's manifest, then its folder and workshop content, each checked by the safety rules. The manifest
    /// goes first: if a file is locked and the folder stays, Steam still shows the game as not installed.
    /// </summary>
    public static Task<UninstallOutcome> RemoveSteamAsync(Game game, string root, IProgress<double> progress) => Task.Run(() =>
    {
        if (SteamRunning()) return new UninstallOutcome(false, "The store is open. Close it and try again", OfferStore: true);
        var r = SteamUninstall.Resolve(root, game.StoreGameId);
        if (r is null) return new(false, "Couldn't find this game in the store's libraries", OfferStore: true);
        var guard = Protected();
        var dir = UninstallSafety.CheckFolder(r.GameDir, [r.Common], guard, DiskProbe.Instance);
        var manifest = UninstallSafety.CheckFile(r.Manifest, [r.SteamApps], guard, DiskProbe.Instance);
        if (!manifest.Allowed || !dir.Allowed && dir.Refusal != SafetyRefusal.Missing)
        {
            CrashLog.Note("Uninstall", $"{game.Title}: refused, {(manifest.Allowed ? dir : manifest).Reason}");
            return new(false, "Game Atlas didn't remove it: the folder isn't safe to delete", OfferStore: true);
        }
        try
        {
            SafeDelete.File(manifest);
            progress.Report(0.05);
            if (dir.Allowed) Log(game, r.GameDir, SafeDelete.Folder(dir));
            progress.Report(0.95);
            if (r.WorkshopDir is { } ws && UninstallSafety.CheckFolder(ws, [r.WorkshopContent], guard, DiskProbe.Instance) is { Allowed: true } w)
                Log(game, ws, SafeDelete.Folder(w));
            progress.Report(1);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Uninstall", ex);
            return new(false, "Some files couldn't be removed");
        }
        return Directory.Exists(r.GameDir)
            ? new(true, $"{game.Title} was uninstalled. Some files were in use and stay in its folder")
            : new(true, $"{game.Title} was uninstalled");
    });

    private static void Log(Game game, string path, DeleteResult d) =>
        CrashLog.Note("Uninstall", $"{game.Title}: removed {d.Files} files ({GameAtlas.Core.Activity.ActivityBoard.Size(d.Bytes)}), {d.Links} links from {path}"
            + (d.Complete ? "" : $"; {d.Failed.Count} couldn't be removed"));

    // ---------------------------------------------------------------- GOG (#266)

    /// <summary>Starts the game's own uninstaller silently; false when there is none or it didn't start.</summary>
    public static bool StartGogUninstaller(Game game)
    {
        var exe = GogUninstall.FindUninstaller(game.InstallDir, game.StoreGameId);
        if (exe is null || game.InstallDir is null) return false;
        var parent = Path.GetDirectoryName(game.InstallDir);
        var check = UninstallSafety.CheckFolder(game.InstallDir, [parent], Protected(), DiskProbe.Instance);
        if (!check.Allowed)
        {
            CrashLog.Note("Uninstall", $"{game.Title}: refused, {check.Reason}");
            return false;
        }
        try
        {
            // ShellExecute, so Windows can ask for permission when the game is in Program Files.
            var info = new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = game.InstallDir };
            info.Arguments = string.Join(" ", GogUninstall.SilentArgs);
            Process.Start(info);
            CrashLog.Note("Uninstall", $"{game.Title}: started {Path.GetFileName(exe)} silently");
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Uninstall", ex);
            return false;
        }
    }
}
