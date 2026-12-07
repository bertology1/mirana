using GameAtlas.Core.Models;
using Xunit;

namespace GameAtlas.Core.Tests;

public class FontStyleTests
{
    [Fact]
    public void AtlasIsTheDefaultAndFirst()
    {
        Assert.Equal(FontStyleId.Atlas, new GameAtlasSettings().FontStyle);
        Assert.Equal(FontStyleId.Atlas, FontStyles.All[0].Id);
        Assert.Equal(5, FontStyles.All.Count);
    }

    [Theory]
    [InlineData(36, 8, 1.0, 40)]    // Arcade at 100 %: 5 × 8
    [InlineData(36, 8, 1.5, 37.333333333333336)]  // 150 %: 56 physical px = 7 × 8
    [InlineData(3, 8, 1.0, 8)]      // never below one screen pixel per font pixel
    [InlineData(36, 12.5, 1.25, 40)] // CRT: 50 physical px = 4 × 12.5
    [InlineData(36, 0, 1.5, 36)]    // not a pixel font
    public void PixelFontsSnapToWholeMultiplesOfTheirGrid(double size, double grid, double scale, double expected)
    {
        var snapped = FontStyles.SnapSize(size, grid, scale);
        Assert.Equal(expected, snapped, 6);
        if (grid > 0) Assert.Equal(0, snapped * scale % grid, 6);
    }

    [Fact]
    public void UnknownStyleFallsBackToAtlas() => Assert.Equal(FontStyleId.Atlas, FontStyles.Get((FontStyleId)99).Id);
}
