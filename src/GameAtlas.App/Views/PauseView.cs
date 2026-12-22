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

/// <summary>Where a game's Lossless Scaling rows are shown while it runs: the pause screen (#379), or the drawer it replaces.</summary>
public interface IShowsImprovements
{
    void SetImprovements(DrawerImprovementsState state);
}

/// <summary>
/// #379: the pause screen: the game is minimised and this fills Game Atlas's own window, so nothing is drawn over the
/// game. Its cover and the in-game shortcuts on the left; Resume (focused first), the Lossless Scaling rows, which take
/// effect when the game is back, and Quit, which has to be held. B resumes. Built in code, sized to the window.
/// </summary>
public sealed partial class PauseView : UserControl, IShowsImprovements
{
    private static readonly Color Back = C(0x0E111A), RowFill = C(0x161A25), FocusFill = C(0x1C2330), Light = C(0xF4F7FA), Ink = C(0x10131A),
        Text2 = C(0xC4CAD6), Muted = C(0x9AA3B2), Red = C(0xFF9A9A), Amber = C(0xF5B041);
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);
    private const string Resume = "resume", Quit = "quit";

    /// <summary>The page, over a plain background of the same colour (the curtain) that can also stand alone.</summary>
    private readonly Grid _root = new();
    private readonly Grid _curtain = new() { Background = new SolidColorBrush(Back) };
    private readonly StackPanel _rows = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly List<string> _keys = [];
    private TextBlock? _played, _status;
    private StackPanel? _hints;
    private Border? _resumeHost, _quitHost;
    private Image? _cover;
    private ImageSource? _coverArt; // kept, so drawing again doesn't blink
    private ScrollViewer? _scroller;
    private double _k = 1;
    private Windows.Foundation.Size _drawnFor;
    private Game? _game;
    private DateTimeOffset _started;
    private bool _library, _shortcuts;
    private int _index;
    private DrawerImprovementsState _state = new([], null, null, "");
    private string? _problem;
    private DispatcherTimer? _hold;
    private DateTime _holdStarted;
    private Border? _fill;
    private double _fillWidth;

    public event Action? ResumeRequested;
    public event Action? QuitRequested;
    public event Action<string, int>? Adjusted;
    public event Action<string>? Pressed;
    /// <summary>A held for a second on Frame generation, for a game with anti-cheat.</summary>
    public event Action? HoldConfirmed;
    public event Action<UiSound>? Sound;

    /// <summary>The battery and time for the top right corner.</summary>
    public Func<string> Status { get; set; } = () => "";

    public bool IsOpen => _game is not null;

    /// <summary>
    /// Only the plain background, without the page: what's behind a game, so nothing is seen changing around or after it
    /// while the game and Game Atlas change places.
    /// </summary>
    public void DrawCurtain()
    {
        _root.OpacityTransition = null; // at once
        _root.Opacity = 0;
        Visibility = Visibility.Visible;
    }

    /// <summary>The page over the curtain, once the screen has settled.</summary>
    public void Reveal()
    {
        _root.OpacityTransition = Motion.Allowed ? new ScalarTransition { Duration = TimeSpan.FromMilliseconds(120) } : null;
        _root.Opacity = 1;
    }

    /// <summary>The curtain goes, unless the page is open.</summary>
    public void LiftCurtain()
    {
        if (!IsOpen) Visibility = Visibility.Collapsed;
    }

    public PauseView()
    {
        Visibility = Visibility.Collapsed;
        _curtain.Children.Add(_root);
        Content = _curtain;
        _tick.Tick += (_, _) => ShowTimes();
        SizeChanged += (_, e) => DispatcherQueue.TryEnqueue(() =>
        {
            if (IsOpen && (Math.Abs(e.NewSize.Width - _drawnFor.Width) > 1 || Math.Abs(e.NewSize.Height - _drawnFor.Height) > 1)) Draw();
        });
        ControllerGlyphs.Changed += () => { if (IsOpen) Draw(); };
    }

    /// <param name="library">The Library button opens and closes it (ROG Xbox Ally), not the hold.</param>
    /// <param name="shortcuts">The in-game shortcuts are on, so they're listed.</param>
    public void Open(Game game, DateTimeOffset started, bool library, bool shortcuts)
    {
        (_game, _started, _library, _shortcuts) = (game, started, library, shortcuts);
        _state = new([], null, null, "");
        _problem = null;
        _index = 0;
        Visibility = Visibility.Visible;
        AutomationProperties.SetName(this, $"Paused, {game.Title}");
        Draw();
        _tick.Start();
    }

    /// <param name="curtain">The game is in front: the plain background stays behind it.</param>
    public void Close(bool curtain)
    {
        StopHold();
        _tick.Stop();
        _game = null;
        _coverArt = null;
        if (curtain) DrawCurtain();
        else Visibility = Visibility.Collapsed;
        _root.Children.Clear(); // nothing left to draw while a game runs
        _rows.Children.Clear();
        _cover = null;
    }

    /// <summary>New values for the Lossless Scaling rows; the focus stays on its row.</summary>
    public void SetImprovements(DrawerImprovementsState state)
    {
        var on = _index < _keys.Count ? _keys[_index] : Resume;
        _state = state;
        if (!IsOpen) return;
        RenderRows();
        if (_keys.IndexOf(on) is >= 0 and var at && at != _index) { _index = at; RenderRows(); }
    }

    /// <summary>Why the game isn't back, above Resume; null takes it away.</summary>
    public void SetProblem(string? problem)
    {
        if (_problem == problem) return;
        _problem = problem;
        _index = 0;
        if (IsOpen) RenderRows();
    }

    // ---- Input ----------------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        if (!IsOpen) return;
        if (_hold is not null)
        {
            if (action is GameAction.A) return; // a held key repeats
            StopHold();
        }
        switch (action)
        {
            case GameAction.B: ResumeRequested?.Invoke(); break;
            case GameAction.Up or GameAction.Down:
                // Up from Resume goes round to Quit, so it's one press away whatever the number of rows; a held press stops.
                var next = _index + (action == GameAction.Up ? -1 : 1);
                if (InputRouter.IsRepeat || action == GameAction.Down) next = Math.Clamp(next, 0, _keys.Count - 1);
                else if (next < 0) next = _keys.Count - 1;
                Sound?.Invoke(next == _index ? UiSound.Bump : UiSound.Move);
                if (next != _index) FocusRow(next);
                break;
            case GameAction.Left or GameAction.Right when RowOf(_keys[_index]) is not null:
                Adjusted?.Invoke(_keys[_index], action == GameAction.Left ? -1 : 1);
                break;
            case GameAction.A: Press(_keys[_index], () => InputRouter.Current?.IsDown(GameAction.A) ?? false); break;
        }
    }

    private void FocusRow(int index)
    {
        _index = index;
        RenderRows();
    }

    private WidgetRow? RowOf(string key) => _state.Rows.Where(r => r.Row.Id == key).Select(r => r.Row).FirstOrDefault();

    private void Press(string key, Func<bool> down)
    {
        if (key == Resume) ResumeRequested?.Invoke();
        else if (key == Quit) StartHold(down, () => QuitRequested?.Invoke());
        else if (RowOf(key)?.HoldToTurnOn == true) StartHold(down, () => HoldConfirmed?.Invoke());
        else Pressed?.Invoke(key);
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

    private double K(double px) => Math.Round(px * _k);

    private void Draw()
    {
        if (_game is not { } game) return;
        var (width, height) = (ActualWidth > 0 ? ActualWidth : 1920, ActualHeight > 0 ? ActualHeight : 1080);
        _drawnFor = new Windows.Foundation.Size(ActualWidth, ActualHeight);
        _k = Math.Clamp(Math.Min(width / 1920, height / 1080), 0.5, 1.5);

        _root.Children.Clear();
        _root.RowDefinitions.Clear();
        _root.Padding = new Thickness(K(72), K(48), K(72), K(32));
        foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) _root.RowDefinitions.Add(new RowDefinition { Height = h });

        var top = new Grid();
        _played = Words("", 24, Text2, FontWeights.Medium);
        _played.TextWrapping = TextWrapping.NoWrap;
        _played.TextTrimming = TextTrimming.CharacterEllipsis;
        _played.Margin = new Thickness(0, 0, K(320), 0);
        _status = Words("", 24, Text2, FontWeights.Medium);
        _status.HorizontalAlignment = HorizontalAlignment.Right;
        top.Children.Add(_played);
        top.Children.Add(_status);
        _root.Children.Add(top);

        var middle = new Grid { ColumnSpacing = K(56), Margin = new Thickness(0, K(32), 0, K(16)) };
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(K(448)) });
        middle.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(middle, 1);
        middle.Children.Add(Left(game));
        var right = new Grid();
        foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) right.RowDefinitions.Add(new RowDefinition { Height = h });
        _resumeHost = new Border();
        _quitHost = new Border { Margin = new Thickness(0, K(12), 0, 0) };
        // The rows' focus ring sits inside the scroller's padding, so it's never cut off.
        if (_scroller is not null) _scroller.Content = null;
        _scroller = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled, IsTabStop = false };
        EdgeFade.Attach(_scroller, top: 24, bottom: 36, eased: true);
        Grid.SetRow(_scroller, 1);
        Grid.SetRow(_quitHost, 2);
        right.Children.Add(_resumeHost);
        right.Children.Add(_scroller);
        right.Children.Add(_quitHost);
        Grid.SetColumn(right, 1);
        middle.Children.Add(right);
        _root.Children.Add(middle);

        _hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(40), HorizontalAlignment = HorizontalAlignment.Right };
        var bar = new Border { Child = _hints, BorderBrush = new SolidColorBrush(C(0x262C3A)), BorderThickness = new Thickness(0, 2, 0, 0), Padding = new Thickness(0, K(20), 0, 0) };
        Grid.SetRow(bar, 2);
        _root.Children.Add(bar);

        ShowTimes();
        RenderRows();
    }

    private void ShowTimes()
    {
        if (_game is not { } game) return;
        if (_played is { } played) played.Text = $"Now playing · {game.Title} · {SessionClock.Words(DateTimeOffset.Now - _started)}";
        if (_status is { } status) status.Text = Status();
    }

    /// <summary>The cover, and under it the shortcuts that work while playing (#381).</summary>
    private FrameworkElement Left(Game game)
    {
        var left = new StackPanel { Spacing = K(14) };
        var title = Words(game.Title, 40, TypeScale.Primary, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Bottom;
        title.Margin = new Thickness(K(28));
        _cover = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var art = new Grid { Width = K(448), Height = K(672), CornerRadius = new CornerRadius(K(16)), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(FocusFill) };
        art.Children.Add(title);
        art.Children.Add(_cover);
        left.Children.Add(art);
        if (_coverArt is { } had) { _cover.Source = had; title.Visibility = Visibility.Collapsed; }
        else _ = LoadCoverAsync(game, _cover, title);
        if (!_shortcuts) return left;

        var heading = Words("While you play, hold", 20, Muted, FontWeights.SemiBold);
        left.Children.Add(heading);
        foreach (var s in Enum.GetValues<InGameShortcut>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10) };
            row.Children.Add(Glyph("⧉"));
            row.Children.Add(Words("+", 20, Muted, FontWeights.SemiBold));
            row.Children.Add(Glyph(ShortcutHold.Button(s)));
            row.Children.Add(Words(ShortcutHold.Label(s), 20, Text2, FontWeights.Medium));
            left.Children.Add(row);
        }
        return left;
    }

    /// <summary>A button by its name on the controller, also with a keyboard in use: only a controller does these.</summary>
    private FrameworkElement Glyph(string button)
    {
        if (!ControllerGlyphs.Keyboard) return PadGlyph.Create(button);
        return new Border
        {
            Child = Words(GameAtlas.Core.Input.PadGlyphs.Spoken(ControllerGlyphs.Kind, button), 17, Ink, FontWeights.Bold), Background = new SolidColorBrush(C(0xE3E8EE)),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3), VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private async Task LoadCoverAsync(Game game, Image into, TextBlock title)
    {
        try
        {
            if (await ImageLoader.LoadAsync(game.Art.Cover ?? game.Art.Tile, 448) is not { } image || !ReferenceEquals(into, _cover)) return;
            into.Source = _coverArt = image;
            title.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { CrashLog.Write("Pause screen cover", ex); }
    }

    private void RenderRows()
    {
        if (_resumeHost is not { } resumeHost || _quitHost is not { } quitHost) return;
        _keys.Clear();
        _rows.Children.Clear();
        _fill = null;

        var first = new StackPanel { Spacing = K(12) };
        if (_problem is { } problem) first.Children.Add(Words(problem, 24, Amber, FontWeights.SemiBold));
        first.Children.Add(ResumeRow());
        resumeHost.Child = first;

        if (_state.Title is { Length: > 0 } title)
        {
            var note = new StackPanel { Spacing = K(6), Margin = new Thickness(K(8), K(20), K(8), 0) };
            note.Children.Add(Words(title, 24, TypeScale.Primary, FontWeights.SemiBold));
            if (_state.Message is { Length: > 0 } message) note.Children.Add(Words(message, 20, Text2, FontWeights.Normal));
            _rows.Children.Add(note);
        }
        string? section = null;
        foreach (var (name, row) in _state.Rows)
        {
            if (name != section)
            {
                var heading = Words(section is null ? $"{name} · applies when you resume" : name, 22, Muted, FontWeights.Medium);
                heading.Margin = new Thickness(K(8), K(20), 0, K(8));
                _rows.Children.Add(heading);
                section = name;
            }
            _rows.Children.Add(ValueRow(row));
        }
        if (_state.Rows.Count > 0)
        {
            var footer = Words(_state.Footer, 20, Muted, FontWeights.Normal);
            footer.Margin = new Thickness(K(8), K(12), K(8), K(24));
            _rows.Children.Add(footer);
        }
        quitHost.Child = QuitRow();
        _index = Math.Clamp(_index, 0, _keys.Count - 1);
        RenderHints();
    }

    private void RenderHints()
    {
        if (_hints is not { } hints) return;
        hints.Children.Clear();
        var key = _keys[_index];
        if (RowOf(key) is { ReadOnly: false }) hints.Children.Add(Hint([PadGlyph.Create("◀▶")], "Change"));
        hints.Children.Add(Hint([PadGlyph.Create("A")], key == Quit ? "Hold to quit" : RowOf(key)?.HoldToTurnOn == true ? "Hold to turn on" : "Select"));
        hints.Children.Add(Hint([PadGlyph.Create("B")], "Resume"));
        if (_library) hints.Children.Add(Words("Library, or hold View and Menu · back to game", 22, Text2, FontWeights.Medium));
        else hints.Children.Add(Hint([Glyph("⧉"), Glyph("☰")], "Hold · back to game"));
    }

    private FrameworkElement Hint(FrameworkElement[] glyphs, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10) };
        foreach (var g in glyphs) row.Children.Add(g);
        row.Children.Add(Words(label, 22, Text2, FontWeights.Medium));
        return row;
    }

    private FrameworkElement ResumeRow()
    {
        var focused = _keys.Count == _index;
        var label = Words("Resume game", 34, focused ? Ink : TypeScale.Primary, FontWeights.Bold);
        return Framed(Resume, new Grid { Children = { label }, MinHeight = K(76) }, "Resume game", focused ? Light : RowFill, Accent.Line);
    }

    private FrameworkElement QuitRow()
    {
        var row = new Grid { ColumnSpacing = K(18), MinHeight = K(60) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Words($"Quit game · hold {ControllerGlyphs.Label("A")}", 26, Red, FontWeights.SemiBold));
        row.Children.Add(HoldBar(160, 1));
        return Framed(Quit, row, "Quit game. Hold to quit. Also closes its program.", _keys.Count == _index ? FocusFill : RowFill, Colors.White);
    }

    private Grid HoldBar(double width, int column)
    {
        _fillWidth = K(width);
        var bar = new Grid { Width = _fillWidth, Height = K(10), CornerRadius = new CornerRadius(K(5)), Background = new SolidColorBrush(C(0x3A2A33)), VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Red) };
        bar.Children.Add(fill);
        Grid.SetColumn(bar, column);
        if (_keys.Count == _index) _fill = fill; // the focused row's
        return bar;
    }

    private FrameworkElement ValueRow(WidgetRow r)
    {
        var focused = _keys.Count == _index;
        var row = new Grid { ColumnSpacing = K(14), MinHeight = K(58), Opacity = r.Dimmed || r.ReadOnly ? 0.6 : 1 };
        for (var i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(r.Label, 26, TypeScale.Primary, FontWeights.Medium));
        if (focused) words.Children.Add(Words(r.Help, 19, Text2, FontWeights.Normal));
        row.Children.Add(words);
        var arrows = !r.ReadOnly && !r.HoldToTurnOn;
        var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10), VerticalAlignment = VerticalAlignment.Center };
        value.Children.Add(Arrow("‹", arrows, focused, r.Id, -1));
        value.Children.Add(Words(r.HoldToTurnOn ? $"Hold {ControllerGlyphs.Label("A")}" : r.Value, 26, focused ? TypeScale.Primary : Text2, FontWeights.SemiBold));
        value.Children.Add(Arrow("›", arrows, focused, r.Id, +1));
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        if (r.HoldToTurnOn) row.Children.Add(HoldBar(100, 2));
        var frame = Framed(r.Id, row, $"{r.Label}, {r.Value}. {r.Help}", focused ? FocusFill : RowFill, Colors.White);
        frame.Margin = new Thickness(0, 0, 0, K(4));
        return frame;
    }

    private TextBlock Arrow(string text, bool shown, bool focused, string id, int direction)
    {
        var arrow = Words(text, 30, !shown ? Colors.Transparent : focused ? Accent.Line : Muted, FontWeights.SemiBold);
        arrow.Padding = new Thickness(8, 0, 8, 0);
        if (shown) arrow.Tapped += (_, e) => { e.Handled = true; Adjusted?.Invoke(id, direction); };
        return arrow;
    }

    private FrameworkElement Framed(string key, FrameworkElement child, string name, Color fill, Color ring)
    {
        var index = _keys.Count;
        _keys.Add(key);
        var focused = index == _index;
        var frame = new Border { Child = child, CornerRadius = new CornerRadius(K(14)), Padding = new Thickness(K(28), K(6), K(28), K(6)), Background = new SolidColorBrush(fill) };
        var outer = new Border
        {
            Child = frame, CornerRadius = new CornerRadius(K(14) + 6), BorderThickness = new Thickness(3), Padding = new Thickness(3),
            BorderBrush = new SolidColorBrush(focused ? ring : Colors.Transparent),
        };
        AutomationProperties.SetName(outer, name);
        var hold = key == Quit || RowOf(key)?.HoldToTurnOn == true;
        outer.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (_hold is not null) return;
            if (index != _index) FocusRow(index);
            if (!hold) Press(key, () => false);
        };
        if (hold)
        {
            // Touch: a long press. The mouse: the left button held down.
            outer.Holding += (_, e) =>
            {
                if (e.HoldingState != Microsoft.UI.Input.HoldingState.Completed) return;
                Sound?.Invoke(UiSound.Confirm);
                if (key == Quit) QuitRequested?.Invoke(); else HoldConfirmed?.Invoke();
            };
            outer.PointerPressed += (_, e) =>
            {
                if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || _hold is not null || !e.GetCurrentPoint(outer).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (index != _index) FocusRow(index);
                Press(key, MouseDown);
            };
        }
        if (focused) outer.Loaded += (_, _) => outer.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0.5 });
        return outer;
    }

    private TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size * _k), FontWeight = TypeScale.Weight(weight), FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.WrapWholeWords,
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool MouseDown() => (GetKeyState(0x01) & 0x8000) != 0;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
