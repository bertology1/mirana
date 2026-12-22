using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>What the Improvements tab shows: the widget's rows, a message in their place or above them, and the line under them.</summary>
public sealed record DrawerImprovementsState(IReadOnlyList<(string Section, WidgetRow Row)> Rows, string? Title, string? Message, string Footer);

/// <summary>
/// #367-#370: the drawer over the running game: its art, then two tabs with LB/RB. Game has the session's clock, Resume
/// (focused first, so a stray A only goes back), Minimise and Quit, which has to be held. Improvements has the widget's
/// rows. B closes. The clock only ticks while it's open. Built in code.
/// </summary>
public sealed partial class InGameDrawerView : UserControl, IShowsImprovements
{
    private static readonly Color Back = C(0x14171E), CardFill = C(0x1A1F2A), FocusFill = C(0x1C2330), Text2 = C(0xC4CAD6), Muted = C(0x9AA3B2), Red = C(0xFF9A9A);
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);
    private const string Resume = "resume", Minimise = "minimise", Quit = "quit";

    private readonly GameArtHeader _art = new(Back);
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
    private readonly StackPanel _body = new();
    private readonly StackPanel _hints = new() { Orientation = Orientation.Horizontal, Spacing = 22 };
    private readonly ScrollViewer _scroller;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly double _k;
    private readonly DateTimeOffset _started;
    private readonly List<string> _keys = [];
    private TextBlock? _clock;
    private bool _improvements;
    private int _index;
    private DrawerImprovementsState _state = new([], null, null, "");
    private DispatcherTimer? _hold;
    private DateTime _holdStarted;
    private Border? _fill;
    private double _fillWidth;

    public event Action? ResumeRequested;
    public event Action? MinimiseRequested;
    public event Action? QuitRequested;
    public event Action<string, int>? Adjusted;
    public event Action<string>? Pressed;
    /// <summary>A held for a second on Frame generation, for a game with anti-cheat.</summary>
    public event Action? HoldConfirmed;
    public event Action<UiSound>? Sound;

    /// <param name="width">The drawer's width; its parts shrink with it on a small or zoomed screen.</param>
    public InGameDrawerView(Game game, DateTimeOffset started, double width, double height)
    {
        _started = started;
        _k = Math.Clamp(width / 640, 0.68, 1);
        if (height < 900) _art.SetHeight(height < 760 ? 180 : 220); // the clock and all three choices fit under it
        _art.SetOverline("In game", submenu: false);
        _art.SetMeta(GameArtHeader.Played(game));
        _art.Show(game);
        _scroller = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled };
        EdgeFade.Attach(_scroller, top: 32, bottom: 48, eased: true);

        var root = new Grid { Background = new SolidColorBrush(Back) };
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) root.RowDefinitions.Add(new RowDefinition { Height = h });
        _tabs.Margin = new Thickness(K(28), K(4), K(28), K(10));
        _body.Margin = new Thickness(K(28), K(4), K(28), K(28));
        _hints.Margin = new Thickness(K(28), K(10), K(28), K(18));
        Grid.SetRow(_tabs, 1);
        Grid.SetRow(_scroller, 2);
        Grid.SetRow(_hints, 3);
        root.Children.Add(_art);
        root.Children.Add(_tabs);
        root.Children.Add(_scroller);
        root.Children.Add(_hints);
        Content = root;
        AutomationProperties.SetName(this, $"In game, {game.Title}");

        _tick.Tick += (_, _) => ShowClock();
        Loaded += (_, _) => _tick.Start();
        Unloaded += (_, _) => { _tick.Stop(); StopHold(); };
        Render();
    }

    private double K(double px) => Math.Round(px * _k);

    /// <summary>New values for the Improvements tab; the focus stays on its row.</summary>
    public void SetImprovements(DrawerImprovementsState state)
    {
        _state = state;
        if (_improvements) Render();
    }

    /// <summary>Demo only (CI screenshots).</summary>
    public void ShowImprovements() => SwitchTab(true);

    private void SwitchTab(bool improvements)
    {
        StopHold();
        if (_improvements == improvements) { Sound?.Invoke(UiSound.Bump); return; }
        Sound?.Invoke(UiSound.Page);
        _improvements = improvements;
        _index = 0;
        Render();
        _scroller.ChangeView(null, 0, null, true);
    }

    // ---- Input ----------------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        if (_hold is not null)
        {
            if (action is GameAction.A) return; // a held key repeats
            StopHold();
            Render();
        }
        switch (action)
        {
            case GameAction.B: Sound?.Invoke(UiSound.Back); ResumeRequested?.Invoke(); break;
            case GameAction.LB: SwitchTab(false); break;
            case GameAction.RB: SwitchTab(true); break;
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_index + (action == GameAction.Up ? -1 : 1), 0, Math.Max(0, _keys.Count - 1));
                Sound?.Invoke(next == _index ? UiSound.Bump : UiSound.Move);
                if (next == _index) break;
                _index = next;
                Render();
                break;
            case GameAction.Left or GameAction.Right when _improvements && _index < _keys.Count:
                Adjusted?.Invoke(_keys[_index], action == GameAction.Left ? -1 : 1);
                break;
            case GameAction.A when _index < _keys.Count: Press(_keys[_index], () => InputRouter.Current?.IsDown(GameAction.A) ?? false); break;
        }
    }

    private WidgetRow? RowOf(string key) => _state.Rows.Where(r => r.Row.Id == key).Select(r => r.Row).FirstOrDefault();

    private void Press(string key, Func<bool> down)
    {
        switch (key)
        {
            case Resume: Sound?.Invoke(UiSound.Confirm); ResumeRequested?.Invoke(); break;
            case Minimise: Sound?.Invoke(UiSound.Confirm); MinimiseRequested?.Invoke(); break;
            case Quit: StartHold(down, () => QuitRequested?.Invoke()); break;
            default:
                if (RowOf(key)?.HoldToTurnOn == true) StartHold(down, () => HoldConfirmed?.Invoke());
                else Pressed?.Invoke(key);
                break;
        }
    }

    /// <summary>A bar fills for a second while A is down; letting go empties it and nothing happens.</summary>
    private void StartHold(Func<bool> down, Action done)
    {
        StopHold();
        _holdStarted = DateTime.UtcNow;
        _hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _hold.Tick += (_, _) =>
        {
            if (!down()) { StopHold(); return; }
            var p = Math.Min(1, (DateTime.UtcNow - _holdStarted) / HoldFor);
            if (_fill is { } fill) fill.Width = _fillWidth * p;
            if (p < 1) return;
            StopHold();
            Sound?.Invoke(UiSound.Confirm);
            done();
        };
        _hold.Start();
    }

    private void StopHold()
    {
        _hold?.Stop();
        _hold = null;
        if (_fill is { } fill) fill.Width = 0;
    }

    // ---- Drawing --------------------------------------------------------------------------------------------------------

    private void Render()
    {
        _keys.Clear();
        _body.Children.Clear();
        _clock = null;
        _fill = null;
        RenderTabs();
        if (_improvements) RenderImprovements(); else RenderGame();
        _index = Math.Clamp(_index, 0, Math.Max(0, _keys.Count - 1));
        _hints.Children.Clear();
        if (_improvements && _keys.Count > 0) { _hints.Children.Add(Hint("◀▶", "Change")); _hints.Children.Add(Hint("A", "Select")); }
        else if (!_improvements) _hints.Children.Add(Hint("A", _keys[_index] == Quit ? "Hold to quit" : "Select"));
        _hints.Children.Add(Hint("B", "Back to game"));
    }

    private void RenderTabs()
    {
        _tabs.Children.Clear();
        _tabs.Children.Add(PadGlyph.Create("LB"));
        foreach (var (label, on, target) in new[] { ("Game", !_improvements, false), ("Improvements", _improvements, true) })
        {
            var tab = new Border
            {
                Child = Words(label, 18, on ? C(0x0B0F14) : TypeScale.Primary, FontWeights.SemiBold), Padding = new Thickness(K(20), K(9), K(20), K(9)), CornerRadius = new CornerRadius(22),
                Background = new SolidColorBrush(on ? C(0xF4F7FA) : FocusFill), VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(tab, on ? $"{label}, selected" : label);
            tab.Tapped += (_, e) => { e.Handled = true; if (target != _improvements) SwitchTab(target); };
            _tabs.Children.Add(tab);
        }
        _tabs.Children.Add(PadGlyph.Create("RB"));
    }

    private void RenderGame()
    {
        var card = new StackPanel { Spacing = 0 };
        var over = Words("THIS SESSION", 16, Muted, FontWeights.SemiBold);
        over.CharacterSpacing = 80;
        card.Children.Add(over);
        _clock = Words("", 1, TypeScale.Primary, FontWeights.SemiBold);
        _clock.FontFamily = TypeScale.DisplayFont;
        _clock.FontSize = K(96);
        TypeScale.Tabular(_clock);
        ShowClock();
        card.Children.Add(_clock);
        card.Children.Add(Words(SessionClock.Started(_started), 18, Text2, FontWeights.Medium));
        _body.Children.Add(new Border { Child = card, Background = new SolidColorBrush(CardFill), CornerRadius = new CornerRadius(16), Padding = new Thickness(K(24), K(14), K(24), K(16)), Margin = new Thickness(0, 0, 0, K(14)) });
        _body.Children.Add(ChoiceRow(Resume, "\uE768", "Resume game", null, TypeScale.Primary));
        _body.Children.Add(ChoiceRow(Minimise, "\uE921", "Minimise game", "Keeps running. Opens Game Atlas.", TypeScale.Primary));
        _body.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(K(8), K(8), K(8), K(8)) });
        _body.Children.Add(ChoiceRow(Quit, "\uE711", "Quit game", $"Hold {ControllerGlyphs.Label("A")}. Also closes its program.", Red));
    }

    private void ShowClock()
    {
        if (_clock is { } clock) clock.Text = SessionClock.Text(DateTimeOffset.Now - _started);
    }

    private FrameworkElement ChoiceRow(string key, string glyph, string label, string? detail, Color color)
    {
        var row = new Grid { ColumnSpacing = K(18), MinHeight = K(58) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = K(26), Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(label, 22, color, FontWeights.SemiBold));
        if (detail is not null) words.Children.Add(Words(detail, 16, Text2, FontWeights.Normal));
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (key == Quit) row.Children.Add(HoldBar(110));
        return Framed(key, row, detail is null ? label : $"{label}. {detail}");
    }

    private Grid HoldBar(double width)
    {
        _fillWidth = K(width);
        var bar = new Grid { Width = _fillWidth, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(C(0x3A2A33)), VerticalAlignment = VerticalAlignment.Center };
        _fill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Red) };
        bar.Children.Add(_fill);
        Grid.SetColumn(bar, 2);
        return bar;
    }

    private void RenderImprovements()
    {
        if (_state.Title is { Length: > 0 } title)
        {
            var note = new StackPanel { Spacing = 6 };
            note.Children.Add(Words(title, 20, TypeScale.Primary, FontWeights.SemiBold));
            if (_state.Message is { Length: > 0 } message) note.Children.Add(Words(message, 17, Text2, FontWeights.Normal));
            _body.Children.Add(new Border { Child = note, Background = new SolidColorBrush(CardFill), CornerRadius = new CornerRadius(14), Padding = new Thickness(K(20), K(14), K(20), K(16)), Margin = new Thickness(0, 0, 0, K(10)) });
        }
        string? section = null;
        foreach (var (name, row) in _state.Rows)
        {
            if (name != section)
            {
                section = name;
                var heading = Words(name.ToUpperInvariant(), 15, Muted, FontWeights.SemiBold);
                heading.CharacterSpacing = 80;
                heading.Margin = new Thickness(K(8), _body.Children.Count == 0 ? 0 : K(16), 0, K(6));
                _body.Children.Add(heading);
            }
            _body.Children.Add(ValueRow(row));
        }
        if (_state.Rows.Count == 0) return;
        var footer = Words(_state.Footer, 17, Muted, FontWeights.Normal);
        footer.Margin = new Thickness(K(8), K(16), K(8), 0);
        _body.Children.Add(footer);
    }

    private FrameworkElement ValueRow(WidgetRow r)
    {
        var focused = _keys.Count == _index;
        var row = new Grid { ColumnSpacing = K(12), MinHeight = K(48), Opacity = r.Dimmed || r.ReadOnly ? 0.6 : 1 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(r.Label, 20, TypeScale.Primary, FontWeights.Medium));
        if (focused && r.HoldToTurnOn) words.Children.Add(Words(r.Help, 16, Text2, FontWeights.Normal)); // why it has to be held
        row.Children.Add(words);
        var arrows = focused && !r.ReadOnly && !r.HoldToTurnOn;
        var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10), VerticalAlignment = VerticalAlignment.Center };
        value.Children.Add(Arrow("‹", arrows, r.Id, -1));
        value.Children.Add(Words(r.HoldToTurnOn ? $"Hold {ControllerGlyphs.Label("A")}" : r.Value, 20, focused ? TypeScale.Primary : Text2, FontWeights.SemiBold));
        value.Children.Add(Arrow("›", arrows, r.Id, +1));
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        if (r.HoldToTurnOn) row.Children.Add(HoldBar(60));
        return Framed(r.Id, row, $"{r.Label}, {r.Value}. {r.Help}");
    }

    private TextBlock Arrow(string text, bool shown, string id, int direction)
    {
        var arrow = Words(text, 24, shown ? Accent.Line : Colors.Transparent, FontWeights.SemiBold);
        arrow.Padding = new Thickness(6, 0, 6, 0);
        if (shown) arrow.Tapped += (_, e) => { e.Handled = true; Adjusted?.Invoke(id, direction); };
        return arrow;
    }

    private FrameworkElement Framed(string key, FrameworkElement child, string name)
    {
        var index = _keys.Count;
        _keys.Add(key);
        var focused = index == _index;
        var frame = new Border
        {
            Child = child, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(3), Padding = new Thickness(K(14), K(4), K(14), K(4)),
            Background = new SolidColorBrush(focused ? FocusFill : Colors.Transparent), BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
        };
        var glow = new Border { Child = frame, CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(focused ? Accent.FillAt(0x73) : Colors.Transparent) };
        AutomationProperties.SetName(glow, name);
        var hold = key == Quit || RowOf(key)?.HoldToTurnOn == true;
        glow.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (_hold is not null) return;
            if (index != _index) { _index = index; Render(); if (_improvements) return; }
            if (!hold) Press(key, () => false);
        };
        if (hold)
        {
            // Touch: a long press. The mouse: the left button held down.
            glow.Holding += (_, e) =>
            {
                if (e.HoldingState != Microsoft.UI.Input.HoldingState.Completed) return;
                Sound?.Invoke(UiSound.Confirm);
                if (key == Quit) QuitRequested?.Invoke(); else HoldConfirmed?.Invoke();
            };
            glow.PointerPressed += (_, e) =>
            {
                if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || _hold is not null || !e.GetCurrentPoint(glow).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (index != _index) { _index = index; Render(); }
                Press(key, MouseDown);
            };
        }
        if (focused) glow.Loaded += (_, _) => glow.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        return glow;
    }

    private FrameworkElement Hint(string button, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(PadGlyph.Create(button));
        row.Children.Add(Words(label, 17, Text2, FontWeights.Medium));
        return row;
    }

    private TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size * Math.Max(0.8, _k)), FontWeight = weight, FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.WrapWholeWords,
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool MouseDown() => (GetKeyState(0x01) & 0x8000) != 0;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
