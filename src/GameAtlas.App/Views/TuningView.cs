using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Tuning;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>
/// Game Tuning (#97): "Find the sweet spot". Frame rate by power limit from the player's own sessions (#98), the
/// power limit for a goal (LB/RB), and the profile to use. A saves the profile and sets Windows' power mode; the
/// power limit and frame cap are set in the handheld maker's app (Windows has no driverless way), so the guide (Y)
/// shows where, and A again opens that app. X marks the next 10 minutes of play as a clean auto-test. In-game
/// settings are a guide only: Game Atlas never edits a game's files. B goes back.
/// </summary>
public sealed partial class TuningView : UserControl, IInputView
{
    private static readonly Color Page = Color.FromArgb(255, 0x10, 0x13, 0x1C);
    private static readonly Color Lime = Color.FromArgb(255, 0xA8, 0xE0, 0x5F);
    private static readonly Color Gold = Color.FromArgb(255, 0xFF, 0xB5, 0x47);
    private static readonly Color Sky = Color.FromArgb(255, 0x5E, 0xC8, 0xFF);
    private static readonly Color Soft = Color.FromArgb(255, 0xC4, 0xCA, 0xD6);
    private static readonly Color Dim = Color.FromArgb(255, 0x9A, 0xA3, 0xB2);
    private static readonly Color PillOff = Color.FromArgb(255, 0x1A, 0x1F, 0x2B);

    private readonly Border _art = new() { Width = 48, Height = 72, CornerRadius = new CornerRadius(4) };
    private readonly TextBlock _crumb = Text("", 17, Dim);
    private readonly TextBlock _device = Text("", 18, Soft);
    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    /// <summary>#160: the cards sit on the page grid (four columns, 32 px gutters at 1080p), two columns each.</summary>
    private readonly Grid _cards = AnalyticsView.PageGrid(0);
    private readonly Grid _overlay = new() { Visibility = Visibility.Collapsed };
    private readonly HintsBar _hints = new();

    private Game? _game;
    private TuningGoal _goal = TuningGoal.Balanced;
    private int _refreshHz = 60;
    private int _screenHeight = 1080;
    private bool _onBattery;
    private string? _handheld;
    private double _batteryWh;
    private TuningResult? _result;
    private int _focus; // 0 Apply, 1 Auto-test
    private Border? _apply, _test;
    private bool _guideOpen;

    public event Action? BackRequested;
    public event Action<string>? Toast;
    /// <summary>A pressed: save this profile for the game (battery or plugged in).</summary>
    public event Action<Game, bool, TuningProfile>? ProfileApplied;
    /// <summary>X pressed: start the game for a 10-minute auto-test.</summary>
    public event Action<Game>? AutoTestRequested;
    /// <summary>The saved profile for a game, battery or plugged in.</summary>
    public Func<string, bool, TuningProfile?>? CurrentProfile { get; set; }

    public TuningView()
    {
        var titleBlock = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        titleBlock.Children.Add(_crumb);
        var h1 = TypeScale.Text("Find the sweet spot", TypeScale.TitleToken);
        h1.FontSize = TypeScale.Scaled(44);
        h1.FontWeight = FontWeights.SemiBold;
        titleBlock.Children.Add(h1);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
        left.Children.Add(_art);
        left.Children.Add(titleBlock);
        var header = new Grid { Height = 112 };
        header.Children.Add(left);
        _device.HorizontalAlignment = HorizontalAlignment.Right;
        _device.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(_device);

        var goalRow = new Grid();
        var goals = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var goalLabel = Text("Goal", 19, Dim);
        goalLabel.Margin = new Thickness(0, 0, 8, 0);
        goalLabel.VerticalAlignment = VerticalAlignment.Center;
        goals.Children.Add(goalLabel);
        goals.Children.Add(_pills);
        AutomationProperties.SetName(_pills, "Goal");
        goalRow.Children.Add(goals);
        var change = Text("LB / RB change goal", 19, Dim);
        change.HorizontalAlignment = HorizontalAlignment.Right;
        change.VerticalAlignment = VerticalAlignment.Center;
        goalRow.Children.Add(change);

        _cards.VerticalAlignment = VerticalAlignment.Stretch;
        // #160: the shared 64 px page margins (#152), scaled with the window.
        void PlaceRows()
        {
            var m = PageLayout.Margin;
            header.Padding = new Thickness(m, 0, m, 0);
            goalRow.Padding = new Thickness(m, 0, m, 0);
            _cards.Margin = new Thickness(m, 28, m, 24);
            _cards.ColumnSpacing = _cards.RowSpacing = PageLayout.Gutter;
        }
        PlaceRows();
        PageLayout.Changed += PlaceRows;

        var page = new Grid { Background = new SolidColorBrush(Page) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(header);
        Grid.SetRow(goalRow, 1);
        page.Children.Add(goalRow);
        Grid.SetRow(_cards, 2);
        page.Children.Add(_cards);
        Grid.SetRow(_hints, 3);
        page.Children.Add(_hints);
        Grid.SetRowSpan(_overlay, 4);
        page.Children.Add(_overlay);
        Content = page;
    }

    /// <summary>Opens Tuning for a game. The refresh rate and screen height decide the frame cap and render resolution.</summary>
    public void SetGame(Game game, int refreshHz, int screenHeight)
    {
        _game = game;
        _refreshHz = refreshHz > 0 ? refreshHz : 60;
        _screenHeight = screenHeight > 0 ? screenHeight : 1080;
        // --demo shows the mockup's 120 Hz handheld screen, whatever the capture machine's screen runs at.
        if (App.Services.Analytics.Demo is not null) (_refreshHz, _screenHeight) = (120, 1080);
        _focus = 0;
        _guideOpen = false;
        _overlay.Visibility = Visibility.Collapsed;
        var demo = App.Services.Analytics.Demo is not null;
        try { _handheld = demo ? "ROG Ally X" : App.Services.Device.Value.HandheldName; } catch (Exception) { _handheld = null; }
        _onBattery = demo || PowerInfo.Battery().OnBattery;
        _batteryWh = demo ? 80 : BatteryWh();
        _goal = CurrentProfile?.Invoke(game.Id, _onBattery)?.Goal ?? TuningGoal.Balanced;
        _crumb.Text = $"{game.Title} › Tuning";
        _device.Text = $"{_handheld ?? "This PC"} · {(_onBattery ? "on battery" : "plugged in")}";
        _art.Child = null;
        _art.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0.6, 1),
            GradientStops = { new GradientStop { Color = Color.FromArgb(255, 0x7A, 0x3B, 0x2E), Offset = 0 }, new GradientStop { Color = Color.FromArgb(255, 0x1E, 0x1A, 0x2E), Offset = 1 } },
        };
        if ((game.Art.Cover ?? game.Art.Tile ?? game.Art.Square) is { } src) _ = LoadArtAsync(src);
        Render();
    }

    private async Task LoadArtAsync(string src)
    {
        if (await ImageLoader.LoadAsync(src, 96) is { } bmp) _art.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
    }

    private static double BatteryWh()
    {
        try { return (Windows.Devices.Power.Battery.AggregateBattery.GetReport().FullChargeCapacityInMilliwattHours ?? 0) / 1000.0; }
        catch (Exception) { return 0; }
    }

    private static string? Platform()
    {
        try { return App.Services.Device.Value.Gpus.FirstOrDefault()?.DriverVersion; } catch (Exception) { return null; }
    }

    private IReadOnlyList<FrameLog> Logs(string gameId) =>
        App.Services.Analytics.Demo is not null ? DemoTuning.Logs(gameId) : App.Services.Analytics.FrameLogs.All;

    private void Render()
    {
        if (_game is not { } game) return;
        RenderPills();
        var logs = Logs(game.Id);
        // Stale (#97): results from another graphics driver aren't mixed with the current one's; when that's all
        // there is, they're used but marked stale.
        var platform = App.Services.Analytics.Demo is not null ? null : Platform();
        var mine = logs.Where(l => l.GameId == game.Id && l.OnBattery == _onBattery).ToList();
        var current = mine.Where(l => l.Platform is null || platform is null || l.Platform == platform).ToList();
        var stale = current.Count == 0 && mine.Count > 0;
        var points = TuningAdvisor.Points(stale ? mine : current, game.Id, _onBattery);
        _result = TuningAdvisor.Recommend(points, _goal, _refreshHz, TuningDevice.Range(_handheld), stale);

        _cards.Children.Clear();
        AnalyticsView.Place(_cards, ChartCard(_result), 0, span: 2);
        AnalyticsView.Place(_cards, SetupCard(_result), 2, span: 2);
        UpdateFocus();
        UpdateHints();
    }

    private void RenderPills()
    {
        _pills.Children.Clear();
        string[] names = ["Longest battery", "Balanced", "Best performance"];
        for (var i = 0; i < names.Length; i++)
        {
            var on = i == (int)_goal;
            var t = Text(names[i], 19, on ? Page : Soft);
            t.FontWeight = on ? FontWeights.Bold : FontWeights.Medium;
            var pill = new Border
            {
                Child = t, Padding = new Thickness(22, 10, 22, 10), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(on ? Lime : PillOff),
            };
            var goal = (TuningGoal)i;
            pill.Tapped += (_, _) => { _goal = goal; Render(); };
            AutomationProperties.SetName(pill, on ? $"{names[i]}, selected" : names[i]);
            _pills.Children.Add(pill);
        }
    }

    // ------------------------------------------------------------------ Frame rate by power limit

    private FrameworkElement ChartCard(TuningResult r)
    {
        var body = new Grid { RowSpacing = 18 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new Grid();
        head.Children.Add(Heading("Frame rate by power limit"));
        var basis = Text(r.Points.Count == 0 ? "No play logged yet" : $"From {r.Hours:0.#} h of your play · {r.Confidence.ToString().ToLowerInvariant()} confidence", 16, Dim);
        basis.HorizontalAlignment = HorizontalAlignment.Right;
        basis.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(basis);
        body.Children.Add(head);

        var box = RecommendedBox(r);
        Grid.SetRow(box, 1);
        body.Children.Add(box);

        if (r.Points.Count == 0)
        {
            var empty = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 720 };
            empty.Children.Add(Text("No frame-rate data for this game yet", 24, TypeScale.Primary, semibold: true));
            empty.Children.Add(Text(EmptyReason(), 19, Soft, wrap: true));
            Grid.SetRow(empty, 2);
            body.Children.Add(empty);
        }
        else
        {
            var chart = Chart(r);
            Grid.SetRow(chart, 2);
            body.Children.Add(chart);
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 28 };
            legend.Children.Add(Key(new Rectangle { Width = 14, Height = 14, Fill = new SolidColorBrush(Sky) }, "Average fps"));
            legend.Children.Add(Key(new Rectangle { Width = 14, Height = 3, Fill = new SolidColorBrush(TypeScale.Primary) }, "1% low (dark line)"));
            if (r.Limit is { } limit) legend.Children.Add(Text(limit, 15, Dim));
            if (r.Stale) legend.Children.Add(Text("From before your last driver update", 15, Gold));
            Grid.SetRow(legend, 3);
            body.Children.Add(legend);
        }
        return Card(body);
    }

    private string EmptyReason()
    {
        var mon = App.Services.Analytics.FrameRate;
        if (!App.Services.CurrentSettings.FrameLogging)
            return "Frame-rate logging is off. Turn it on in Settings › For You, then play for a while, or press X for a 10-minute auto-test.";
        if (mon.Status == FrameRateMonitor.State.NoPermission || !FrameRateMonitor.CanTrace())
            return "Windows only lets administrators and members of the Performance Log Users group log frame rates. Add your account to that group (Computer Management › Local Users and Groups), sign out and in, then play for a while.";
        return "Play it for a while at different power limits, or press X for a 10-minute auto-test. Each session is logged in the background, only while the game is in front.";
    }

    private FrameworkElement RecommendedBox(TuningResult r)
    {
        var row = new Grid { ColumnSpacing = 28 };
        for (var i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var pick = r.Recommended;
        var drain = pick is null ? null : pick.DrainPerHour ?? Estimate(pick.Watts);
        var life = TuningAdvisor.BatteryLife(drain);
        Stat(row, 0, "Recommended", pick is null ? "—" : $"{pick.Watts} W", Lime, TypeScale.Primary);
        Stat(row, 1, "Average · 1% low", pick is null ? "—" : $"{Math.Round(pick.AverageFps)} · {Math.Round(pick.OnePercentLow)} fps", Soft, TypeScale.Primary);
        Stat(row, 2, _onBattery ? "Battery" : "On battery", life is { } l ? $"~{TuningAdvisor.Duration(l)}" : "—", Soft, Gold);

        if (Compare(r) is { } vs)
        {
            var t = Text(vs, 17, Soft, wrap: true);
            t.MaxWidth = 240;
            t.LineHeight = Math.Round(t.FontSize * 1.4);
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 3);
            row.Children.Add(t);
        }
        return new Border
        {
            Child = row, Padding = new Thickness(22, 18, 22, 18), CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x1B, 0x24, 0x14)), BorderBrush = new SolidColorBrush(Lime), BorderThickness = new Thickness(2),
        };
    }

    private double? Estimate(int watts) => _batteryWh > 0 ? TuningAdvisor.EstimateDrain(watts, _batteryWh) : null;

    /// <summary>"vs your 18 W now: 5 fps less, 1h 25m more play", against the profile in use.</summary>
    private string? Compare(TuningResult r)
    {
        if (r.Recommended is not { } pick || _game is null) return null;
        var now = CurrentProfile?.Invoke(_game.Id, _onBattery)?.TdpWatts ?? (App.Services.Analytics.Demo is not null ? 18 : null);
        if (now is not { } w) return null;
        if (w == pick.Watts) return "This is the profile you use now.";
        var at = r.Points.FirstOrDefault(p => p.Watts == w);
        var parts = new List<string>();
        if (at is not null)
        {
            var d = (int)Math.Round(at.AverageFps - pick.AverageFps);
            if (d != 0) parts.Add(d > 0 ? $"{d} fps less" : $"{-d} fps more");
        }
        if (TuningAdvisor.BatteryLife(Estimate(pick.Watts)) is { } a && TuningAdvisor.BatteryLife(Estimate(w)) is { } b && Math.Abs((a - b).TotalMinutes) >= 5)
            parts.Add(a > b ? $"{TuningAdvisor.Duration(a - b)} more play" : $"{TuningAdvisor.Duration(b - a)} less play");
        return parts.Count == 0 ? $"About the same as your {w} W now" : $"vs your {w} W now: {string.Join(", ", parts)}";
    }

    private static void Stat(Grid row, int column, string label, string value, Color labelColor, Color valueColor)
    {
        var s = new StackPanel { Spacing = 4 };
        s.Children.Add(Text(label, 16, labelColor));
        var v = TypeScale.Number(new TextBlock { Text = value }, 44);
        v.Foreground = new SolidColorBrush(valueColor);
        s.Children.Add(v);
        Grid.SetColumn(s, column);
        row.Children.Add(s);
    }

    private readonly List<UIElement> _bars = [];

    /// <summary>One bar per power limit: height is the average fps, the dark line inside it the 1 % low.</summary>
    private FrameworkElement Chart(TuningResult r)
    {
        _bars.Clear();
        var max = Math.Max(1, r.Points.Max(p => p.AverageFps));
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 12 };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var axis = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(255, 0x2A, 0x31, 0x42)) };
        Grid.SetRow(axis, 1);
        Grid.SetColumnSpan(axis, Math.Max(1, r.Points.Count));
        for (var i = 0; i < r.Points.Count; i++)
        {
            var p = r.Points[i];
            var rec = p.Watts == r.Recommended?.Watts;
            var color = rec ? Lime : Sky;
            var label = rec ? Lime : Soft;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var col = new Grid { RowSpacing = 8, Margin = new Thickness(0, 12, 0, 0) };
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, 1 - p.AverageFps / max), GridUnitType.Star) });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, p.AverageFps / max), GridUnitType.Star) });
            var fps = Text($"{Math.Round(p.AverageFps)}", 17, label, semibold: true);
            fps.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(fps, 1);
            col.Children.Add(fps);

            var bar = new Grid { Background = new SolidColorBrush(color) };
            var low = Math.Clamp(p.OnePercentLow / Math.Max(1, p.AverageFps), 0, 1);
            bar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, 1 - low), GridUnitType.Star) });
            bar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3) });
            bar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0.0001, low), GridUnitType.Star) });
            var line = new Rectangle { Fill = new SolidColorBrush(Page) };
            Grid.SetRow(line, 1);
            bar.Children.Add(line);
            Grid.SetRow(bar, 2);
            col.Children.Add(bar);
            _bars.Add(bar);
            AutomationProperties.SetName(col, $"{p.Watts} W: {Math.Round(p.AverageFps)} fps average, {Math.Round(p.OnePercentLow)} fps 1% low{(rec ? ", recommended" : "")}");
            Grid.SetColumn(col, i);
            grid.Children.Add(col);

            var w = Text($"{p.Watts} W", 17, label);
            w.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(w, 2);
            Grid.SetColumn(w, i);
            grid.Children.Add(w);
        }
        grid.Children.Add(axis);
        return grid;
    }

    private static StackPanel Key(FrameworkElement swatch, string label)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        swatch.VerticalAlignment = VerticalAlignment.Center;
        s.Children.Add(swatch);
        s.Children.Add(Text(label, 15, Dim));
        return s;
    }

    // ------------------------------------------------------------------ Recommended setup

    private (string Upscaling, string Resolution) Setup(TuningGoal goal) => goal switch
    {
        TuningGoal.BestPerformance => ("Off", $"{_screenHeight}p"),
        TuningGoal.LongestBattery => ("FSR · Balanced", _screenHeight >= 1080 ? "720p" : "600p"),
        _ => ("FSR · Quality", _screenHeight >= 1080 ? "900p" : "720p"),
    };

    private FrameworkElement SetupCard(TuningResult r)
    {
        var s = new StackPanel { Spacing = 10 };
        s.Children.Add(Heading("Recommended setup"));
        s.Children.Add(Section("Your profile", Lime));
        var (up, res) = Setup(_goal);
        Row(s, "Power limit (TDP)", r.Recommended is { } p ? $"{p.Watts} W" : "—");
        Row(s, "Frame cap", $"{r.FrameCap} fps{(_refreshHz >= 90 ? " + VRR" : "")}");
        Row(s, "Upscaling", up);
        Row(s, "Render resolution", res);

        var game = Section("Set these in the game", Gold);
        game.Margin = new Thickness(0, 10, 0, 0);
        s.Children.Add(game);
        s.Children.Add(Text("No settings guide for this game yet.", 19, Soft, wrap: true));
        var note = Text("Game Atlas never changes a game's own settings files.", 15, Dim, wrap: true);
        note.LineHeight = Math.Round(note.FontSize * 1.4);
        s.Children.Add(note);

        _apply = ActionButton("A", r.Recommended is { } a ? $"Apply {a.Watts} W profile" : "Apply profile", primary: true);
        _test = ActionButton("X", "Run a 10-minute auto-test", primary: false);
        _apply.Tapped += (_, _) => { _focus = 0; Apply(); };
        _test.Tapped += (_, _) => { _focus = 1; AutoTest(); };
        var buttons = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Bottom };
        buttons.Children.Add(_apply);
        buttons.Children.Add(_test);

        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(s);
        Grid.SetRow(buttons, 1);
        g.Children.Add(buttons);
        return Card(g);
    }

    private static TextBlock Section(string text, Color color)
    {
        var t = Text(text.ToUpperInvariant(), 16, color);
        t.CharacterSpacing = 80;
        return t;
    }

    private static void Row(StackPanel s, string key, string value)
    {
        var g = new Grid();
        g.Children.Add(Text(key, 19, Soft));
        var v = Text(value, 19, TypeScale.Primary, semibold: true);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        g.Children.Add(v);
        AutomationProperties.SetName(g, $"{key}: {value}");
        s.Children.Add(g);
    }

    private static Border ActionButton(string button, string label, bool primary)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(AnalyticsView.ButtonDot(button));
        var t = Text(label, 20, primary ? Page : TypeScale.Primary, semibold: primary);
        t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        var b = new Border
        {
            Child = row, Height = 64, Padding = new Thickness(20, 0, 20, 0), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(primary ? TypeScale.Primary : Color.FromArgb(255, 0x23, 0x29, 0x37)),
        };
        AutomationProperties.SetName(b, label);
        return b;
    }

    private void UpdateFocus()
    {
        // The focused button gets a 4 px lime ring, 4 px outside it (as in the mockup).
        foreach (var (b, i) in new[] { (_apply, 0), (_test, 1) })
        {
            if (b is null) continue;
            var on = i == _focus;
            b.BorderThickness = new Thickness(on ? 4 : 0);
            b.BorderBrush = new SolidColorBrush(on ? Lime : Colors.Transparent);
            b.Background = new SolidColorBrush(on ? TypeScale.Primary : Color.FromArgb(255, 0x23, 0x29, 0x37));
            if (((StackPanel)b.Child).Children[1] is TextBlock t)
            {
                t.Foreground = new SolidColorBrush(on ? Page : TypeScale.Primary);
                t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Medium;
            }
        }
    }

    private void UpdateHints()
    {
        if (_guideOpen) _hints.SetHints(("A", OemName() is { } n ? $"Open {n}" : "Done"), ("B", "Close"));
        else _hints.SetHints(("Y", "Show guide"), ("B", "Back"));
    }

    // ------------------------------------------------------------------ Actions

    private TuningProfile? Profile()
    {
        if (_result?.Recommended is not { } p) return null;
        var (up, res) = Setup(_goal);
        return new TuningProfile(p.Watts, _result.FrameCap, up, res, _goal, DateTimeOffset.Now);
    }

    private void Apply()
    {
        if (_game is null) return;
        if (Profile() is not { } profile)
        {
            Toast?.Invoke("Nothing to apply yet: play for a while, or run the auto-test (X).");
            return;
        }
        App.Services.Sounds.Play(UiSound.Confirm);
        ProfileApplied?.Invoke(_game, _onBattery, profile);
        // Windows' power mode follows the goal; the power limit itself is set in the maker's app (see the guide).
        DeviceControls.SetPowerMode(_goal switch
        {
            TuningGoal.LongestBattery => PowerMode.Efficiency,
            TuningGoal.BestPerformance => PowerMode.Performance,
            _ => PowerMode.Balanced,
        });
        ShowGuide(applied: true);
    }

    private void AutoTest()
    {
        if (_game is null) return;
        if (!App.Services.CurrentSettings.FrameLogging)
        {
            Toast?.Invoke("Turn on frame-rate logging in Settings › For You first.");
            return;
        }
        if (!FrameRateMonitor.CanTrace())
        {
            Toast?.Invoke("Frame-rate logging needs your account in the Performance Log Users group.");
            return;
        }
        App.Services.Sounds.Play(UiSound.Confirm);
        AutoTestRequested?.Invoke(_game);
    }

    private string? OemName()
    {
        try { return DeviceDetectorTool()?.Name; } catch (Exception) { return null; }
    }

    private static GameAtlas.Core.Updates.VendorTool? DeviceDetectorTool() =>
        GameAtlas.Core.Updates.DeviceDetector.OemTool(App.Services.Device.Value);

    /// <summary>
    /// The guide (Y, and after A): where to set the power limit and frame cap on this handheld, and the in-game
    /// settings. Shown over the screen; B closes it.
    /// </summary>
    private void ShowGuide(bool applied)
    {
        if (_game is null) return;
        var profile = Profile();
        var s = new StackPanel { Spacing = 16, MaxWidth = 860 };
        var title = Heading(applied ? "Profile saved" : "Tuning guide");
        s.Children.Add(title);
        if (applied)
            s.Children.Add(Text($"Saved for {_game.Title} {(_onBattery ? "on battery" : "plugged in")}. Windows' power mode is set to match. Finish on your handheld:", 19, Soft, wrap: true));
        var n = 1;
        foreach (var step in TuningDevice.Steps(_handheld, profile?.TdpWatts ?? TuningDevice.Range(_handheld).Min, _result?.FrameCap ?? 30))
            s.Children.Add(Text($"{n++}. {step}", 19, TypeScale.Primary, wrap: true));
        if (profile is not null)
            s.Children.Add(Text($"{n}. In the game: upscaling {profile.Upscaling}, render resolution {profile.RenderResolution}.", 19, TypeScale.Primary, wrap: true));
        s.Children.Add(Text("Game Atlas doesn't install a driver to change the power limit itself, and never edits a game's files.", 15, Dim, wrap: true));

        _overlay.Children.Clear();
        _overlay.Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x05, 0x07, 0x0B));
        var card = Card(s);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.MaxWidth = 960;
        _overlay.Children.Add(card);
        _overlay.Visibility = Visibility.Visible;
        _guideOpen = true;
        UpdateHints();
    }

    private void CloseGuide()
    {
        _overlay.Visibility = Visibility.Collapsed;
        _guideOpen = false;
        UpdateHints();
    }

    public void OnShown()
    {
        if (!Motion.FirstVisit("tuning") || _bars.Count == 0) return;
        Motion.Entrance(_cards.Children.ToList(), EntranceKind.Rise, TimeSpan.FromMilliseconds(60));
        Motion.Entrance(_bars, EntranceKind.GrowUp, TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(420), fade: false);
    }

    public void OnAction(GameAction action)
    {
        if (_guideOpen)
        {
            if (action is GameAction.B or GameAction.Y) { App.Services.Sounds.Play(UiSound.Back); CloseGuide(); }
            else if (action is GameAction.A)
            {
                if (DeviceDetectorTool() is { } tool && tool.ExeCandidates.FirstOrDefault(File.Exists) is { } exe)
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true }); }
                    catch (Exception) { Toast?.Invoke($"Couldn't open {tool.Name}."); }
                }
                CloseGuide();
            }
            return;
        }
        switch (action)
        {
            case GameAction.B:
                App.Services.Sounds.Play(UiSound.Back);
                BackRequested?.Invoke();
                break;
            case GameAction.LB or GameAction.RB:
                var next = Math.Clamp((int)_goal + (action == GameAction.RB ? 1 : -1), 0, 2);
                if (next == (int)_goal) return;
                App.Services.Sounds.Play(UiSound.Move);
                _goal = (TuningGoal)next;
                Render();
                break;
            case GameAction.Up or GameAction.Down:
                var f = action == GameAction.Down ? 1 : 0;
                if (f == _focus) return;
                App.Services.Sounds.Play(UiSound.Move);
                _focus = f;
                UpdateFocus();
                break;
            case GameAction.A:
                if (_focus == 0) Apply(); else AutoTest();
                break;
            case GameAction.X:
                AutoTest();
                break;
            case GameAction.Y:
                App.Services.Sounds.Play(UiSound.Confirm);
                ShowGuide(applied: false);
                break;
        }
    }

    // ------------------------------------------------------------------ Helpers

    private static TextBlock Heading(string text)
    {
        var t = TypeScale.Text(text, TypeScale.SectionToken);
        t.FontSize = TypeScale.Scaled(30);
        t.FontWeight = FontWeights.Medium;
        return t;
    }

    private static TextBlock Text(string text, double size, Color color, bool semibold = false, bool wrap = false)
    {
        var t = TypeScale.Text(text, TypeScale.BodyToken);
        t.FontSize = TypeScale.Scaled(size);
        t.LineHeight = 0;
        t.Foreground = new SolidColorBrush(color);
        if (semibold) t.FontWeight = FontWeights.SemiBold;
        t.TextWrapping = wrap ? TextWrapping.WrapWholeWords : TextWrapping.NoWrap;
        if (!wrap) t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    /// <summary>#160: For You's flat card (#153): #141A22, a faint 1 px edge, 18 px corners, no hard shadow.</summary>
    private static AnalyticsView.CardBox Card(UIElement child) =>
        new(child, false, AnalyticsView.GridCardFill, AnalyticsView.GridCardLine,
            new Thickness(AnalyticsView.Px(28), AnalyticsView.Px(24), AnalyticsView.Px(28), AnalyticsView.Px(24)));
}
