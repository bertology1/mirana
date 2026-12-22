namespace GameAtlas.Core.InGame;

/// <summary>
/// #366/#367: View + Menu (Create + Options) held together for half a second opens the pause screen (#379), and goes back to the game.
/// Fires once per hold: both must be let go before the next. A short press of the two never fires.
/// </summary>
public sealed class MenuHold
{
    public static readonly TimeSpan HoldFor = TimeSpan.FromMilliseconds(500);
    private DateTimeOffset? _since;
    private bool _fired;

    /// <param name="both">Both buttons are down on one controller.</param>
    /// <returns>True at the moment the hold is long enough.</returns>
    public bool Update(bool both, DateTimeOffset now)
    {
        if (!both) { _since = null; _fired = false; return false; }
        _since ??= now;
        if (_fired || now - _since < HoldFor) return false;
        return _fired = true;
    }
}

/// <summary>
/// #366: Create and Options in a PlayStation controller's raw input report. While a game is in front, Windows hands
/// controller readings only to the game, but raw input still reaches a window that asks for it in the background.
/// </summary>
public static class SonyReport
{
    public const int Vendor = 0x054C;
    private const byte L1 = 0x01, R1 = 0x02, Create = 0x10, Options = 0x20;

    /// <summary>
    /// What's down of Create, Options, L1 and R1; null for a report that doesn't carry the buttons. Report 0x01 is 64 bytes over
    /// USB. Over Bluetooth it's a short one (10 bytes, which Windows can hand over padded to 78) until a program asks for
    /// the full report (0x31 DualSense, 0x11 DualShock 4).
    /// </summary>
    public static PadButtons? Buttons(ReadOnlySpan<byte> report, bool dualSense)
    {
        if (report.Length < 7) return null;
        int at;
        switch (report[0])
        {
            case 0x01: at = dualSense && report.Length == 64 ? 9 : 6; break;
            case 0x31 when dualSense: at = 10; break;
            case 0x11 when !dualSense: at = 8; break;
            default: return null;
        }
        if (report.Length <= at) return null;
        var b = report[at];
        return ((b & Create) != 0 ? PadButtons.View : 0) | ((b & Options) != 0 ? PadButtons.Menu : 0)
            | ((b & L1) != 0 ? PadButtons.LB : 0) | ((b & R1) != 0 ? PadButtons.RB : 0);
    }

    /// <summary>Create and Options are both down; null for a report that doesn't carry the buttons.</summary>
    public static bool? BothDown(ReadOnlySpan<byte> report, bool dualSense) =>
        Buttons(report, dualSense) is { } b ? b.HasFlag(PadButtons.View | PadButtons.Menu) : null;

    /// <summary>DualSense and DualSense Edge; the others Game Atlas knows are DualShock 4.</summary>
    public static bool IsDualSense(int product) => product is 0x0CE6 or 0x0DF2;
}

/// <summary>#368: the session's clock: from Play, the same start as the session that's recorded.</summary>
public static class SessionClock
{
    public static string Text(TimeSpan played)
    {
        if (played < TimeSpan.Zero) played = TimeSpan.Zero;
        return $"{(int)played.TotalHours}:{played.Minutes:00}:{played.Seconds:00}";
    }

    /// <summary>#379: "1 h 12 min", "12 min", or "just started" in the first minute.</summary>
    public static string Words(TimeSpan played) => played.TotalMinutes < 1 ? "just started"
        : played.TotalHours < 1 ? $"{played.Minutes} min" : $"{(int)played.TotalHours} h {played.Minutes} min";

    public static string Started(DateTimeOffset start) => $"Started {start.LocalDateTime.ToShortTimeString()}";
}
