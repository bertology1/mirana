using GameAtlas.Core.Analytics;
using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Xunit;

namespace GameAtlas.Core.Tests;

public class StageLeftTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 20, 0, 0, DateTimeKind.Local);

    private static byte[] Picture(int w, int h, Func<int, int, (byte Grey, byte Alpha)> at)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (g, a) = at(x, y);
                var i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = g;
                px[i + 3] = a;
            }
        return px;
    }

    [Fact]
    public void Only_a_logo_that_is_lost_on_the_backdrop_glows()
    {
        bool Glows(Func<int, int, (byte, byte)> at) => LogoGlow.Needed(Picture(100, 40, at), 100, 40);
        Assert.True(Glows((_, _) => (20, 255)));
        Assert.False(Glows((_, _) => (240, 255)));
        Assert.False(Glows((_, _) => (0, 0))); // blank
        Assert.False(Glows((x, _) => x % 6 < 2 ? ((byte)255, (byte)255) : ((byte)10, (byte)255))); // dark letters with a light edge
        Assert.True(Glows((x, _) => x < 50 ? ((byte)10, (byte)255) : ((byte)255, (byte)255))); // half of it can't be read
    }

    private static PlaySession Session(string id, DateTime from, DateTime to) => new(id, from, to, false, null, null);

    [Fact]
    public void A_week_shares_a_session_over_midnight_and_leaves_other_games_out()
    {
        var days = PlayWeek.Days("a", [
            Session("a", Now.Date.AddHours(-1), Now.Date.AddHours(2)),
            Session("a", Now.Date.AddDays(-7), Now.Date.AddDays(-7).AddHours(3)),
            Session("b", Now.AddHours(-2), Now.AddHours(-1)),
        ], Now);
        Assert.Equal([0, 0, 0, 0, 0, 60, 120], days.Select(d => d.Minutes));
        Assert.True(days[6].Today);
        Assert.All(days, d => Assert.Single(d.Letter));
    }

    [Fact]
    public void An_empty_week_says_why()
    {
        Assert.Equal("Play to see your play time", PlayWeek.Why(null, null, Now));
        Assert.Equal("Play to see your play time", PlayWeek.Why(0, null, Now));
        Assert.Equal("Nothing recorded here", PlayWeek.Why(90, Now.AddDays(-2), Now));
        Assert.Equal("No play in the last 7 days", PlayWeek.Why(90, Now.AddDays(-20), Now));
        Assert.Equal("No play in the last 7 days", PlayWeek.Why(90, null, Now));
        Assert.Equal(["45 min", "1.5 h", "12 h"], new[] { 45, 90, 720 }.Select(PlayWeek.Time));
    }

    private const string News = """
        {"appnews":{"newsitems":[
          {"title":"Winter sale: 50% off","date":1790000000},
          {"title":"Community update: meet the team","date":1789000000},
          {"title":"Hotfix &amp; balance","date":1788000000},
          {"title":"A new chapter","date":1789500000,"tags":["patchnotes"]},
          {"title":"Patch 1.0","date":1700000000}]}}
        """;

    [Fact]
    public void The_latest_update_is_no_sale_and_no_talk()
    {
        Assert.Equal("A new chapter", UpdateNews.Latest(News)!.Title);
        Assert.Equal("Hotfix & balance", UpdateNews.Latest(News.Replace("patchnotes", "other"))!.Title);
        Assert.Null(UpdateNews.Latest("""{"appnews":{"newsitems":[]}}"""));
        Assert.Throws<System.Text.Json.JsonException>(() => UpdateNews.Latest("{}"));
    }

    private sealed class Answers(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Asked++; return Task.FromResult(answer()); }
    }

    [Fact]
    public async Task News_is_kept_for_six_hours_and_when_steam_does_not_answer()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var ok = new Answers(() => new HttpResponseMessage { Content = new StringContent(News) });
            var news = new UpdateNews(new HttpClient(ok), file);
            var now = DateTimeOffset.Now;
            Assert.Equal("A new chapter", (await news.GetAsync("620", now))!.Title);
            await news.GetAsync("620", now.AddHours(5));
            Assert.Equal(1, ok.Asked);

            var down = new Answers(() => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
            var again = new UpdateNews(new HttpClient(down), file);
            Assert.Equal("A new chapter", (await again.GetAsync("620", now.AddHours(7)))!.Title);
            Assert.Equal(1, down.Asked);
            Assert.Null(await again.GetAsync("440", now));
            Assert.Null(again.Kept("440")); // asked again next time

            var none = new UpdateNews(new HttpClient(new Answers(() => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden))), file);
            Assert.Null(await none.GetAsync("440", now));
            Assert.False(none.Needs("440", now));
        }
        finally { File.Delete(file); }
    }

    private static Game G(string id, bool installed, int minutes = 0, params int[] tags) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("steam://x"), Tags = tags, PlaytimeMinutes = minutes,
        LastPlayed = minutes > 0 ? DateTimeOffset.Now.AddDays(-1) : null, Install = installed ? InstallState.Installed : InstallState.NotInstalled,
    };

    [Fact]
    public void Free_spots_get_the_best_matches_then_other_unplayed_games()
    {
        Game[] games = [G("p1", true, 600, 1), G("p2", true, 600, 1), G("p3", false, 600, 1), G("a", false, 0, 2), G("z", false, 0, 1), G("hidden", false, 0, 1),
            G("no", false, 0, 1), G("beaten", false, 0, 1)];
        IReadOnlyList<string> Pick(int n, IEnumerable<Game> from) => InstallPicks.For([.. from], new Dictionary<string, PlayStatus> { ["beaten"] = PlayStatus.Beaten },
            g => g.Tags!, [], ["hidden"], ["No"], n, DateTimeOffset.Now).Select(g => g.Id).ToList();
        Assert.Equal(["z", "a"], Pick(9, games));
        Assert.Equal(["z"], Pick(1, games));
        Assert.Empty(Pick(0, games));
        Assert.Equal(["a", "z"], Pick(9, games.Skip(3))); // too few to go by: A–Z
    }

    /// <summary>#469: at every size, on both screens, the rows go from the sidebar's top to its bottom, and the details get what the covers leave.</summary>
    [Theory]
    [InlineData(1920, 1080, 3, 5, 7, 721, 588, 514), InlineData(1920, 1200, 3, 4, 5, 508, 617, 667)]
    public void The_covers_go_from_the_sidebars_top_to_its_bottom(double width, double height, int large, int medium, int small, double largeInfo, double mediumInfo, double smallInfo)
    {
        const double k = DesignBoard.Unit, gap = 16;
        var board = DesignBoard.For(width, height);
        var (top, bottom) = (AppSidebar.Top * k, board.Height - AppSidebar.Bottom * k);
        Assert.Equal((56, 1084), (Math.Round(top / k), Math.Round(bottom / k)));
        var room = board.Width - (PageSides.Left + PageSides.Right) * k;
        var expected = new[] { (large, largeInfo), (medium, mediumInfo), (small, smallInfo) };
        foreach (var size in Enum.GetValues<TileSize>())
        {
            var plan = StageFit.Plan(size, room, top, bottom, gap, PageSides.Space * k, PageSides.StageInfo * k, board.Zoom);
            Assert.Equal(expected[(int)size].Item1, plan.Columns);
            Assert.InRange(plan.Info / k, expected[(int)size].Item2 - 2, expected[(int)size].Item2 + 14); // covers are whole screen px
            Assert.Equal(bottom - top, plan.Rows * plan.Height + (plan.Rows - 1) * plan.RowGap, 6);
            Assert.InRange(plan.RowGap, gap - 0.01, gap + 2);
            Assert.InRange(plan.Tile * 1.5, plan.Height - 1.5, plan.Height);
            Assert.Equal(room, plan.Info + PageSides.Space * k + plan.Columns * plan.Tile + (plan.Columns - 1) * gap, 3);
        }
    }

    [Fact]
    public void Genre_icons_are_at_most_three_and_never_twice()
    {
        Assert.Equal([GameGenres.ActionRoguelike, GameGenres.Action, GameGenres.Rpg],
            GameGenres.Icons([GameGenres.ActionRoguelike, GameGenres.Roguelike, 1, GameGenres.Action, GameGenres.Rpg, GameGenres.ActionRpg, GameGenres.Puzzle]));
        Assert.Equal([GameGenres.Platformer], GameGenres.Icons([], "platformer"));
        Assert.Empty(GameGenres.Icons([], "Card & board"));
        Assert.Empty(GameGenres.Icons([]));
    }

    [Theory]
    [InlineData("en-US", "8:40", "PM"), InlineData("de-DE", "20:40", null)]
    public void The_sidebars_time_has_am_or_pm_apart(string culture, string time, string? half) =>
        Assert.Equal((time, half), AppSidebar.Clock(new DateTime(2026, 12, 31, 20, 40, 0), System.Globalization.CultureInfo.GetCultureInfo(culture)));
}
