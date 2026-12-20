using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#350: Settings › Appearance › Tile spacing.</summary>
public class TileSpacingTests
{
    [Theory]
    [InlineData(TileSpacing.Roomy, 40, 48)]
    [InlineData(TileSpacing.Cozy, 24, 29)]
    [InlineData(TileSpacing.Snug, 16, 19)]
    [InlineData(TileSpacing.Tight, 8, 10)]
    public void Each_step_has_its_gap_and_rows_one_point_two_times_that(TileSpacing s, double gap, double rowGap)
    {
        Assert.Equal(gap, TileSpacings.Gap(s));
        Assert.Equal(rowGap, TileSpacings.RowGap(TileSpacings.Gap(s)));
    }

    [Fact]
    public void Focus_growth_never_covers_more_than_half_the_gap_and_never_grows_past_today()
    {
        Assert.Equal(1.04f, TileSpacings.FocusScale(40));
        Assert.Equal(1.04f, TileSpacings.FocusScale(16));
        var tight = TileSpacings.FocusScale(8);
        Assert.True(tight < 1.04f);
        // Each side grows by half of (scale − 1) × tile: at most half the gap.
        Assert.True((tight - 1) * 224 / 2 <= 8 / 2.0 + 1e-4);
    }

    [Fact]
    public void Glow_shrinks_with_the_spacing()
    {
        Assert.Equal(1, TileSpacings.GlowFactor(40));
        Assert.True(TileSpacings.GlowFactor(8) < TileSpacings.GlowFactor(16));
        Assert.True(TileSpacings.GlowFactor(8) >= 0.5);
    }

    [Fact]
    public void Arrows_stop_at_the_ends()
    {
        Assert.Equal(TileSpacing.Roomy, TileSpacings.Step(TileSpacing.Roomy, -1));
        Assert.Equal(TileSpacing.Cozy, TileSpacings.Step(TileSpacing.Roomy, 1));
        Assert.Equal(TileSpacing.Tight, TileSpacings.Step(TileSpacing.Tight, 1));
        Assert.Equal("Tight · 8 px", TileSpacings.Label(TileSpacing.Tight));
    }

    [Fact]
    public void Closer_tiles_are_bigger_with_the_same_columns()
    {
        var roomy = WallGrid.Tile(7, 1792, 40);
        var tight = WallGrid.Tile(7, 1792, 8);
        Assert.True(tight > roomy);
        Assert.Equal(1792, 7 * tight + 6 * tight * 8 / 224, 3);
        // Posters keep seven columns whatever the spacing.
        Assert.Equal(WallGrid.PosterColumns, WallGrid.Columns(false, 1792, 900, 0, 8));
    }

    [Fact]
    public async Task Default_is_roomy_and_the_choice_is_kept_after_a_restart()
    {
        Assert.Equal(TileSpacing.Roomy, new GameAtlasSettings().TileSpacing);
        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, "settings.json");
        await new SettingsStore(path).SaveAsync(new GameAtlasSettings { TileSpacing = TileSpacing.Snug });
        Assert.Equal(TileSpacing.Snug, (await new SettingsStore(path).LoadAsync()).TileSpacing);
        Directory.Delete(dir, true);
    }
}
