using Microsoft.UI.Xaml;

namespace GameAtlas.App.Services;

/// <summary>
/// #382: how a page reaches the app's sidebar. A page calls <see cref="Request"/> when ◀ is pressed on its first
/// column or item; MainWindow opens the sidebar. ▲▼ move, A opens, ▶ or B returns to the page where it was.
/// </summary>
public static class SidebarFocus
{
    /// <summary>MainWindow's handler. Without one, the press bumps.</summary>
    public static event Action? Requested;

    /// <summary>A page's own panel or dialog opened or closed (<see cref="IsCovered"/>).</summary>
    public static event Action? CoverChanged;

    /// <summary>The mouse wheel moves along Home's row like ◀▶, but scrolling back to the start never opens the sidebar.</summary>
    public static bool FromWheel { get; set; }

    private static readonly HashSet<object> Covered = [];

    /// <summary>A held ◀ stops at the first column: only a new press opens the sidebar.</summary>
    public static void Request()
    {
        if (InputRouter.IsRepeat || FromWheel) return;
        if (Requested is null) { App.Services.Sounds.Play(UiSound.Bump); return; }
        Requested();
    }

    /// <summary>Whether <paramref name="page"/> shows something of its own that the sidebar must not sit on.</summary>
    public static bool IsCovered(object page) => Covered.Contains(page);

    public static void Cover(object page, bool on)
    {
        if (on ? Covered.Add(page) : Covered.Remove(page)) CoverChanged?.Invoke();
    }

    /// <summary>Hides the sidebar on <paramref name="page"/> while any of these layers (a sheet, a drawer, a recap) shows.</summary>
    public static void CoverWith(object page, params UIElement[] layers)
    {
        foreach (var layer in layers)
            layer.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,
                (_, _) => Cover(page, layers.Any(l => l.Visibility == Visibility.Visible)));
    }
}
