namespace GameAtlas.Core.InGame;

public enum TakeoverStep { Nothing, TakeFrontBack, SendAway }

/// <summary>
/// While a game is played the Library button is the in-game drawer's. Armoury Crate SE hears the same press and still does
/// the button's own action, which can't be stopped from here, so what that opens is sent away again. Only after a press
/// the drawer used: in any other case the button keeps its own function.
/// </summary>
public sealed class LibraryTakeover
{
    /// <summary>How long after a press the Xbox app or Armoury Crate counts as that press's doing (a cold start is slow).</summary>
    public static readonly TimeSpan ForItsApps = TimeSpan.FromSeconds(8);
    /// <summary>The same for any other program, which is only put behind, never minimised.</summary>
    public static readonly TimeSpan ForOthers = TimeSpan.FromSeconds(2);
    private const int MostPerPress = 6;

    private DateTimeOffset? _pressed;
    private int _left;

    /// <summary>The drawer used a press, to open or to close.</summary>
    public void Pressed(DateTimeOffset now) => (_pressed, _left) = (now, MostPerPress);

    /// <summary>The player went somewhere on purpose (Minimise, Quit, Game Atlas): nothing is sent away any more.</summary>
    public void End() => _pressed = null;

    /// <summary>The programs the button opens by itself.</summary>
    public static bool IsItsApp(string process) =>
        process.Equals("XboxPcApp", StringComparison.OrdinalIgnoreCase) || process.StartsWith("ArmouryCrate", StringComparison.OrdinalIgnoreCase);

    /// <param name="process">The program that came to the front; null when it can't be told.</param>
    public TakeoverStep Front(string? process, DateTimeOffset now)
    {
        if (_pressed is not { } at || _left == 0 || process is null) return TakeoverStep.Nothing;
        var its = IsItsApp(process);
        if (now - at > (its ? ForItsApps : ForOthers)) return TakeoverStep.Nothing;
        _left--;
        return its ? TakeoverStep.SendAway : TakeoverStep.TakeFrontBack;
    }
}
