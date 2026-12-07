using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>
/// Analytics (#76–#81): the fourth section, LB Home · Library · Apps · Analytics RB. LT/RT switch between Overview,
/// Games, Device health and Expedition. Built in code from <see cref="AnalyticsInput"/>; the numbers come from
/// <see cref="AnalyticsCalculator"/> so they're unit-tested.
/// </summary>
public sealed partial class AnalyticsView : UserControl, IInputView
{
    internal static readonly Color CardFill = Color.FromArgb(255, 0x16, 0x1B, 0x24);
    internal static readonly Color CardLine = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);
    internal static readonly Color Green = Color.FromArgb(255, 0x9B, 0xE0, 0x4A);
    internal static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB0, 0x41);
    internal static readonly Color Blue = Color.FromArgb(255, 0x5A, 0xC8, 0xFA);
    internal static readonly Color Purple = Color.FromArgb(255, 0x8E, 0x7C, 0xF0);
    internal static readonly Color Track = Color.FromArgb(255, 0x2A, 0x33, 0x40);
    internal static readonly Color GreenFill = Color.FromArgb(255, 0x1A, 0x22, 0x14);

    private enum Sub { Overview, Games, Health, Expedition }

    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    private readonly TextBlock _switchHint = TypeScale.Text("LT / RT switch view", TypeScale.SecondaryToken);
    private readonly Grid _content = new();
    private readonly HintsBar _hints = new();
    private readonly Grid _recap = new() { Visibility = Visibility.Collapsed };
    private readonly ShareSheet _share = new() { Visibility = Visibility.Collapsed };
    private Sub _sub;
    private AnalyticsInput? _input;
    private IReadOnlyList<GameProgress> _progress = [];
    private string? _problem;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Func<GameAtlasSettings, GameAtlasSettings>, string>? SettingsChange;
    public event Action<string>? Toast;

    public nint WindowHandle { get => _share.WindowHandle; set => _share.WindowHandle = value; }
    public string DataDir { get => _share.DataDir; set => _share.DataDir = value; }

    public AnalyticsView()
    {
        _switchHint.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _switchHint.HorizontalAlignment = HorizontalAlignment.Right;
        _switchHint.VerticalAlignment = VerticalAlignment.Center;
        var top = new Grid { Margin = new Thickness(96, 8, 96, 24) };
        top.Children.Add(_pills);
        top.Children.Add(_switchHint);

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(top);
        _content.Margin = new Thickness(96, 0, 96, 16);
        Grid.SetRow(_content, 1);
        page.Children.Add(_content);
        Grid.SetRow(_hints, 2);
        page.Children.Add(_hints);

        var root = new Grid();
        root.Children.Add(page);
        root.Children.Add(_recap);
        root.Children.Add(_share);
        Content = root;
        _share.Closed += () => ShowHints();
        _share.Toast += t => Toast?.Invoke(t);
        TypeScale.Changed += () =>
        {
            TypeScale.Style(_switchHint, TypeScale.SecondaryToken);
            Render();
        };
    }

    public void SetData(AnalyticsInput input, string? problem)
    {
        _input = input;
        _problem = problem;
        _progress = AnalyticsCalculator.AllProgress(input);
        Render();
        if (_recap.Visibility == Visibility.Visible) RenderRecap();
    }

    public void OnShown()
    {
        Render();
    }

    private void Render()
    {
        RenderPills();
        _content.Children.Clear();
        if (_input is null) return;
        _content.Children.Add(_sub switch
        {
            Sub.Overview => BuildOverview(),
            Sub.Games => BuildGames(),
            Sub.Health => BuildHealth(),
            _ => BuildExpeditionEntry(),
        });
        ShowHints();
    }

    private string ExpeditionName => $"Expedition {(_input?.Now ?? DateTimeOffset.Now).Year}";

    private void RenderPills()
    {
        _pills.Children.Clear();
        string[] names = ["Overview", "Games", "Device health", ExpeditionName];
        for (var i = 0; i < names.Length; i++)
        {
            var on = i == (int)_sub;
            var t = TypeScale.Text(names[i], TypeScale.HintToken);
            t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Medium;
            t.Foreground = new SolidColorBrush(on ? Color.FromArgb(255, 0x0B, 0x0E, 0x13) : TypeScale.Primary);
            var pill = new Border
            {
                Child = t, Padding = new Thickness(20, 9, 20, 10), CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(on ? Green : Color.FromArgb(255, 0x1C, 0x22, 0x2C)),
            };
            var index = i;
            pill.Tapped += (_, _) => SwitchTo((Sub)index);
            AutomationProperties.SetName(pill, on ? $"{names[i]}, selected" : names[i]);
            _pills.Children.Add(pill);
        }
    }

    private void SwitchTo(Sub sub)
    {
        if (sub == _sub) return;
        App.Services.Sounds.Play(UiSound.Page);
        _sub = sub;
        _overviewFocus = 0;
        _gameIndex = 0;
        _inChips = false;
        Render();
    }

    private void ShowHints()
    {
        if (_share.Visibility == Visibility.Visible) return; // the sheet has its own
        if (_recap.Visibility == Visibility.Visible) { _hints.SetHints(("B", "Exit"), ("Y", "Share this card"), ("A", "Next")); return; }
        switch (_sub)
        {
            case Sub.Overview: _hints.SetHints(("B", "Back"), ("Y", "Share"), ("A", "Open")); break;
            case Sub.Games: _hints.SetHints(("X", FocusedProgress()?.Status == PlayStatus.NotTracked ? "Track anyway" : "Set status"), ("Y", "Share"), ("B", "Back"), ("A", "Play")); break;
            case Sub.Health: _hints.SetHints(_chargeTip ? [("X", "Sort"), ("B", "Back"), ("A", "Open device settings")] : [("X", "Sort"), ("B", "Back")]); break;
            default: _hints.SetHints(("B", "Back"), ("A", "Open recap")); break;
        }
    }

    public void OnAction(GameAction action)
    {
        if (_share.Visibility == Visibility.Visible) { _share.OnAction(action); return; }
        if (_recap.Visibility == Visibility.Visible) { RecapAction(action); return; }
        if (action is GameAction.LT or GameAction.RT)
        {
            var next = (int)_sub + (action == GameAction.RT ? 1 : -1);
            if (next < 0 || next > (int)Sub.Expedition) { App.Services.Sounds.Play(UiSound.Bump); return; }
            SwitchTo((Sub)next);
            return;
        }
        if (action == GameAction.B)
        {
            App.Services.Sounds.Play(UiSound.Back);
            if (_sub == Sub.Games && _inChips) { _inChips = false; Render(); return; }
            if (_sub != Sub.Overview) { _sub = Sub.Overview; Render(); return; }
            BackRequested?.Invoke();
            return;
        }
        switch (_sub)
        {
            case Sub.Overview: OverviewAction(action); break;
            case Sub.Games: GamesAction(action); break;
            case Sub.Health: HealthAction(action); break;
            default:
                if (action == GameAction.A) OpenRecap();
                break;
        }
    }

    // ------------------------------------------------------------------ Building blocks

    internal static Border Card(UIElement child, bool focused = false, Color? fill = null, Color? line = null) => new()
    {
        Child = child, Padding = new Thickness(30, 26, 30, 26), CornerRadius = new CornerRadius(10),
        Background = new SolidColorBrush(fill ?? CardFill),
        BorderBrush = new SolidColorBrush(focused ? Colors.White : line ?? CardLine),
        BorderThickness = new Thickness(focused ? 3 : 1),
    };

    internal static TextBlock Heading(string text)
    {
        var t = TypeScale.Text(text, TypeScale.SectionToken);
        t.FontSize = TypeScale.Scaled(28);
        return t;
    }

    internal static TextBlock Muted(string text, double size = 17)
    {
        var t = TypeScale.Text(text, TypeScale.SecondaryToken);
        t.FontSize = TypeScale.Scaled(size);
        t.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        t.TextWrapping = TextWrapping.WrapWholeWords;
        return t;
    }

    internal static TextBlock Plain(string text, double size = 19, bool semibold = false)
    {
        var t = TypeScale.Text(text, TypeScale.BodyToken);
        t.FontSize = TypeScale.Scaled(size);
        t.LineHeight = 0;
        if (semibold) t.FontWeight = FontWeights.SemiBold;
        t.TextWrapping = TextWrapping.WrapWholeWords;
        return t;
    }

    /// <summary>A big number in the font style's number font (#82): pixel fonts snap to their grid.</summary>
    internal static TextBlock Big(string text, double size, Color color)
    {
        var t = TypeScale.Number(new TextBlock { Text = text }, size);
        t.Foreground = new SolidColorBrush(color);
        return t;
    }

    internal static Grid Bar(double fraction, Color color, double height = 6)
    {
        fraction = Math.Clamp(fraction, 0, 1); // never above 100 % (#77)
        var g = new Grid { Height = height };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star) });
        var track = new Rectangle { Fill = new SolidColorBrush(Track), RadiusX = height / 2, RadiusY = height / 2 };
        Grid.SetColumnSpan(track, 2);
        g.Children.Add(track);
        if (fraction > 0) g.Children.Add(new Rectangle { Fill = new SolidColorBrush(color), RadiusX = height / 2, RadiusY = height / 2 });
        return g;
    }

    /// <summary>The game's cover, small, with a colour block while it loads or when there's none.</summary>
    internal static Border Cover(Game? game, double width, double height, double radius = 4)
    {
        var box = new Border
        {
            Width = width, Height = height, CornerRadius = new CornerRadius(radius),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x3A, 0x2E, 0x48)),
        };
        if ((game?.Art.Cover ?? game?.Art.Tile ?? game?.Art.Square) is { } src)
            _ = LoadCoverAsync(box, src, (int)Math.Round(width * 2));
        return box;
    }

    private static async Task LoadCoverAsync(Border box, string src, int decode)
    {
        if (await ImageLoader.LoadAsync(src, decode) is { } bmp)
            box.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
    }

    internal static string Hours(double h) => h >= 10 ? $"{Math.Round(h):0}h" : $"{h:0.#}h";

    // ------------------------------------------------------------------ Overview (#76)

    private int _overviewFocus;

    private UIElement BuildOverview()
    {
        var input = _input!;
        var grid = new Grid { ColumnSpacing = 28, RowSpacing = 28 };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.25, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Most played
        var most = AnalyticsCalculator.MostPlayed(input);
        var mp = new StackPanel { Spacing = 8 };
        mp.Children.Add(Heading("Most played"));
        mp.Children.Add(Muted(most.FromSessions ? "Last 30 days" : "Played in the last 30 days · total hours"));
        if (most.Top.Count == 0) mp.Children.Add(Muted("Play something from Home and it shows up here."));
        var max = most.Top.Count > 0 ? most.Top.Max(t => t.Hours) : 1;
        foreach (var (game, hours) in most.Top)
        {
            var row = new Grid { ColumnSpacing = 14, Margin = new Thickness(0, 6, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Cover(game, 28, 40));
            var right = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            var line = new Grid();
            var name = Plain(game.Title, 19);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.TextWrapping = TextWrapping.NoWrap;
            name.Margin = new Thickness(0, 0, 60, 0);
            line.Children.Add(name);
            var h = Plain(Hours(hours), 19);
            h.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(h);
            right.Children.Add(line);
            right.Children.Add(Bar(hours / max, Green));
            Grid.SetColumn(right, 1);
            row.Children.Add(right);
            mp.Children.Add(row);
        }
        Place(grid, Card(mp, _overviewFocus == 0), 0, 0);

        // Beat rate
        var rate = AnalyticsCalculator.BeatRate(_progress);
        var br = new StackPanel { Spacing = 12 };
        br.Children.Add(Heading("Beat rate"));
        br.Children.Add(Big($"{Math.Round(rate.Rate * 100):0}%", 72, Amber));
        br.Children.Add(Plain($"{rate.Beaten} beaten of {rate.Started} {(rate.Started == 1 ? "game" : "games")} started", 19));
        (PlayStatus S, Color C)[] parts = [(PlayStatus.Completed, Green), (PlayStatus.Beaten, Amber), (PlayStatus.Playing, Blue), (PlayStatus.Abandoned, Purple), (PlayStatus.NotStarted, Track)];
        var total = Math.Max(1, parts.Sum(p => rate.ByStatus[p.S]));
        var stacked = new Grid { Height = 16, ColumnSpacing = 3 };
        foreach (var (s, c) in parts)
        {
            if (rate.ByStatus[s] == 0) continue;
            stacked.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rate.ByStatus[s], GridUnitType.Star) });
            var r = new Rectangle { Fill = new SolidColorBrush(c), RadiusX = 2, RadiusY = 2 };
            Grid.SetColumn(r, stacked.ColumnDefinitions.Count - 1);
            stacked.Children.Add(r);
        }
        br.Children.Add(stacked);
        var legend = new Grid { RowSpacing = 6, ColumnSpacing = 20 };
        legend.ColumnDefinitions.Add(new ColumnDefinition());
        legend.ColumnDefinitions.Add(new ColumnDefinition());
        for (var r = 0; r < 3; r++) legend.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        (string, Color?)[] keys =
        [
            ($"Completed {rate.ByStatus[PlayStatus.Completed]}", Green), ($"Beaten {rate.ByStatus[PlayStatus.Beaten]}", Amber),
            ($"Playing {rate.ByStatus[PlayStatus.Playing]}", Blue), ($"Abandoned {rate.ByStatus[PlayStatus.Abandoned]}", Purple),
            ($"Not started {rate.ByStatus[PlayStatus.NotStarted]}", Track), ($"{rate.EndingsFound} endings found", null),
        ];
        for (var i = 0; i < keys.Length; i++)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (keys[i].Item2 is { } kc) sp.Children.Add(new Rectangle { Width = 12, Height = 12, Fill = new SolidColorBrush(kc), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(Plain(keys[i].Item1, 17));
            Grid.SetRow(sp, i / 2);
            Grid.SetColumn(sp, i % 2);
            legend.Children.Add(sp);
        }
        br.Children.Add(legend);
        Place(grid, Card(br, _overviewFocus == 1), 1, 0);

        // Latest achievement
        var latest = AnalyticsCalculator.Latest(input);
        var la = new Grid { RowSpacing = 14 };
        la.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        la.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        la.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        la.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        la.Children.Add(Heading("Latest achievement"));
        if (latest is not null)
        {
            var body = new Grid { ColumnSpacing = 20 };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var art = Cover(latest.Game, 100, 100, 8);
            art.BorderBrush = new SolidColorBrush(Amber);
            art.BorderThickness = new Thickness(3);
            body.Children.Add(art);
            var info = new StackPanel { Spacing = 4 };
            info.Children.Add(Plain(latest.Achievement.Name, 22, semibold: true));
            var p = latest.Progress;
            info.Children.Add(Muted(p.EndingsTotal > 0 && p.EndingsFound > 0 ? $"{latest.Game.Title} · ending {p.EndingsFound} of {p.EndingsTotal}" : latest.Game.Title));
            if (latest.Achievement.GlobalPercent is { } gp)
            {
                var rare = Muted(gp < 10 ? $"Rare · {gp:0.#}% of players" : $"{gp:0.#}% of players");
                rare.Foreground = new SolidColorBrush(gp < 10 ? Amber : TypeScale.SecondaryColor);
                info.Children.Add(rare);
            }
            Grid.SetColumn(info, 1);
            body.Children.Add(info);
            Grid.SetRow(body, 1);
            la.Children.Add(body);
            var when = Muted($"Unlocked {Ago(input.Now - latest.Achievement.UnlockedAt!.Value)}");
            Grid.SetRow(when, 2);
            la.Children.Add(when);
            var week = new Grid { BorderBrush = new SolidColorBrush(CardLine), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 16, 0, 0) };
            week.Children.Add(Plain("This week", 19));
            var n = Big($"{latest.ThisWeek}", 28, TypeScale.Primary);
            n.HorizontalAlignment = HorizontalAlignment.Right;
            week.Children.Add(n);
            Grid.SetRow(week, 3);
            la.Children.Add(week);
        }
        else
        {
            var none = Muted(_problem ?? "Steam achievements show here once you've played with Steam signed in.");
            Grid.SetRow(none, 1);
            la.Children.Add(none);
        }
        Place(grid, Card(la, _overviewFocus == 2), 2, 0);

        // Device health summary
        var dh = new Grid { ColumnSpacing = 40 };
        dh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });
        dh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(Heading("Device health"));
        if (input.Battery is { } b)
        {
            left.Children.Add(Big($"{Math.Round(b.Health * 100):0}%", 72, Blue));
            left.Children.Add(Plain(b.CycleCount is { } cc ? $"Battery health · {cc} charge cycles" : "Battery health", 18));
        }
        else left.Children.Add(Muted("No battery found. Device health is for handhelds and laptops."));
        if (AnalyticsCalculator.AverageDrain(input) is { } avg) left.Children.Add(Plain($"Gaming drain avg {Math.Round(avg):0}% per hour", 18));
        dh.Children.Add(left);
        var chart = new StackPanel { Spacing = 10 };
        chart.Children.Add(Muted("Hours on battery, last 7 days"));
        chart.Children.Add(WeekChart(AnalyticsCalculator.BatteryWeek(input), 170));
        if (AnalyticsCalculator.DrainByGame(input).FirstOrDefault() is { } worst)
            chart.Children.Add(Plain($"Biggest drain: {worst.Game.Title}, {Math.Round(worst.PercentPerHour):0}% per hour", 18));
        Grid.SetColumn(chart, 1);
        dh.Children.Add(chart);
        var dhCard = Card(dh, _overviewFocus == 3);
        Place(grid, dhCard, 0, 1, span: 2);

        // Expedition entry
        var ex = AnalyticsCalculator.Expedition(input);
        var ep = new Grid();
        var top = new StackPanel { Spacing = 14 };
        var title = Heading(ex.Title);
        title.Foreground = new SolidColorBrush(Green);
        top.Children.Add(title);
        top.Children.Add(Plain(ex.Hours > 0
            ? $"Your {(ex.SinceInstalled ? "time" : "year")} on the map is ready: {Math.Round(ex.Hours):0} hours, {ex.GamesBeaten} {(ex.GamesBeaten == 1 ? "game" : "games")} beaten."
            : "Your recap fills in as you play from Game Atlas.", 20));
        ep.Children.Add(top);
        var open = HintChip("A", "Open recap");
        open.VerticalAlignment = VerticalAlignment.Bottom;
        ep.Children.Add(open);
        Place(grid, Card(ep, _overviewFocus == 4, GreenFill, Green), 2, 1);
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement e, int col, int row, int span = 1)
    {
        Grid.SetColumn(e, col);
        Grid.SetRow(e, row);
        Grid.SetColumnSpan(e, span);
        grid.Children.Add(e);
    }

    /// <summary>A controller button glyph: A green, B red, X blue, Y yellow.</summary>
    internal static Border ButtonDot(string button)
    {
        var color = button switch { "A" => Color.FromArgb(255, 0x2E, 0xB8, 0x72), "B" => Color.FromArgb(255, 0xE5, 0x48, 0x4D), "X" => Color.FromArgb(255, 0x3B, 0x82, 0xF6), _ => Color.FromArgb(255, 0xE8, 0xB9, 0x31) };
        return new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = button, FontWeight = FontWeights.Bold, FontSize = 15, Foreground = new SolidColorBrush(button == "Y" ? Color.FromArgb(255, 0x11, 0x11, 0x11) : Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
    }

    internal static StackPanel HintChip(string button, string label)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        sp.Children.Add(ButtonDot(button));
        var t = Plain(label, 19);
        t.VerticalAlignment = VerticalAlignment.Center;
        sp.Children.Add(t);
        return sp;
    }

    internal static Grid WeekChart(IReadOnlyList<(DateOnly Day, double Hours)> week, double height)
    {
        var grid = new Grid { ColumnSpacing = 14, Height = height + 50 };
        var max = Math.Max(0.5, week.Count > 0 ? week.Max(w => w.Hours) : 1);
        for (var i = 0; i < week.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var col = new Grid();
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 6 };
            var label = Muted(week[i].Hours > 0 ? Hours(week[i].Hours) : "", 16);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(label);
            stack.Children.Add(new Rectangle { Height = Math.Max(2, height * week[i].Hours / max), Fill = new SolidColorBrush(Blue) });
            col.Children.Add(stack);
            var day = Muted(week[i].Day.ToDateTime(TimeOnly.MinValue).ToString("ddd"), 16);
            day.HorizontalAlignment = HorizontalAlignment.Center;
            day.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(day, 1);
            col.Children.Add(day);
            Grid.SetColumn(col, i);
            grid.Children.Add(col);
        }
        return grid;
    }

    internal static string Ago(TimeSpan t) =>
        t.TotalMinutes < 2 ? "just now" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} minutes ago" : t.TotalHours < 2 ? "1 hour ago"
        : t.TotalDays < 1 ? $"{(int)t.TotalHours} hours ago" : t.TotalDays < 2 ? "yesterday" : $"{(int)t.TotalDays} days ago";

    private void OverviewAction(GameAction action)
    {
        // Cards: 0 1 2 / 3 (wide) 4.
        int? next = action switch
        {
            GameAction.Left => _overviewFocus switch { 1 => 0, 2 => 1, 4 => 3, _ => (int?)null },
            GameAction.Right => _overviewFocus switch { 0 => 1, 1 => 2, 3 => 4, _ => (int?)null },
            GameAction.Down => _overviewFocus switch { 0 or 1 => 3, 2 => 4, _ => (int?)null },
            GameAction.Up => _overviewFocus switch { 3 => 0, 4 => 2, _ => (int?)null },
            _ => -1,
        };
        if (next is null) { App.Services.Sounds.Play(UiSound.Bump); return; }
        if (next >= 0)
        {
            App.Services.Sounds.Play(UiSound.Move);
            _overviewFocus = next.Value;
            Render();
            return;
        }
        if (action == GameAction.A)
        {
            App.Services.Sounds.Play(UiSound.Confirm);
            switch (_overviewFocus)
            {
                case 0 or 1: SwitchTo(Sub.Games); break;
                case 2:
                    if (AnalyticsCalculator.Latest(_input!) is { } l) { FocusGame(l.Game.Id); }
                    SwitchToKeepFocus(Sub.Games);
                    break;
                case 3: SwitchTo(Sub.Health); break;
                default: OpenRecap(); break;
            }
        }
        else if (action == GameAction.Y)
        {
            var game = _overviewFocus == 2 ? AnalyticsCalculator.Latest(_input!)?.Game : AnalyticsCalculator.MostPlayed(_input!).Top.FirstOrDefault().Game;
            if (game is not null) ShareGame(game);
            else App.Services.Sounds.Play(UiSound.Bump);
        }
    }

    private void SwitchToKeepFocus(Sub sub)
    {
        var keep = _gameIndex;
        SwitchTo(sub);
        _gameIndex = keep;
        Render();
    }

    private void ShareGame(Game game)
    {
        var p = _progress.FirstOrDefault(x => x.GameId == game.Id);
        if (p is null) return;
        _share.Show(ShareCard.ForGame(game, p));
    }
}
