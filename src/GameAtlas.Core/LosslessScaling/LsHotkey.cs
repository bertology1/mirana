namespace GameAtlas.Core.LosslessScaling;

/// <summary>
/// Lossless Scaling's Scale shortcut (#112) as Windows virtual-key codes, read from Settings.xml where LS stores the
/// key as a WinForms <c>Keys</c> name ("S", "F10", "Home") and the modifiers as a comma-separated list
/// ("Control, Alt"). Game Atlas presses it with SendInput to turn scaling on or off while a game runs.
/// </summary>
public sealed record LsHotkey(ushort Key, IReadOnlyList<ushort> Modifiers, string Display)
{
    public const ushort VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12, VkWin = 0x5B;

    public static readonly LsHotkey Default = new(0x53, [VkControl, VkAlt], "Ctrl+Alt+S");

    public static LsHotkey Parse(string? key, string? modifiers)
    {
        if (string.IsNullOrWhiteSpace(key) || KeyCode(key.Trim()) is not { } vk) return Default;
        var mods = new List<ushort>();
        var names = new List<string>();
        foreach (var raw in (modifiers ?? "").Split([',', '+', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            (ushort Vk, string Name)? m = raw.ToLowerInvariant() switch
            {
                "control" or "ctrl" => (VkControl, "Ctrl"),
                "alt" or "menu" => (VkAlt, "Alt"),
                "shift" => (VkShift, "Shift"),
                "win" or "windows" or "lwin" => (VkWin, "Win"),
                _ => null,
            };
            if (m is { } found && !mods.Contains(found.Vk)) { mods.Add(found.Vk); names.Add(found.Name); }
        }
        names.Add(KeyName(key.Trim()));
        return new LsHotkey(vk, mods, string.Join("+", names));
    }

    private static string KeyName(string key) => key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]) ? key[1..] : key;

    /// <summary>The virtual-key code for a WinForms Keys name, or null when it isn't one we know.</summary>
    public static ushort? KeyCode(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0])) return char.ToUpperInvariant(name[0]);
        if (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1])) return name[1];
        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name[1..], out var f) && f is >= 1 and <= 24) return (ushort)(0x70 + f - 1);
        if (name.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && name.Length == 7 && char.IsDigit(name[6])) return (ushort)(0x60 + name[6] - '0');
        return name.ToLowerInvariant() switch
        {
            "home" => 0x24, "end" => 0x23, "insert" => 0x2D, "delete" => 0x2E, "pageup" or "prior" => 0x21, "pagedown" or "next" => 0x22,
            "space" => 0x20, "tab" => 0x09, "pause" => 0x13, "scroll" => 0x91, "oemtilde" => 0xC0,
            "up" => 0x26, "down" => 0x28, "left" => 0x25, "right" => 0x27,
            _ => null,
        };
    }
}
