using GameAtlas.Core.Navigation;
using System.Diagnostics;
using GameAtlas.Core.Handheld;
using GameAtlas.Core.Stores;
using Microsoft.Win32;

namespace GameAtlas.App.Services;

/// <summary>
/// #344/#345: what Clean up &amp; get ready to play reads from Windows. Only reads: the registry, the process list and
/// the system drive. Changes go through Windows Settings pages, or "Close before games" after the user says OK.
/// </summary>
public static class ReadyReader
{
    private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static ReadyFacts Facts()
    {
        var maker = Read(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer") as string;
        var (gpu, driver) = Graphics();
        return new ReadyFacts
        {
            PowerModePluggedIn = Read(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayAcPowerScheme") as string,
            PowerModeOnBattery = Read(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActiveOverlayDcPowerScheme") as string,
            HasBattery = HasBattery(),
            // Windows has Game Mode on unless this is 0.
            GameMode = Read(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") is int g ? g != 0 : true,
            Background = Background(),
            StartupApps = StartupApps(),
            GraphicsName = gpu,
            DriverVersion = driver,
            DeviceMaker = ReadyToPlay.MakerApp(maker),
            StorageSense = Read(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01") is int s ? s != 0 : null,
        };
    }

    private static object? Read(RegistryKey root, string key, string name)
    {
        try
        {
            using var k = root.OpenSubKey(key);
            return k?.GetValue(name);
        }
        catch (Exception) { return null; }
    }

    internal static bool HasBattery()
    {
        try { return Windows.System.Power.PowerManager.BatteryStatus != Windows.System.Power.BatteryStatus.NotPresent; }
        catch (Exception) { return true; }
    }

    private static (string? Name, string? Version) Graphics()
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(DisplayClass);
            if (cls is null) return (null, null);
            foreach (var sub in cls.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)).Order())
            {
                try
                {
                    using var k = cls.OpenSubKey(sub);
                    if (k?.GetValue("DriverDesc") is not string desc || desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)) continue;
                    return (desc, k.GetValue("DriverVersion") as string);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return (null, null);
    }

    /// <summary>Apps that start with Windows: Run entries (yours and the PC's) and the Startup folder, less those turned off.</summary>
    private static int? StartupApps()
    {
        try
        {
            var count = 0;
            foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using var run = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                using var approved = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
                foreach (var name in run?.GetValueNames() ?? Array.Empty<string>())
                    if (!Disabled(approved, name)) count++;
            }
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            using var approvedFolder = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder");
            if (Directory.Exists(folder))
                foreach (var file in Directory.EnumerateFiles(folder))
                    if (!Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && !Disabled(approvedFolder, Path.GetFileName(file))) count++;
            return count;
        }
        catch (Exception) { return null; }
    }

    // Task Manager's on/off: the first byte is odd when the app is turned off.
    private static bool Disabled(RegistryKey? approved, string name) => approved?.GetValue(name) is byte[] { Length: > 0 } b && (b[0] & 1) == 1;

    /// <summary>Apps running in the background now: this session's processes using 80 MB or more, grouped by app.</summary>
    public static IReadOnlyList<BackgroundApp> Background()
    {
        var session = Process.GetCurrentProcess().SessionId;
        var list = new List<(string, long, string?)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.SessionId != session) continue;
                var bytes = p.WorkingSet64;
                if (bytes < 80L << 20) continue;
                string? title = null;
                try { title = p.MainWindowTitle; } catch (Exception) { }
                list.Add((p.ProcessName, bytes, title));
            }
            catch (Exception) { }
            finally { p.Dispose(); }
        }
        return ReadyToPlay.Group(list);
    }

    /// <summary>Asks the picked apps to close the way their own close button would. Nothing is ever ended by force.</summary>
    public static int Close(IEnumerable<string> processNames)
    {
        var asked = 0;
        foreach (var name in processNames.Where(n => !ReadyToPlay.IsProtected(n)))
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) asked++; }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
        return asked;
    }

    /// <summary>The system drive: total and free bytes.</summary>
    public static (string Name, long Total, long Free)? SystemDrive()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            var d = new DriveInfo(root);
            return (root.TrimEnd('\\'), d.TotalSize, d.AvailableFreeSpace);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Where Clean up looks: Steam's libraries, Windows' temp folder, crash dumps and Game Atlas's artwork cache.</summary>
    public static CleanupRoots Roots(string dataDir)
    {
        var steamApps = new List<string>();
        try
        {
            if (GameUninstaller.SteamRoot() is { } root)
            {
                var libraries = new List<string> { root };
                var folders = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (File.Exists(folders)) libraries.AddRange(SteamScanner.ParseLibraryFolders(File.ReadAllText(folders)));
                steamApps.AddRange(libraries.Select(l => Path.Combine(l, "steamapps")).Distinct(StringComparer.OrdinalIgnoreCase));
            }
        }
        catch (Exception ex) { CrashLog.Write("Clean up · Steam libraries", ex); }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new CleanupRoots(steamApps, Path.GetTempPath(), string.IsNullOrEmpty(local) ? null : Path.Combine(local, "CrashDumps"), Path.Combine(dataDir, "art"));
    }

    /// <summary>The device maker's app (Armoury Crate, Legion Space, MSI Center M); false when it isn't installed.</summary>
    public static async Task<bool> OpenMakerAppAsync()
    {
        try
        {
            // #375: found in Windows' own app list and opened through it, like any app in the Start menu.
            if (await Task.Run(() => StartMenuItems.MakerApp(AppsFolder.List())) is { } app)
            {
                CrashLog.Note("Open maker app", app.Name);
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{app.Id}") { UseShellExecute = true });
                return true;
            }
        }
        catch (Exception ex) { CrashLog.Write("Open maker app", ex); }
        return false;
    }
}
