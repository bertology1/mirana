using GameAtlas.App.Services;
using GameAtlas.App.Views;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace GameAtlas.App;

/// <summary>
/// #292: keyboard and mouse beside the controller. Ctrl+, opens Settings, Page Up and Page Down scroll the page, the
/// mouse's back button is B, and the wheel scrolls what's under the pointer (or, where nothing scrolls, moves along
/// the row on Home and down the page elsewhere). #293: moving the mouse more than 6 px, a click or the wheel picks the
/// keyboard and mouse glyphs and shows the cursor; touch changes nothing.
/// </summary>
public sealed partial class MainWindow
{
    private void InitPointer()
    {
        _input.SettingsRequested += () =>
        {
            if (TermsOpen || SteamInstall.IsOpen || UninstallConfirm.IsOpen || Collections.IsOpen || ChooseDisc.IsOpen || QuitAsk.IsOpen || TextSheet.IsOpen || _paused is not null || _launching || _dialog is not null || _current == Settings) return;
            _services.Sounds.Play(UiSound.Open);
            LeaveTopBar();
            Open(Settings);
        };
        _input.ScrollRequested += ScrollPage;
        _input.RightStick += y => { if (TextSheet.IsOpen) TextSheet.ScrollBy(-y * 28); }; // #358: the right stick scrolls a sheet
        ControllerGlyphs.Changed += SectionGlyphs;
        SectionGlyphs();
        Shell.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnPointerMoved), true);
        Shell.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed), true);
        Shell.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler(OnPointerWheel), true);
    }

    /// <summary>#293: LB/RB beside the sections read Q/E with keyboard and mouse.</summary>
    private void SectionGlyphs()
    {
        if (LbGlyph.Child is TextBlock lb) lb.Text = ControllerGlyphs.Label("LB");
        if (RbGlyph.Child is TextBlock rb) rb.Text = ControllerGlyphs.Label("RB");
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return; // touch keeps the last set
        var at = e.GetCurrentPoint(Shell).Position;
        if (ControllerGlyphs.Tracker.MouseAt(at.X, at.Y)) PointerCursor.Moved();
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        ControllerGlyphs.Tracker.Click();
        PointerCursor.Moved();
        if (e.GetCurrentPoint(Shell).Properties.IsXButton1Pressed)
        {
            e.Handled = true;
            OnAction(GameAction.B);
        }
    }

    private void OnPointerWheel(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        ControllerGlyphs.Tracker.Wheel();
        PointerCursor.Moved();
        if (e.Handled) return; // a list under the pointer scrolled itself (Shift+wheel: sideways)
        var props = e.GetCurrentPoint(Shell).Properties;
        if (props.MouseWheelDelta == 0) return;
        var back = props.MouseWheelDelta > 0;
        var sideways = props.IsHorizontalMouseWheel || _paused is null && _current is HomeView { IsWall: false } ||
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (props.IsHorizontalMouseWheel) back = !back; // a tilt to the right is positive
        e.Handled = true;
        OnAction(sideways ? back ? GameAction.Left : GameAction.Right : back ? GameAction.Up : GameAction.Down);
    }

    /// <summary>Page Up / Page Down: the page's list by most of a screen; where nothing scrolls, one step.</summary>
    private void ScrollPage(int direction)
    {
        if (_paused is null && _current is DependencyObject view && Scroller(view) is { } scroller)
        {
            scroller.ChangeView(null, scroller.VerticalOffset + direction * scroller.ViewportHeight * 0.85, null);
            return;
        }
        OnAction(direction < 0 ? GameAction.Up : GameAction.Down);
    }

    private static ScrollViewer? Scroller(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>([root]);
        while (queue.Count > 0)
        {
            var next = queue.Dequeue();
            if (next is ScrollViewer { ScrollableHeight: > 0, Visibility: Visibility.Visible } found) return found;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(next); i++) queue.Enqueue(VisualTreeHelper.GetChild(next, i));
        }
        return null;
    }
}
