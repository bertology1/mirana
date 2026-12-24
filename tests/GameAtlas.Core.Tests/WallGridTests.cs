using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#347: the Wall of Fame's columns: 6 posters beside the sidebar (#384), larger square tiles that still fill the screen.</summary>
public class WallGridTests
{
    [Fact]
    public void Posters_stay_at_six_and_no_smaller_than_before()
    {
        Assert.Equal(6, WallGrid.Columns(false, 1632, 700, 44));
        Assert.True(WallGrid.Tile(6, 1632) >= WallGrid.Tile(7, 1790));
    }

    [Fact]
    public void Square_tiles_are_about_a_posters_height_at_1080p()
    {
        var columns = WallGrid.Columns(true, 1632, 760, 44);
        Assert.Equal(4, columns);
        var tile = WallGrid.Tile(columns, 1632);
        Assert.InRange(tile, 330, 370); // a 237 × 355 poster at 1920 px is about this tall
        Assert.True(WallGrid.RowsFitting(columns, 1632, 760, 44) >= WallGrid.RowsShown);
    }

    [Fact]
    public void A_short_screen_gets_more_columns_so_the_next_row_peeks_in()
    {
        var columns = WallGrid.Columns(true, 1632, 380, 44);
        Assert.True(columns > 4);
        Assert.True(WallGrid.RowsFitting(columns, 1632, 380, 44) >= WallGrid.RowsShown || columns == WallGrid.MaxColumns);
    }

    [Fact]
    public void Unknown_height_uses_the_width_rule() => Assert.Equal(4, WallGrid.Columns(true, 1200, 0));

    [Fact]
    public void Stage_left_has_four_posters_or_three_squares_at_1080p()
    {
        // #384: right of the split at 789 of 1920 px, less the glow's room and the page margin.
        Assert.Equal(4, WallGrid.StageColumns(false, 1021, 860, 1, 44));
        Assert.Equal(3, WallGrid.StageColumns(true, 1021, 860, 1, 44));
        Assert.InRange(WallGrid.Tile(4, 1021), 200, 230);
        Assert.InRange(WallGrid.Tile(3, 1021), 280, 310);
    }

    [Theory]
    [InlineData(1920, 224, 789)]
    [InlineData(1280, 149, 685)]
    [InlineData(1000, 117, 558)]
    public void Stage_left_details_take_a_third_of_the_page_beside_the_sidebar(double width, double left, double split) =>
        Assert.Equal(split, WallGrid.StageSplit(width, left));

    [Fact]
    public void Stage_left_keeps_at_least_two_columns() => Assert.Equal(2, WallGrid.StageColumns(false, 300, 600, 1.4));
}
