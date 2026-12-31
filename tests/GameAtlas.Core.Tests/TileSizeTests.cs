using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#447: Settings › Appearance › Tile size. #384, #415: the page beside the sidebar.</summary>
public class TileSizeTests
{
    /// <summary>The cover in screen px on a 1920 × 1080 screen, from the design's table.</summary>
    [Theory]
    [InlineData(TileSize.Large, 6, 256)]
    [InlineData(TileSize.Medium, 8, 187)]
    [InlineData(TileSize.Small, 10, 145)]
    public void The_columns_fill_the_page_beside_the_sidebar(TileSize size, int columns, double cover)
    {
        Assert.Equal(columns, TileSizes.Columns(size));
        var board = DesignBoard.For(1920, 1080);
        var width = board.Width / DesignBoard.Unit - PageSides.Left - PageSides.Right;
        var tile = TileSizes.Tile(width, columns, TileSizes.Gap);
        Assert.InRange(tile * DesignBoard.Unit * board.Zoom, cover - 1, cover + 1);
        Assert.InRange(width - (columns * tile + (columns - 1) * TileSizes.Gap), 0, columns);
    }

    [Fact]
    public void Home_layouts_follow_the_size()
    {
        Assert.Equal([336, 272, 224], Enum.GetValues<TileSize>().Select(TileSizes.RowHeight));
    }

    [Fact]
    public void The_space_is_56_on_both_sides_of_the_sidebar()
    {
        Assert.Equal(240, PageSides.Left);
    }

    [Fact]
    public void Arrows_stop_at_the_ends()
    {
        Assert.Equal(TileSize.Large, TileSizes.Step(TileSize.Large, -1));
        Assert.Equal(TileSize.Medium, TileSizes.Step(TileSize.Large, 1));
        Assert.Equal(TileSize.Small, TileSizes.Step(TileSize.Small, 1));
    }

    [Fact]
    public async Task Each_screen_has_its_own_size_and_an_old_tile_spacing_is_ignored()
    {
        var fresh = new GameAtlasSettings();
        Assert.Equal((TileSize.Large, TileSize.Medium), (fresh.TileSize, fresh.ExternalTileSize));
        Assert.Equal((TileSize.Large, TileSize.Medium), (fresh.TileSizeFor(external: false), fresh.TileSizeFor(external: true)));

        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, "settings.json");
        await File.WriteAllTextAsync(path, """{ "TileSpacing": "Tight", "ExternalTileSize": "Small" }""");
        var read = await new SettingsStore(path).LoadAsync();
        Assert.Equal((TileSize.Large, TileSize.Small), (read.TileSize, read.ExternalTileSize));
        Directory.Delete(dir, true);
    }
}
