using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>
/// For You › Highlights (#76, #153: on the 4-column page grid): "You might like" (five posters, each with a one-line
/// reason), "Coming soon for you" (three games), and four cards: Your go-to games, Games you've beaten, Latest unlock, How your handheld is doing. Suggestions are
/// worked out on the device (<see cref="Recommender"/>). X: Not for me / Remind me; Y: Why this?; A: View in store.
/// </summary>
public sealed partial class AnalyticsView
{
    internal static readonly Color Lime = Color.FromArgb(255, 0xA8, 0xE0, 0x5F);
    internal static readonly Color Gold = Color.FromArgb(255, 0xFF, 0xB5, 0x47);
    internal static readonly Color Sky = Color.FromArgb(255, 0x5E, 0xC8, 0xFF);
    internal static readonly Color Soft = Color.FromArgb(255, 0xC4, 0xCA, 0xD6);
    internal static readonly Color Faint = Color.FromArgb(255, 0x9A, 0xA3, 0xB2);

    private enum Zone { Shelf, Soon, Cards }
    private Zone _zone;
    private int _shelfIndex, _soonIndex, _cardIndex;
    private readonly Grid _why = new() { Visibility = Visibility.Collapsed };

    private ForYouShelves Shelves => _input?.Shelves ?? ForYouShelves.Empty;
    private IReadOnlyList<Suggestion> Suggestions => ForYouSource.HasCatalogue ? Shelves.Suggestions : []; // #285
    private IReadOnlyList<Upcoming> Soon => ForYouSource.HasCatalogue ? Shelves.Soon : [];

    // #153: the mockup's colours for captions, notes, dates and the card values.
    internal static readonly Color Caption = Color.FromArgb(255, 0xAE, 0xB8, 0xC4);
    internal static readonly Color Note = Color.FromArgb(255, 0x85, 0x92, 0xA1);
    internal static readonly Color Bright = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);
    internal static readonly Color DateGold = Color.FromArgb(255, 0xE9, 0xB5, 0x52);
    internal static readonly Color BarGreen = Color.FromArgb(255, 0x7E, 0xD9, 0x57);
    internal static readonly Color HandheldBlue = Color.FromArgb(255, 0x5A, 0xB8, 0xFF);

    /// <summary>"Coming soon for you" shows three games (#153).</summary>
    private int SoonShown => Math.Min(3, Soon.Count);

    /// <summary>
    /// #153: For You's page grid, the same on every view: four equal columns with 32 px gutters inside the page's
    /// 64 px margins (424 px columns at 1080p; <see cref="PageLayout"/>), rows 32 px apart, so every card edge lines up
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

    /// <summary>
    /// Highlights (#153): top row 520 px: You might like (3 columns) and Coming soon for you (1); bottom row 272 px:
    /// four 1-column cards with one anatomy (title, main value, one sentence).
    /// </summary>
    private UIElement BuildHighlights()
    {
        var input = _input!;
        var page = PageGrid(520, 272);
        if (ForYouSource.HasCatalogue)
        {
            Place(page, BuildShelf(), 0, 0, span: 3);
            Place(page, BuildSoon(), 3, 0);
        }
        else Place(page, MoreSoonCard(), 0, 0, span: 4); // #285: no game database for now
        FrameworkElement[] list = [GoToCard(input), BeatenCard(), LatestCard(input), HandheldCard(input)];
        for (var i = 0; i < list.Length; i++) Place(page, list[i], i, 1);
        return page;
    }

    /// <summary>#285: where the suggestions were, while there's no game database to pick them from.</summary>
    private FrameworkElement MoreSoonCard()
    {
        var body = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        body.Children.Add(CardTitle("More here soon", 26));
        body.Children.Add(Muted("Suggestions and upcoming games are taking a break. The cards below come from your own play on this handheld.", 19));
        return Card(body);
    }

    // ------------------------------------------------------------------ You might like

    private FrameworkElement BuildShelf()
    {
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new Grid();
        head.Children.Add(CardTitle("You might like", 26));
        var sub = Muted("Based on games you've played 2 h+ and beaten", 16);
        sub.Foreground = new SolidColorBrush(Note);
        sub.FontWeight = FontWeights.Medium;
        sub.HorizontalAlignment = HorizontalAlignment.Right;
        sub.VerticalAlignment = VerticalAlignment.Bottom;
        sub.Margin = new Thickness(0, 0, 0, 3);
        sub.TextWrapping = TextWrapping.NoWrap;
        head.Children.Add(sub);
        body.Children.Add(head);

        FrameworkElement content;
        if (Suggestions.Count == 0)
        {
            // Fewer than 3 games to go on (#76): ask for favourites instead of guessing.
            var empty = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            if (Shelves.Problem is { } problem && Shelves.Qualifying >= Recommender.MinQualifying)
                empty.Children.Add(Plain(problem, 22));
            else
            {
                empty.Children.Add(Plain("Tell us what you like", 26, semibold: true));
                var need = Math.Max(1, Recommender.MinQualifying - Shelves.Qualifying);
                empty.Children.Add(Muted($"Suggestions start from games you've played for 2 hours or beaten. Pin {need} more " +
                    $"{(need == 1 ? "favourite" : "favourites")} in the Library (Game options › Favourite), or keep playing, and they'll show up here.", 19));
            }
            empty.Children.Add(Muted("Worked out on this handheld. Your play history never leaves it.", 17));
            content = empty;
        }
        else
        {
            // Five 2:3 posters with equal 24 px gaps (236 × 354 at 1080p), each with a one-line reason 14 px below.
            var gap = Px(24);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, VerticalAlignment = VerticalAlignment.Top };
            var posters = new List<(Border Art, TextBlock Caption)>();
            for (var i = 0; i < Suggestions.Count && i < 5; i++)
            {
                var (cell, art, caption) = Poster(Suggestions[i], _zone == Zone.Shelf && _shelfIndex == i);
                row.Children.Add(cell);
                posters.Add((art, caption));
            }
            var area = new Grid { Margin = new Thickness(0, Px(28), 0, 0) };
            area.Children.Add(row);
            area.SizeChanged += (_, e) =>
            {
                var captionRoom = Px(14) + Math.Ceiling(TypeScale.Scaled(16) * 1.4);
                var w = Math.Floor((e.NewSize.Width - 4 * gap) / 5);
                var h = Math.Max(120, Math.Min(Math.Round(w * 1.5), e.NewSize.Height - captionRoom));
                w = Math.Round(h / 1.5);
                foreach (var (art, caption) in posters)
                {
                    art.Width = w;
                    art.Height = h;
                    caption.Width = w;
                }
            };
            content = area;
        }
        Grid.SetRow(content, 1);
        body.Children.Add(content);
        return Card(body);
    }

    /// <summary>
    /// A suggestion (#153): the poster with no title over the art (the art carries it; a generated colour block shows
    /// the title until the art loads), and one line of reason under it, trimmed with "…". Focused: a 3 px white ring
    /// and 1.04 scale, and the caption turns white.
    /// </summary>
    private (FrameworkElement Cell, Border Art, TextBlock Caption) Poster(Suggestion s, bool focused)
    {
        var art = new Border { CornerRadius = new CornerRadius(12), Background = Gradient(s.Game.Title) };
        var layers = new Grid();
        var img = new Image { Stretch = Stretch.UniformToFill };
        layers.Children.Add(img);
        _ = LoadPoster(img, s.Game, 480);
        var shade = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(14, 16, 14, 14),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop { Color = Color.FromArgb(0, 0x10, 0x13, 0x1C), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(0xF0, 0x10, 0x13, 0x1C), Offset = 0.55 },
            }, 90),
        };
        var title = CardTitle(s.Game.Title, 22);
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.MaxLines = 2;
        shade.Child = title;
        layers.Children.Add(shade);
        img.ImageOpened += (_, _) => shade.Visibility = Visibility.Collapsed;
        art.Child = layers;

        var frame = new Grid { RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5) };
        frame.Children.Add(art);
        if (focused)
        {
            frame.RenderTransform = new ScaleTransform { ScaleX = 1.04, ScaleY = 1.04 };
            frame.Children.Add(new Border
            {
                Margin = new Thickness(-3), CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(3),
                BorderBrush = new SolidColorBrush(Bright), IsHitTestVisible = false,
            });
        }

        var caption = OneLine(s.Reason, 16, FontWeights.Medium, focused ? Bright : Caption);
        caption.Margin = new Thickness(0, Px(14), 0, 0);
        caption.HorizontalAlignment = HorizontalAlignment.Left;
        var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        cell.Children.Add(frame);
        cell.Children.Add(caption);
        AutomationProperties.SetName(cell, $"{s.Game.Title}. {s.Reason}");
        return (cell, art, caption);
    }

    /// <summary>One line of text, trimmed with "…" (#153: no caption wraps).</summary>
    internal static TextBlock OneLine(string text, double size, Windows.UI.Text.FontWeight weight, Color color)
    {
        var t = Plain(text, size);
        t.FontWeight = weight;
        t.Foreground = new SolidColorBrush(color);
        t.TextWrapping = TextWrapping.NoWrap;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.MaxLines = 1;
        return t;
    }

    /// <summary>
    /// The game's portrait poster from SteamGridDB, else the colour block (#285: no other source). The demo's invented
    /// games keep their colour blocks.
    /// </summary>
    private static async Task LoadPoster(Image img, Candidate game, int decode)
    {
        string? src = null;
        if (App.Services.Analytics.Demo is null)
        {
            try { src = await App.Services.Posters.PosterAsync(game.Title); } catch (Exception) { }
        }
        if (src is not null) await LoadInto(img, src, decode);
    }

    private static async Task LoadInto(Image img, string src, int decode)
    {
        if (await ImageLoader.LoadAsync(src, decode) is { } bmp) img.Source = bmp;
    }

    /// <summary>A steady colour for art that hasn't loaded, from the title.</summary>
    private static LinearGradientBrush Gradient(string title)
    {
        (Color A, Color B)[] palette =
        [
            (Color.FromArgb(255, 0x8C, 0x3B, 0x5A), Color.FromArgb(255, 0x1E, 0x10, 0x22)), (Color.FromArgb(255, 0x2F, 0x7A, 0x8C), Color.FromArgb(255, 0x0F, 0x1E, 0x2A)),
            (Color.FromArgb(255, 0x4A, 0x3F, 0x8C), Color.FromArgb(255, 0x12, 0x10, 0x2A)), (Color.FromArgb(255, 0x5C, 0x7A, 0x2F), Color.FromArgb(255, 0x16, 0x20, 0x1A)),
            (Color.FromArgb(255, 0x9A, 0x5A, 0x1F), Color.FromArgb(255, 0x2A, 0x1A, 0x10)), (Color.FromArgb(255, 0x1F, 0x5E, 0x8C), Color.FromArgb(255, 0x0F, 0x1A, 0x33)),
        ];
        var h = 0;
        foreach (var ch in title) h = h * 31 + ch;
        var (a, b) = palette[Math.Abs(h % palette.Length)];
        return new LinearGradientBrush(new GradientStopCollection { new GradientStop { Color = a, Offset = 0 }, new GradientStop { Color = b, Offset = 1 } }, 70);
    }

    // ------------------------------------------------------------------ Coming soon for you

    /// <summary>
    /// #153: three equal rows, 104 px tall and 12 px apart, 28 px under the title: a 64 × 96 thumbnail, then the title,
    /// date and reason, one line each with "…". "Ⓧ Remind me on release" sits at the card's bottom-left.
    /// </summary>
    private FrameworkElement BuildSoon()
    {
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(CardTitle("Coming soon for you", 26));
        var list = new StackPanel { Spacing = Px(12), Margin = new Thickness(0, Px(28), 0, 0) };
        if (Soon.Count == 0)
            list.Children.Add(Muted("New games from studios and series you play show up here.", 17));
        var reminders = _input?.Reminders ?? [];
        for (var i = 0; i < SoonShown; i++)
        {
            var u = Soon[i];
            var focused = _zone == Zone.Soon && _soonIndex == i;
            var row = new Grid { ColumnSpacing = Px(18), Height = Px(104) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var art = new Border
            {
                Width = Px(64), Height = Px(96), CornerRadius = new CornerRadius(8), Background = Gradient(u.Game.Title),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var soonArt = new Image { Stretch = Stretch.UniformToFill };
            art.Child = soonArt;
            _ = LoadPoster(soonArt, u.Game, 192);
            row.Children.Add(art);
            var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(OneLine(u.Game.Title, 19, FontWeights.Bold, Bright));
            var reminded = reminders.Any(r => r.Id == u.Game.Id);
            text.Children.Add(OneLine(reminded ? $"{u.When} · reminder on" : u.When, 16, FontWeights.SemiBold, DateGold));
            text.Children.Add(OneLine(u.Reason, 15, FontWeights.Medium, Caption));
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            // The ring sits outside the row (negative margin), so focusing a row never moves the others.
            var frame = new Border
            {
                Child = row, Padding = new Thickness(6), Margin = new Thickness(-9), CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(focused ? Bright : Colors.Transparent), BorderThickness = new Thickness(3),
            };
            AutomationProperties.SetName(frame, $"{u.Game.Title}, {u.When}. {u.Reason}");
            list.Children.Add(frame);
        }
        Grid.SetRow(list, 1);
        body.Children.Add(list);
        if (Soon.Count > 0)
        {
            // #362: the button's name in the set in use ("Square: Remind me…"); Xbox keeps its circled X.
            var foot = OneLine(!ControllerGlyphs.Keyboard && ControllerGlyphs.Kind == GameAtlas.Core.Input.PadFamily.Xbox
                ? "Ⓧ Remind me on release" : $"{ControllerGlyphs.Label("X")}: Remind me on release", 16, FontWeights.Medium, Note);
            foot.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetRow(foot, 1);
            body.Children.Add(foot);
        }
        return Card(body);
    }

    // ------------------------------------------------------------------ The four cards

    /// <summary>
    /// #153: one anatomy for the bottom cards: the title at the top, the main value (big number, bars or unlock) in a
    /// 72 px band 72 px from the card's top, and one sentence 156 px from the top, all at 1080p.
    /// </summary>
    private FrameworkElement SmallCard(string title, FrameworkElement value, string sentence, int index, Color? sentenceColor = null)
    {
        var body = new Grid();
        var head = CardTitle(title, 22);
        head.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(head);
        var band = new Grid { Height = Px(72), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Px(48), 0, 0) };
        value.VerticalAlignment = VerticalAlignment.Center;
        band.Children.Add(value);
        body.Children.Add(band);
        var line = Plain(sentence, 16);
        line.FontWeight = FontWeights.Medium;
        line.Foreground = new SolidColorBrush(sentenceColor ?? Caption);
        line.LineHeight = Math.Round(line.FontSize * 1.45);
        line.MaxLines = 3;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        line.VerticalAlignment = VerticalAlignment.Top;
        line.Margin = new Thickness(0, Px(132), 0, 0);
        body.Children.Add(line);
        var card = Card(body, _zone == Zone.Cards && _cardIndex == index);
        AutomationProperties.SetName(card, $"{title}. {sentence}");
        return card;
    }

    /// <summary>The big number of a card: 64 px at 1080p.</summary>
    private static TextBlock CardNumber(string text, Color color) => Big(text, Px(64), color);

    private FrameworkElement GoToCard(AnalyticsInput input)
    {
        var most = AnalyticsCalculator.MostPlayed(input);
        if (most.Top.Count == 0)
            return SmallCard("Your go-to games", CardNumber("–", Faint), "Play something from Home and your favourites show up here.", 0);
        var list = new StackPanel();
        var max = most.Top.Max(t => t.Hours);
        var top = most.Top.Take(2).ToList();
        for (var i = 0; i < top.Count; i++)
        {
            var (game, hours) = top[i];
            var line = new Grid();
            var name = OneLine(game.Title, 16, FontWeights.Medium, Color.FromArgb(255, 0xE3, 0xE8, 0xEE));
            name.Margin = new Thickness(0, 0, 56, 0);
            line.Children.Add(name);
            var h = OneLine(Hours(hours), 16, FontWeights.Medium, Caption);
            h.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(h);
            list.Children.Add(line);
            var bar = Bar(hours / max, BarGreen, 4);
            bar.Margin = new Thickness(0, 6, 0, i < top.Count - 1 ? 8 : 0);
            list.Children.Add(bar);
        }
        var sentence = most.Top.Count > 2
            ? $"Then {most.Top[2].Game.Title} · {Hours(most.Top[2].Hours)}"
            : most.FromSessions ? "Your most played in the last 30 days." : "Your most played lately.";
        return SmallCard("Your go-to games", list, sentence, 0);
    }

    private FrameworkElement BeatenCard()
    {
        var rate = AnalyticsCalculator.BeatRate(_progress);
        var endings = rate.EndingsFound > 0 ? $", and found {rate.EndingsFound} {(rate.EndingsFound == 1 ? "ending" : "endings")}" : "";
        var line = rate.Started == 0
            ? "Games you finish show up here."
            : $"You've beaten {rate.Beaten} of the {rate.Started} {(rate.Started == 1 ? "game" : "games")} you started{endings}.";
        return SmallCard("Games you've beaten", CardNumber($"{Math.Round(rate.Rate * 100):0}%", DateGold), line, 1);
    }

    private FrameworkElement LatestCard(AnalyticsInput input)
    {
        var latest = AnalyticsCalculator.Latest(input);
        if (latest is null)
            return SmallCard("Latest unlock", CardNumber("–", Faint),
                _problem ?? "Your newest achievement shows here once you've played with Steam signed in.", 2);
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var art = Cover(latest.Game, Px(64), Px(64), 10);
        art.BorderBrush = new SolidColorBrush(DateGold);
        art.BorderThickness = new Thickness(2);
        row.Children.Add(art);
        var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(OneLine(latest.Achievement.Name, 20, FontWeights.Bold, Bright));
        var p = latest.Progress;
        info.Children.Add(OneLine(p.EndingsTotal > 0 && p.EndingsFound > 0 ? $"{latest.Game.Title} · ending {p.EndingsFound} of {p.EndingsTotal}" : latest.Game.Title,
            15, FontWeights.Medium, Caption));
        Grid.SetColumn(info, 1);
        row.Children.Add(info);
        string sentence;
        Color? color = null;
        if (latest.Achievement.GlobalPercent is { } gp)
        {
            sentence = gp < 10 ? $"Rare · only {gp:0.#}% of players have it." : $"{gp:0.#}% of players have it.";
            if (gp < 10) color = DateGold;
        }
        else sentence = $"You unlocked it {Ago(input.Now - latest.Achievement.UnlockedAt!.Value)}.";
        return SmallCard("Latest unlock", row, sentence, 2, color);
    }

    private FrameworkElement HandheldCard(AnalyticsInput input)
    {
        if (input.Battery is not { } b)
            return SmallCard("How your handheld is doing", CardNumber("–", HandheldBlue), "No battery here. This is for handhelds and laptops.", 3);
        var pct = Math.Round(b.Health * 100);
        var health = pct >= 85 ? "Battery health is good." : pct >= 70 ? "Battery health is fair." : "Your battery is worn; it holds less charge than it did.";
        var line = AnalyticsCalculator.AverageDrain(input) is { } avg ? $"{health} Games use about {Math.Round(avg):0}% an hour." : health;
        return SmallCard("How your handheld is doing", CardNumber($"{pct:0}%", HandheldBlue), line, 3);
    }

    private static TextBlock CardTitle(string text, double size)
    {
        var t = TypeScale.Text(text, TypeScale.SectionToken);
        t.FontSize = TypeScale.Scaled(size);
        t.FontWeight = FontWeights.Bold;
        t.TextWrapping = TextWrapping.NoWrap;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    // ------------------------------------------------------------------ Controller

    private void HighlightsHints()
    {
        switch (_zone)
        {
            case Zone.Shelf when Suggestions.Count > 0:
                _hints.SetHints(("A", "View in store"), ("X", "Not for me"), ("Y", "Why this?"), ("B", "Back"));
                break;
            case Zone.Soon when SoonShown > 0:
                var on = (_input?.Reminders ?? []).Any(r => r.Id == Soon[Math.Min(_soonIndex, SoonShown - 1)].Game.Id);
                _hints.SetHints(("A", "View in store"), ("X", on ? "Reminder off" : "Remind me"), ("B", "Back"));
                break;
            case Zone.Cards:
                _hints.SetHints(_cardIndex is 0 or 2 ? [("A", "Open"), ("Y", "Share"), ("B", "Back")] : [("A", "Open"), ("B", "Back")]);
                break;
            default:
                _hints.SetHints(("B", "Back"));
                break;
        }
    }

    private void HighlightsAction(GameAction action)
    {
        var shelf = Math.Min(5, Suggestions.Count);
        var soon = SoonShown;
        bool Move(Zone z, int index)
        {
            App.Services.Sounds.Play(UiSound.Move);
            _zone = z;
            switch (z) { case Zone.Shelf: _shelfIndex = index; break; case Zone.Soon: _soonIndex = index; break; default: _cardIndex = index; break; }
            Render();
            return true;
        }
        var moved = (action, _zone) switch
        {
            (GameAction.Left, Zone.Shelf) when _shelfIndex > 0 => Move(Zone.Shelf, _shelfIndex - 1),
            (GameAction.Right, Zone.Shelf) when _shelfIndex < shelf - 1 => Move(Zone.Shelf, _shelfIndex + 1),
            (GameAction.Right, Zone.Shelf) when soon > 0 => Move(Zone.Soon, 0),
            (GameAction.Down, Zone.Shelf) => Move(Zone.Cards, Math.Min(3, shelf == 0 ? 0 : _shelfIndex * 4 / Math.Max(1, shelf))),
            (GameAction.Left, Zone.Soon) => shelf > 0 ? Move(Zone.Shelf, shelf - 1) : Move(Zone.Cards, 2),
            (GameAction.Up, Zone.Soon) when _soonIndex > 0 => Move(Zone.Soon, _soonIndex - 1),
            (GameAction.Down, Zone.Soon) when _soonIndex < soon - 1 => Move(Zone.Soon, _soonIndex + 1),
            (GameAction.Down, Zone.Soon) => Move(Zone.Cards, 3),
            (GameAction.Left, Zone.Cards) when _cardIndex > 0 => Move(Zone.Cards, _cardIndex - 1),
            (GameAction.Right, Zone.Cards) when _cardIndex < 3 => Move(Zone.Cards, _cardIndex + 1),
            (GameAction.Up, Zone.Cards) when _cardIndex == 3 && soon > 0 => Move(Zone.Soon, soon - 1),
            (GameAction.Up, Zone.Cards) => shelf > 0 ? Move(Zone.Shelf, Math.Min(shelf - 1, (int)Math.Round(_cardIndex * shelf / 4.0))) : soon > 0 ? Move(Zone.Soon, 0) : false,
            _ => false,
        };
        if (moved) return;
        if (action == GameAction.Up) { TopBarFocus.Request(); return; } // #164: nothing above, so the top bar
        if (action is GameAction.Left or GameAction.Right or GameAction.Up or GameAction.Down) { App.Services.Sounds.Play(UiSound.Bump); return; }

        if (_zone == Zone.Shelf && _shelfIndex < shelf)
        {
            var s = Suggestions[_shelfIndex];
            if (action == GameAction.A) ViewInStore(s.Game.Title);
            else if (action == GameAction.X) NotForMe(s);
            else if (action == GameAction.Y) ShowWhy(s);
            return;
        }
        if (_zone == Zone.Soon && _soonIndex < soon)
        {
            var u = Soon[_soonIndex];
            if (action == GameAction.A) ViewInStore(u.Game.Title);
            else if (action == GameAction.X) ToggleReminder(u);
            return;
        }
        if (_zone == Zone.Cards)
        {
            if (action == GameAction.A)
            {
                App.Services.Sounds.Play(UiSound.Confirm);
                switch (_cardIndex)
                {
                    case 0 or 1: SwitchTo(Sub.Games); break;
                    case 2:
                        if (AnalyticsCalculator.Latest(_input!) is { } l) FocusGame(l.Game.Id);
                        SwitchToKeepFocus(Sub.Games);
                        break;
                    default: SwitchTo(Sub.Health); break;
                }
            }
            else if (action == GameAction.Y && _cardIndex is 0 or 2)
            {
                var game = _cardIndex == 2 ? AnalyticsCalculator.Latest(_input!)?.Game : AnalyticsCalculator.MostPlayed(_input!).Top.FirstOrDefault().Game;
                if (game is not null) ShareGame(game);
                else App.Services.Sounds.Play(UiSound.Bump);
            }
        }
    }

    /// <summary>A: the store's own search for the title, in the browser (no store is named on screen).</summary>
    private void ViewInStore(string title)
    {
        App.Services.Sounds.Play(UiSound.Confirm);
        _ = Windows.System.Launcher.LaunchUriAsync(new Uri("https://store.steampowered.com/search/?term=" + Uri.EscapeDataString(title)));
    }

    /// <summary>X on a suggestion: it goes, and games like it count less from now on (#76).</summary>
    private void NotForMe(Suggestion s)
    {
        App.Services.Sounds.Play(UiSound.Confirm);
        var no = new NotForMe(s.Game.Id, s.Game.Title, s.Game.Genres, s.Game.Tags);
        SettingsChange?.Invoke(st =>
        {
            var f = st.ForYou.Copy();
            f.NotForMe = [.. f.NotForMe.Where(n => n.Id != no.Id), no];
            return st with { ForYou = f };
        }, $"Got it. You'll see fewer games like {s.Game.Title}");
        var rest = Suggestions.Where(x => x.Game.Id != s.Game.Id).ToList();
        _input = _input! with { Shelves = Shelves with { Suggestions = rest } };
        _shelfIndex = Math.Min(_shelfIndex, Math.Max(0, rest.Count - 1));
        Render();
    }

    /// <summary>X on a coming-soon game: a reminder on release day, or off again.</summary>
    private void ToggleReminder(Upcoming u)
    {
        App.Services.Sounds.Play(UiSound.Confirm);
        var on = (_input?.Reminders ?? []).Any(r => r.Id == u.Game.Id);
        var reminder = new Reminder(u.Game.Id, u.Game.Title, u.Game.Released, u.Game.Tba, u.Game.Image);
        SettingsChange?.Invoke(st =>
        {
            var f = st.ForYou.Copy();
            f.Reminders = on ? [.. f.Reminders.Where(r => r.Id != u.Game.Id)] : [.. f.Reminders.Where(r => r.Id != u.Game.Id), reminder];
            return st with { ForYou = f };
        }, on ? $"Reminder for {u.Game.Title} is off" : $"We'll remind you when {u.Game.Title} comes out");
        var list = (_input?.Reminders ?? []).Where(r => r.Id != u.Game.Id).ToList();
        if (!on) list.Add(reminder);
        _input = _input! with { Reminders = list };
        Render();
    }

    // ------------------------------------------------------------------ Why this?

    private void ShowWhy(Suggestion s)
    {
        App.Services.Sounds.Play(UiSound.Open);
        _why.Children.Clear();
        _why.Background = new SolidColorBrush(Color.FromArgb(0xC0, 0x05, 0x07, 0x0B));
        var sp = new StackPanel { Spacing = 16 };
        sp.Children.Add(CardTitle("Why this?", 30));
        sp.Children.Add(Plain(s.Game.Title, 24, semibold: true));
        sp.Children.Add(Plain(s.Reason, 20));
        if (s.Because.Count > 0) sp.Children.Add(Muted($"Games of yours it's like: {string.Join(", ", s.Because)}", 18));
        if (s.Shared.Count > 0) sp.Children.Add(Muted($"What they share: {string.Join(", ", s.Shared)}", 18));
        sp.Children.Add(Muted("Picked from games you've played for 2 hours or more and games you've beaten. Games you dropped and " +
            "games you said aren't for you count against similar ones. Worked out on this handheld: your play history never leaves it.", 17));
        var close = HintChip("B", "Close");
        close.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(close);
        var card = Card(sp, padding: new Thickness(40, 34, 40, 34));
        card.MaxWidth = 760;
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        _why.Children.Add(card);
        _why.Visibility = Visibility.Visible;
        _hints.SetHints(("B", "Close"));
    }

    private bool WhyAction(GameAction action)
    {
        if (_why.Visibility != Visibility.Visible) return false;
        if (action is GameAction.B or GameAction.A or GameAction.Y)
        {
            App.Services.Sounds.Play(UiSound.Back);
            _why.Visibility = Visibility.Collapsed;
            ShowHints();
        }
        return true;
    }
}
