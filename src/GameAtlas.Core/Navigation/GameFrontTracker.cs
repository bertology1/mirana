namespace GameAtlas.Core.Navigation;

/// <summary>
/// After Play: whether the game has settled in front yet. While a game starts, Windows can hand the front back to
/// Game Atlas on its own (a launcher or splash window closes before the game's window appears, or Lossless Scaling's
/// window comes and goes). That isn't the player coming back, so Game options (Now playing) only opens once the game
/// has been in front for <see cref="SettleTime"/>, or once <see cref="GiveUpAfter"/> has passed since Play.
/// </summary>
public sealed class GameFrontTracker
{
    /// <summary>How long the game stays in front before coming back to Game Atlas counts as the player's choice.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    /// <summary>After this long since Play, coming back always counts, even if the game was never seen in front.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(90);

    private DateTimeOffset _started;
    private DateTimeOffset? _inFrontSince;
    private bool _settled;

    /// <summary>At Play.</summary>
    public void Start(DateTimeOffset now)
    {
        _started = now;
        _inFrontSince = null;
        _settled = false;
    }

    /// <summary>A window came to the front: <paramref name="isGame"/> says whether it's the game's.</summary>
    public void Foreground(bool isGame, DateTimeOffset now)
    {
        if (isGame)
        {
            _inFrontSince ??= now;
            return;
        }
        if (_inFrontSince is { } since && now - since >= SettleTime) _settled = true;
        _inFrontSince = null;
    }

    /// <summary>#368: the player asked to leave the game (Minimise game): coming back counts, however early it is.</summary>
    public void PlayerLeft()
    {
        _settled = true;
        _inFrontSince = null;
    }

    /// <summary>True once coming back to Game Atlas counts as the player coming back.</summary>
    public bool Settled(DateTimeOffset now) =>
        _settled || _inFrontSince is { } since && now - since >= SettleTime || now - _started >= GiveUpAfter;
}
