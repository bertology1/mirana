using System.Text.Json.Serialization;

namespace GameAtlas.Core.Navigation;

/// <summary>#447: Settings › Appearance › Tile size, one for the device's own screen and one for an external display.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TileSize>))]
public enum TileSize { Large, Medium, Small }

/// <summary>
/// #447: how many tiles each size puts in a row. The columns always fill the page from <see cref="PageSides.Left"/> to
/// <see cref="PageSides.Right"/> from the right edge, 24 px apart, so the tile's size follows from their number. Sizes
/// are design px (<see cref="DesignBoard"/>).
/// </summary>
public static class TileSizes
{
    public static readonly string[] Names = ["Large", "Medium", "Small"];

    /// <summary>Between columns and rows, at every size.</summary>
    public const double Gap = 24;

    /// <summary>The Library, Apps and Home's Wall of Fame.</summary>
    public static int Columns(TileSize s) => s switch { TileSize.Medium => 8, TileSize.Small => 10, _ => 6 };

    /// <summary>The posters' height in Home's rows (Top Shelf and Footlights).</summary>
    public static double RowHeight(TileSize s) => s switch { TileSize.Medium => 272, TileSize.Small => 224, _ => 336 };

    /// <summary>The next or previous size, stopping at the ends.</summary>
    public static TileSize Step(TileSize s, int direction) => (TileSize)Math.Clamp((int)s + Math.Sign(direction), 0, Names.Length - 1);

    /// <summary>
    /// The width of each of <paramref name="columns"/> tiles across <paramref name="width"/>, <paramref name="gap"/>
    /// apart. Rounded down to a whole screen px (<paramref name="raster"/> of them in a unit), so rounding never drops a column.
    /// </summary>
    public static double Tile(double width, int columns, double gap, double raster = 1) =>
        Math.Max(1, Math.Floor((width - (columns - 1) * gap) / columns * raster) / raster);
}

/// <summary>#382, #384, #415: where the sidebar and a page's content sit, in design px: 56 px on both sides of the sidebar.</summary>
public static class PageSides
{
    public const double Space = 56;
    /// <summary>The page's content, right of the sidebar: 240.</summary>
    public const double Left = Space + AppSidebar.Width + Space;
    /// <summary>From the content to the right edge.</summary>
    public const double Right = 66;
    /// <summary>#469: the least width of Stage Left's details; its tiles start 56 px after them (StageFit.Plan).</summary>
    public const double StageInfo = 500;
}
