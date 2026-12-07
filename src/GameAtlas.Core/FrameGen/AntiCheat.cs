namespace GameAtlas.Core.FrameGen;

/// <summary>
/// Kernel anti-cheat in a game's folder (#135). LS draws over the game, which some anti-cheats treat as tampering, so
/// frame generation starts as Not recommended for these games and hotkeys are never sent to them.
/// </summary>
public static class AntiCheat
{
    /// <summary>Folder or file names (case-insensitive) that mean anti-cheat, and the name shown for each.</summary>
    public static readonly IReadOnlyList<(string Marker, string Name)> Markers =
    [
        ("EasyAntiCheat", "Easy Anti-Cheat"),
        ("EasyAntiCheat_EOS", "Easy Anti-Cheat"),
        ("BattlEye", "BattlEye"),
        ("BEService.exe", "BattlEye"),
        ("BEService_x64.exe", "BattlEye"),
        ("vgc.exe", "Vanguard"),
        ("vgk.sys", "Vanguard"),
        ("xigncode", "XIGNCODE3"),
        ("x3.xem", "XIGNCODE3"),
        ("nProtect", "nProtect GameGuard"),
        ("GameGuard", "nProtect GameGuard"),
        ("mhyprot2.sys", "mhyprot"),
        ("mhyprot3.sys", "mhyprot"),
        ("mhyprot.sys", "mhyprot"),
    ];

    /// <summary>The anti-cheat found in <paramref name="installDir"/> (two levels down), or null.</summary>
    public static string? Detect(string? installDir, int depth = 2)
    {
        if (installDir is null || !Directory.Exists(installDir)) return null;
        try { return Scan(installDir, depth); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Scan(string dir, int depth)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
        {
            var name = Path.GetFileName(entry);
            foreach (var (marker, shown) in Markers)
                if (name.Equals(marker, StringComparison.OrdinalIgnoreCase)) return shown;
        }
        if (depth <= 0) return null;
        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            try { if (Scan(sub, depth - 1) is { } found) return found; }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>Whether the game counts as using anti-cheat: the player's Yes/No, else the detection.</summary>
    public static bool Uses(AntiCheatSetting setting, string? detected) => setting switch
    {
        AntiCheatSetting.Yes => true,
        AntiCheatSetting.No => false,
        _ => detected is not null,
    };
}
