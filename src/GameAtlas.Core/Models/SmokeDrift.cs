namespace GameAtlas.Core.Models;

/// <summary>
/// #278/#303: whether Home's smoke drifts, and if not, why: one reason, in the order a player can act on, so the log
/// says what kept it still (a report of "the smoke doesn't move" can then be answered from log.txt).
/// </summary>
public static class SmokeDrift
{
    /// <summary>Null when it drifts; otherwise the first reason it's paused.</summary>
    public static string? PausedBecause(bool shown, bool pluggedIn, bool reduceMotion, bool energySaver, bool animationsOff,
        bool active, bool idle) =>
        !shown ? "not shown (Smooth bottom shadow, a dimmed page or the backdrop off)"
        : reduceMotion ? "Reduce motion is on"
        : !pluggedIn ? "on battery"
        : energySaver ? "Windows energy saver is on"
        : animationsOff ? "Windows animation effects are off"
        : !active ? "Game Atlas is in the background or a game is running"
        : idle ? "idle (no input for 90 s)"
        : null;
}
