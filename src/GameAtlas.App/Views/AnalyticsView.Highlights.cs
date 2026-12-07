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
/// For You › Highlights (#76): "You might like" (five posters, each with a one-line reason), "Coming soon for you",
/// and four cards: Your go-to games, Games you've beaten, Latest unlock, How your handheld is doing. Suggestions are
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
    private IReadOnlyList<Suggestion> Suggestions => Shelves.Suggestions;
    private IReadOnlyList<Upcoming> Soon => Shelves.Soon;

    private UIElement BuildHighlights()
    {
        var input = _input!;
        var page = new Grid { RowSpacing = 24 };
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(488, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(236, GridUnitType.Star) });

        var top = new Grid { ColumnSpacing = 28 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        top.Children.Add(BuildShelf());
        var soon = BuildSoon();
        Grid.SetColumn(soon, 1);
        top.Children.Add(soon);
        page.Children.Add(top);

        var cards = new Grid { ColumnSpacing = 28 };
        for (var i = 0; i < 4; i++) cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FrameworkElement[] list = [GoToCard(input), BeatenCard(), LatestCard(input), HandheldCard(input)];
        for (var i = 0; i < list.Length; i++)
        {
            Grid.SetColumn(list[i], i);
            cards.Children.Add(list[i]);
        }
        Grid.SetRow(cards, 1);
        page.Children.Add(cards);
        return page;
    }

    // ------------------------------------------------------------------ You might like

    private FrameworkElement BuildShelf()
    {
        var body = new Grid { RowSpacing = 16 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new Grid();
        head.Children.Add(CardTitle("You might like", 30));
        var sub = Muted("Based on games you've played for 2h+ and beaten", 16);
        sub.Foreground = new SolidColorBrush(Faint);
        sub.HorizontalAlignment = HorizontalAlignment.Right;
        sub.VerticalAlignment = VerticalAlignment.Bottom;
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
            var row = new Grid { ColumnSpacing = 32 };
            for (var i = 0; i < 5; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var posters = new List<(Border Art, Border Frame)>();
            for (var i = 0; i < Suggestions.Count && i < 5; i++)
            {
                var (cell, art) = Poster(Suggestions[i], _zone == Zone.Shelf && _shelfIndex == i);
                Grid.SetColumn(cell, i);
                row.Children.Add(cell);
                posters.Add((art, cell));
            }
            // Posters are 2:3, as big as the card allows (224 × 336 at 1080p).
            row.SizeChanged += (_, e) =>
            {
                var w = (e.NewSize.Width - 4 * 32) / 5;
                var h = Math.Max(120, Math.Min(w * 1.5, e.NewSize.Height - 64));
                foreach (var (art, frame) in posters)
                {
                    art.Height = h;
                    art.Width = Math.Min(w, h / 1.5);
                    // The focus ring and the reason line are as wide as the poster, never the whole column.
                    if (frame.Child is FrameworkElement stack) stack.Width = art.Width;
                }
            };
            content = row;
        }
        Grid.SetRow(content, 1);
        body.Children.Add(content);
        return Card(body, padding: new Thickness(28, 24, 28, 20));
    }

    private (Border Cell, Border Art) Poster(Suggestion s, bool focused)
    {
        var art = new Border
        {
            CornerRadius = new CornerRadius(8), Background = Gradient(s.Game.Title), HorizontalAlignment = HorizontalAlignment.Left,
        };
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
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        shade.Child = title;
        layers.Children.Add(shade);
        // The handheld-fit badge needs community Tuning results (#97), which don't exist yet: no badge rather than a guess.
        art.Child = layers;

        var why = Muted(s.Reason, 15);
        why.Foreground = new SolidColorBrush(Soft);
        why.MaxLines = 2;
        why.TextTrimming = TextTrimming.CharacterEllipsis;
        why.Margin = new Thickness(0, 10, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(art);
        stack.Children.Add(why);
        var cell = new Border
        {
            Child = stack, Padding = new Thickness(6), Margin = new Thickness(-9), CornerRadius = new CornerRadius(12),
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(cell, $"{s.Game.Title}. {s.Reason}");
        return (cell, art);
    }

    /// <summary>
    /// The game's portrait poster from SteamGridDB; RAWG's landscape screenshot only when there's none (it's cropped
    /// to fill). The demo's invented games keep their colour blocks.
    /// </summary>
    private static async Task LoadPoster(Image img, Candidate game, int decode)
    {
        string? src = null;
        if (App.Services.Analytics.Demo is null)
        {
            try { src = await App.Services.Posters.PosterAsync(game.Title); } catch (Exception) { }
        }
        src ??= game.Image;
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

    private FrameworkElement BuildSoon()
    {
        var body = new Grid { RowSpacing = 18 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.Children.Add(CardTitle("Coming soon for you", 30));
        var list = new StackPanel { Spacing = 14 };
        if (Soon.Count == 0)
            list.Children.Add(Muted("New games from studios and series you play show up here.", 17));
        var reminders = _input?.Reminders ?? [];
        for (var i = 0; i < Soon.Count; i++)
        {
            var u = Soon[i];
            var focused = _zone == Zone.Soon && _soonIndex == i;
            var row = new Grid { ColumnSpacing = 16 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var art = new Border { Width = 64, Height = 96, CornerRadius = new CornerRadius(4), Background = Gradient(u.Game.Title) };
            var soonArt = new Image { Stretch = Stretch.UniformToFill };
            art.Child = soonArt;
            _ = LoadPoster(soonArt, u.Game, 192);
            row.Children.Add(art);
            var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            var name = Plain(u.Game.Title, 19, semibold: true);
            name.MaxLines = 1;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(name);
            var reminded = reminders.Any(r => r.Id == u.Game.Id);
            var when = Plain(reminded ? $"{u.When} · reminder on" : u.When, 16);
            when.Foreground = new SolidColorBrush(Gold);
            text.Children.Add(when);
            var why = Muted(u.Reason, 15);
            why.Foreground = new SolidColorBrush(Soft);
            why.MaxLines = 2;
            text.Children.Add(why);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var frame = new Border
            {
                Child = row, Padding = new Thickness(6), Margin = new Thickness(-9, -6, -9, -6), CornerRadius = new CornerRadius(8),
                BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(3),
            };
            AutomationProperties.SetName(frame, $"{u.Game.Title}, {u.When}. {u.Reason}");
            list.Children.Add(frame);
        }
        Grid.SetRow(list, 1);
        body.Children.Add(list);
        var foot = Muted("X on a game: remind me on release", 16);
        foot.Foreground = new SolidColorBrush(Faint);
        Grid.SetRow(foot, 2);
        body.Children.Add(foot);
        return Card(body, padding: new Thickness(28, 24, 28, 22));
    }

    // ------------------------------------------------------------------ The four cards

    private FrameworkElement SmallCard(string title, UIElement content, int index)
    {
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(CardTitle(title, 22));
        body.Children.Add(content);
        var card = Card(body, _zone == Zone.Cards && _cardIndex == index, padding: new Thickness(24, 22, 24, 22));
        AutomationProperties.SetName(card, title);
        return card;
    }

    private FrameworkElement GoToCard(AnalyticsInput input)
    {
        var most = AnalyticsCalculator.MostPlayed(input);
        var list = new StackPanel { Spacing = 12 };
        if (most.Top.Count == 0) list.Children.Add(Muted("Play something from Home and your favourites show up here."));
        var max = most.Top.Count > 0 ? most.Top.Max(t => t.Hours) : 1;
        foreach (var (game, hours) in most.Top.Take(3))
        {
            var item = new StackPanel { Spacing = 5 };
            var line = new Grid();
            var name = Plain(game.Title, 17);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.TextWrapping = TextWrapping.NoWrap;
            name.Margin = new Thickness(0, 0, 56, 0);
            line.Children.Add(name);
            var h = Plain(Hours(hours), 17);
            h.Foreground = new SolidColorBrush(Soft);
            h.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(h);
            item.Children.Add(line);
            item.Children.Add(Bar(hours / max, Lime, 6, square: true));
            list.Children.Add(item);
        }
        return SmallCard("Your go-to games", list, 0);
    }

    private FrameworkElement BeatenCard()
    {
        var rate = AnalyticsCalculator.BeatRate(_progress);
        var sp = new StackPanel { Spacing = 10 };
        sp.Children.Add(Big($"{Math.Round(rate.Rate * 100):0}%", 56, Gold));
        var endings = rate.EndingsFound > 0 ? $", and found {rate.EndingsFound} {(rate.EndingsFound == 1 ? "ending" : "endings")}" : "";
        var line = rate.Started == 0
            ? "Games you finish show up here."
            : $"You've beaten {rate.Beaten} of the {rate.Started} {(rate.Started == 1 ? "game" : "games")} you started{endings}.";
        var t = Muted(line, 17);
        t.Foreground = new SolidColorBrush(Soft);
        sp.Children.Add(t);
        return SmallCard("Games you've beaten", sp, 1);
    }

    private FrameworkElement LatestCard(AnalyticsInput input)
    {
        var latest = AnalyticsCalculator.Latest(input);
        var sp = new StackPanel { Spacing = 14 };
        if (latest is null)
        {
            sp.Children.Add(Muted(_problem ?? "Your newest achievement shows here once you've played with Steam signed in.", 17));
            return SmallCard("Latest unlock", sp, 2);
        }
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var art = Cover(latest.Game, 64, 64, 6);
        art.BorderBrush = new SolidColorBrush(Gold);
        art.BorderThickness = new Thickness(3);
        row.Children.Add(art);
        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var name = Plain(latest.Achievement.Name, 18);
        name.FontWeight = FontWeights.Bold;
        info.Children.Add(name);
        var p = latest.Progress;
        var game = Muted(p.EndingsTotal > 0 && p.EndingsFound > 0 ? $"{latest.Game.Title} · ending {p.EndingsFound} of {p.EndingsTotal}" : latest.Game.Title, 15);
        game.Foreground = new SolidColorBrush(Soft);
        info.Children.Add(game);
        Grid.SetColumn(info, 1);
        row.Children.Add(info);
        sp.Children.Add(row);
        if (latest.Achievement.GlobalPercent is { } gp)
        {
            var rare = Muted(gp < 10 ? $"Rare · only {gp:0.#}% of players have it" : $"{gp:0.#}% of players have it", 15);
            rare.Foreground = new SolidColorBrush(gp < 10 ? Gold : Soft);
            sp.Children.Add(rare);
        }
        else
        {
            var when = Muted($"You unlocked it {Ago(input.Now - latest.Achievement.UnlockedAt!.Value)}", 15);
            when.Foreground = new SolidColorBrush(Soft);
            sp.Children.Add(when);
        }
        return SmallCard("Latest unlock", sp, 2);
    }

    private FrameworkElement HandheldCard(AnalyticsInput input)
    {
        var sp = new StackPanel { Spacing = 10 };
        string line;
        if (input.Battery is { } b)
        {
            var pct = Math.Round(b.Health * 100);
            sp.Children.Add(Big($"{pct:0}%", 56, Sky));
            var health = pct >= 85 ? "Battery health is good." : pct >= 70 ? "Battery health is fair." : "Your battery is worn; it holds less charge than it did.";
            line = AnalyticsCalculator.AverageDrain(input) is { } avg ? $"{health} Games use about {Math.Round(avg):0}% an hour." : health;
        }
        else
        {
            sp.Children.Add(Big("–", 56, Sky));
            line = "No battery here. This is for handhelds and laptops.";
        }
        var t = Muted(line, 17);
        t.Foreground = new SolidColorBrush(Soft);
        sp.Children.Add(t);
        return SmallCard("How your handheld is doing", sp, 3);
    }

    private static TextBlock CardTitle(string text, double size)
    {
        var t = TypeScale.Text(text, TypeScale.SectionToken);
        t.FontSize = TypeScale.Scaled(size);
        t.FontWeight = FontWeights.Medium;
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
            case Zone.Soon when Soon.Count > 0:
                var on = (_input?.Reminders ?? []).Any(r => r.Id == Soon[Math.Min(_soonIndex, Soon.Count - 1)].Game.Id);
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
        var soon = Soon.Count;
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
