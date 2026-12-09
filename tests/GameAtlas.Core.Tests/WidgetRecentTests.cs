using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#220: the widget's "Jump back in" list when no game is running.</summary>
public class WidgetRecentTests
{
    private static Game G(string id, int daysAgo, InstallState install = InstallState.Installed, GameKind kind = GameKind.Game,
        bool played = true) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id.ToUpperInvariant(), Launch = new UriLaunch("steam://rungameid/1"),
        LastPlayed = played ? DateTimeOffset.UnixEpoch.AddDays(1000 - daysAgo) : null, Install = install, Kind = kind,
    };

    [Fact]
    public void Picks_the_three_most_recently_played_installed_games()
    {
        var games = new[]
        {
            G("a", 5), G("b", 1), G("c", 3), G("d", 2), G("e", 0, InstallState.NotInstalled),
            G("f", 0, kind: GameKind.App), G("g", 0, played: false),
        };
        var picked = WidgetRecent.Pick(games, new Dictionary<string, FrameGenSettings>());
        Assert.Equal(["b", "d", "c"], picked.Select(p => p.Game.Id));
    }

    [Fact]
    public void Words_frame_generation_for_each_game()
    {
        Assert.Equal("Not set up", WidgetRecent.Status(null));
        Assert.Equal("Frame gen off", WidgetRecent.Status(FrameGenSettings.Defaults));
        Assert.Equal("Frame gen off", WidgetRecent.Status(new FrameGenSettings { State = FrameGenState.NotRecommended }));
        Assert.Equal("Frame gen on · 2×", WidgetRecent.Status(new FrameGenSettings { State = FrameGenState.On, Multiplier = 2 }));
        Assert.Equal("Frame gen on · Adaptive 60",
            WidgetRecent.Status(new FrameGenSettings { State = FrameGenState.On, Mode = FrameGenMode.Adaptive, AdaptiveTargetFps = 60 }));
        Assert.Equal("Your LS profile", WidgetRecent.Status(new FrameGenSettings { State = FrameGenState.FollowLsProfile }));
    }

    [Fact]
    public void Recent_games_travel_to_the_widget()
    {
        var view = new WidgetView { Recent = [new WidgetRecentGame("steam:1", "Tidewright", "art/x.png", "Frame gen on · 2×")] };
        var back = WidgetProtocol.Deserialize(WidgetProtocol.Serialize(view))!;
        Assert.Equal("Tidewright", Assert.Single(back.Recent).Title);
    }
}
