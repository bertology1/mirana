namespace GameAtlas.Core.Diagnostics;

/// <summary>
/// #297: a session that was still running when Windows shut down or restarted isn't a crash. Windows ends the app
/// without a clean exit then, so the session marker stays; without this the next start said "closed unexpectedly".
/// </summary>
public static class ShutdownCheck
{
    /// <summary>A Windows error this close to the shutdown is Windows ending the app, not a crash.</summary>
    public static readonly TimeSpan ShutdownWindow = TimeSpan.FromMinutes(2);

    /// <summary>
    /// When Windows ended the previous session, if it did: the earliest of a shutdown or restart logged after the
    /// session started, and the device's boot when that came after the session started. Null: no sign of a shutdown.
    /// </summary>
    public static DateTimeOffset? EndedBy(DateTimeOffset sessionStart, DateTimeOffset bootTime, DateTimeOffset? shutdownLogged)
    {
        DateTimeOffset? ended = bootTime > sessionStart ? bootTime : null;
        if (shutdownLogged is { } s && s >= sessionStart && (ended is null || s < ended)) ended = s;
        return ended;
    }

    /// <summary>
    /// #300: errors written while Windows was ending the session (the minutes before a shutdown or restart, up to this
    /// boot) aren't a crash, even when the app closed cleanly: Windows closes the window at a restart, so the session
    /// ends clean, and work still running then (a toast's animation) fails with "Access is denied". Entries from this
    /// boot, and from well before the shutdown, are kept.
    /// </summary>
    public static IReadOnlyList<CrashLogEntry> DropNearShutdown(IReadOnlyList<CrashLogEntry> entries, DateTimeOffset bootTime, DateTimeOffset? shutdownLogged)
    {
        var cut = shutdownLogged is { } s && s < bootTime ? s : bootTime;
        return entries.Where(e => e.Time >= bootTime || e.Time < cut - ShutdownWindow).ToList();
    }

    /// <summary>
    /// The previous session's evidence once a shutdown is taken into account: an unclean session ended by Windows is
    /// clean, and a Windows error counts only if it came well before the shutdown (a real crash, then a restart).
    /// </summary>
    public static (DateTimeOffset? UncleanStart, WindowsErrorEvent? Error) Adjust(
        DateTimeOffset? uncleanStart, WindowsErrorEvent? error, DateTimeOffset? endedByWindows)
    {
        if (uncleanStart is null || endedByWindows is not { } ended) return (uncleanStart, error);
        var crashBefore = error is not null && error.Time < ended - ShutdownWindow;
        return (crashBefore ? uncleanStart : null, crashBefore ? error : null);
    }
}
