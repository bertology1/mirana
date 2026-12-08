using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#194: coming back to Game Atlas only counts as the player's doing once the game has settled in front.</summary>
public class GameFrontTrackerTests
{
    private static readonly DateTimeOffset Play = new(2026, 12, 8, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Back_in_front_while_the_game_starts_does_not_count()
    {
        var front = new GameFrontTracker();
        front.Start(Play);
        // A launcher window, then Game Atlas again before the game's window appeared.
        front.Foreground(isGame: false, Play.AddSeconds(2));
        Assert.False(front.Settled(Play.AddSeconds(3)));
        // The game shows for a moment, then Lossless Scaling's window takes the front.
        front.Foreground(isGame: true, Play.AddSeconds(6));
        front.Foreground(isGame: false, Play.AddSeconds(8));
        Assert.False(front.Settled(Play.AddSeconds(8)));
    }

    [Fact]
    public void Back_after_the_game_was_in_front_for_five_seconds_counts()
    {
        var front = new GameFrontTracker();
        front.Start(Play);
        front.Foreground(isGame: true, Play.AddSeconds(4));
        Assert.False(front.Settled(Play.AddSeconds(8)));
        // Still in front at 9 s: the check is made as Game Atlas comes back, before the hook reports it.
        Assert.True(front.Settled(Play.AddSeconds(9)));
        front.Foreground(isGame: false, Play.AddSeconds(30));
        Assert.True(front.Settled(Play.AddSeconds(31)));
        // Settled stays settled for the rest of the session.
        front.Foreground(isGame: true, Play.AddSeconds(40));
        front.Foreground(isGame: false, Play.AddSeconds(41));
        Assert.True(front.Settled(Play.AddSeconds(41)));
    }

    [Fact]
    public void After_ninety_seconds_coming_back_always_counts_and_a_new_launch_starts_over()
    {
        var front = new GameFrontTracker();
        front.Start(Play);
        Assert.False(front.Settled(Play.AddSeconds(89)));
        Assert.True(front.Settled(Play + GameFrontTracker.GiveUpAfter));

        front.Foreground(isGame: true, Play.AddSeconds(100));
        front.Foreground(isGame: false, Play.AddSeconds(200));
        var next = Play.AddMinutes(10);
        front.Start(next);
        Assert.False(front.Settled(next.AddSeconds(1)));
    }
}
