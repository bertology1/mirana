namespace GameAtlas.Core.Handheld;

/// <summary>#345: a checklist row's dot: green fine, amber worth a look, grey info.</summary>
public enum ReadyStatus { Good, Look, Info }

/// <summary>What the checklist reads from Windows (all read-only; null when it couldn't be read).</summary>
public sealed record ReadyFacts
{
    /// <summary>The power mode overlay GUIDs Windows keeps for plugged in and on battery.</summary>
    public string? PowerModePluggedIn { get; init; }
    public string? PowerModeOnBattery { get; init; }
    public bool HasBattery { get; init; } = true;
    public bool? GameMode { get; init; }
    public IReadOnlyList<BackgroundApp> Background { get; init; } = [];
    public int? StartupApps { get; init; }
    public string? GraphicsName { get; init; }
    public string? DriverVersion { get; init; }
    public string? DeviceMaker { get; init; }
    public bool? StorageSense { get; init; }
}

/// <summary>A user app running in the background, by its process name, with the memory it uses.</summary>
public sealed record BackgroundApp(string ProcessName, string Name, long Bytes);

/// <summary>One checklist row: what, its status and value, and the one action (a Windows Settings page or a toggle).</summary>
public sealed record ReadyRow(string Key, string Title, ReadyStatus Status, string Value, string Action, string? SettingsUri);

/// <summary>
/// #345: Get ready to play. Each row shows how a setting that matters for games stands and offers one action. Game
/// Atlas changes nothing itself: actions open the matching Windows Settings page (Store policy 10.2.8), except "Close
/// before games", which only closes apps the player picked, after they say OK. No performance claims are made.
/// </summary>
public static class ReadyToPlay
{
    public const string PowerKey = "power", GameModeKey = "gamemode", BackgroundKey = "background", StartupKey = "startup",
        DriverKey = "driver", StorageSenseKey = "storagesense";

    /// <summary>Windows' power mode overlays (Settings › Power › Power mode).</summary>
    public const string BestPerformance = "ded574b5-45a0-4f42-8737-46345c09c238", BestEfficiency = "961cc777-2547-4f9d-8174-7d86181b8a7a",
        BetterBattery = "3af9b8d9-7c97-431d-ad78-34a8bfea439f";

    public static string PowerModeName(string? overlay) => overlay?.Trim('{', '}').ToLowerInvariant() switch
    {
        BestPerformance => "Best performance",
        BestEfficiency => "Best power efficiency",
        BetterBattery => "Better battery",
        null => "Unknown",
        _ => "Balanced",
    };

    /// <summary>Processes never offered for "Close before games": Windows, Game Atlas, Lossless Scaling, the maker's apps.</summary>
    public static readonly IReadOnlyList<string> Protected =
    [
        "explorer", "dwm", "csrss", "winlogon", "services", "lsass", "svchost", "sihost", "ctfmon", "fontdrvhost", "searchhost",
        "startmenuexperiencehost", "shellexperiencehost", "textinputhost", "runtimebroker", "applicationframehost", "systemsettings",
        "securityhealthsystray", "msmpeng", "gamebar", "gamebarftserver", "gamebarpresencewriter", "xboxgamebarwidgets", "audiodg", "smartscreen",
        "gameatlas", "gameatlas.broker", "losslessscaling",
        "armourycrate", "armourycrateservice", "armourysocketserver", "asusoptimization", "legionspace", "legionzone", "lenovovantage",
        "msi center", "msicenter", "msi.centralserver",
    ];

    /// <summary>Apps the player would know and might want closed (shown first when present).</summary>
    public static readonly IReadOnlyDictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["discord"] = "Discord", ["onedrive"] = "OneDrive", ["msedge"] = "Microsoft Edge", ["chrome"] = "Google Chrome",
        ["firefox"] = "Firefox", ["spotify"] = "Spotify", ["teams"] = "Microsoft Teams", ["ms-teams"] = "Microsoft Teams",
        ["slack"] = "Slack", ["dropbox"] = "Dropbox", ["opera"] = "Opera", ["brave"] = "Brave", ["whatsapp"] = "WhatsApp",
    };

    public static bool IsProtected(string processName) =>
        Protected.Any(p => processName.Equals(p, StringComparison.OrdinalIgnoreCase)) || processName.StartsWith("GameAtlas", StringComparison.OrdinalIgnoreCase);

    /// <summary>The background list: protected processes out, the same app's processes added up, the biggest first.</summary>
    public static IReadOnlyList<BackgroundApp> Group(IEnumerable<(string ProcessName, long Bytes, string? Title)> processes) =>
        processes.Where(p => !IsProtected(p.ProcessName))
            .GroupBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BackgroundApp(g.Key, Known.TryGetValue(g.Key, out var n) ? n : g.Select(x => x.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? g.Key, g.Sum(x => x.Bytes)))
            .OrderByDescending(a => a.Bytes).ToList();

    public static IReadOnlyList<ReadyRow> Rows(ReadyFacts f, bool closeBeforeGames, IReadOnlyCollection<string> closeApps)
    {
        var rows = new List<ReadyRow>();

        var plugged = PowerModeName(f.PowerModePluggedIn);
        var battery = PowerModeName(f.PowerModeOnBattery);
        var power = f.HasBattery ? $"Plugged in: {plugged} · On battery: {battery}" : plugged;
        rows.Add(new(PowerKey, "Windows power mode", f.PowerModePluggedIn is null ? ReadyStatus.Info : plugged == "Best performance" ? ReadyStatus.Good : ReadyStatus.Look,
            power, "Set", "ms-settings:powersleep"));

        rows.Add(new(GameModeKey, "Game Mode", f.GameMode switch { true => ReadyStatus.Good, false => ReadyStatus.Look, _ => ReadyStatus.Info },
            f.GameMode switch { true => "On", false => "Off", _ => "Unknown" }, "Open", "ms-settings:gaming-gamemode"));

        var top = f.Background.Take(3).ToList();
        var total = f.Background.Sum(a => a.Bytes);
        var background = top.Count == 0 ? "None of note"
            : string.Join(", ", top.Select(a => a.Name)) + (f.Background.Count > 3 ? $" and {f.Background.Count - 3} more" : "") + $" · {Cleanup.Size(total)}";
        rows.Add(new(BackgroundKey, "Apps running in the background", total > 1L << 30 ? ReadyStatus.Look : ReadyStatus.Info, background,
            closeBeforeGames ? $"Close before games: On ({closeApps.Count})" : "Close before games: Off", null));

        rows.Add(new(StartupKey, "Apps that start with Windows", f.StartupApps is > 8 ? ReadyStatus.Look : ReadyStatus.Info,
            f.StartupApps is { } n ? $"{n} app{(n == 1 ? "" : "s")}" : "Unknown", "Review", "ms-settings:startupapps"));

        rows.Add(new(DriverKey, "Graphics driver", ReadyStatus.Info,
            f.GraphicsName is null ? "Unknown" : f.DriverVersion is { } v ? $"{f.GraphicsName} · {v}" : f.GraphicsName,
            f.DeviceMaker is { } maker ? $"Open {maker}" : "Open", null));

        rows.Add(new(StorageSenseKey, "Storage Sense", f.StorageSense switch { true => ReadyStatus.Good, _ => ReadyStatus.Info },
            f.StorageSense switch { true => "On", false => "Off", _ => "Unknown" }, "Open", "ms-settings:storagesense"));
        return rows;
    }

    /// <summary>The device maker's app for the Graphics driver row, from the PC's maker.</summary>
    public static string? MakerApp(string? manufacturer) => manufacturer?.ToUpperInvariant() switch
    {
        { } m when m.Contains("ASUS") => "Armoury Crate",
        { } m when m.Contains("LENOVO") => "Legion Space",
        { } m when m.Contains("MICRO-STAR") || m.Contains("MSI") => "MSI Center M",
        _ => null,
    };

    /// <summary>"Close before games": the picked apps running now, to ask about before a game starts.</summary>
    public static IReadOnlyList<BackgroundApp> ToClose(IEnumerable<BackgroundApp> running, IReadOnlyCollection<string> picked) =>
        running.Where(a => picked.Contains(a.ProcessName, StringComparer.OrdinalIgnoreCase) && !IsProtected(a.ProcessName)).ToList();
}
