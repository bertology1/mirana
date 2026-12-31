using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.ForYou;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>For You › Buzz (#452): what's going on on Steam, three of its charts side by side.</summary>
public sealed partial class ForYouView
{
    private static readonly (Chart Chart, string Name, string Note)[] Charts =
        [(Chart.Trending, "Trending", "Rising fast"), (Chart.Playing, "Most played", "Today"), (Chart.Sellers, "Top sellers", "This week")];

    private void DrawBuzz(ShopShown store)
    {
        const double gap = 56;
        var wide = (Wide - Left - Right - 2 * gap) / 3;
        for (var i = 0; i < Charts.Length; i++)
        {
            var (chart, name, note) = Charts[i];
            var x = Left + i * (wide + gap);
            At(Beside(Words(name, 36, TypeScale.Primary, title: true), Words(note, 28, Second)), x, 130, wide);
            var games = store.Charts[chart];
            if (games.Count == 0)
            {
                var says = Words(Shop.ChartSays(chart), 28, Second);
                says.TextWrapping = TextWrapping.WrapWholeWords;
                At(says, x, 200, wide);
                continue;
            }
            _lines.Add([.. games.Select((g, n) => n == 0 ? First(chart, g, x, wide) : Entry(chart, g, n + 1, x, 408 + (n - 1) * 108, wide))]);
        }
        if (_lines.Count > 0) return;
        // Nothing at all to show: there's still something to focus, and a way on.
        var button = new Border
        {
            Background = new SolidColorBrush(C(0x1C2330)), CornerRadius = new CornerRadius(K(14)), Padding = new Thickness(K(32), K(16), K(32), K(18)), Child = Words("Open Library", 32, TypeScale.Primary),
        };
        var (view, paint) = Ringed(button, 14);
        At(view, Left, 360);
        _lines.Add([Reach(new Spot("way", "library", "Open Library", view, paint) { Does = "Open", Open = () => LibraryRequested?.Invoke() })]);
    }

    private static string About(Chart chart, RankedGame g)
    {
        if (chart == Chart.Playing && g.Players is { } players) return $"{SteamShop.Many(players)} players";
        if (g.Price.Length > 0) return $"{SteamShop.Short(g.Price)}{(g.Sale is { } s ? $" · -{s.Off}%" : "")}";
        return GameGenres.Of(g.Tags) is [var tag, ..] ? GameGenres.Name(tag) ?? "" : "";
    }

    /// <summary>What kind of game is trending, or how a chart's game moved since last week.</summary>
    private static (FrameworkElement? Mark, string Said) Mark(Chart chart, RankedGame g, double icon)
    {
        if (chart == Chart.Trending) return GameGenres.Of(g.Tags) is [var tag, ..] ? (GenreIcon.Create(tag, icon, TypeScale.Primary), GameGenres.Name(tag) ?? "") : (null, "");
        var (text, said) = g.Moved switch { null => ("New", "new"), > 0 and var n => ($"▲{n}", $"up {n}"), < 0 and var n => ($"▼{-n}", $"down {-n}"), _ => ("–", "unchanged") };
        return (Words(text, 28, g.Moved is null or > 0 ? Good : Second), said);
    }

    private Spot First(Chart chart, RankedGame g, double x, double wide)
    {
        var picture = new Border();
        _ = Picture(picture, g.Art, K(wide));
        static Border Chip(FrameworkElement child, HorizontalAlignment side) => new()
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD9, 11, 14, 19)), CornerRadius = new CornerRadius(K(10)), Padding = new Thickness(K(12), K(4), K(12), K(6)), Margin = new Thickness(K(12)),
            HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top, Child = child,
        };
        var about = About(chart, g);
        var (mark, said) = Mark(chart, g, K(32));
        var says = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(K(20), 0, K(20), K(12)), Children = { Words(g.Name, 40, Colors.White, title: true), Words(about, 28, C(0xE3E8EE)) } };
        var card = new Grid { Children = { picture, Shade(0.1, 0.9), Chip(Words("#1", 32, Colors.White), HorizontalAlignment.Left), says } };
        if (mark is not null) card.Children.Add(Chip(mark, HorizontalAlignment.Right));
        var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(C(0x1C2330)), Child = card }, 14, grow: 1.03f);
        At(view, x, 196, wide, 200);
        return Reach(new Spot($"{chart}", $"{g.AppId}", Spoken(1, g, about, said), view, paint) { Does = "Store page", Open = () => OpenStore(g.AppId) });
    }

    private Spot Entry(Chart chart, RankedGame g, int rank, double x, double y, double wide)
    {
        var row = new Grid { ColumnSpacing = K(16), Padding = new Thickness(K(16), K(8), K(16), K(8)), Background = new SolidColorBrush(Colors.Transparent) };
        foreach (var width in (GridLength[])[new(K(28)), new(K(96)), new(1, GridUnitType.Star), GridLength.Auto]) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        row.RowDefinitions.Add(new RowDefinition());
        row.RowDefinitions.Add(new RowDefinition());
        void Put(FrameworkElement view, int column, int line = 0, int lines = 1, int columns = 1)
        {
            Grid.SetColumn(view, column);
            Grid.SetRow(view, line);
            Grid.SetRowSpan(view, lines);
            Grid.SetColumnSpan(view, columns);
            row.Children.Add(view);
        }
        Put(Words($"{rank}", 32, TypeScale.Primary), 0, lines: 2);
        var picture = new Border { Height = K(64), CornerRadius = new CornerRadius(K(8)), Background = new SolidColorBrush(C(0x222836)) };
        _ = Picture(picture, g.Art, K(150));
        Put(picture, 1, lines: 2);
        var name = Words(g.Name, 28, TypeScale.Primary);
        name.VerticalAlignment = VerticalAlignment.Bottom;
        Put(name, 2);
        var about = About(chart, g);
        var line = Words(about, 28, Second);
        line.VerticalAlignment = VerticalAlignment.Top;
        Put(line, 2, 1, columns: 2);
        var (mark, said) = Mark(chart, g, K(32));
        if (mark is not null) { mark.VerticalAlignment = VerticalAlignment.Bottom; Put(mark, 3); }
        var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(12)), Child = row }, 12);
        At(view, x, y, wide, 96);
        return Reach(new Spot($"{chart}", $"{g.AppId}", Spoken(rank, g, about, said), view, paint) { Does = "Store page", Open = () => OpenStore(g.AppId) });
    }

    private static string Spoken(int rank, RankedGame g, string about, string said) => string.Join(", ", new[] { $"{rank}. {g.Name}", about, said == about ? "" : said }.Where(t => t.Length > 0));
}
