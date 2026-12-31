using GameAtlas.Core.Analytics;
using GameAtlas.Core.Demo;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#453: You might like.</summary>
public class LikesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private static Game G(string id, int minutes, int daysAgo, params int[] tags) => new()
    {
        Id = $"steam:{id}", Store = StoreId.Steam, StoreGameId = id, Title = $"Game {id}", Launch = new UriLaunch("steam://x"), PlaytimeMinutes = minutes, LastPlayed = Now.AddDays(-daysAgo), Tags = [.. tags],
    };
    private static PopularGame P(int id, params int[] tags) => new(id, $"Popular {id}", "", [.. tags], 90);
    private static AnalyticsInput Input(params Game[] games) => new(games, new Dictionary<string, GameAchievements>(), new CuratedGames([]), [], null, null, new Dictionary<string, PlayStatus>(), new HashSet<string>(), Now);
    private static IReadOnlyList<Like> For(AnalyticsInput input, IReadOnlyList<PopularGame> popular, params NotForMe[] not) =>
        Likes.For(input, AnalyticsCalculator.AllProgress(input).ToDictionary(p => p.GameId), [], not, popular, g => g.Tags ?? []);

    // Played most lately: 1. Played most of all: 2.
    private static readonly Game[] Played = [G("1", 300, 1, 10, 11, 12, 4182), G("2", 3000, 60, 20, 21, 22), G("3", 500, 30, 30, 31, 32)];

    [Fact]
    public void They_are_like_the_game_played_lately_or_most_which_is_named()
    {
        var likes = For(Input(Played), [P(50, 20, 21, 22), P(51, 10, 11, 12), P(52, 30, 31, 32), P(53, 10, 11, 4182)]);
        Assert.Equal([(50, "steam:2"), (51, "steam:1")], likes.Select(l => (l.Game.AppId, l.Of.Id))); // not like the third, and a tag every game has doesn't count
    }

    [Fact]
    public void It_needs_three_games_to_go_by()
    {
        Assert.Empty(For(Input(Played[0], Played[1], G("3", 90, 2, 10)), [P(51, 10, 11, 12)]));
        var progress = new Dictionary<string, GameProgress>();
        Assert.Equal(3, Likes.Basis(Input(Played[0], Played[1], G("3", 90, 2, 10)), progress, ["steam:3"]).Count); // a favourite counts
    }

    [Fact]
    public void Owned_games_and_not_for_me_never_show()
    {
        PopularGame[] popular = [P(3, 10, 11, 12), P(51, 10, 11, 12), P(52, 10, 11, 12), P(53, 10, 11, 12), P(54, 10, 11, 12)];
        var input = Input(Played) with { Owned = new HashSet<string> { "steam:52", InstallPicks.Key("Popular 53") } }; // hidden from Home, or from another store
        Assert.Equal([51, 54], For(input, popular).Select(l => l.Game.AppId));
        Assert.Equal([54], For(input, popular, new NotForMe(51, "Popular 51", [], [])).Select(l => l.Game.AppId));
        Assert.Empty(For(input, popular, new NotForMe(900, "Other", [], ["10", "11", "12"]), new NotForMe(901, "Another", [], ["10", "11", "12"]))); // games like those count less
    }

    [Fact]
    public void The_others_keep_their_places_when_one_goes()
    {
        Like L(int id) => new(P(id), Played[0]);
        Assert.Equal([1, 3, 9], Likes.Keep([L(1), L(2), L(3)], [L(9), L(3), L(1), L(8)], g => g.AppId != 2).Select(l => l.Game.AppId));
        Assert.Equal([9, 8], Likes.Keep([], [L(9), L(8)], _ => true).Select(l => l.Game.AppId));
    }

    [Fact]
    public void The_demo_has_some()
    {
        var input = DemoAnalytics.Create(DemoLibrary.Create(Now).Games, Now);
        Assert.True(For(input, DemoShop.Create(Now).Popular).Count >= 6);
    }
}
