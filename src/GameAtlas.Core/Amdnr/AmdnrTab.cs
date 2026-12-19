using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Amdnr;

/// <summary>#340: what the broker reads about the device for the AMDNR tab (CPU and GPU names, AMD's driver).</summary>
/// <param name="AdrenalinVersion">AMD Software's version ("26.9.1"), from the display driver's registry key.</param>
/// <param name="HipRuntime">amdhip64_7.dll is in System32 (AMDNR needs it; Adrenalin 26.9.1 installs it).</param>
public sealed record AmdnrDevice(string? CpuName, string? GpuName, string? AdrenalinVersion, bool HipRuntime);

/// <summary>#340: whether the AMDNR tab shows, and whether AMDNR can run.</summary>
public enum AmdnrGate { Hidden, NeedsDriver, Ready }

/// <summary>#340: AMDNR in the running game, read from the game's own folder only.</summary>
public sealed record AmdnrInGame(bool Installed, string? Version);

/// <summary>What the broker knows when it builds the tab.</summary>
public sealed record AmdnrFacts(
    AmdnrDevice Device,
    string? LauncherPath,
    string? LauncherVersion,
    string? GameTitle,
    AmdnrInGame? InGame,
    bool AntiCheat);

/// <summary>
/// #340: the widget's AMDNR tab. AMDNR (by 3zwr1) is a third-party mod; Game Atlas never downloads or ships it, nor its
/// launcher: the tab links to the official release page, the player saves the launcher themselves, and Game Atlas finds
/// it, opens it and shows whether AMDNR is in the running game. None of AMDNR's own code, records or UI is used.
/// </summary>
public static class AmdnrTab
{
    public const string TabId = "amdnr", Label = "AMDNR";
    public const string ReleasesUrl = "https://github.com/3zwr1/AMD-NR---OptiScaler/releases/latest";
    public const string LauncherName = "AMDNR-Launcher.exe";
    public const string MinAdrenalin = "26.9.1";

    public const string DeviceId = "nr:device", LauncherId = "nr:launcher", GameId = "nr:game", GetId = "nr:get",
        OpenId = "nr:open", ToggleId = "nr:toggle", MenuId = "nr:menu";
    public const string Status = "Status", WhilePlaying = "While playing";

    public const string Title = "AMDNR (third-party)";
    public const string Credit = "AMDNR by 3zwr1 · Experimental";
    public const string RiskNote = "Unofficial mod, not made by AMD or Game Atlas. Uses models derived from NVIDIA DLSS. " +
        "Experimental, with a large frame-rate cost. Use at your own risk.";
    public const string AntiCheatNote = "This game uses anti-cheat. AMDNR may get you banned.";
    public const string GetHelp = "Opens the official release page on the desktop. Save " + LauncherName +
        " in Downloads; Game Atlas finds it there. Game Atlas never downloads AMDNR.";
    public const string OpenHelp = "Opens on the desktop. Quit the game before installing or updating AMDNR in it.";
    public const string KeysWhenClosed = "Sent to the game when you close Game Bar";

    /// <summary>Virtual keys AMDNR uses: Home toggles Neural Rendering, Insert opens its menu.</summary>
    public const ushort HomeKey = 0x24, InsertKey = 0x2D;

    public static bool IsRow(string? id) => id is not null && id.StartsWith("nr:", StringComparison.Ordinal);

    // ---- Gating ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Chips with 12 or more RDNA 3 compute units, by the names Windows reports (CPU or GPU). Updatable: add a name here.
    /// The base Z1 (4 CUs), 760M/740M (8/4 CUs), 860M/840M (8/4 CUs) and Intel chips aren't on it.
    /// </summary>
    public static readonly IReadOnlyList<string> SupportedChips = ["Z1 Extreme", "Z2 Extreme", "780M", "880M", "890M"];

    /// <summary>Names that look like a supported one but aren't (checked first).</summary>
    public static readonly IReadOnlyList<string> ExcludedChips = ["Z2 Go", "Z2 A", "760M", "740M", "860M", "840M"];

    public static bool ChipSupported(AmdnrDevice device)
    {
        foreach (var name in new[] { device.GpuName, device.CpuName })
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (ExcludedChips.Any(x => Contains(name, x))) return false;
        }
        return SupportedChips.Any(x => Contains(device.GpuName, x) || Contains(device.CpuName, x));
    }

    public static AmdnrGate Gate(AmdnrDevice device) =>
        !ChipSupported(device) ? AmdnrGate.Hidden
        : !DriverNewEnough(device.AdrenalinVersion) || !device.HipRuntime ? AmdnrGate.NeedsDriver
        : AmdnrGate.Ready;

    /// <summary>What's missing on a supported chip, or null.</summary>
    public static string? DriverProblem(AmdnrDevice device) =>
        !DriverNewEnough(device.AdrenalinVersion) ? $"Needs Adrenalin {MinAdrenalin} or newer" +
            (device.AdrenalinVersion is { Length: > 0 } v ? $" (this device has {v})" : "")
        : !device.HipRuntime ? "AMD's HIP runtime (amdhip64_7.dll) is missing. Reinstall Adrenalin " + MinAdrenalin + " or newer."
        : null;

    public static bool DriverNewEnough(string? version) => Compare(version, MinAdrenalin) >= 0;

    /// <summary>Dotted versions compared part by part ("26.10.1" is newer than "26.9.1"); unreadable is oldest.</summary>
    public static int Compare(string? a, string? b)
    {
        var x = Parts(a);
        var y = Parts(b);
        if (x is null) return y is null ? 0 : -1;
        if (y is null) return 1;
        for (var i = 0; i < Math.Max(x.Count, y.Count); i++)
        {
            var c = (i < x.Count ? x[i] : 0).CompareTo(i < y.Count ? y[i] : 0);
            if (c != 0) return c;
        }
        return 0;
    }

    private static List<int>? Parts(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        var parts = new List<int>();
        foreach (var p in version.Trim().TrimStart('v', 'V').Split('.'))
        {
            var digits = new string(p.TakeWhile(char.IsDigit).ToArray());
            if (digits.Length == 0) break;
            parts.Add(int.Parse(digits));
        }
        return parts.Count == 0 ? null : parts;
    }

    // ---- Finding the launcher ----------------------------------------------------------------------------------------

    /// <summary>Where a launcher the player saved is looked for, in order: Game Atlas's own folder, then Downloads, the desktop.</summary>
    public static IReadOnlyList<string> LauncherFolders(string dataDir, string userProfile, string? desktop, string? localAppData) =>
        new[]
        {
            Path.Combine(dataDir, "ThirdParty", "AMDNR"),
            Path.Combine(userProfile, "Downloads"),
            desktop,
            localAppData is null ? null : Path.Combine(localAppData, "Programs", "AMDNR"),
        }.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f!).ToList();

    /// <summary>The first launcher found (also a browser's "AMDNR-Launcher (1).exe" copy), else null.</summary>
    public static string? FindLauncher(IEnumerable<string> folders, Func<string, IEnumerable<string>> listExes)
    {
        foreach (var folder in folders)
        {
            IEnumerable<string> files;
            try { files = listExes(folder); }
            catch (Exception) { continue; }
            var exact = files.FirstOrDefault(f => FileName(f).Equals(LauncherName, StringComparison.OrdinalIgnoreCase));
            var copy = files.Where(f => FileName(f).StartsWith("AMDNR-Launcher", StringComparison.OrdinalIgnoreCase)
                && f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).LastOrDefault();
            if ((exact ?? copy) is { } found) return found;
        }
        return null;
    }

    // ---- AMDNR in the game ---------------------------------------------------------------------------------------------

    /// <summary>DLL names OptiScaler (which AMDNR builds on) is loaded as, next to the game's exe.</summary>
    public static readonly IReadOnlyList<string> ProxyNames = ["dxgi.dll", "winmm.dll", "version.dll", "dbghelp.dll", "wininet.dll", "winhttp.dll", "d3d12.dll", "OptiScaler.dll"];

    /// <summary>
    /// Whether AMDNR is in the game, from files in the game's folder only (never AMDNR's own records): its runtime
    /// (LmxxfNrRuntime.*), or a [DlssNr] section in OptiScaler.ini. The version is the proxy DLL's, when it has one.
    /// </summary>
    /// <param name="folders">The exe's folder first, then the install folder.</param>
    public static AmdnrInGame InGame(IEnumerable<string> folders, Func<string, IEnumerable<string>> listFiles,
        Func<string, string?> readText, Func<string, string?> fileVersion)
    {
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IReadOnlyList<string> files;
            try { files = listFiles(folder).ToList(); }
            catch (Exception) { continue; }
            var runtime = files.Any(f => FileName(f).StartsWith("LmxxfNrRuntime.", StringComparison.OrdinalIgnoreCase));
            var ini = files.FirstOrDefault(f => FileName(f).Equals("OptiScaler.ini", StringComparison.OrdinalIgnoreCase));
            var section = ini is not null && HasSection(readText(ini), "DlssNr");
            if (!runtime && !section) continue;
            string? version = null;
            foreach (var name in ProxyNames)
            {
                var dll = files.FirstOrDefault(f => FileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
                if (dll is not null && fileVersion(dll) is { Length: > 0 } v) { version = v; break; }
            }
            return new AmdnrInGame(true, version);
        }
        return new AmdnrInGame(false, null);
    }

    public static bool HasSection(string? ini, string section) =>
        ini is not null && ini.Split('\n').Any(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));

    // ---- Rows ----------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<WidgetRowView> Rows(AmdnrFacts f)
    {
        var rows = new List<WidgetRowView>();
        string? group = Status;
        void Info(string id, string label, string value, string help)
        {
            rows.Add(new WidgetRowView(id, "Stepper", label, value, help, false, null, false, true, group));
            group = null;
        }
        var problem = DriverProblem(f.Device);
        Info(DeviceId, "Device", problem is null ? "Supported ✓" : "Needs a driver update",
            problem ?? ChipName(f.Device) ?? "A chip AMDNR supports");
        if (problem is not null) return rows;

        Info(LauncherId, "AMDNR Launcher", f.LauncherPath is null ? "Not on this device" : f.LauncherVersion ?? "Found",
            f.LauncherPath is null ? "Save it from the official release page" : f.LauncherPath);
        if (f.GameTitle is { } game)
            Info(GameId, $"In {game}", f.InGame is { Installed: true } g ? g.Version ?? "Installed" : "Not installed",
                f.InGame is { Installed: true } ? "Read from the game's folder" : "Install it with the AMDNR Launcher, with the game closed");

        if (f.LauncherPath is null)
            rows.Add(new WidgetRowView(GetId, "Link", "Get AMDNR Launcher", "↗", GetHelp, false, null, false, false));
        else
            rows.Add(new WidgetRowView(OpenId, "Link", "Open AMDNR Launcher", "↗", OpenHelp, false, null, false, false));

        if (f.InGame is { Installed: true })
        {
            rows.Add(new WidgetRowView(ToggleId, "Link", "Toggle Neural Rendering", "Home", KeysWhenClosed, false, null, false, false, WhilePlaying));
            rows.Add(new WidgetRowView(MenuId, "Link", "Open AMDNR menu", "Insert",
                KeysWhenClosed + ". Then the D-pad moves, A selects, B closes the menu.", false, null, false, false));
        }
        return rows;
    }

    /// <summary>The chip's name for the Device row: the GPU's, else the CPU's.</summary>
    public static string? ChipName(AmdnrDevice device) =>
        SupportedChips.Select(c => Contains(device.GpuName, c) ? device.GpuName : Contains(device.CpuName, c) ? device.CpuName : null)
            .FirstOrDefault(n => n is not null)?.Trim();

    /// <summary>The file's name, with either separator (Windows paths are tested on Linux too).</summary>
    private static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static bool Contains(string? name, string part) =>
        name is not null && System.Text.RegularExpressions.Regex.IsMatch(name, $@"(^|[^A-Za-z0-9]){System.Text.RegularExpressions.Regex.Escape(part)}($|[^A-Za-z0-9])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}
