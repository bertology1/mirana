using GameAtlas.App.Services;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #472: a prompt ("X Game page") that a finger or the mouse can press: it does what its button does, through the same input
/// as the controller, so it acts on the focused game and only in the window in front. A prompt that asks to hold ("Hold to
/// quit") holds A for as long as it's pressed. It never takes the focus. Used by the bar and by every window's own prompts.
/// </summary>
public static class HintTouch
{
    private static readonly SolidColorBrush Clear = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush Down = new(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    /// <summary>The pressed state's room round the prompt.</summary>
    public const double Side = 8;

    /// <summary>At least 48 px on the screen.</summary>
    public static double Least => Math.Ceiling(48 / Math.Max(0.1, PageLayout.Raster));

    /// <summary>
    /// The prompt in its touch area. With <paramref name="height"/> 0 it takes no more room than the prompt itself: the touch
    /// area reaches past it.
    /// </summary>
    public static FrameworkElement Wrap(string button, string label, FrameworkElement content, double height = 0)
    {
        content.VerticalAlignment = VerticalAlignment.Center;
        var area = new Border { Child = content, Background = Clear, CornerRadius = new CornerRadius(8), Padding = new Thickness(Side, 0, Side, 0), VerticalAlignment = VerticalAlignment.Center };
        if (height > 0) area.Height = Math.Max(height, Least);
        else
        {
            var over = Math.Max(0, (Least - PadGlyph.Size) / 2);
            area.MinHeight = Least;
            area.Margin = new Thickness(-Side, -over, -Side, -over);
        }
        AutomationProperties.SetName(area, AutomationProperties.GetName(content) is { Length: > 0 } name ? name : $"{ControllerGlyphs.Spoken(button)}: {label}");
        var hold = button == "A" && label.StartsWith("Hold", StringComparison.Ordinal);
        area.PointerPressed += (_, e) =>
        {
            var mouse = e.Pointer.PointerDeviceType == PointerDeviceType.Mouse;
            if (mouse && !e.GetCurrentPoint(area).Properties.IsLeftButtonPressed) return;
            area.Background = Down;
            if (!hold) return;
            e.Handled = true;
            WaitForRelease(area);
            InputRouter.Current?.HoldOnScreen(mouse);
        };
        void Up(object s, PointerRoutedEventArgs e) => area.Background = Clear;
        area.PointerReleased += Up;
        area.PointerExited += Up;
        area.PointerCanceled += Up;
        area.PointerCaptureLost += Up;
        area.Tapped += (_, e) =>
        {
            e.Handled = true; // never the tile behind
            if (hold) return;
            // "◀▶ Change": its left half is ◀, the rest ▶.
            InputRouter.Current?.Tap(button == "◀▶" && e.GetPosition(area).X < Side + PadGlyph.Size / 2 ? "◀" : button);
        };
        return area;
    }

    /// <summary>The whole window is asked, as a window that redraws while it counts takes the pressed prompt away.</summary>
    private static void WaitForRelease(FrameworkElement area)
    {
        if (area.XamlRoot?.Content is not UIElement root) return;
        PointerEventHandler? up = null;
        up = (_, _) =>
        {
            InputRouter.Current?.LetGo();
            root.RemoveHandler(UIElement.PointerReleasedEvent, up);
            root.RemoveHandler(UIElement.PointerCanceledEvent, up);
        };
        root.AddHandler(UIElement.PointerReleasedEvent, up, true);
        root.AddHandler(UIElement.PointerCanceledEvent, up, true);
    }
}
