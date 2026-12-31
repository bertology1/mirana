using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.HomeInfo;
using GameAtlas.Core.Models;
using Windows.UI;
using Colors = Microsoft.UI.Colors;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace GameAtlas.App.Views;

/// <summary>
/// For You (#450): three tabs, Deals (#451), Buzz (#452) and You (#453), each on one screen; LT/RT switch between them and rows of games
/// scroll sideways. The SteamOS version's design, in its sizes: every number here is a design pixel on the 1920 × 1200 board (#463).
/// What Steam told is taken once when the page opens, so nothing moves while it's in use; only what was never there comes in later.
/// </summary>
public sealed partial class ForYouView : UserControl, IInputView, IGameMenuPage
{
    internal enum Tab { Deals, Buzz, You }

    private const double Left = 240, Right = 64;
    private static readonly Color Second = C(0xAEB9C6), Good = C(0xB8F25C), Dark = C(0x0B0E13), CardFill = Color.FromArgb(0xE6, 20, 26, 34);

    private static readonly (Tab Tab, string Path)[] Tabs =
    [
        (Tab.Deals, "M19 5L5 19M7 9a2 2 0 1 0 0-4a2 2 0 0 0 0 4zM17 19a2 2 0 1 0 0-4a2 2 0 0 0 0 4z"),
        (Tab.Buzz, "M12 3c1 4 6 5.5 6 11a6 6 0 0 1-12 0c0-2.5 1-4 2.5-5c0 2 1 3 2 3c0-4 0-6 1.5-9z"),
        (Tab.You, "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21c0-4 4-6 8-6s8 2 8 6"),
    ];

    /// <summary>Something that can have the focus. Its zone and key find it again after the page is drawn anew.</summary>
    private sealed class Spot(string zone, string key, string spoken, FrameworkElement view, Action<bool> paint)
    {
        public string Zone { get; } = zone;
        public string Key { get; } = key;
        public string Spoken { get; } = spoken;
        public FrameworkElement View { get; } = view;
        public Action<bool> Paint { get; } = paint;
        public string Does { get; init; } = "";
        public Action? Open { get; init; }
        public Game? Game { get; init; }
        public Action? Hide { get; init; }
    }

    private readonly Canvas _page = new();
    private readonly HintsBar _hints = new() { HidesWhenCovered = true, VerticalAlignment = VerticalAlignment.Bottom };
    private Tab _tab;
    /// <summary>What can have the focus: Deals' and You's rows from the top, Buzz's columns from the left.</summary>
    private readonly List<List<Spot>> _lines = [];
    private Spot? _now;
    /// <summary>Where each tab and each row was left.</summary>
    private readonly Dictionary<Tab, (string Zone, string Key)> _left = [];
    private readonly Dictionary<string, string> _inRow = [];
    private ShopShown? _store;
    private bool _covered;

    public event Action<Game>? LaunchRequested;
    public event Action<Game>? OptionsRequested;
    public event Action<Game>? MenuRequested;
    public event Action? BackRequested;
    public event Action? BatteryRequested;
    public event Action? LibraryRequested;
    /// <summary>Its tags go with it, so games like it count less (#453).</summary>
    public event Action<NotForMe>? NotForMeRequested;
    /// <summary>An address of the store: the page in Steam's app, and the one on the web.</summary>
    public event Action<string, string>? StoreRequested;

    /// <summary>The drives of this device (#453).</summary>
    internal Func<IReadOnlyList<DriveSpace>>? Drives { get; set; }

    private static Shop Shop => App.Services.Shop;

    public ForYouView()
    {
        var root = new Grid();
        _hints.BackdropShades = true; // no shade above the bar: the page ends there
        root.Children.Add(_page);
        root.Children.Add(_hints);
        Content = root;
        PageLayout.Changed += Redraw;
        TypeScale.Changed += Redraw;
        Shop.Arrived += () => DispatcherQueue.TryEnqueue(OnArrived);
    }

    private bool Shown => Visibility == Visibility.Visible;
    private void Redraw() { if (Shown) Build(); }

    internal Game? MenuGame => _now?.Game;
    Game? IGameMenuPage.MenuGame => MenuGame;

    public void OnShown()
    {
        _store = Shop.Now();
        TakeYou(fresh: true);
        Build();
    }

    /// <summary>Opens on this tab.</summary>
    internal void Choose(Tab tab) { _tab = tab; Redraw(); }

    public void SetCovered(bool covered)
    {
        _covered = covered;
        _now?.Paint(!covered);
    }

    private void OnArrived()
    {
        if (!Shown || _store is null) return;
        var filled = _store.Fill(Shop.Now());
        var same = ReferenceEquals(filled.Sales, _store.Sales) && filled.Charts.All(c => ReferenceEquals(c.Value, _store.Charts[c.Key]));
        // An empty row says why, and that can have changed.
        var waiting = _tab switch { Tab.Deals => filled.Sales.Count == 0, Tab.Buzz => filled.Charts.Values.Any(c => c.Count == 0), _ => _you is { Likes.Count: 0 } };
        _store = filled;
        if (_you is { Likes.Count: 0 }) TakeYou(fresh: false); // #453: Steam's popular games came in
        if (!same || waiting) Build();
    }

    // ------------------------------------------------------------------ The page

    private static double Wide => PageLayout.Board.Width / PageLayout.Scale;

    private void Build()
    {
        if (_store is null) return;
        _page.Margin = new Thickness(0, -PageLayout.BarBottom, 0, 0); // from the top of the screen: the tabs are beside the clock
        _page.Children.Clear();
        _lines.Clear();
        _now = null;
        (_beside, _likeOf) = (null, null);
        DrawTabs();
        switch (_tab)
        {
            case Tab.Deals: DrawDeals(_store); break;
            case Tab.Buzz: DrawBuzz(_store); break;
            default: DrawYou(); break;
        }
        var all = _lines.SelectMany(l => l).ToList();
        var next = (_left.TryGetValue(_tab, out var left) ? all.FirstOrDefault(s => s.Zone == left.Zone && s.Key == left.Key) ?? InRow(all.Where(s => s.Zone == left.Zone).ToList()) : null) ?? all.FirstOrDefault();
        if (next is null) ShowHints(); else Focus(next, quiet: true);
    }

    private void DrawTabs()
    {
        for (var i = 0; i < Tabs.Length; i++)
        {
            var (tab, path) = Tabs[i];
            var on = tab == _tab;
            var box = new Border
            {
                CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(on ? TypeScale.Primary : C(0x1C2330)),
                Child = LineIcon(path, K(40), on ? Dark : TypeScale.Primary),
            };
            AutomationProperties.SetName(box, $"{tab}, tab {i + 1} of {Tabs.Length}{(on ? ", open" : "")}");
            box.Tapped += (_, e) => { e.Handled = true; Switch(tab); };
            At(box, Left + i * 108, 40, 96, 72);
        }
        var name = Words(_tab.ToString(), 32, TypeScale.Primary, title: true);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(24), Children = { name } };
        var age = _tab switch { Tab.Deals => _store!.DealsAge(DateTimeOffset.Now), Tab.Buzz => _store!.ChartsAge(DateTimeOffset.Now), _ => _you is { Likes.Count: > 0 } ? _store!.LikesAge(DateTimeOffset.Now) : "" };
        if (age.Length > 0) row.Children.Add(Words(age, 28, Second));
        At(row, Left + Tabs.Length * 108 + 2, 40, h: 72);
    }

    private void Switch(Tab tab)
    {
        if (tab == _tab) return;
        App.Services.Sounds.Play(UiSound.Page);
        _tab = tab;
        Build();
        Say($"{tab}, tab {(int)tab + 1} of {Tabs.Length}. {_now?.Spoken}");
    }

    // ------------------------------------------------------------------ Focus

    /// <summary>Where a row was left, or its first.</summary>
    private Spot? InRow(List<Spot> row) => row.Count == 0 ? null : row.FirstOrDefault(s => _inRow.GetValueOrDefault(s.Zone) == s.Key) ?? row[0];

    private void Focus(Spot next, bool quiet = false)
    {
        _now?.Paint(false);
        _now = next;
        _left[_tab] = (next.Zone, next.Key);
        _inRow[next.Zone] = next.Key;
        next.Paint(!_covered);
        ShowHints();
        OnFocused(next);
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ReferenceEquals(_now, next)) next.View.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = !quiet && Motion.Allowed });
        });
        if (!quiet) Say(next.Spoken);
    }

    /// <summary>One that goes hands the focus to its neighbour: the next, or else the one before.</summary>
    private void HandOver(Spot gone)
    {
        var row = _lines.First(l => l.Contains(gone)).Where(s => s.Zone == gone.Zone).ToList();
        var i = row.IndexOf(gone);
        if ((row.ElementAtOrDefault(i + 1) ?? row.ElementAtOrDefault(i - 1)) is not { } next) return;
        _left[_tab] = (next.Zone, next.Key);
        _inRow[next.Zone] = next.Key;
    }

    /// <summary>The focus here isn't a XAML focus, so Narrator is told as it moves.</summary>
    private void Say(string words) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                AutomationNotificationProcessing.MostRecent, words, "GameAtlasForYou");
        }
        catch (Exception ex) { CrashLog.Write("For You narration", ex); }
    });

    private void ShowHints() => _hints.SetHints(("LT", "Previous tab"), ("RT", "Next tab"), ("Y", _now?.Hide is null ? "" : "Not for me"),
        ("X", _now?.Game is null ? "" : "Game page"), ("B", "Home"), ("A", _now?.Does ?? ""));

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.LT or GameAction.RT:
                Switch((Tab)(((int)_tab + (action == GameAction.RT ? 1 : 2)) % Tabs.Length)); // round, as on SteamOS
                break;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                BackRequested?.Invoke();
                break;
            case GameAction.A when _now is { Open: { } open }: open(); break;
            case GameAction.X when _now is { Game: { } game }: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(game); break;
            case GameAction.Y when _now is { Hide: { } hide }: hide(); break;
            case GameAction.Left or GameAction.Right or GameAction.Up or GameAction.Down: Move(action); break;
            default: if (!InputRouter.IsRepeat) sounds.Play(UiSound.Bump); break;
        }
    }

    private void Move(GameAction way)
    {
        var line = _now is null ? -1 : _lines.FindIndex(l => l.Contains(_now));
        if (line < 0) { if (way == GameAction.Left) SidebarFocus.Request(); else App.Services.Sounds.Play(UiSound.Bump); return; }
        var at = _lines[line].IndexOf(_now!);
        Spot? next;
        if (_tab == Tab.Buzz)
        {
            // Columns: left and right go to the same height in the next one.
            next = way switch
            {
                GameAction.Up => _lines[line].ElementAtOrDefault(at - 1),
                GameAction.Down => _lines[line].ElementAtOrDefault(at + 1),
                GameAction.Left => line > 0 ? _lines[line - 1][Math.Min(at, _lines[line - 1].Count - 1)] : null,
                _ => line + 1 < _lines.Count ? _lines[line + 1][Math.Min(at, _lines[line + 1].Count - 1)] : null,
            };
        }
        else if (_now!.Zone is "power" or "health") next = MoveInDevice(way, line, at);
        else if (_tab == Tab.You) next = MoveInYou(way, line, at);
        else
            next = way switch
            {
                GameAction.Left => _lines[line].ElementAtOrDefault(at - 1),
                GameAction.Right => _lines[line].ElementAtOrDefault(at + 1),
                GameAction.Up => line > 0 ? InRow(_lines[line - 1]) : null,
                _ => line + 1 < _lines.Count ? InRow(_lines[line + 1]) : null,
            };
        if (next is null)
        {
            if (way == GameAction.Left) SidebarFocus.Request(); // #382
            else App.Services.Sounds.Play(UiSound.Bump);
            return;
        }
        App.Services.Sounds.Play(UiSound.Move);
        Focus(next);
    }

    // ------------------------------------------------------------------ Parts

    private static double K(double px) => Math.Round(px * PageLayout.Scale);
    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private T At<T>(T view, double x, double y, double w = double.NaN, double h = double.NaN) where T : FrameworkElement
    {
        Canvas.SetLeft(view, K(x));
        Canvas.SetTop(view, K(y));
        if (!double.IsNaN(w)) view.Width = K(w);
        if (!double.IsNaN(h)) view.Height = K(h);
        _page.Children.Add(view);
        return view;
    }

    private static TextBlock Words(string text, double size, Color ink, bool title = false) => new()
    {
        Text = text, FontFamily = title ? TypeScale.TitleFont : TypeScale.UiFont, FontSize = TypeScale.Scaled(size * PageLayout.Scale), Foreground = new SolidColorBrush(ink),
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>A line and what's beside it, which keeps its width.</summary>
    private static Grid Beside(FrameworkElement words, params FrameworkElement[] ends)
    {
        var row = new Grid { ColumnSpacing = K(16) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(words);
        foreach (var end in ends)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(end, row.ColumnDefinitions.Count - 1);
            row.Children.Add(end);
        }
        return row;
    }

    [GeneratedRegex(@"[a-zA-Z]|-|(?<!\d)\.")]
    private static partial Regex Joint();

    /// <summary>A path of the SteamOS version, with the spaces XAML's parser wants.</summary>
    private static Path Line(string path, Color ink, bool fill = false)
    {
        var data = Joint().Replace(path, m => m.Value == "." ? "0." : $" {m.Value}");
        var line = new Path { Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data) };
        if (fill) { line.Fill = new SolidColorBrush(ink); return line; }
        (line.Stroke, line.StrokeThickness, line.StrokeLineJoin) = (new SolidColorBrush(ink), 2, PenLineJoin.Round);
        line.StrokeStartLineCap = line.StrokeEndLineCap = PenLineCap.Round;
        return line;
    }

    private static Viewbox LineIcon(string path, double size, Color ink, bool fill = false) => new()
    {
        Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas { Width = 24, Height = 24, Children = { Line(path, ink, fill) } },
    };

    /// <summary>What takes the focus: a white ring with the accent's glow around it, and <paramref name="grow"/> as it's focused.</summary>
    private static (Grid View, Action<bool> Paint) Ringed(FrameworkElement content, double radius, double ring = 3, float grow = 1)
    {
        var line = Math.Max(2, K(ring));
        Border Around(double thick, double off, Color ink) => new()
        {
            Margin = new Thickness(-off), CornerRadius = new CornerRadius(K(radius) + off), BorderThickness = new Thickness(thick), BorderBrush = new SolidColorBrush(ink), IsHitTestVisible = false,
        };
        var rings = new Grid { Opacity = 0, IsHitTestVisible = false, Children = { Around(4, line + 4, Accent.FillAt(0x4D)), Around(2, line + 2, Accent.FillAt(0x80)), Around(line, line, Colors.White) } };
        var view = new Grid { Children = { content, rings } };
        if (grow > 1)
        {
            view.ScaleTransition = new Vector3Transition { Duration = Motion.Or0(Motion.Focus) };
            view.SizeChanged += (_, e) => view.CenterPoint = new System.Numerics.Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        }
        return (view, on =>
        {
            rings.Opacity = on ? 1 : 0;
            view.Scale = on ? new System.Numerics.Vector3(grow, grow, 1) : System.Numerics.Vector3.One;
            Canvas.SetZIndex(view, on ? 1 : 0);
        });
    }

    /// <summary>Touch and mouse: a tap focuses and opens; a mouse that moves over it focuses it.</summary>
    private Spot Reach(Spot spot)
    {
        AutomationProperties.SetName(spot.View, spot.Spoken);
        spot.View.Tapped += (_, e) => { e.Handled = true; Focus(spot, quiet: true); spot.Open?.Invoke(); };
        spot.View.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse && PointerCursor.MovedLast && !ReferenceEquals(_now, spot)) Focus(spot, quiet: true);
        };
        if (spot.Game is { } game)
            spot.View.RightTapped += (_, e) => { e.Handled = true; Focus(spot, quiet: true); MenuRequested?.Invoke(game); };
        return spot;
    }

    /// <summary>A row that scrolls sideways, with room around it for the ring and the glow of the focused one.</summary>
    private void Row(IEnumerable<FrameworkElement> items, double x, double y, double w, double h, double gap, double side = 36)
    {
        const double room = 36;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(gap), Padding = new Thickness(K(side), K(room), K(side), K(room)) };
        foreach (var i in items) row.Children.Add(i);
        var scroller = new ScrollViewer
        {
            Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollMode = ScrollMode.Disabled, IsTabStop = false,
        };
        EdgeFade.Attach(scroller, horizontal: true);
        // In a holder: the fades put the scroller in a grid of their own, which wouldn't keep its place on the canvas.
        At(new Grid { Children = { scroller } }, x - side, y - room, w + 2 * side, h + 2 * room);
    }

    /// <summary>A picture of the store in <paramref name="box"/>, once it's here.</summary>
    private static async Task Picture(Border box, string path, double width, Action? loaded = null)
    {
        try
        {
            if (path.Length == 0 || await Shop.Pictures.GetAsync(path) is not { } file) return;
            if (await ImageLoader.LoadAsync(file, (int)Math.Ceiling(width * PageLayout.Raster)) is not { } picture) return;
            box.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            loaded?.Invoke();
        }
        catch (Exception ex) { CrashLog.Write("For You picture", ex); }
    }

    private static Rectangle Shade(double from, double to, double? middle = null)
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb((byte)(from * 255), 8, 11, 16), Offset = 0 });
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb((byte)(to * 255), 8, 11, 16), Offset = 1 });
        if (middle is { } m) b.GradientStops.Insert(1, new GradientStop { Color = Color.FromArgb((byte)(m * 255), 8, 11, 16), Offset = 0.5 });
        return new Rectangle { Fill = b, IsHitTestVisible = false };
    }

    private void OpenStore(int appId)
    {
        App.Services.Sounds.Play(UiSound.Open);
        StoreRequested?.Invoke(SteamShop.PageInSteam(appId), SteamShop.Page(appId));
    }
}
