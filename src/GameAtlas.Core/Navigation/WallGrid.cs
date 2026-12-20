namespace GameAtlas.Core.Navigation;

/// <summary>
/// #347: how many columns Home's Wall of Fame uses. Posters keep 7 across the page. Square tiles are as tall as a
/// poster would be (so the wall keeps using the screen: 5 across at 1920 px), and get one more column at a time while
/// fewer than 1⅓ rows fit the height (a short or tall screen, large text), so the next row always peeks in.
/// </summary>
public static class WallGrid
{
    public const int PosterColumns = 7, MaxColumns = 9;
    /// <summary>The 224 : 40 tile-to-gap rule and the 48 px row gap, as in the Library's grid.</summary>
    private const double TileUnit = 224, GapUnit = 40, RowGapUnit = 48;
    /// <summary>At least this many rows show, so the row after the last full one peeks in by about a third.</summary>
    public const double RowsShown = 4.0 / 3;

    /// <param name="width">The grid's width between the page margins.</param>
    /// <param name="height">The height the grid scrolls in (down to the hint bar); 0 when not known yet.</param>
    /// <param name="pad">The focus glow's room above and below the tiles.</param>
    public static int Columns(bool square, double width, double height, double pad = 0)
    {
        if (!square) return PosterColumns;
        var columns = Math.Max(3, (int)Math.Round(PosterColumns / 1.5));
        while (columns < MaxColumns && height > 0 && RowsFitting(columns, width, height, pad) < RowsShown) columns++;
        return columns;
    }

    /// <summary>The tile's width with <paramref name="columns"/> across <paramref name="width"/> at the 224 : 40 rule.</summary>
    public static double Tile(int columns, double width) => width / (columns + (columns - 1) * GapUnit / TileUnit);

    /// <summary>How many square rows fit <paramref name="height"/> (fractions count).</summary>
    public static double RowsFitting(int columns, double width, double height, double pad = 0)
    {
        var tile = Tile(columns, width);
        var rowGap = tile * RowGapUnit / TileUnit;
        return (height - 2 * pad + rowGap) / (tile + rowGap);
    }
}
