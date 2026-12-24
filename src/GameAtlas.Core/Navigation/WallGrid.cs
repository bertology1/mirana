namespace GameAtlas.Core.Navigation;

/// <summary>
/// #347: how many columns Home's Wall of Fame uses. Posters keep 6 across the page (7 until the sidebar, #384). Square tiles are as tall as a
/// poster would be (so the wall keeps using the screen: 4 across at 1920 px), and get one more column at a time while
/// fewer than 1⅓ rows fit the height (a short or tall screen, large text), so the next row always peeks in.
/// </summary>
public static class WallGrid
{
    public const int PosterColumns = 6, MaxColumns = 9;
    /// <summary>The 224 : 40 tile-to-gap rule, as in the Library's grid. #350: the gap is the tile spacing setting's (40 at Roomy), rows 1.2× that.</summary>
    private const double TileUnit = 224, GapUnit = 40;
    /// <summary>At least this many rows show, so the row after the last full one peeks in by about a third.</summary>
    public const double RowsShown = 4.0 / 3;

    /// <param name="width">The grid's width between the page margins.</param>
    /// <param name="height">The height the grid scrolls in (down to the hint bar); 0 when not known yet.</param>
    /// <param name="pad">The focus glow's room above and below the tiles.</param>
    /// <param name="gap">#350: the gap between columns at 1080p (the tile spacing setting).</param>
    public static int Columns(bool square, double width, double height, double pad = 0, double gap = GapUnit)
    {
        if (!square) return PosterColumns;
        var columns = Math.Max(3, (int)Math.Round(PosterColumns / 1.5));
        while (columns < MaxColumns && height > 0 && RowsFitting(columns, width, height, pad, gap) < RowsShown) columns++;
        return columns;
    }

    /// <summary>#348 Stage Left: a poster about 207 px wide (at 1080p), a square about 262 px (close to a poster's area).</summary>
    public const double StagePoster = 207, StageSquare = 262;

    /// <summary>#348 Stage Left's details column: the left 1/3 of the page beside the sidebar (#384), never under 536 px, never over half.</summary>
    public const double StageMinDetails = 536;

    /// <summary>#348: where Stage Left's grid starts, with the page's content starting at <paramref name="left"/>: 789 px at 1920.</summary>
    public static double StageSplit(double width, double left) =>
        Math.Round(left + Math.Min((width - left) / 2, Math.Max(StageMinDetails, (width - left) / 3)));

    /// <summary>
    /// #348: the columns of Stage Left's grid on the rest: as many as keep the tiles near their size at this scale
    /// (about 4 posters or 3 squares at 1920 × 1080), at least 2, and for square tiles one more while fewer than 1⅓
    /// rows fit, so the next row peeks in.
    /// </summary>
    public static int StageColumns(bool square, double width, double height, double scale, double pad = 0, double gapUnit = GapUnit)
    {
        var target = (square ? StageSquare : StagePoster) * Math.Max(0.1, scale);
        var gap = target * gapUnit / TileUnit;
        var columns = Math.Clamp((int)Math.Round((width + gap) / (target + gap)), 2, MaxColumns);
        while (square && columns < MaxColumns && height > 0 && RowsFitting(columns, width, height, pad, gapUnit) < RowsShown) columns++;
        return columns;
    }

    /// <summary>The tile's width with <paramref name="columns"/> across <paramref name="width"/> at the 224 : gap rule (224 : 40 at Roomy).</summary>
    public static double Tile(int columns, double width, double gap = GapUnit) => width / (columns + (columns - 1) * gap / TileUnit);

    /// <summary>How many square rows fit <paramref name="height"/> (fractions count).</summary>
    public static double RowsFitting(int columns, double width, double height, double pad = 0, double gap = GapUnit)
    {
        var tile = Tile(columns, width, gap);
        var rowGap = tile * TileSpacings.RowGap(gap) / TileUnit;
        return (height - 2 * pad + rowGap) / (tile + rowGap);
    }
}
