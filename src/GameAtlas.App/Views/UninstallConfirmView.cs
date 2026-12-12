using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #267: "Uninstall &lt;Game&gt;?" over a dimmed screen. The store's logo beside the title (never its name), the size it
/// frees and what happens to saves. Focus starts on Cancel, B cancels, and the uninstall button needs A held: it fills
/// while A is down and answers only when full. Built in code.
/// </summary>
public sealed partial class UninstallConfirmView : UserControl
{
    private static readonly Color Card = C(0x161A25), Text = C(0xF2F4F7), Text2 = C(0xC4CAD6), ButtonFill = C(0x2A3142),
        Dark = C(0x10131C), GreenA = C(0x5DC21E), RedB = C(0xE5534B), Danger = C(0xC8453E);

    private readonly DialogChrome _chrome; // #290: dim layer and shadow, shared with every dialog over a page
    private UninstallConfirmModel? _model;
    private TaskCompletionSource<UninstallChoice>? _answer;
    private DispatcherTimer? _holdTimer;
    private DateTime _holdStarted;
    private bool _holdByMouse; // #299: the hold started with the mouse button on the uninstall button

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private const int VkLButton = 0x01;

    /// <summary>The primary mouse button is down (the swapped-buttons setting is respected).</summary>
    private static bool MouseDown() => (GetKeyState(VkLButton) & 0x8000) != 0;

    /// <summary>A sound for a move or an answer (the window plays it).</summary>
    public event Action<UiSound>? Sound;

    public UninstallConfirmView()
    {
        _chrome = new DialogChrome(this, 16, () => OnAction(GameAction.B));
        ControllerGlyphs.Changed += () => { if (IsOpen) Render(); }; // #293: keycaps with keyboard and mouse
    }

    public bool IsOpen => _chrome.IsOpen;

    /// <summary>Shows the dialog; the task ends with the player's choice (Cancel when it's closed another way).</summary>
    public Task<UninstallChoice> AskAsync(UninstallConfirmModel model)
    {
        _answer?.TrySetResult(UninstallChoice.Cancel);
        _model = model;
        _answer = new TaskCompletionSource<UninstallChoice>();
        _chrome.Show();
        Render();
        TypeScale.Sync(this, force: true);
        return _answer.Task;
    }

    public void Close() => Answer(UninstallChoice.Cancel);

    public void OnAction(GameAction action)
    {
        if (_model is null) return;
        switch (action)
        {
            case GameAction.Left or GameAction.Right:
                if (_model.Move(action == GameAction.Left ? -1 : 1)) { StopTimer(); Sound?.Invoke(UiSound.Move); Render(); }
                break;
            case GameAction.A:
                // #299: a held key repeats; while the fill runs, a repeat is not a new press.
                if (_model.Holding) break;
                if (_model.PressA() is { } choice) Answer(choice);
                else StartHold(mouse: false);
                break;
            case GameAction.B:
                Sound?.Invoke(UiSound.Back);
                Answer(_model.PressB());
                break;
        }
    }

    private void StartHold(bool mouse)
    {
        StopTimer();
        _holdByMouse = mouse;
        _holdStarted = DateTime.UtcNow;
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _holdTimer.Tick += (_, _) =>
        {
            if (_model is null) { StopTimer(); return; }
            var down = _holdByMouse ? MouseDown() : InputRouter.Current?.IsDown(GameAction.A) ?? false;
            var done = _model.Tick(DateTime.UtcNow - _holdStarted, down);
            if (done is { } choice) { Answer(choice); return; }
            if (_model.HoldProgress is null) StopTimer();
            Render();
        };
        _holdTimer.Start();
        Render();
    }

    private void StopTimer()
    {
        _holdTimer?.Stop();
        _holdTimer = null;
    }

    private void Answer(UninstallChoice choice)
    {
        StopTimer();
        if (choice != UninstallChoice.Cancel) Sound?.Invoke(UiSound.Confirm);
        _chrome.Hide();
        _model = null;
        var answer = _answer;
        _answer = null;
        answer?.TrySetResult(choice);
    }

    private void Render()
    {
        _chrome.SetCard(null);
        if (_model is not { } m) return;

        var panel = new StackPanel { Spacing = 18 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        head.Children.Add(StoreIcons.Logo(m.Store, 40));
        var title = Words(m.Title, 30, Text, FontWeights.SemiBold);
        title.FontFamily = TypeScale.TitleFont;
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.MaxWidth = 520;
        head.Children.Add(title);
        AutomationProperties.SetName(head, $"{m.Title} ({m.Store.Display()})");
        panel.Children.Add(head);
        if (m.FreesLine is { } frees) panel.Children.Add(Words(frees, 22, Text, FontWeights.Medium));
        var body = Words(m.Body, 20, Text2, FontWeights.Normal);
        body.TextWrapping = TextWrapping.WrapWholeWords;
        panel.Children.Add(body);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 12, 0, 0) };
        for (var i = 0; i < m.Buttons.Count; i++) buttons.Children.Add(Button(m, m.Buttons[i], i == m.Focus));
        panel.Children.Add(buttons);

        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 6, 0, 0) };
        hints.Children.Add(Hint("A", GreenA, m.Focused.Hold ? m.HintFor(m.Focused, ControllerGlyphs.Label("A")) : "Select"));
        hints.Children.Add(Hint("B", RedB, "Cancel"));
        panel.Children.Add(hints);

        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(16), Padding = new Thickness(40, 36, 40, 32),
            MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel,
        });
    }

    private FrameworkElement Button(UninstallConfirmModel m, UninstallButton b, bool focused)
    {
        var grid = new Grid { MinWidth = 180, Height = 64, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(b.Hold ? Danger : ButtonFill) };
        if (b.Hold && focused && m.HoldProgress is { } p)
        {
            // The fill grows left to right while A is held (#267).
            var fill = new Border { Background = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Left };
            grid.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * p;
            fill.Width = Math.Max(0, grid.ActualWidth * p);
            grid.Children.Add(fill);
        }
        var label = Words(b.Label, 21, Colors.White, FontWeights.SemiBold, center: true);
        label.Margin = new Thickness(28, 0, 28, 0);
        grid.Children.Add(label);
        var frame = new Border
        {
            Child = grid, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3),
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
        };
        AutomationProperties.SetName(frame, b.Hold ? $"{b.Label}. Hold {ControllerGlyphs.Spoken("A")} to confirm" : b.Label);
        frame.Tapped += (_, _) =>
        {
            // Touch: a tap focuses; the hold is the controller's (or a long press on the button).
            var index = m.Buttons.ToList().IndexOf(b);
            if (index != m.Focus) { m.Move(index - m.Focus); Render(); return; }
            if (!b.Hold) Answer(b.Choice);
        };
        frame.Holding += (_, e) =>
        {
            if (b.Hold && e.HoldingState == Microsoft.UI.Input.HoldingState.Completed) Answer(b.Choice);
        };
        frame.PointerPressed += (_, e) =>
        {
            // #299: the mouse: press and hold the left button on Uninstall; letting go early resets the fill.
            if (!b.Hold || e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse) return;
            if (!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed || m.Holding) return;
            var index = m.Buttons.ToList().IndexOf(b);
            if (index != m.Focus) m.Move(index - m.Focus);
            if (m.PressA() is null) StartHold(mouse: true);
            e.Handled = true;
        };
        return frame;
    }

    private static FrameworkElement Hint(string glyph, Color colour, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (ControllerGlyphs.Keyboard) row.Children.Add(HintsBar.ButtonGlyph(glyph)); // #293
        else row.Children.Add(new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(colour),
            Child = Words(ControllerGlyphs.Label(glyph), 15, Dark, FontWeights.Bold, center: true),
        });
        row.Children.Add(Words(label, 18, Text2, FontWeights.Medium));
        return row;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight, bool center = false) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
