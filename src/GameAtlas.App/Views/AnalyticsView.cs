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
/// For You (#76–#81, was Analytics): the fourth section, LB Home · Library · Apps · For You RB. LT/RT switch between
/// Highlights, Your games, Your handheld and Expedition. Built in code from <see cref="AnalyticsInput"/>; the numbers come from
/// <see cref="AnalyticsCalculator"/> so they're unit-tested.
/// </summary>
public sealed partial class AnalyticsView : UserControl, IInputView
{
    internal static readonly Color CardFill = Color.FromArgb(255, 0x16, 0x1A, 0x25);
    internal static readonly Color CardLine = Color.FromArgb(255, 0x2A, 0x31, 0x42);
    internal static readonly Color Green = Color.FromArgb(255, 0x9B, 0xE0, 0x4A);
    internal static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB0, 0x41);
    internal static readonly Color Blue = Color.FromArgb(255, 0x5A, 0xC8, 0xFA);
    internal static readonly Color Purple = Color.FromArgb(255, 0x8E, 0x7C, 0xF0);
    internal static readonly Color Track = Color.FromArgb(255, 0x2A, 0x33, 0x40);
    internal static readonly Color GreenFill = Color.FromArgb(255, 0x1A, 0x22, 0x14);

    private enum Sub { Highlights, Games, Health, Expedition }

    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    private readonly TextBlock _switchHint = TypeScale.Text("LT / RT switch view", TypeScale.SecondaryToken);
    private readonly Grid _content = new();
    private readonly HintsBar _hints = new() { HidesWhenCovered = true };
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
        root.Children.Add(_why);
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
        ClearAnim();
        _content.Children.Add(_sub switch
        {
            Sub.Highlights => BuildHighlights(),
            Sub.Games => BuildGames(),
            Sub.Health => BuildHealth(),
            _ => BuildExpeditionEntry(),
        });
        ShowHints();
        // Each view animates in once per session, the first time it's on screen (#99, #100).
        if (Visibility == Visibility.Visible && Motion.FirstVisit($"foryou-{_sub}"))
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    private string ExpeditionName => $"Expedition {(_input?.Now ?? DateTimeOffset.Now).Year}";

    private void RenderPills()
    {
        _pills.Children.Clear();
        string[] names = ["Highlights", "Your games", "Your handheld", ExpeditionName];
        for (var i = 0; i < names.Length; i++)
        {
            var on = i == (int)_sub;
            var t = TypeScale.Text(names[i], TypeScale.HintToken);
            t.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            t.Foreground = new SolidColorBrush(on ? Color.FromArgb(255, 0x10, 0x13, 0x1C) : Soft);
            var pill = new Border
            {
                Child = t, Padding = new Thickness(20, 9, 20, 10), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(on ? Lime : Color.FromArgb(255, 0x1A, 0x1F, 0x2B)),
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
        _zone = Zone.Shelf;
        _shelfIndex = _soonIndex = _cardIndex = 0;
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
            case Sub.Highlights: HighlightsHints(); break;
            case Sub.Games: _hints.SetHints(("X", FocusedProgress()?.Status == PlayStatus.NotTracked ? "Track anyway" : "Set status"), ("Y", "Share"), ("B", "Back"), ("A", "Play")); break;
            case Sub.Health: _hints.SetHints(_chargeTip ? [("X", "Sort"), ("B", "Back"), ("A", "Open device settings")] : [("X", "Sort"), ("B", "Back")]); break;
            default: _hints.SetHints(("B", "Back"), ("A", "Open recap")); break;
        }
    }

    public void OnAction(GameAction action)
    {
        if (_share.Visibility == Visibility.Visible) { _share.OnAction(action); return; }
        if (_recap.Visibility == Visibility.Visible) { RecapAction(action); return; }
        if (WhyAction(action)) return;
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
            if (_sub != Sub.Highlights) { _sub = Sub.Highlights; Render(); return; }
            BackRequested?.Invoke();
            return;
        }
        switch (_sub)
        {
            case Sub.Highlights: HighlightsAction(action); break;
            case Sub.Games: GamesAction(action); break;
            case Sub.Health: HealthAction(action); break;
            default:
                if (action == GameAction.A) OpenRecap();
                break;
        }
    }

    // ------------------------------------------------------------------ Building blocks

    /// <summary>
    /// A card as the For You mockups draw them (#76): #161A25, a 2 px #2A3142 edge, 6 px corners and a hard shadow
    /// 6 px down and right. Focused: a 3 px white edge.
    /// </summary>
    internal static CardBox Card(UIElement child, bool focused = false, Color? fill = null, Color? line = null, Thickness? padding = null)
    {
        var card = new CardBox(child, focused, fill ?? CardFill, line ?? CardLine, padding ?? new Thickness(30, 26, 30, 26));
        AnimCards.Add(card);
        return card;
    }

    internal sealed class CardBox : Grid
    {
        public Border Inner { get; }

        public CardBox(UIElement child, bool focused, Color fill, Color line, Thickness padding)
        {
            Margin = new Thickness(0, 0, 6, 6);
            Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(255, 0x05, 0x07, 0x0B)),
                Translation = new System.Numerics.Vector3(6, 6, 0),
            });
            Inner = new Border
            {
                Child = child, Padding = padding, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(fill),
                BorderBrush = new SolidColorBrush(focused ? Colors.White : line), BorderThickness = new Thickness(focused ? 3 : 2),
            };
            Children.Add(Inner);
        }
    }

    // What the current view's entrance animates (#100), gathered while it's built. UI thread only.
    private static readonly List<UIElement> AnimCards = [], AnimUpBars = [], AnimRightBars = [];
    private static readonly List<TextBlock> AnimNumbers = [];

    private static void ClearAnim() { AnimCards.Clear(); AnimUpBars.Clear(); AnimRightBars.Clear(); AnimNumbers.Clear(); }

    /// <summary>
    /// For You's entrance (#100), once per view per session: cards rise 60 ms apart; big numbers count up over
    /// 700 ms; bars grow from the baseline over 420 ms, 40 ms apart; horizontal bars over 500 ms, 80 ms apart.
    /// </summary>
    private void PlayEntrance()
    {
        var cards = AnimCards.ToList();
        var up = AnimUpBars.ToList();
        var right = AnimRightBars.ToList();
        var numbers = AnimNumbers.ToList();
        Motion.Entrance(cards, EntranceKind.Rise, TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(260), distance: 14);
        Motion.Entrance(up, EntranceKind.GrowUp, TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(420), fade: false,
            delay: i => TimeSpan.FromMilliseconds(80 + 40 * i));
        Motion.Entrance(right, EntranceKind.GrowRight, TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(500), fade: false);
        foreach (var n in numbers) Motion.CountUp(n, TimeSpan.FromMilliseconds(700));
    }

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
        AnimNumbers.Add(t);
        return t;
    }

    internal static Grid Bar(double fraction, Color color, double height = 6, bool square = false)
    {
        var r = square ? 0 : height / 2;
        fraction = Math.Clamp(fraction, 0, 1); // never above 100 % (#77)
        var g = new Grid { Height = height };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star) });
        var track = new Rectangle { Fill = new SolidColorBrush(square ? Color.FromArgb(255, 0x26, 0x2C, 0x3A) : Track), RadiusX = r, RadiusY = r };
        Grid.SetColumnSpan(track, 2);
        g.Children.Add(track);
        if (fraction > 0)
        {
            var fill = new Rectangle { Fill = new SolidColorBrush(color), RadiusX = r, RadiusY = r };
            AnimRightBars.Add(fill);
            g.Children.Add(fill);
        }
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
            var bar = new Rectangle { Height = Math.Max(2, height * week[i].Hours / max), Fill = new SolidColorBrush(Blue) };
            AnimUpBars.Add(bar);
            stack.Children.Add(bar);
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
