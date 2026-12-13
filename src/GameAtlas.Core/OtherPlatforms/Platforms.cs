namespace GameAtlas.Core.OtherPlatforms;

/// <summary>A platform as Game Atlas shows it: a short text badge, never a logo (#306).</summary>
/// <param name="Name">The badge text and the name in lists: "PS1".</param>
/// <param name="Hue">The colour (0–360) of its generated tiles when a game has no art (#307).</param>
/// <param name="FileTypes">File types to tick when the program isn't recognised.</param>
public sealed record PlatformInfo(string Name, int Hue, IReadOnlyList<string> FileTypes);

/// <summary>
/// The platforms to choose from (#306), and the built-in presets for programs Game Atlas recognises. Both are static
/// data in the package, changed only by a Store update, never fetched.
/// </summary>
public static class Platforms
{
    public static readonly IReadOnlyList<PlatformInfo> All =
    [
        new("PS1", 265, [".cue", ".chd", ".pbp", ".m3u", ".iso"]),
        new("PS2", 220, [".iso", ".chd", ".cso"]),
        new("PSP", 200, [".iso", ".cso", ".pbp", ".chd"]),
        new("NES", 0, [".nes"]),
        new("SNES", 290, [".sfc", ".smc"]),
        new("N64", 130, [".z64", ".n64", ".v64"]),
        new("GameCube", 250, [".iso", ".gcm", ".rvz", ".gcz", ".ciso"]),
        new("Wii", 190, [".iso", ".rvz", ".wbfs", ".gcz", ".ciso"]),
        new("Wii U", 180, [".wud", ".wux", ".wua", ".rpx"]),
        new("GB", 95, [".gb"]),
        new("GBC", 160, [".gbc", ".gb"]),
        new("GBA", 240, [".gba"]),
        new("NDS", 210, [".nds"]),
        new("Genesis", 15, [".md", ".gen", ".bin"]),
        new("Saturn", 35, [".cue", ".chd", ".m3u"]),
        new("Dreamcast", 25, [".gdi", ".cdi", ".chd", ".m3u"]),
        new("Arcade", 330, [".zip"]),
    ];

    public static PlatformInfo? Find(string? name) =>
        name is null ? null : All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The generated tile's hue for a platform: its own, or one from the name for a platform not in the list.</summary>
    public static int HueOf(string platform)
    {
        if (Find(platform) is { } p) return p.Hue;
        var h = 0u;
        foreach (var c in platform) h = unchecked(h * 31 + c);
        return (int)(h % 360);
    }

    /// <summary>Every file type any platform uses, for the File types step's extra choices.</summary>
    public static IReadOnlyList<string> KnownFileTypes { get; } =
        All.SelectMany(p => p.FileTypes).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>What a recognised program fills in (#306): its platforms, file types and launch options.</summary>
public sealed record LaunchPreset(string Name, IReadOnlyList<string> ExePrefixes, IReadOnlyList<string> Platforms, IReadOnlyList<string> FileTypes, string Arguments)
{
    public bool Matches(string exePath)
    {
        var file = OtherLaunch.FileName(exePath);
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && ExePrefixes.Any(p => file.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }
}

public static class LaunchPresets
{
    /// <summary>Static data: recognised by the .exe's file name. The user can change everything they fill in.</summary>
    public static readonly IReadOnlyList<LaunchPreset> All =
    [
        new("DuckStation", ["duckstation"], ["PS1"], [".cue", ".chd", ".pbp", ".m3u", ".iso"], "-batch -fullscreen \"{file}\""),
        new("PCSX2", ["pcsx2"], ["PS2"], [".iso", ".chd", ".cso"], "-batch -fullscreen \"{file}\""),
        new("PPSSPP", ["ppsspp"], ["PSP"], [".iso", ".cso", ".pbp", ".chd"], "--fullscreen \"{file}\""),
        new("Dolphin", ["dolphin"], ["GameCube", "Wii"], [".iso", ".gcm", ".rvz", ".gcz", ".ciso", ".wbfs"], "-b -e \"{file}\""),
        new("Cemu", ["cemu"], ["Wii U"], [".wud", ".wux", ".wua", ".rpx"], "-f -g \"{file}\""),
        new("mGBA", ["mgba"], ["GBA", "GBC", "GB"], [".gba", ".gbc", ".gb"], "-f \"{file}\""),
        new("Snes9x", ["snes9x"], ["SNES"], [".sfc", ".smc"], "-fullscreen \"{file}\""),
        new("melonDS", ["melonds"], ["NDS"], [".nds"], "-f \"{file}\""),
        new("Flycast", ["flycast"], ["Dreamcast"], [".gdi", ".cdi", ".chd", ".m3u"], "\"{file}\""),
        new("Redream", ["redream"], ["Dreamcast"], [".gdi", ".cdi", ".chd", ".cue"], "\"{file}\""),
    ];

    public static LaunchPreset? For(string? exePath) =>
        string.IsNullOrWhiteSpace(exePath) ? null : All.FirstOrDefault(p => p.Matches(exePath));

    /// <summary>
    /// The File types and Launch options a new launcher starts with: the preset's when the program is recognised (its
    /// file types narrowed to the platform's when they overlap), else the platform's file types and "{file}".
    /// </summary>
    public static (List<string> FileTypes, string Arguments) Defaults(string? exePath, string? platform)
    {
        var preset = For(exePath);
        var info = Platforms.Find(platform);
        if (preset is not null)
        {
            var types = info is null ? preset.FileTypes.ToList()
                : preset.FileTypes.Where(t => info.FileTypes.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
            return (types.Count > 0 ? types : preset.FileTypes.ToList(), preset.Arguments);
        }
        return (info?.FileTypes.ToList() ?? [], OtherLaunch.DefaultArguments);
    }

    /// <summary>The platform to suggest first for a recognised program.</summary>
    public static string? SuggestedPlatform(string? exePath) => For(exePath)?.Platforms.FirstOrDefault();
}
