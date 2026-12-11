using System.Runtime.InteropServices;

namespace GameAtlas.App.Services;

/// <summary>
/// #293: the mouse cursor shows when the mouse moves and hides on a key press or controller input, so it never sits
/// over the page while the player uses the keyboard or a controller. Focus stays where it was either way.
/// </summary>
public static class PointerCursor
{
    private static bool _hidden;

    /// <summary>True when the mouse was the last thing that moved (a key or button since then hides it).</summary>
    public static bool MovedLast { get; private set; }

    public static void Moved() { MovedLast = true; Show(true); }

    public static void KeyOrButton() { MovedLast = false; Show(false); }

    /// <summary>ShowCursor keeps a count per thread: called at most once each way, so it stays balanced.</summary>
    public static void Show(bool show)
    {
        if (show == !_hidden) return;
        try
        {
            ShowCursor(show);
            _hidden = !show;
        }
        catch (Exception) { } // cosmetic only
    }

    [DllImport("user32.dll")] private static extern int ShowCursor(bool show);
}
