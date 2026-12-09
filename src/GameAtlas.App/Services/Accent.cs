using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>
/// #232: the Ultraviolet accent, matching the app icon. A pair: <see cref="Fill"/> for surfaces (toggles when on,
/// slider and progress fills, primary buttons, the focus glow) with white text on it, and the lighter
/// <see cref="Line"/> for thin lines, small icons, dots and small text, where the fill is too dim on the dark
/// background. Never white text on <see cref="Line"/>. The white focus ring and the status colours don't change.
/// App.xaml has the same pair as AccentFill / AccentLine and their brushes.
/// </summary>
public static class Accent
{
    public static readonly Color Fill = Color.FromArgb(255, 0x7A, 0x5C, 0xFF);
    public static readonly Color Line = Color.FromArgb(255, 0xA8, 0x93, 0xFF);

    /// <summary>The fill accent at <paramref name="alpha"/> (0–255): the Settings pane icon box at about 18 %.</summary>
    public static Color FillAt(byte alpha) => Color.FromArgb(alpha, Fill.R, Fill.G, Fill.B);
}
