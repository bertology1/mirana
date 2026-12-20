using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#347: the Wall of Fame's columns: 7 posters, larger square tiles that still fill the screen.</summary>
public class WallGridTests
{
    [Fact]
    public void Posters_stay_at_seven() => Assert.Equal(7, WallGrid.Columns(false, 1776, 700, 44));

    [Fact]
    public void Square_tiles_are_about_a_posters_height_at_1080p()
    {
        var columns = WallGrid.Columns(true, 1776, 760, 44);
        Assert.Equal(5, columns);
        var tile = WallGrid.Tile(columns, 1776);
        Assert.InRange(tile, 300, 340); // a 224 × 336 poster at 1920 px is about this tall
        Assert.True(WallGrid.RowsFitting(columns, 1776, 760, 44) >= WallGrid.RowsShown);
    }

    [Fact]
    public void A_short_screen_gets_more_columns_so_the_next_row_peeks_in()
    {
        var columns = WallGrid.Columns(true, 1776, 380, 44);
        Assert.True(columns > 5);
        Assert.True(WallGrid.RowsFitting(columns, 1776, 380, 44) >= WallGrid.RowsShown || columns == WallGrid.MaxColumns);
    }

    [Fact]
    public void Unknown_height_uses_the_width_rule() => Assert.Equal(5, WallGrid.Columns(true, 1200, 0));

    [Fact]
    public void Stage_left_has_five_posters_or_four_squares_at_1080p()
    {
        // #348: the right 2/3 of 1920 px (1280), less the glow's room and the page margin.
        Assert.Equal(5, WallGrid.StageColumns(false, 1170, 860, 1, 44));
        Assert.Equal(4, WallGrid.StageColumns(true, 1170, 860, 1, 44));
        Assert.InRange(WallGrid.Tile(5, 1170), 195, 220);
        Assert.InRange(WallGrid.Tile(4, 1170), 250, 275);
    }

    [Theory]
    [InlineData(1920, 640)]
    [InlineData(1280, 600)]
    [InlineData(1000, 500)]
    public void Stage_left_details_take_a_third_at_least_600(double width, double split) =>
        Assert.Equal(split, WallGrid.StageSplit(width));

    [Fact]
    public void Stage_left_keeps_at_least_two_columns() => Assert.Equal(2, WallGrid.StageColumns(false, 300, 600, 1.4));
}
