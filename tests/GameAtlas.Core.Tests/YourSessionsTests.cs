using GameAtlas.Core.Analytics;

namespace GameAtlas.Core.Tests;

public class YourSessionsTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 15, 0, 0, DateTimeKind.Local);

    private static PlaySession S(string id, DateTime end, int minutes) =>
        new(id, new DateTimeOffset(end.AddMinutes(-minutes)), new DateTimeOffset(end), false, null, null);

    [Fact]
    public void Played_games_show_the_last_session_totals_and_up_to_seven_bars()
    {
        var log = new List<PlaySession>
        {
            S("hades", Now.AddDays(-9).Date.AddHours(20), 30),
            S("hades", Now.AddDays(-8).Date.AddHours(20), 45),
            S("hades", Now.AddDays(-7).Date.AddHours(20), 60),
            S("hades", Now.AddDays(-6).Date.AddHours(20), 40),
            S("hades", Now.AddDays(-5).Date.AddHours(20), 50),
            S("hades", Now.AddDays(-4).Date.AddHours(20), 45),
            S("hades", Now.AddDays(-3).Date.AddHours(20), 20),
            S("hades", Now.AddDays(-2).Date.AddHours(20), 90),
            S("hades", Now.AddDays(-1).Date.AddHours(20), 72),
            S("hades", Now.AddDays(-1).Date.AddHours(21), 1), // a blip: not a session
            S("other", Now.AddHours(-1), 300),
        };
        var p = YourSessions.For("hades", log, 999, null, true, Now)!;
        Assert.Equal(SessionsKind.Played, p.Kind);
        Assert.Equal("Last session: 1 h 12 m, yesterday evening", p.Headline.Final);
        Assert.Equal("7 h total · 9 sessions · usually about 45 min", p.Totals!.Final);
        Assert.Equal(7, p.Bars.Count);
        Assert.Equal(0, p.Placeholders);
        Assert.Equal(1.0, p.Bars.Max());
        Assert.Equal(72 / 90.0, p.Bars[^1], 3); // the newest, last
        Assert.Equal("last 7 sessions", p.Caption);
        Assert.Equal("Last session: 0 h 0 m, yesterday evening", p.Headline.Render(0)); // counts up from 0
        Assert.Equal("Last session: 1 h 6 m, yesterday evening", p.Headline.Render(0.5));
    }

    [Fact]
    public void A_few_sessions_fill_the_rest_with_placeholders()
    {
        var p = YourSessions.For("g", [S("g", Now.AddHours(-2), 25), S("g", Now.AddHours(-1), 50)], null, null, true, Now)!;
        Assert.Equal("Last session: 50 min, this afternoon", p.Headline.Final);
        Assert.Equal("1 h total · 2 sessions", p.Totals!.Final);
        Assert.Equal(2, p.Bars.Count);
        Assert.Equal(5, p.Placeholders);
        Assert.Equal("2 of last 7", p.Caption);
    }

    [Fact]
    public void Store_only_and_never_played_and_not_installed()
    {
        var store = YourSessions.For("g", [], 420, new DateTimeOffset(Now.AddDays(-21)), true, Now)!;
        Assert.Equal(SessionsKind.StoreOnly, store.Kind);
        Assert.True(store.StoreMark);
        Assert.Equal("Last played 3 weeks ago, on", store.Headline.Final);
        Assert.Equal("7 h total on", store.Totals!.Final);
        Assert.Empty(store.Bars);
        Assert.Equal(7, store.Placeholders);
        Assert.Equal("Your sessions show here after you play", store.Caption);

        var line = YourSessions.InstallLine(new DateTimeOffset(Now.AddDays(-3)), 41_231_686_042L, "Internal SSD", Now);
        Assert.Equal("Installed 3 days ago · 38.4 GB on Internal SSD", line);
        var fresh = YourSessions.For("g", [], null, null, true, Now, line)!;
        Assert.Equal(SessionsKind.NotPlayed, fresh.Kind);
        Assert.Equal("Not played yet", fresh.Headline.Final);
        Assert.Equal(line, fresh.Totals!.Final);
        Assert.Equal("Play to start your history", fresh.Caption);

        Assert.Null(YourSessions.For("g", [], null, null, installed: false, Now));
        Assert.Null(YourSessions.InstallLine(null, null, null, Now));
    }

    [Theory]
    [InlineData(0, 9, "this morning")]
    [InlineData(0, 23, "tonight")]
    [InlineData(0, 2, "last night")]   // 2 am today belongs to the night before
    [InlineData(1, 19, "yesterday evening")]
    [InlineData(1, 23, "last night")]
    [InlineData(3, 14, "Monday afternoon")]
    [InlineData(10, 14, "last week")]
    [InlineData(40, 14, "last month")]
    public void When_says_the_day_and_part_of_day(int daysAgo, int hour, string expected)
    {
        var end = new DateTimeOffset(Now.Date.AddDays(-daysAgo).AddHours(hour));
        Assert.Equal(expected, YourSessions.When(end, Now));
    }

    [Fact]
    public void Median_is_the_middle_length()
    {
        Assert.Equal(TimeSpan.FromMinutes(45), YourSessions.Median([TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(45), TimeSpan.FromMinutes(90)]));
        Assert.Equal(TimeSpan.FromMinutes(40), YourSessions.Median([TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(50)]));
    }
}
