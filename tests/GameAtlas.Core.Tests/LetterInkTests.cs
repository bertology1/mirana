using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Xunit;

namespace GameAtlas.Core.Tests;

public class LetterInkTests
{
    /// <summary>#470: every font a style uses is measured, so no mark falls back to its uncentred box.</summary>
    [Fact]
    public void Every_font_in_use_is_measured()
    {
        foreach (var family in FontStyles.All.Append(FontStyles.EasyRead).SelectMany(s => new[] { s.UiFamily, s.DisplayFamily }).Distinct())
            Assert.NotEqual((0, 0), LetterInk.Shift(family, "1"));
    }

    [Fact]
    public void Letters_move_by_what_is_seen()
    {
        Assert.Equal((0.1, -0.01), LetterInk.Shift("Bitcount Prop Single", "A")); // no room on its left, 0.2 em on its right
        Assert.Equal((0.05, -0.01), LetterInk.Shift("Bitcount Prop Single", "RT"));
        Assert.Equal(0, LetterInk.Shift("Inter", "X").X);
        Assert.Equal(LetterInk.Shift("Inter", "Os").Y, LetterInk.Shift("Inter", "Op").Y); // a tail doesn't lift the word
        Assert.Equal((0, 0), LetterInk.Shift("Inter", "\u25C0"));
        Assert.Equal((0, 0), LetterInk.Shift("Unknown", "A"));
        Assert.Equal((0, 0), LetterInk.Shift("Inter", ""));
    }
}
