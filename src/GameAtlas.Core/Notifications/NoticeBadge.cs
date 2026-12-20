namespace GameAtlas.Core.Notifications;

/// <summary>
/// #355: the unread-notification count on the top bar's avatar (it replaces the lone dot). Things that need the
/// player's attention (updates waiting, a restart) count as unread until the player opens them; a new one makes the
/// number come back. No badge at zero.
/// </summary>
public sealed class NoticeBadge
{
    private int _waiting;
    private int _seen;

    /// <summary>How many are unread now: 0 once opened, until more arrive.</summary>
    public int Unread => _waiting > _seen ? _waiting : 0;

    /// <summary>The number of things waiting changed. Fewer than were seen lowers the seen mark with it.</summary>
    public void SetWaiting(int waiting)
    {
        _waiting = Math.Max(0, waiting);
        if (_seen > _waiting) _seen = _waiting;
    }

    /// <summary>The player opened them: the badge goes until something new arrives.</summary>
    public void MarkSeen() => _seen = _waiting;

    /// <summary>The badge's text: "2", "9+"; empty at zero.</summary>
    public static string Text(int unread) => unread <= 0 ? "" : unread > 9 ? "9+" : unread.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The Narrator's words: "2 unread notifications", "1 unread notification".</summary>
    public static string Spoken(int unread) => unread == 1 ? "1 unread notification" : $"{unread} unread notifications";
}
