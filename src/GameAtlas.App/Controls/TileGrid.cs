using GameAtlas.Core.Navigation;

namespace GameAtlas.App.Controls;

/// <summary>
/// The one grid every artwork grid uses (#61, #93; #354: 4 px ring, 22 px accent glow): 224 px columns, 40 px between columns and 48 px between rows at
/// 1080p, all scaled with the screen. Posters are 224 × 336, squares (covers, icons) 224 × 224, and wide art
/// (backgrounds, logos) spans two columns (488 px). Focus is the same everywhere: 1.04× scale, a 3 px white ring and a
/// soft glow in the art's colour (28 px blur, 2 px spread), and every container that clips tiles keeps
/// <see cref="FocusPad"/> of room inside its edge so the ring is never cut off.
/// </summary>
public static class TileGrid
{
    /// <summary>Column width at 1080p.</summary>
    public const double Column = 224;
    /// <summary>Gap between columns at 1080p (#93): Roomy, the widest. #350: <see cref="Spacing"/> is the one in use.</summary>
    public const double Gap = 40;
    /// <summary>
    /// #350: the gap between columns at 1080p from Settings › Appearance › Tile spacing (40, 24, 16 or 8). Every grid
    /// reads it when it lays out; MainWindow sets it at start and when the setting changes.
    /// </summary>
    public static double Spacing { get; set; } = Gap;
    /// <summary>#350: the focused tile's scale for the current spacing: never covers more than half the gap, at most 1.04×.</summary>
    public static float Focus => TileSpacings.FocusScale(Spacing);
    /// <summary>#350: the focus glow's blur for the current spacing (28 px at Roomy, less as tiles get closer).</summary>
    public static double GlowNow => Math.Round(Glow * TileSpacings.GlowFactor(Spacing));
    /// <summary>#350: how much of the glow and shadow is kept for the current spacing.</summary>
    public static float GlowFactor => (float)TileSpacings.GlowFactor(Spacing);
    /// <summary>Gap between rows at 1080p (#93).</summary>
    public const double RowGap = 48;
    /// <summary>Scale of the focused tile.</summary>
    public const float FocusScale = 1.04f;
    /// <summary>The white focus ring.</summary>
    public const double Ring = 4; // #354
    /// <summary>The glow outside the ring, in the art's colour: its blur (#93).</summary>
    public const double Glow = 22; // #354: tight, in the accent purple
    /// <summary>How far the glow's shape reaches past the card (#93).</summary>
    public const float GlowSpread = 2;
    /// <summary>Room a clipping container leaves inside its edge: ring + glow + scale growth is about 14 px.</summary>
    public const double FocusPad = 16;

    /// <summary>Poster height for a column width (2:3).</summary>
    public static double PosterHeight(double column) => Math.Round(column * 1.5);

    /// <summary>The width of art spanning <paramref name="columns"/> columns: 2 columns = 480 px at 1080p.</summary>
    public static double Span(int columns, double column, double gap) => columns * column + (columns - 1) * gap;

    /// <summary>The row gap that goes with a column gap: 1.2× (48 for 40 at 1080p).</summary>
    public static double RowGapFor(double gap) => TileSpacings.RowGap(gap);

    /// <summary>The width <paramref name="columns"/> columns take at 1080p: 7 columns = 1808 px, 5 = 1280 px.</summary>
    public static double Width(int columns) => Span(columns, Column, Spacing);

    /// <summary>
    /// Column and gap that fill <paramref name="width"/> with exactly <paramref name="columns"/> columns, keeping the
    /// 224 : spacing ratio (224 : 40 at Roomy, #350). Rounded down to whole device pixels so rounding can never push the last column to the next row.
    /// </summary>
    public static (double Column, double Gap) Fit(double width, int columns, double rasterScale = 1)
    {
        var k = Math.Max(0.1, width / Width(columns));
        var gap = Math.Round(Spacing * k);
        var column = Math.Floor((width - (columns - 1) * gap) / columns * rasterScale) / rasterScale;
        return (Math.Max(1, column), gap);
    }

    /// <summary>Focus padding for a layout factor: never under 16 px.</summary>
    public static double Pad(double factor) => Math.Max(FocusPad, Math.Round(FocusPad * factor));
}
