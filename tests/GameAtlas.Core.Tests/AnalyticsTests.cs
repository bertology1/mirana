using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using Xunit;

namespace GameAtlas.Core.Tests;

public class AnalyticsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 20, 0, 0, TimeSpan.Zero);

    private static Game G(string id, int minutes = 0, int daysAgo = 1) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"),
        PlaytimeMinutes = minutes, LastPlayed = minutes > 0 ? Now.AddDays(-daysAgo) : null,
    };

    private static GameAchievements Ach(string gameId, params (string Id, bool On)[] list) =>
        new(gameId, list.Select(a => new Achievement(a.Id, a.Id, a.On, a.On ? Now.AddHours(-2) : null, 10)).ToList(), Now);

    private static AnalyticsInput In(IReadOnlyList<Game> games, IEnumerable<GameAchievements>? ach = null, IEnumerable<CuratedGame>? cur = null,
        IEnumerable<PlaySession>? sessions = null, Dictionary<string, PlayStatus>? overrides = null, int? battery = null) =>
        new(games, (ach ?? []).ToDictionary(a => a.GameId), new CuratedGames(cur ?? []), (sessions ?? []).ToList(), null, battery,
            overrides ?? [], new HashSet<string>(), Now);

    [Fact]
    public void AnEndingAchievementMarksTheGameBeaten()
    {
        var g = G("a", 600);
        var input = In([g], [Ach("a", ("end1", true), ("end2", false), ("x", false))],
            [new CuratedGame { Id = "a", Endings = ["end1", "end2"], EndingCount = 5 }]);
        var p = AnalyticsCalculator.Progress(g, input);
        Assert.Equal(PlayStatus.Beaten, p.Status);
        Assert.Equal(1, p.EndingsFound);
        Assert.Equal(5, p.EndingsTotal);
        Assert.Equal(1, p.ToFirstEnding);
    }

    [Fact]
    public void CompletedOnlyAtEveryAchievement()
    {
        var g = G("a", 60);
        var full = AnalyticsCalculator.Progress(g, In([g], [Ach("a", ("1", true), ("2", true))]));
        Assert.Equal(PlayStatus.Completed, full.Status);
        Assert.Equal(1, full.Completion);
        // Choosing Completed by hand below 100 % gives Beaten.
        var partial = AnalyticsCalculator.Progress(g, In([g], [Ach("a", ("1", true), ("2", false))], overrides: new() { ["a"] = PlayStatus.Completed }));
        Assert.Equal(PlayStatus.Beaten, partial.Status);
    }

    [Fact]
    public void ChaptersComeBeforePlayTime()
    {
        var g = G("a", 60 * 30);
        var chapters = Enumerable.Range(1, 11).Select(i => $"ch{i}").ToList();
        var ach = Ach("a", [.. chapters.Select((c, i) => (c, i < 7))]);
        var p = AnalyticsCalculator.Progress(g, In([g], [ach], [new CuratedGame { Id = "a", Chapters = chapters, MainStoryHours = 20 }]));
        Assert.Equal(7, p.Chapter);
        Assert.Equal(11, p.Chapters);
        Assert.False(p.Estimated);
        Assert.Equal(7 / 11.0, p.ToFirstEnding!.Value, 6);
    }

    [Fact]
    public void PlayTimeEstimateIsLabelledAndNeverReaches100()
    {
        var g = G("a", 60 * 50); // 50 h against a 20 h story
        var p = AnalyticsCalculator.Progress(g, In([g], cur: [new CuratedGame { Id = "a", MainStoryHours = 20 }]));
        Assert.True(p.Estimated);
        Assert.True(p.ToFirstEnding < 1);
    }

    [Fact]
    public void MultiplayerOnlyIsNotTrackedUnlessChosen()
    {
        var g = G("a", 600);
        var cur = new CuratedGame { Id = "a", MultiplayerOnly = true };
        Assert.Equal(PlayStatus.NotTracked, AnalyticsCalculator.Progress(g, In([g], cur: [cur])).Status);
        var input = In([g], cur: [cur]) with { TrackAnyway = new HashSet<string> { "a" } };
        Assert.Equal(PlayStatus.Playing, AnalyticsCalculator.Progress(g, input).Status);
    }

    [Fact]
    public void BeatRateCountsBeatenOfStarted()
    {
        var games = new[] { G("a", 10), G("b", 10), G("c"), G("d", 10) };
        var input = In(games, [Ach("a", ("e", true))], [new CuratedGame { Id = "a", Endings = ["e"] }],
            overrides: new() { ["d"] = PlayStatus.Abandoned });
        var rate = AnalyticsCalculator.BeatRate(AnalyticsCalculator.AllProgress(input));
        Assert.Equal(1, rate.Beaten);
        Assert.Equal(3, rate.Started); // a beaten, b playing, d abandoned; c not started
        Assert.Equal(1, rate.ByStatus[PlayStatus.NotStarted]);
    }

    [Fact]
    public void MostPlayedUsesTheLast30DaysOfSessions()
    {
        var games = new[] { G("a", 6000), G("b", 60) };
        var sessions = new[]
        {
            new PlaySession("a", Now.AddDays(-40), Now.AddDays(-40).AddHours(9), false, null, null), // too old
            new PlaySession("a", Now.AddDays(-2), Now.AddDays(-2).AddHours(1), false, null, null),
            new PlaySession("b", Now.AddDays(-1), Now.AddDays(-1).AddHours(3), false, null, null),
        };
        var top = AnalyticsCalculator.MostPlayed(In(games, sessions: sessions));
        Assert.True(top.FromSessions);
        Assert.Equal(["b", "a"], top.Top.Select(t => t.Game.Id));
        Assert.Equal(3, top.Top[0].Hours, 3);
    }

    [Fact]
    public void DrainAndSessionsLeft()
    {
        var g = G("a", 600);
        var sessions = Enumerable.Range(0, 3).Select(i =>
            new PlaySession("a", Now.AddDays(-i - 1), Now.AddDays(-i - 1).AddHours(1), true, 80, 60, "Balanced")).ToList();
        var input = In([g], sessions: sessions, battery: 80);
        var drain = Assert.Single(AnalyticsCalculator.DrainByGame(input));
        Assert.Equal(20, drain.PercentPerHour, 3);
        Assert.Equal(TimeSpan.FromHours(5), drain.FullCharge);
        Assert.Equal("Balanced", drain.Profile);
        Assert.Equal(4, AnalyticsCalculator.SessionsLeft(g, input)); // 80 % ÷ 20 %/h = 4 h, in 1 h sessions
    }

    [Fact]
    public void ExpeditionSaysSinceYouInstalledWithLessThanAYear()
    {
        var g = G("a", 600);
        var s = new PlaySession("a", Now.AddDays(-30), Now.AddDays(-30).AddHours(4).AddMinutes(12), false, null, null);
        var e = AnalyticsCalculator.Expedition(In([g], sessions: [s]));
        Assert.True(e.SinceInstalled);
        Assert.Equal("Expedition 2026", e.Title);
        Assert.Contains(e.Slides, x => x.Line.Contains("since you installed"));
        Assert.DoesNotContain(e.Slides, x => (x.Kicker + x.Big + x.Line).Contains("Wrap", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(e.Slides, x => x.Big == "4h 12m");
    }

    [Fact]
    public void SteamCommunityXmlAndGlobalPercentages()
    {
        const string xml = """
            <playerstats><privacyState>public</privacyState><achievements>
            <achievement closed="1"><name><![CDATA[First Steps]]></name><apiname><![CDATA[ACH_1]]></apiname><unlockTimestamp>1700000000</unlockTimestamp></achievement>
            <achievement closed="0"><name><![CDATA[The End]]></name><apiname><![CDATA[ACH_END]]></apiname></achievement>
            </achievements></playerstats>
            """;
        var list = SteamAchievements.ParsePlayerXml(xml)!;
        Assert.Equal(2, list.Count);
        Assert.True(list[0].Unlocked);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), list[0].UnlockedAt);
        Assert.Null(list[1].UnlockedAt);
        var global = SteamAchievements.ParseGlobal("""{"achievementpercentages":{"achievements":[{"name":"ACH_1","percent":"55.5"},{"name":"ACH_END","percent":8.2}]}}""");
        Assert.Equal(8.2, global["ACH_END"]);
        Assert.Equal(55.5, SteamAchievements.WithRarity(list, global)[0].GlobalPercent);
        Assert.True(SteamAchievements.IsPrivate("<playerstats><privacyState>private</privacyState></playerstats>"));
    }

    [Fact]
    public void BatteryReportXml()
    {
        const string xml = """
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
              <Batteries><Battery><DesignCapacity>80000</DesignCapacity><FullChargeCapacity>72800</FullChargeCapacity><CycleCount>214</CycleCount></Battery></Batteries>
              <RecentUsage>
                <UsageEntry LocalTimestamp="2026-12-06T10:00:00" Ac="0" ChargeCapacity="60000" FullChargeCapacity="72800" />
                <UsageEntry LocalTimestamp="2026-12-06T12:00:00" Ac="1" ChargeCapacity="72800" FullChargeCapacity="72800" />
                <UsageEntry LocalTimestamp="2026-12-06T15:00:00" Ac="0" ChargeCapacity="72800" FullChargeCapacity="72800" />
              </RecentUsage>
              <History>
                <HistoryEntry LocalEndDate="2026-01-15" DesignCapacity="80000" FullChargeCapacity="79000" />
                <HistoryEntry LocalEndDate="2026-12-01" DesignCapacity="80000" FullChargeCapacity="72800" />
              </History>
            </BatteryReport>
            """;
        var h = BatteryReport.Parse(xml)!;
        Assert.Equal(0.91, h.Health, 3);
        Assert.Equal(214, h.CycleCount);
        Assert.Equal(2, h.ByMonth.Count);
        Assert.Equal(3, BatteryReport.HoursPluggedInFull(h, DateTimeOffset.MinValue), 3);
        var now = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 7)));
        var week = BatteryReport.HoursOnBatteryByDay(h, now);
        Assert.Equal(7, week.Count);
        Assert.Equal(2, week[^2].Hours); // yesterday: 10:00–12:00 on battery
    }

    [Fact]
    public void CuratedFileMergesUserEntriesOverShipped()
    {
        var shipped = CuratedGames.Parse("""{ "version": 1, "games": [ { "id": "steam:1", "endings": ["E1"], "mainStoryHours": 12 } ] }""");
        var user = CuratedGames.Parse("""{ "version": 1, "games": [ { "id": "STEAM:1", "endings": ["E1","E2"] }, ] }""");
        var all = new CuratedGames(shipped.Concat(user));
        Assert.Equal(2, all.Find("steam:1")!.EndingTotal);
        Assert.Empty(CuratedGames.Parse("not json"));
        Assert.DoesNotContain("endingTotal", CuratedGames.Serialize(shipped));
    }
}

public class DemoAnalyticsTests
{
    [Fact]
    public void TheDemoFillsEveryAnalyticsView()
    {
        var now = new DateTimeOffset(2026, 12, 7, 20, 0, 0, TimeSpan.Zero);
        var games = GameAtlas.Core.Demo.DemoLibrary.Create(now).Games;
        var input = GameAtlas.Core.Demo.DemoAnalytics.Create(games, now);
        var progress = AnalyticsCalculator.AllProgress(input);
        Assert.Equal(PlayStatus.Beaten, progress.Single(p => p.GameId == "steam:1145360").Status);
        Assert.Equal(PlayStatus.Completed, progress.Single(p => p.GameId == "steam:413150").Status);
        Assert.Equal(PlayStatus.NotTracked, progress.Single(p => p.GameId == "steam:620").Status);
        Assert.Equal(PlayStatus.Abandoned, progress.Single(p => p.GameId == "steam:1091500").Status);
        Assert.True(progress.Single(p => p.GameId == "steam:504230").Estimated);
        Assert.Equal(5, AnalyticsCalculator.MostPlayed(input).Top.Count);
        Assert.Equal("The Second Ending", AnalyticsCalculator.Latest(input)!.Achievement.Name);
        Assert.NotEmpty(AnalyticsCalculator.DrainByGame(input));
        Assert.Equal(4.0, AnalyticsCalculator.BatteryWeek(input)[5].Hours);
        Assert.True(BatteryReport.HoursPluggedInFull(input.Battery!, now.AddDays(-7)) >= 8);
        Assert.Contains(AnalyticsCalculator.Expedition(input).Slides, s => s.Big == "4h 12m");
    }
}
