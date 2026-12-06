namespace GameAtlas.App.Controls;

/// <summary>
/// The one grid every artwork grid uses (#61): 224 px columns with 32 px gaps at 1080p, both scaled with the screen.
/// Posters are 224 × 336, squares (covers, icons) 224 × 224, and wide art (backgrounds, logos) spans two columns
/// (480 px). Focus is the same everywhere: 1.04× scale, a 3 px white ring and a 6 px glow in the art's colour, and
/// every container that clips tiles keeps <see cref="FocusPad"/> of room inside its edge so that frame is never cut off.
/// </summary>
public static class TileGrid
{
    /// <summary>Column width at 1080p.</summary>
    public const double Column = 224;
    /// <summary>Gap between columns and between rows at 1080p.</summary>
    public const double Gap = 32;
    /// <summary>Scale of the focused tile.</summary>
    public const float FocusScale = 1.04f;
    /// <summary>The white focus ring.</summary>
    public const double Ring = 3;
    /// <summary>The glow outside the ring, in the art's colour.</summary>
    public const double Glow = 6;
    /// <summary>Room a clipping container leaves inside its edge: ring + glow + scale growth is about 14 px.</summary>
    public const double FocusPad = 16;

    /// <summary>Poster height for a column width (2:3).</summary>
    public static double PosterHeight(double column) => Math.Round(column * 1.5);

    /// <summary>The width of art spanning <paramref name="columns"/> columns: 2 columns = 480 px at 1080p.</summary>
    public static double Span(int columns, double column, double gap) => columns * column + (columns - 1) * gap;

    /// <summary>The width <paramref name="columns"/> columns take at 1080p: 7 columns = 1760 px, 5 = 1248 px.</summary>
    public static double Width(int columns) => Span(columns, Column, Gap);

    /// <summary>
    /// Column and gap that fill <paramref name="width"/> with exactly <paramref name="columns"/> columns, keeping the
    /// 224 : 32 ratio. Rounded down to whole device pixels so rounding can never push the last column to the next row.
    /// </summary>
    public static (double Column, double Gap) Fit(double width, int columns, double rasterScale = 1)
    {
        var k = Math.Max(0.1, width / Width(columns));
        var gap = Math.Round(Gap * k);
        var column = Math.Floor((width - (columns - 1) * gap) / columns * rasterScale) / rasterScale;
        return (Math.Max(1, column), gap);
    }

    /// <summary>Focus padding for a layout factor: never under 16 px.</summary>
    public static double Pad(double factor) => Math.Max(FocusPad, Math.Round(FocusPad * factor));
}
