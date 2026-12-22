using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #371: the rail on the left of the Library. At rest it's 128 px of art tiles with a bar beside the current category;
/// with the focus it's 480 px (560 with large text) over the dimmed grid, with names and counts, and + for a new
/// collection at the top. Stores are their logo and count, never their name. No input is taken here: the Library passes
/// it on while the rail is open. Built in code.
/// </summary>
public sealed partial class LibraryRailView : UserControl
{
    /// <summary>The + above the categories.</summary>
    public const int Plus = -1;
    public static readonly TimeSpan OpenTime = TimeSpan.FromMilliseconds(240);
    private static readonly Color RestFill = C(0x12161F), OpenFill = C(0x151A25), FocusFill = C(0x222836), CountColor = C(0x9AA3B2);

    private readonly Border _panel = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _body = new();
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled };
    private readonly StackPanel _rows = new();
    private readonly List<(Border Glow, Border Frame)> _frames = [];
    private (Border Glow, Border Frame)? _plus;
    private IReadOnlyList<RailItem> _items = [];
    private string _current = "";
    private double _scale = 1;

    /// <summary>A category was chosen with a tap or a click.</summary>
    public event Action<int>? Chosen;
    /// <summary>+ was tapped.</summary>
    public event Action? CreateRequested;
    /// <summary>Right-click (or a long press) on one of the player's collections.</summary>
    public event Action<int>? EditRequested;
    /// <summary>The library icon at the top was tapped: open the rail, or close it.</summary>
    public event Action? ToggleRequested;

    public bool IsOpen { get; private set; }
    /// <summary>The focused category while the rail is open, or <see cref="Plus"/>.</summary>
    public int Index { get; private set; }

    public LibraryRailView()
    {
        IsTabStop = false;
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_scroller, 1);
        _scroller.Content = _rows;
        _body.Children.Add(_scroller);
        _panel.Child = _body;
        Content = _panel;
        EdgeFade.Attach(_scroller, top: 40, bottom: 96, eased: true);
        TypeScale.Changed += Build;
    }

    public void SetItems(IReadOnlyList<RailItem> items, string current, double scale)
    {
        var same = _scale == scale && _items.Count == items.Count && _items.Zip(items).All(p => Same(p.First, p.Second));
        _items = items;
        _scale = scale;
        var moved = _current != current;
        _current = current;
        if (Index >= items.Count) Index = items.Count - 1;
        if (!same) Build();
        else if (moved) { if (IsOpen) Paint(); else Build(); }
    }

    /// <summary>The same row on screen: name, count and posters (the filters' id sets are never compared).</summary>
    private static bool Same(RailItem a, RailItem b) =>
        a.Key == b.Key && a.Name == b.Name && a.Count == b.Count && a.Covers.Select(g => g.Art.Cover).SequenceEqual(b.Covers.Select(g => g.Art.Cover));

    public void Open(bool open, int index = 0)
    {
        if (open) Index = Math.Clamp(index, Plus, _items.Count - 1);
        if (IsOpen == open) { Paint(); return; }
        IsOpen = open;
        Build();
        if (open) Reveal();
    }

    /// <summary>▲▼: false at either end.</summary>
    public bool Move(int by)
    {
        var next = Math.Clamp(Index + by, Plus, _items.Count - 1);
        if (next == Index) return false;
        FocusOn(next);
        return true;
    }

    public void FocusOn(int index)
    {
        Index = Math.Clamp(index, Plus, _items.Count - 1);
        Paint();
        BringIntoView(Index, animate: true);
    }

    private double K(double px) => Math.Round(px * _scale);

    private void Build()
    {
        _rows.Children.Clear();
        _frames.Clear();
        _plus = null;
        while (_body.Children.Count > 1) _body.Children.RemoveAt(1);
        _panel.Width = K(IsOpen ? LibraryLayout.RailOpenWidth(TypeScale.Factor) : LibraryLayout.RailWidth);
        _panel.CornerRadius = new CornerRadius(K(18));
        _panel.Background = new SolidColorBrush(IsOpen ? OpenFill : RestFill);
        _panel.Padding = IsOpen ? new Thickness(K(14), K(18), K(14), 0) : new Thickness(0, K(14), 0, 0);
        _rows.Spacing = IsOpen ? K(4) : K(LibraryLayout.RailGap);
        _rows.Padding = new Thickness(0, K(14), 0, K(24));
        _body.Children.Add(IsOpen ? OpenHeader() : RestHeader());
        for (var i = 0; i < _items.Count; i++) _rows.Children.Add(IsOpen ? OpenRow(_items[i], i) : RestRow(_items[i], i));
        Paint();
        BringIntoView(IsOpen ? Index : LibraryRail.IndexOf(_items, _current), animate: false);
    }

    private FrameworkElement RestHeader()
    {
        var head = new StackPanel { Spacing = K(10), HorizontalAlignment = HorizontalAlignment.Center };
        var icon = Box(K(44), "\uE8F1", K(26), Colors.Transparent, C(0xC4CAD6));
        AutomationProperties.SetName(icon, "Categories");
        ToolTipService.SetToolTip(icon, "Categories");
        icon.Tapped += (_, e) => { e.Handled = true; ToggleRequested?.Invoke(); };
        head.Children.Add(icon);
        head.Children.Add(PlusButton());
        return head;
    }

    private FrameworkElement OpenHeader()
    {
        var head = new Grid { Padding = new Thickness(K(8), 0, 0, 0) };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock
        {
            Text = "Your library", FontFamily = TypeScale.TitleFont, FontSize = TypeScale.Scaled(30 * TextK), FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(TypeScale.Primary), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var plus = PlusButton();
        Grid.SetColumn(plus, 1);
        head.Children.Add(plus);
        return head;
    }

    private FrameworkElement PlusButton()
    {
        var circle = Box(K(52), "\uE710", K(22), FocusFill, TypeScale.Primary);
        circle.CornerRadius = new CornerRadius(K(26));
        var framed = Framed(circle, K(26) + 3);
        framed.Glow.HorizontalAlignment = HorizontalAlignment.Center;
        _plus = framed;
        AutomationProperties.SetName(framed.Glow, "New collection");
        ToolTipService.SetToolTip(framed.Glow, "New collection");
        framed.Glow.Tapped += (_, e) => { e.Handled = true; CreateRequested?.Invoke(); };
        return framed.Glow;
    }

    private FrameworkElement RestRow(RailItem item, int index)
    {
        var row = new Grid { Height = K(LibraryLayout.RailTile), Background = new SolidColorBrush(Colors.Transparent) };
        var tile = Tile(item, K(LibraryLayout.RailTile));
        row.Children.Add(tile);
        if (item.Key == _current)
            row.Children.Add(new Border
            {
                Width = K(5), CornerRadius = new CornerRadius(K(2.5)), Background = new SolidColorBrush(Accent.Line),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(K(4), K(14), 0, K(14)),
            });
        Hook(row, item, index);
        ToolTipService.SetToolTip(row, item.Kind == RailKind.Store ? item.CountText : $"{item.Name} · {item.CountText}");
        return row;
    }

    private FrameworkElement OpenRow(RailItem item, int index)
    {
        var row = new Grid { Padding = new Thickness(K(8)), ColumnSpacing = K(20), Background = new SolidColorBrush(Colors.Transparent) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(Tile(item, K(80)));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        // A store is its logo (the tile) and its count, never its name.
        if (item.Kind != RailKind.Store)
            words.Children.Add(new TextBlock
            {
                Text = item.Name, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(26 * TextK), FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(TypeScale.Primary), TextWrapping = TextWrapping.WrapWholeWords,
                MaxLines = TypeScale.Factor >= LibraryLayout.LargeText ? 2 : 1, TextTrimming = TextTrimming.CharacterEllipsis,
            });
        words.Children.Add(new TextBlock
        {
            Text = item.CountText, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(19 * TextK), Foreground = new SolidColorBrush(CountColor),
        });
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        var framed = Framed(row, K(16) + 3);
        _frames.Add(framed);
        Hook(framed.Glow, item, index);
        return framed.Glow;
    }

    /// <summary>Text on a small window shrinks with it a little, so names keep fitting beside the tile.</summary>
    private double TextK => Math.Clamp(_scale, 0.8, 1);

    private void Hook(FrameworkElement row, RailItem item, int index)
    {
        AutomationProperties.SetName(row, $"{item.Name}, {item.CountText}");
        row.Tapped += (_, e) => { e.Handled = true; Chosen?.Invoke(index); };
        if (!item.CanEdit) return;
        row.RightTapped += (_, e) => { e.Handled = true; EditRequested?.Invoke(index); };
    }

    /// <summary>The white focus ring with the accent's glow round it; both clear until the row has the focus.</summary>
    private static (Border Glow, Border Frame) Framed(FrameworkElement child, double radius)
    {
        var frame = new Border { Child = child, CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(3) };
        var glow = new Border { Child = frame, CornerRadius = new CornerRadius(radius + 4), BorderThickness = new Thickness(4) };
        return (glow, frame);
    }

    private void Paint()
    {
        for (var i = 0; i < _frames.Count; i++) PaintFrame(_frames[i], IsOpen && i == Index, _items[i].Key == _current);
        if (_plus is { } plus) PaintFrame(plus, IsOpen && Index == Plus, false);
    }

    private static void PaintFrame((Border Glow, Border Frame) f, bool focused, bool current)
    {
        f.Frame.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
        f.Glow.BorderBrush = new SolidColorBrush(focused ? Accent.FillAt(0x73) : Colors.Transparent);
        f.Frame.Background = new SolidColorBrush(focused ? FocusFill : current ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Colors.Transparent);
    }

    /// <summary>The category's art: a store's logo, a collection's four posters, or a gradient with an icon.</summary>
    private static Grid Tile(RailItem item, double size)
    {
        var (from, to, glyph) = item.Kind switch
        {
            RailKind.Installed => (0x1F7A6B, 0x5FD6B4, "\uE896"),
            RailKind.Updates => (0x1F5A9A, 0x5FA8E6, "\uE895"),
            RailKind.Favourites => (0x7A5CFF, 0xF06BB0, "\uEB52"),
            RailKind.OtherPlatforms => (0x5A3B86, 0x5A3B86, "\uE7FC"),
            RailKind.Collection => Shade(item.Name),
            RailKind.Store => (StoreFill(item.Filter.Store), StoreFill(item.Filter.Store), ""),
            _ => (0x5B3FD6, 0xA893FF, "\uE80A"),
        };
        var tile = new Grid
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(Math.Round(size * 14 / 96)), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops = { new GradientStop { Color = C(from), Offset = 0 }, new GradientStop { Color = C(to), Offset = 1 } },
            },
        };
        if (item.Kind == RailKind.Store && item.Filter.Store is { } store)
        {
            var logo = StoreIcons.Logo(store, Math.Round(size * 0.46));
            logo.HorizontalAlignment = HorizontalAlignment.Center;
            logo.VerticalAlignment = VerticalAlignment.Center;
            tile.Children.Add(logo);
            return tile;
        }
        tile.Children.Add(new FontIcon
        {
            Glyph = glyph, FontSize = Math.Round(size * 0.38), Foreground = new SolidColorBrush(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        if (item.Covers.Count == GameAtlas.Core.Library.GameCollections.Posters)
        {
            tile.RowDefinitions.Add(new RowDefinition());
            tile.RowDefinitions.Add(new RowDefinition());
            tile.ColumnDefinitions.Add(new ColumnDefinition());
            tile.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var child in tile.Children.OfType<FrameworkElement>()) { Grid.SetRowSpan(child, 2); Grid.SetColumnSpan(child, 2); }
            _ = PostersAsync(tile, item.Covers, (int)Math.Ceiling(size));
        }
        return tile;
    }

    /// <summary>Four posters over the gradient, once all four are there (never three and a gap).</summary>
    private static async Task PostersAsync(Grid tile, IReadOnlyList<Game> games, int decode)
    {
        try
        {
            var art = await Task.WhenAll(games.Select(g => ImageLoader.LoadAsync(g.Art.Cover, decode)));
            if (art.Any(a => a is null)) return;
            tile.Children.Clear();
            for (var i = 0; i < art.Length; i++)
            {
                var image = new Image { Source = art[i], Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
                Grid.SetRow(image, i / 2);
                Grid.SetColumn(image, i % 2);
                tile.Children.Add(image);
            }
        }
        catch (Exception ex) { CrashLog.Write("Collection posters", ex); } // the gradient stays
    }

    /// <summary>A collection's own colours, from its name, so two collections don't look the same.</summary>
    private static (int From, int To, string Glyph) Shade(string name)
    {
        (int, int)[] pairs = [(0x7A3FA8, 0xD68CF0), (0xA8452F, 0xF0A06B), (0x2F6FA8, 0x6BC4F0), (0x8A6A1F, 0xE8C15F), (0x2F8A5A, 0x8CE0A8), (0xA82F62, 0xF08CB4)];
        var h = 17;
        foreach (var c in name) h = unchecked(h * 31 + c);
        var (from, to) = pairs[(int)((uint)h % (uint)pairs.Length)];
        return (from, to, "\uE8B7");
    }

    private static int StoreFill(StoreId? store) => store switch
    {
        StoreId.Steam => 0x2A4A78,
        StoreId.Xbox => 0x2F6B3A,
        StoreId.Epic => 0x2B2F3A,
        _ => 0x4A3B6B,
    };

    private static Border Box(double size, string glyph, double glyphSize, Color fill, Color ink) => new()
    {
        Width = size, Height = size, Background = new SolidColorBrush(fill), HorizontalAlignment = HorizontalAlignment.Center,
        Child = new FontIcon { Glyph = glyph, FontSize = glyphSize, Foreground = new SolidColorBrush(ink) },
    };

    /// <summary>After the layout pass (#34), so a list that was just built has sizes.</summary>
    private void BringIntoView(int index, bool animate)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || index >= _rows.Children.Count) return;
            if (index < 0) { _scroller.ChangeView(null, 0, null, !(animate && Motion.Allowed)); return; }
            if (_rows.Children[index] is FrameworkElement row)
                row.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = animate && Motion.Allowed });
        });
    }

    /// <summary>240 ms ease-out: the open rail is uncovered from the resting width; at once with Reduce motion.</summary>
    private void Reveal()
    {
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(_panel);
            visual.Clip = null;
            if (!Motion.Allowed) return;
            var c = visual.Compositor;
            var clip = c.CreateInsetClip();
            visual.Clip = clip;
            var wipe = c.CreateScalarKeyFrameAnimation();
            wipe.InsertKeyFrame(0f, (float)(_panel.Width - K(LibraryLayout.RailWidth)));
            wipe.InsertKeyFrame(1f, 0f, Motion.Ease(c));
            wipe.Duration = OpenTime;
            clip.StartAnimation("RightInset", wipe);
        }
        catch (Exception ex) { CrashLog.Write("Rail", ex); } // cosmetic only
    }

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
