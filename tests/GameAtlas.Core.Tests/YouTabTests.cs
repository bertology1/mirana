using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.HomeInfo;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#453: what the You tab shows.</summary>
public class YouTabTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private static Game G(string id, int? minutes = null, int? daysAgo = null, InstallState install = InstallState.Installed) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("steam://x"), PlaytimeMinutes = minutes,
        LastPlayed = daysAgo is { } d ? Now.AddDays(-d) : null, Install = install,
    };
    private static PlaySession S(string id, double daysAgo, double hours, int used) =>
        new(id, Now.AddDays(-daysAgo), Now.AddDays(-daysAgo).AddHours(hours), true, 90, 90 - used);
    private static AnalyticsInput Input(Game[] games, PlaySession[]? sessions = null, BatteryHealth? battery = null, Dictionary<string, PlayStatus>? set = null) =>
        new(games, new Dictionary<string, GameAchievements>(), new CuratedGames([]), sessions ?? [], battery, null, set ?? [], new HashSet<string>(), Now, ForYouShelves.Empty, []);

    [Fact]
    public void Pick_up_again_is_the_last_one_left_for_two_weeks()
    {
        var input = Input([G("a", 300, 40), G("b", 300, 20), G("c", 300, 3), G("d", 30, 16), G("e", 300, 15, InstallState.NotInstalled), G("f", 300, 15)], set: new() { ["f"] = PlayStatus.Abandoned });
        Assert.Equal("b", YouTab.PickUpAgain(input, AnalyticsCalculator.AllProgress(input))?.Id);
        var away = Input([G("a", 300, 40, InstallState.NotInstalled), G("e", 300, 15, InstallState.NotInstalled), G("i", 300, 15, InstallState.Installing), G("c", 300, 3)]);
        Assert.Equal("e", YouTab.PickUpAgain(away, AnalyticsCalculator.AllProgress(away))?.Id); // none installed: one to install
    }

    [Fact]
    public void Most_played_counts_two_weeks_and_shows_two()
    {
        var most = YouTab.MostPlayed(Input([G("a"), G("b"), G("c")], [S("a", 1, 2, 10), S("b", 2, 3, 10), S("c", 3, 1, 10), S("c", 20, 9, 10)]));
        Assert.Equal(["b", "a"], most.Select(m => m.Game.Id));
        Assert.Equal(3, most[0].Hours, 3);
        // Started elsewhere: Steam's own count is higher, and one Game Atlas never saw.
        var steam = YouTab.MostPlayed(Input([G("a"), G("b"), G("c")], [S("a", 1, 2, 10), S("b", 2, 3, 10)]) with { Recent = new Dictionary<string, int> { ["a"] = 300, ["c"] = 210, ["b"] = 60, ["gone"] = 900 } });
        Assert.Equal([("a", 5.0), ("c", 3.5)], steam.Select(m => (m.Game.Id, Math.Round(m.Hours, 2))));
    }

    [Fact]
    public void Two_weeks_come_from_the_totals_kept_each_day()
    {
        using var dir = new TempDir();
        var totals = new PlayTotals(dir.Path);
        IReadOnlyDictionary<string, int> Day(int day, int minutes, int weeks = 0) => totals.Take("1", [new LocalPlay("620", minutes, weeks, Now.AddDays(day))], Now.AddDays(day));
        Assert.Empty(Day(0, 100)); // nothing to compare with yet
        Assert.Equal(90, Day(0, 100, 90)["steam:620"]); // Steam's own figure, when it has one
        Assert.Equal(60, Day(3, 160)["steam:620"]);
        for (var d = 4; d < 12; d++) Day(d, 160);
        Assert.Equal(80, Day(12, 180)["steam:620"]);
        Assert.Equal(20, new PlayTotals(dir.Path).Take("1", [new LocalPlay("620", 180, 0, null)], Now.AddDays(18))["steam:620"]); // a restart, and the first hour is over two weeks old
        Assert.Empty(Day(60, 900)); // not looked for weeks: nobody knows when it was played
        Assert.Empty(Day(61, 10)); // another count
        Assert.Empty(totals.Take("2", [new LocalPlay("620", 500, 0, null)], Now.AddDays(61))); // each account has its own
        Assert.Empty(totals.Take("1", [new LocalPlay("620", 10, 90, Now)], Now.AddDays(61))); // Steam's figure from long ago
        File.WriteAllText(Path.Combine(dir.Path, "play-totals-1.json"), "{\"620\":[null]}");
        Assert.Empty(totals.Take("1", [new LocalPlay("620", 10, 0, null)], Now));
    }

    [Fact]
    public void Power_is_watts_with_the_time_a_charge_lasts()
    {
        var battery = new BatteryHealth(80_000, 72_000, 112, [], []);
        var power = YouTab.Power(Input([G("a"), G("b"), G("c")], [S("a", 1, 2, 66), S("b", 2, 2, 20), S("c", 2, 0.3, 20), S("b", 60, 2, 80)], battery));
        Assert.Equal([("a", "24 W", "about 3 h"), ("b", "7 W", "about 10 h")], power.Select(p => (p.Game.Id, p.Draw, p.Lasts)));
        Assert.Equal("33% an hour", YouTab.Power(Input([G("a")], [S("a", 1, 2, 66)]))[0].Draw);
    }

    [Fact]
    public void A_figure_the_device_does_not_report_is_left_out()
    {
        const long gb = 1L << 30;
        var all = YouTab.Device(new BatteryHealth(80_000, 72_000, 112, [], []), [new("Internal drive", 1024 * gb, 212 * gb, System: true), new("Games", 512 * gb, 100 * gb), new("Card", 256 * gb, 8 * gb, Card: true)]);
        Assert.Equal(["Battery health 90% 72 of 80 Wh", "Charge cycles 112 ", "Internal storage 212 GB free of 1 TB", "SD card 8 GB free of 256 GB"], all.Select(f => $"{f.Name} {f.Value} {f.More}"));
        Assert.Equal(["Internal storage", "Games"], YouTab.Device(null, [new("Internal drive", 9 * gb, gb, System: true), new("Games", 512 * gb, 100 * gb)]).Select(f => f.Name));
        Assert.Empty(YouTab.Device(null, []));
    }

    [Fact]
    public void Owned_not_played_yet_leaves_out_what_was_played_or_is_not_for_me()
    {
        Game[] games = [G("Bee"), G("Ant", install: InstallState.NotInstalled), G("Cat", 5), G("Dog", daysAgo: 2), G("Eel!")];
        Assert.Equal(["Ant", "Bee"], InstallPicks.NotPlayed(games, new Dictionary<string, PlayStatus>(), _ => [], [], ["eel"], 20, Now).Select(g => g.Id));
    }

    [Theory]
    [InlineData(0.5, "30 min")]
    [InlineData(4.24, "4.2 h")]
    [InlineData(12.4, "12 h")]
    public void Hours_are_short(double hours, string shown) => Assert.Equal(shown, YouTab.Hours(hours));

    [Theory]
    [InlineData(0, "today")]
    [InlineData(19, "19 days ago")]
    [InlineData(75, "in October")]
    public void Days_are_words(int days, string shown) => Assert.Equal(shown, Ago.Day(Now.AddDays(-days), Now));

    [Fact]
    public void An_achievements_icon_comes_from_steams_servers_only()
    {
        string Xml(string icon) => $"<playerstats><achievements><achievement closed=\"1\"><iconClosed><![CDATA[{icon}]]></iconClosed><name>A</name><apiname>a</apiname></achievement></achievements></playerstats>";
        Assert.Equal("https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/1/a.jpg", SteamAchievements.ParsePlayerXml(Xml("http://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/1/a.jpg"))![0].Icon);
        Assert.Null(SteamAchievements.ParsePlayerXml(Xml("https://example.com/a.jpg"))![0].Icon);
    }
}
