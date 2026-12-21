namespace GameAtlas.Core.Ai;

/// <summary>
/// #337: Windows' Automatic Super Resolution (Auto SR) upscales games with the AI chip. Findings (docs/ai.md): Windows
/// gives apps no supported way to read or change it per game; it's set in Windows Settings › System › Display › Graphics
/// (per app) and, while playing, in Game Bar. Microsoft lists it as a preview on the ROG Xbox Ally X only among
/// handhelds. So Game Atlas shows a row that opens Windows' Graphics page, only there, and changes nothing itself.
/// </summary>
public static class AutoSr
{
    /// <summary>Windows Settings › System › Display › Graphics, where Auto SR is set per app.</summary>
    public const string SettingsUri = "ms-settings:display-advancedgraphics";

    /// <summary>Whether to show the Auto SR row on this handheld (its name from <see cref="Updates.Handhelds"/>).</summary>
    public static bool Supported(string? handheld) => handheld == "ROG Xbox Ally X";

    public const string Title = "Auto SR (Windows)";

    public const string Detail = "Windows can upscale this game with the AI chip. Opens Windows' Graphics settings, where it's set per game.";
}
