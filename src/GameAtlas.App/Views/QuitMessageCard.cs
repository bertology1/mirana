using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.InGame;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #369: "… didn't close" and "Can't close this program": a title, one line and two buttons, the safe one focused.
/// Force quit has to be held; the bar fills meanwhile. The same card is shown over the game and in Game Atlas.
/// </summary>
public sealed partial class QuitMessageCard : UserControl
{
    private static readonly Color Text2 = C(0xC4CAD6);
    private readonly QuitMessage _message;
    private readonly TaskCompletionSource<QuitAnswer> _answer = new();
    private readonly StackPanel _panel = new() { Spacing = 20 };
    private DispatcherTimer? _hold;
    private DateTime _holdStarted;
    private Border? _fill;

    public event Action<UiSound>? Sound;

    public QuitMessageCard(QuitMessage message)
    {
        _message = message;
        Content = new Border { Child = _panel, Background = new SolidColorBrush(C(0x171D29)), CornerRadius = new CornerRadius(22), Padding = new Thickness(40, 34, 40, 30) };
        Render();
        Unloaded += (_, _) => StopHold();
    }

    public Task<QuitAnswer> Answer => _answer.Task;

    /// <summary>Closed another way: the game is kept.</summary>
    public void Dismiss() => Done(QuitAnswer.Keep);

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.Left or GameAction.Right:
                StopHold();
                Sound?.Invoke(_message.Move(action == GameAction.Left ? -1 : 1) ? UiSound.Move : UiSound.Bump);
                Render();
                break;
            case GameAction.A when _hold is null: Press(() => InputRouter.Current?.IsDown(GameAction.A) ?? false); break;
            case GameAction.B: Sound?.Invoke(UiSound.Back); Done(QuitAnswer.Keep); break;
        }
    }

    private void Press(Func<bool> down)
    {
        if (_message.Press() is { } answer) { Sound?.Invoke(UiSound.Confirm); Done(answer); return; }
        _holdStarted = DateTime.UtcNow;
        _hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _hold.Tick += (_, _) =>
        {
            var held = _message.Tick(DateTime.UtcNow - _holdStarted, down());
            if (_fill is { } fill) fill.Width = (fill.Parent as FrameworkElement)?.ActualWidth * (_message.Progress ?? 0) ?? 0;
            if (held is { } done) { Sound?.Invoke(UiSound.Confirm); Done(done); }
            else if (_message.Progress is null) { StopHold(); Render(); }
        };
        _hold.Start();
    }

    private void StopHold()
    {
        _hold?.Stop();
        _hold = null;
    }

    private void Done(QuitAnswer answer)
    {
        StopHold();
        _answer.TrySetResult(answer);
    }

    private void Render()
    {
        _panel.Children.Clear();
        var title = Words(_message.Title, 32, TypeScale.Primary, FontWeights.SemiBold);
        title.FontFamily = TypeScale.TitleFont;
        _panel.Children.Add(title);
        _panel.Children.Add(Words(_message.Body, 21, Text2, FontWeights.Normal));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 8, 0, 0) };
        for (var i = 0; i < _message.Buttons.Count; i++) buttons.Children.Add(Button(i));
        _panel.Children.Add(buttons);
        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
        hints.Children.Add(Hint("A", _message.Focused.Hold ? $"Hold: {_message.Focused.Label}" : "Select"));
        hints.Children.Add(Hint("B", _message.Buttons[0].Label));
        _panel.Children.Add(hints);
        AutomationProperties.SetName(this, $"{_message.Title}. {_message.Body}");
    }

    private FrameworkElement Button(int index)
    {
        var b = _message.Buttons[index];
        var focused = index == _message.Focus;
        var body = new Grid { MinWidth = 190, MinHeight = 62, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(b.Hold ? C(0x8E2F2C) : C(0x2A3142)) };
        if (b.Hold)
        {
            _fill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)) };
            body.Children.Add(_fill);
        }
        var label = Words(b.Hold ? $"Hold {ControllerGlyphs.Label("A")}: {b.Label}" : b.Label, 21, Colors.White, FontWeights.SemiBold);
        label.Margin = new Thickness(26, 0, 26, 0);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(label);
        var frame = new Border { Child = body, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent) };
        AutomationProperties.SetName(frame, b.Hold ? $"{b.Label}. Hold {ControllerGlyphs.Spoken("A")}" : b.Label);
        frame.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (_hold is not null) return;
            if (index != _message.Focus) { _message.Move(index - _message.Focus); Render(); }
            if (!b.Hold) Press(() => false);
        };
        if (!b.Hold) return frame;
        // Touch: a long press. The mouse: the left button held down.
        frame.Holding += (_, e) => { if (e.HoldingState == Microsoft.UI.Input.HoldingState.Completed) { Sound?.Invoke(UiSound.Confirm); Done(b.Answer); } };
        frame.PointerPressed += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || _hold is not null || !e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (index != _message.Focus) { _message.Move(index - _message.Focus); Render(); }
            Press(MouseDown);
        };
        return frame;
    }

    private static FrameworkElement Hint(string button, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(PadGlyph.Create(button));
        row.Children.Add(Words(label, 18, Text2, FontWeights.Medium));
        return row;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.WrapWholeWords,
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool MouseDown() => (GetKeyState(0x01) & 0x8000) != 0;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}

/// <summary>#369: the same message inside Game Atlas (Quit from Now playing), over the dimmed page.</summary>
public sealed partial class QuitMessageView : UserControl
{
    private readonly DialogChrome _chrome;
    private QuitMessageCard? _card;

    public QuitMessageView() => _chrome = new DialogChrome(this, 22, () => _card?.Dismiss());

    public event Action<UiSound>? Sound;

    public bool IsOpen => _chrome.IsOpen;

    public void OnAction(GameAction action) => _card?.OnAction(action);

    public async Task<QuitAnswer> AskAsync(QuitMessageCard card)
    {
        _card?.Dismiss();
        _card = card;
        card.MaxWidth = 720;
        card.Sound += sound => Sound?.Invoke(sound);
        _chrome.Show();
        _chrome.SetCard(card);
        try { return await card.Answer; }
        finally { if (ReferenceEquals(_card, card)) { _card = null; _chrome.Hide(); } }
    }
}
