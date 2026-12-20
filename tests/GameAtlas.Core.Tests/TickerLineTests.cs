using GameAtlas.Core.HomeInfo;

namespace GameAtlas.Core.Tests;

/// <summary>#352: Home's bottom-left on one line.</summary>
public class TickerLineTests
{
    [Fact]
    public void Storage_title_and_value()
    {
        var card = new TickerCard("storage", TickerCardKind.Storage, "x", "Internal SSD: 212 GB free of 1 TB", "SD card 40 GB free");
        Assert.Equal(("Internal SSD", "212 GB free of 1 TB"), TickerLine.Of(card));
    }

    [Fact]
    public void A_title_with_a_size_after_a_dot_splits_there_else_the_second_line_is_the_value()
    {
        Assert.Equal(("3 game updates waiting", "4.8 GB"), TickerLine.Split("3 game updates waiting · 4.8 GB", "Hades"));
        Assert.Equal(("Played 1 h today", "This week 6 h"), TickerLine.Split("Played 1 h today", "This week 6 h"));
        Assert.Equal(("Installing Tidebound", ""), TickerLine.Split("Installing Tidebound", null));
    }

    [Theory]
    [InlineData("212 GB free of 1 TB", "212 GB free")]
    [InlineData("42% · 31.2 of 74 GB · 18 min left", "42% · 18 min left")]
    [InlineData("42% · 31.2 GB of 74 GB · 18 min left", "42% · 18 min left")]
    [InlineData("This week 6 h · most played Hades", "This week 6 h · most played Hades")]
    [InlineData("", "")]
    public void The_value_loses_its_of_sizes_first(string value, string shortened) =>
        Assert.Equal(shortened, TickerLine.Short(value));

    [Fact]
    public void Narrator_hears_the_whole_line() =>
        Assert.Equal("Internal SSD, 212 GB free of 1 TB", TickerLine.Spoken("Internal SSD", "212 GB free of 1 TB"));
}
