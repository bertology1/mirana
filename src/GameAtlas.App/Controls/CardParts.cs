using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Controls;

/// <summary>What the pages of cards share: Battery details, Tuning, the recap and the share sheet.</summary>
internal static partial class CardParts
{
    internal static readonly Color CardLine = Color.FromArgb(255, 0x2A, 0x31, 0x42);
    internal static readonly Color Green = Color.FromArgb(255, 0x9B, 0xE0, 0x4A);
    internal static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB0, 0x41);
    internal static readonly Color Blue = Color.FromArgb(255, 0x5A, 0xC8, 0xFA);
    internal static readonly Color Track = Color.FromArgb(255, 0x2A, 0x33, 0x40);

    // #153: For You's cards on the page grid: #141A22, a 1 px edge of white at 7 %, 18 px corners, no hard shadow.
    internal static readonly Color GridCardFill = Color.FromArgb(255, 0x14, 0x1A, 0x22);
    internal static readonly Color GridCardLine = Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF);

    /// <summary>
    /// A For You card (#153): #141A22 with a faint 1 px edge, 18 px corners, 24 / 28 px padding at 1080p. Focused: a
    /// 3 px white ring drawn over the edge, so nothing inside moves.
    /// </summary>
    internal static CardBox Card(UIElement child, bool focused = false, Color? fill = null, Color? line = null, Thickness? padding = null)
    {
        var card = new CardBox(child, focused, fill ?? GridCardFill, line ?? GridCardLine,
            padding ?? new Thickness(Px(28), Px(24), Px(28), Px(24)));
        AnimCards.Add(card);
        return card;
    }

    /// <summary>The one card style (#153, #160): For You and Tuning.</summary>
    internal sealed partial class CardBox : Grid
    {
        public Border Inner { get; }

        public CardBox(UIElement child, bool focused, Color fill, Color line, Thickness padding)
        {
            Inner = new Border
            {
                Child = child, Padding = padding, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(fill),
                BorderBrush = new SolidColorBrush(line), BorderThickness = new Thickness(1),
            };
            Children.Add(Inner);
            if (focused)
                Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(18), BorderBrush = new SolidColorBrush(Colors.White),
                    BorderThickness = new Thickness(3), IsHitTestVisible = false,
                });
        }
    }

    // What the current view's entrance animates (#100), gathered while it's built. UI thread only.
    internal static readonly List<UIElement> AnimCards = [], AnimUpBars = [], AnimRightBars = [];
    private static readonly List<TextBlock> AnimNumbers = [];

    internal static void ClearEntrance() { AnimCards.Clear(); AnimUpBars.Clear(); AnimRightBars.Clear(); AnimNumbers.Clear(); }

    /// <summary>
    /// A page of cards' entrance (#100), once per session: cards rise 60 ms apart; big numbers count up over
    /// 700 ms; bars grow from the baseline over 420 ms, 40 ms apart; horizontal bars over 500 ms, 80 ms apart.
    /// </summary>
    internal static void PlayEntrance()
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

    internal static TextBlock Plain(string text, double size = 19)
    {
        var t = TypeScale.Text(text, TypeScale.BodyToken);
        t.FontSize = TypeScale.Scaled(size);
        t.LineHeight = 0;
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

    internal static string Hours(double h) => h >= 10 ? $"{Math.Round(h):0} h" : $"{h:0.#} h";

    /// <summary>A controller button glyph: A green, B red, X blue, Y yellow.</summary>
    internal static Border ButtonDot(string button)
    {
        var color = button switch { "A" => Color.FromArgb(255, 0x2E, 0xB8, 0x72), "B" => Color.FromArgb(255, 0xE5, 0x48, 0x4D), "X" => Color.FromArgb(255, 0x3B, 0x82, 0xF6), _ => Color.FromArgb(255, 0xE8, 0xB9, 0x31) };
        return new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = button, FontSize = 16, Foreground = new SolidColorBrush(button == "Y" ? Color.FromArgb(255, 0x11, 0x11, 0x11) : Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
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

    /// <summary>
    /// #153: For You's page grid, the same on every view: four equal columns with 32 px gutters beside the
    /// sidebar (384 px columns at 1080p, #384; <see cref="PageLayout"/>), rows 32 px apart, so every card edge lines up
    /// with the card above or below it.
    /// </summary>
    internal static Grid PageGrid(params double[] rows)
    {
        var g = new Grid { ColumnSpacing = PageLayout.Gutter, RowSpacing = PageLayout.Gutter, VerticalAlignment = VerticalAlignment.Top };
        for (var i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var h in rows)
            g.RowDefinitions.Add(new RowDefinition { Height = h > 0 ? new GridLength(Math.Round(h * PageLayout.Scale)) : new GridLength(1, GridUnitType.Star) });
        return g;
    }

    internal static T Place<T>(Grid grid, T element, int column, int row = 0, int span = 1) where T : FrameworkElement
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        Grid.SetColumnSpan(element, span);
        grid.Children.Add(element);
        return element;
    }

    /// <summary>A length from the 1080p mockup, scaled with the window.</summary>
    internal static double Px(double v) => Math.Round(v * PageLayout.Scale);
}
