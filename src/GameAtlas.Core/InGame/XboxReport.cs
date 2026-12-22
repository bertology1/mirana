using System.Text.RegularExpressions;

namespace GameAtlas.Core.InGame;

/// <summary>
/// #366: View and Menu on an Xbox-class controller as its raw input device reports them: buttons 1-10 are A, B, X, Y, LB,
/// RB, View, Menu, LS and RS. Only devices with "IG_" in their name have that order (how Microsoft marks XInput
/// controllers); on others 7 and 8 are often the triggers.
/// </summary>
public static partial class XboxReport
{
    public const ushort LB = 5, RB = 6, View = 7, Menu = 8;

    public static PadButtons Buttons(ReadOnlySpan<ushort> pressed) =>
        (pressed.Contains(View) ? PadButtons.View : 0) | (pressed.Contains(Menu) ? PadButtons.Menu : 0)
        | (pressed.Contains(LB) ? PadButtons.LB : 0) | (pressed.Contains(RB) ? PadButtons.RB : 0);

    public static bool BothDown(ReadOnlySpan<ushort> pressed) => pressed.Contains(View) && pressed.Contains(Menu);

    public static bool IsXbox(string devicePath) => devicePath.Contains("IG_", StringComparison.OrdinalIgnoreCase);

    /// <summary>"0B05:1B4C", for the log; the rest of the path can identify the device.</summary>
    public static string Id(string devicePath) =>
        Ids().Match(devicePath) is { Success: true } m ? $"{m.Groups[1].Value}:{m.Groups[2].Value}".ToUpperInvariant() : "unknown";

    [GeneratedRegex(@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex Ids();
}
