using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #379: the pause screen: the game is minimised and this fills Game Atlas's own window, so nothing is drawn over the
/// game. #465: its cover on the left; its logo or name, the session time, Resume (focused first) and Quit, which has to be
/// held, on the right. B resumes. Built in code; sizes are values on a 1920 x 1200 board (#463).
/// </summary>
public sealed partial class PauseView : UserControl
{
    private static readonly Color Back = C(0x0E111A), RowFill = C(0x161A25), FocusFill = C(0x1C2330), Light = C(0xF4F7FA), Ink = C(0x10131A),
        Text2 = C(0xC4CAD6), Muted = C(0x9AA3B2), Red = C(0xFF9A9A), Amber = C(0xF5B041);
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);
    private const string Resume = "resume", Quit = "quit";

    /// <summary>The page, over a plain background of the same colour (the curtain) that can also stand alone.</summary>
    private readonly Grid _root = new();
    private readonly Grid _curtain = new() { Background = new SolidColorBrush(Back) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly List<string> _keys = [];
    private TextBlock? _played, _status;
    private StackPanel? _hints;
    private Border? _resumeHost, _quitHost;
    private Image? _cover;
    private ImageSource? _coverArt, _logoArt; // kept, so drawing again doesn't blink
    private bool _logoGlow;
    private double _k = 1;
    private Windows.Foundation.Size _drawnFor;
    private Game? _game;
    private DateTimeOffset _started;
    private bool _library, _shortcuts;
    private int _index;
    private string? _problem;
    private DispatcherTimer? _hold;
    private DateTime _holdStarted;
    private Border? _fill;
    private double _fillWidth;

    public event Action? ResumeRequested;
    public event Action? QuitRequested;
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
    /// <param name="shortcuts">The sound shortcut is on, so it's shown.</param>
    public void Open(Game game, DateTimeOffset started, bool library, bool shortcuts)
    {
        (_game, _started, _library, _shortcuts) = (game, started, library, shortcuts);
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
        _coverArt = _logoArt = null;
        if (curtain) DrawCurtain();
        else Visibility = Visibility.Collapsed;
        _root.Children.Clear(); // nothing left to draw while a game runs
        _cover = null;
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
                var next = _index + (action == GameAction.Up ? -1 : 1);
                next = Math.Clamp(next, 0, _keys.Count - 1);
                Sound?.Invoke(next == _index ? UiSound.Bump : UiSound.Move);
                if (next != _index) FocusRow(next);
                break;
            case GameAction.A: Press(_keys[_index], () => InputRouter.Current?.IsDown(GameAction.A) ?? false); break;
        }
    }

    private void FocusRow(int index)
    {
        _index = index;
        RenderRows();
    }

    private void Press(string key, Func<bool> down)
    {
        if (key == Resume) ResumeRequested?.Invoke();
        else StartHold(down, () => QuitRequested?.Invoke());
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
        var (width, height) = (ActualWidth > 0 ? ActualWidth : 1920, ActualHeight > 0 ? ActualHeight : 1200);
        _drawnFor = new Windows.Foundation.Size(ActualWidth, ActualHeight);
        _k = Math.Min(width / 1920, height / 1200);

        _root.Children.Clear();
        _root.RowDefinitions.Clear();
        _root.Padding = new Thickness(K(56), K(56), K(56), K(32));
        foreach (var h in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) _root.RowDefinitions.Add(new RowDefinition { Height = h });

        _status = Words("", 30, Text2);
        _status.HorizontalAlignment = HorizontalAlignment.Right;
        _root.Children.Add(_status);

        var middle = new Grid { ColumnSpacing = K(96), MaxWidth = K(1560), VerticalAlignment = VerticalAlignment.Center };
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        middle.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(middle, 1);
        middle.Children.Add(Cover(game));
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(Title(game));
        _played = Words("", 34, Text2);
        _played.Margin = new Thickness(0, K(20), 0, K(48));
        right.Children.Add(_played);
        _resumeHost = new Border();
        _quitHost = new Border { Margin = new Thickness(0, K(24), 0, 0) };
        right.Children.Add(_resumeHost);
        right.Children.Add(_quitHost);
        if (_shortcuts) right.Children.Add(Shortcut());
        Grid.SetColumn(right, 1);
        middle.Children.Add(right);
        _root.Children.Add(middle);

        _hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(40), HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetRow(_hints, 2);
        _root.Children.Add(_hints);

        ShowTimes();
        RenderRows();
    }

    private void ShowTimes()
    {
        if (_game is null) return;
        if (_played is { } played) played.Text = $"Playing for {SessionClock.Words(DateTimeOffset.Now - _started)}";
        if (_status is { } status) status.Text = Status();
    }

    private FrameworkElement Cover(Game game)
    {
        var title = Words(game.Title, 44, TypeScale.Primary);
        title.VerticalAlignment = VerticalAlignment.Bottom;
        title.Margin = new Thickness(K(28));
        _cover = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var art = new Grid { Width = K(480), Height = K(720), CornerRadius = new CornerRadius(K(18)), Background = new SolidColorBrush(FocusFill), VerticalAlignment = VerticalAlignment.Center };
        art.Children.Add(title);
        art.Children.Add(_cover);
        if (_coverArt is { } had) { _cover.Source = had; title.Visibility = Visibility.Collapsed; }
        else _ = LoadCoverAsync(game, _cover, title);
        return art;
    }

    /// <summary>The game's logo, or its name.</summary>
    private FrameworkElement Title(Game game)
    {
        var name = Words(game.Title, 88, TypeScale.Primary);
        name.FontFamily = TypeScale.DisplayFont;
        name.MaxLines = 2;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetName(name, game.Title);
        var logo = new Image { Stretch = Stretch.Uniform, MaxHeight = K(200), MaxWidth = K(760), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        var behind = new Border { IsHitTestVisible = false };
        var light = new LogoLight(behind, logo, shadow: false); // #458
        void Show(ImageSource art) { _ = light.SetAsync(game.Art.TitleLogo, _logoGlow); logo.Source = art; logo.Visibility = Visibility.Visible; name.Visibility = Visibility.Collapsed; }
        logo.ImageFailed += (_, _) => { logo.Visibility = Visibility.Collapsed; name.Visibility = Visibility.Visible; };
        if (_logoArt is { } had) Show(had);
        else if (game.Art.TitleLogo is { } source) _ = LoadAsync(source);
        return new Grid { Children = { name, behind, logo } };

        async Task LoadAsync(string from)
        {
            try
            {
                if (await ImageLoader.LoadAsync(from, 760) is not { } image || !ReferenceEquals(_game, game)) return;
                var (_, glow) = await ArtSampler.LogoAsync(from);
                if (!ReferenceEquals(_game, game)) return;
                _logoGlow = glow;
                _logoArt = image;
                Show(image);
            }
            catch (Exception ex) { CrashLog.Write("Pause screen logo", ex); }
        }
    }

    /// <summary>#381: the sound shortcut, on one line under the rows.</summary>
    private FrameworkElement Shortcut()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(12), Margin = new Thickness(K(6), K(36), 0, 0) };
        row.Children.Add(Words("While you play, hold", 28, Muted));
        row.Children.Add(Glyph("⧉"));
        row.Children.Add(Words("+", 28, Muted));
        row.Children.Add(Glyph(ShortcutHold.Button(InGameShortcut.Mute)));
        row.Children.Add(Words(ShortcutHold.Label(InGameShortcut.Mute), 28, Text2));
        return row;
    }

    /// <summary>A button by its name on the controller, also with a keyboard in use: only a controller does these.</summary>
    private FrameworkElement Glyph(string button)
    {
        if (!ControllerGlyphs.Keyboard) return PadGlyph.Create(button);
        return new Border
        {
            Child = Words(GameAtlas.Core.Input.PadGlyphs.Spoken(ControllerGlyphs.Kind, button), 24, Ink), Background = new SolidColorBrush(C(0xE3E8EE)),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3), VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private async Task LoadCoverAsync(Game game, Image into, TextBlock title)
    {
        try
        {
            if (await ImageLoader.LoadAsync(game.Art.Cover ?? game.Art.Tile, 480) is not { } image || !ReferenceEquals(into, _cover)) return;
            into.Source = _coverArt = image;
            title.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { CrashLog.Write("Pause screen cover", ex); }
    }

    private void RenderRows()
    {
        if (_resumeHost is not { } resumeHost || _quitHost is not { } quitHost) return;
        _keys.Clear();
        _fill = null;

        var first = new StackPanel { Spacing = K(12) };
        if (_problem is { } problem) first.Children.Add(Words(problem, 30, Amber));
        first.Children.Add(ResumeRow());
        resumeHost.Child = first;

        quitHost.Child = QuitRow();
        _index = Math.Clamp(_index, 0, _keys.Count - 1);
        RenderHints();
    }

    private void RenderHints()
    {
        if (_hints is not { } hints) return;
        hints.Children.Clear();
        var key = _keys[_index];
        hints.Children.Add(Press("A", key == Quit ? "Hold to quit" : "Resume game"));
        hints.Children.Add(Press("B", "Back to game"));
        if (_library) hints.Children.Add(Words("Library, or hold View and Menu · back to game", 28, Text2));
        else hints.Children.Add(Hint([Glyph("⧉"), Glyph("☰")], "Hold · back to game"));
    }

    /// <summary>#472: a prompt that can be pressed too.</summary>
    private FrameworkElement Press(string button, string label) => HintTouch.Wrap(button, label, Hint([PadGlyph.Create(button)], label));

    private FrameworkElement Hint(FrameworkElement[] glyphs, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10) };
        foreach (var g in glyphs) row.Children.Add(g);
        row.Children.Add(Words(label, 28, Text2));
        return row;
    }

    private FrameworkElement ResumeRow()
    {
        var focused = _keys.Count == _index;
        var label = Words("Resume game", 44, focused ? Ink : TypeScale.Primary);
        return Framed(Resume, new Grid { Children = { label }, MinHeight = K(120) }, "Resume game", focused ? Light : RowFill, Accent.Line);
    }

    private FrameworkElement QuitRow()
    {
        var row = new Grid { ColumnSpacing = K(18), MinHeight = K(96) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Words($"Quit game · hold {ControllerGlyphs.Label("A")}", 34, Red));
        row.Children.Add(HoldBar());
        return Framed(Quit, row, "Quit game. Hold to quit. Also closes its program.", _keys.Count == _index ? FocusFill : RowFill, Colors.White);
    }

    private Grid HoldBar()
    {
        _fillWidth = K(160);
        var bar = new Grid { Width = _fillWidth, Height = K(10), CornerRadius = new CornerRadius(K(5)), Background = new SolidColorBrush(C(0x3A2A33)), VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Red) };
        bar.Children.Add(fill);
        Grid.SetColumn(bar, 1);
        if (_keys.Count == _index) _fill = fill; // the focused row's
        return bar;
    }

    private FrameworkElement Framed(string key, FrameworkElement child, string name, Color fill, Color ring)
    {
        var index = _keys.Count;
        _keys.Add(key);
        var focused = index == _index;
        var frame = new Border { Child = child, CornerRadius = new CornerRadius(K(14)), Padding = new Thickness(K(36), 0, K(36), 0), Background = new SolidColorBrush(fill) };
        var outer = new Border
        {
            Child = frame, CornerRadius = new CornerRadius(K(14) + 6), BorderThickness = new Thickness(3), Padding = new Thickness(3),
            BorderBrush = new SolidColorBrush(focused ? ring : Colors.Transparent),
        };
        AutomationProperties.SetName(outer, name);
        var hold = key == Quit;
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
                QuitRequested?.Invoke();
            };
            outer.PointerPressed += (_, e) =>
            {
                if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || _hold is not null || !e.GetCurrentPoint(outer).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (index != _index) FocusRow(index);
                Press(key, MouseDown);
            };
        }
        return outer;
    }

    private TextBlock Words(string text, double size, Color color) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size * _k), FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.WrapWholeWords,
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool MouseDown() => (GetKeyState(0x01) & 0x8000) != 0;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
