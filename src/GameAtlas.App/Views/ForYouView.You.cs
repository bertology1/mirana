using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>For You › You (#453): games to start, three cards, and the power by game with the device's health. All of it from this device.</summary>
public sealed partial class ForYouView
{
    private const string Trophy = "M7 3h10v2h4v2a5 5 0 0 1-4.3 5A5 5 0 0 1 13 15.9V18h3v3H8v-3h3v-2.1A5 5 0 0 1 7.3 12 5 5 0 0 1 3 7V5h4zm0 4H5a3 3 0 0 0 2 2.8zm10 0v2.8A3 3 0 0 0 19 7z";
    private static readonly Dictionary<string, string> FigureIcons = new()
    {
        ["battery"] = "M3 8h15v8H3zM21 11v2M6 11v2M9 11v2M12 11v2",
        ["cycles"] = "M20 12a8 8 0 0 1-14 5.3M4 12a8 8 0 0 1 14-5.3M18 3v4h-4M6 21v-4h4",
        ["drive"] = "M4 6h16v12H4zM4 13h16M7 15.5h.01M10 15.5h.01",
        ["card"] = "M9 3h9v18H6V6zM10 6v3M13 6v3M16 6v3",
    };

    private sealed record YouShown(IReadOnlyList<Game> Own, Game? Again, int AgainMinutes, DateTimeOffset? AgainAt, IReadOnlyList<(Game Game, double Hours)> Most,
        (Game Game, Achievement What)? Earned, IReadOnlyList<GamePower> Power, IReadOnlyList<DeviceFigure> Figures)
    {
        /// <summary>Everything that shows, to see whether there's anything to draw anew.</summary>
        public string Says => string.Join('|', Own.Select(g => $"{g.Id}{g.Install}").Append($"/{Again?.Id}{AgainMinutes}{AgainAt:d}").Concat(Most.Select(m => $"{m.Game.Id}{YouTab.Hours(m.Hours)}"))
            .Append($"/{Earned?.Game.Id}{Earned?.What.Id}").Concat(Power.Select(p => $"{p.Game.Id}{p.Draw}{p.Lasts}")).Concat(Figures.Select(f => $"{f.Name}{f.Value}{f.More}")));
    }

    private AnalyticsInput? _input;
    private YouShown? _you;
    private TextBlock? _beside;

    /// <summary>The library, the play sessions, the achievements and the battery report, as they are now.</summary>
    internal void SetData(AnalyticsInput input)
    {
        _input = input;
        if (!Shown) return;
        var before = _you?.Says;
        TakeYou(fresh: false);
        if (_tab == Tab.You && _you?.Says != before) Build();
    }

    private void TakeYou(bool fresh)
    {
        if (_input is not { } input) return;
        try
        {
            var settings = App.Services.CurrentSettings;
            var progress = AnalyticsCalculator.AllProgress(input);
            var statuses = progress.GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First().Status);
            var own = InstallPicks.NotPlayed(input.Games, statuses, App.Services.Synopses.Genres, settings.Favourites, settings.ForYou.NotForMe.Select(n => n.Title), YouTab.MostGames, input.Now);
            // While the page is in use every game keeps its place, and new ones come at the end.
            if (!fresh && _you is { } old)
            {
                var now = own.ToDictionary(g => g.Id);
                own = [.. old.Own.Where(g => now.ContainsKey(g.Id)).Select(g => now[g.Id]), .. own.Where(g => old.Own.All(o => o.Id != g.Id))];
            }
            var again = YouTab.PickUpAgain(input, progress);
            var games = input.Games.DistinctBy(g => g.Id).ToDictionary(g => g.Id);
            var earned = input.Achievements.Where(a => games.ContainsKey(a.Key)).SelectMany(a => a.Value.List.Where(x => x is { Unlocked: true, UnlockedAt: not null }).Select(x => (Game: games[a.Key], What: x)))
                .OrderByDescending(x => x.What.UnlockedAt).Take(1).ToList();
            _you = new YouShown(own, again, again is null ? 0 : Math.Max(again.PlaytimeMinutes ?? 0, progress.FirstOrDefault(p => p.GameId == again.Id)?.Minutes ?? 0),
                again is null ? null : YouTab.LastPlayed(input).GetValueOrDefault(again.Id), YouTab.MostPlayed(input), earned.Count > 0 ? earned[0] : null,
                YouTab.Power(input, TypeScale.Factor >= 1.25 ? 3 : YouTab.MostPower), YouTab.Device(input.Battery, Drives?.Invoke() ?? []));
        }
        catch (Exception ex) { CrashLog.Write("For You › You", ex); }
    }

    private void DrawYou()
    {
        if (_you is not { } you) return;
        var wide = Wide - Left - Right;
        DrawOwn(you.Own, wide);
        DrawCards(you, wide);
        DrawDevice(you, wide);
    }

    private void DrawOwn(IReadOnlyList<Game> own, double wide)
    {
        var heading = Words("Owned, not played yet", 36, TypeScale.Primary, title: true);
        _beside = Words("", 28, Second);
        At(new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(24), Children = { heading, _beside } }, Left, 130);
        if (own.Count == 0)
        {
            At(Words("You’ve played every game you own, or marked it Not for me.", 28, Second), Left, 212);
            return;
        }
        var line = own.Select(g =>
        {
            var tile = new GameTile { Width = K(184), Height = K(276), DecodeWidth = (int)Math.Ceiling(K(184) * PageLayout.Raster), Shape = TileShape.Poster, FocusScale = 1.04f };
            tile.SetGame(g);
            Spot? spot = null;
            spot = new Spot("own", g.Id, $"{g.Title}{(g.IsInstalled ? "" : ", not installed")}", tile, on => tile.FocusLevel = on ? TileFocus.Focused : TileFocus.None)
            {
                Does = g.IsInstalled ? "Play" : "Install", Game = g, Open = () => LaunchRequested?.Invoke(g),
                Hide = () => { App.Services.Sounds.Play(UiSound.Confirm); HandOver(spot!); NotForMeRequested?.Invoke(g); },
            };
            return Reach(spot);
        }).ToList();
        _lines.Add(line);
        Row(line.Select(s => s.View), Left, 212, wide, 276, 16);
    }

    /// <summary>The focused game's name beside the row's: not every cover can be read.</summary>
    private void OnFocused(Spot spot)
    {
        if (_beside is not null) _beside.Text = spot is { Zone: "own", Game: { } g } ? g.Title : "";
    }

    private static Border Cover(Game game, double w, double h, double radius)
    {
        var box = new Border { Width = K(w), Height = K(h), CornerRadius = new CornerRadius(K(radius)), Background = new SolidColorBrush(C(0x222836)), VerticalAlignment = VerticalAlignment.Center };
        _ = Load();
        return box;

        async Task Load()
        {
            try
            {
                if (await ImageLoader.LoadAsync(game.Art.Cover ?? game.Art.Tile ?? game.Art.Square, (int)Math.Ceiling(K(w) * PageLayout.Raster)) is { } picture)
                    box.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill };
            }
            catch (Exception ex) { CrashLog.Write("For You cover", ex); }
        }
    }

    private static Grid Meter(double share, double high)
    {
        var bar = new Grid { Height = K(high), CornerRadius = new CornerRadius(K(high) / 2), Background = new SolidColorBrush(C(0x2A3242)) };
        share = Math.Clamp(share, 0.02, 1);
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        bar.Children.Add(new Border { Background = new SolidColorBrush(Accent.Fill), CornerRadius = new CornerRadius(K(high) / 2) });
        return bar;
    }

    private void DrawCards(YouShown you, double wide)
    {
        const double gap = 24;
        var each = (wide - 2 * gap) / 3;
        var line = new List<Spot>();
        void Card(string key, string spoken, Game game, UIElement content, string does, Action open)
        {
            var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(CardFill), Padding = new Thickness(K(20), K(14), K(20), K(14)), Child = content }, 14);
            At(view, Left + line.Count * (each + gap), 524, each, 232);
            line.Add(Reach(new Spot("card", key, spoken, view, paint) { Game = game, Does = does, Open = open }));
        }
        Action Page(Game g) => () => { App.Services.Sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); };

        if (you.Again is { } again)
        {
            var played = $"{YouTab.Hours(you.AgainMinutes / 60.0)} played";
            var last = you.AgainAt is { } at ? $"{(Narrow ? "Played" : "Last played")} {Ago.Day(at, DateTimeOffset.Now)}" : "";
            var says = new StackPanel { Spacing = K(4), VerticalAlignment = VerticalAlignment.Center, Children = { Words("Pick up again", 28, Second), Words(again.Title, 40, TypeScale.Primary, title: true), Words(played, 28, Second), Words(last, 28, Second) } };
            var row = new Grid { ColumnSpacing = K(24) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Cover(again, 134, 200, 10));
            Grid.SetColumn(says, 1);
            row.Children.Add(says);
            Card("again", $"Pick up again: {again.Title}, {played}. {last}", again, row, "Play", () => LaunchRequested?.Invoke(again));
        }
        if (you.Most.Count > 0)
        {
            var says = new StackPanel { Spacing = K(12), Children = { Words("Most played, last 2 weeks", 28, Second) } };
            foreach (var (game, hours) in you.Most)
            {
                var row = new Grid { ColumnSpacing = K(16) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(Cover(game, 40, 60, 6));
                var words = new StackPanel { Spacing = K(6), VerticalAlignment = VerticalAlignment.Center, Children = { Beside(Words(game.Title, 28, TypeScale.Primary), Words(YouTab.Hours(hours), 28, Second)), Meter(hours / you.Most[0].Hours, 10) } };
                Grid.SetColumn(words, 1);
                row.Children.Add(words);
                says.Children.Add(row);
            }
            Card("most", "Most played, last 2 weeks: " + string.Join(", ", you.Most.Select(m => $"{m.Game.Title}, {YouTab.Hours(m.Hours)}")), you.Most[0].Game, says, "Game page", Page(you.Most[0].Game));
        }
        if (you.Earned is { } earned)
        {
            var badge = new Border { Child = LineIcon(Trophy, K(56), C(0xE7C66B), fill: true) };
            _ = Badge();
            var frame = new Border { Width = K(96), Height = K(96), CornerRadius = new CornerRadius(K(14)), BorderThickness = new Thickness(Math.Max(2, K(3))), BorderBrush = new SolidColorBrush(C(0xE7C66B)), Background = new SolidColorBrush(C(0x222836)), Child = badge };
            var name = Words(earned.What.Name, 40, TypeScale.Primary, title: true);
            (name.TextWrapping, name.MaxLines) = (TextWrapping.WrapWholeWords, 2);
            name.LineHeight = Math.Round(name.FontSize * 1.1);
            var row = new Grid { ColumnSpacing = K(20), Height = K(104) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(frame);
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var where = $"{earned.Game.Title}, {Ago.Day(earned.What.UnlockedAt!.Value, DateTimeOffset.Now)}";
            var says = new StackPanel { Spacing = K(8), Children = { Words("Latest achievement", 28, Second), row, Words(where, 28, Second) } };
            Card("earned", $"Latest achievement: {earned.What.Name}, {where}", earned.Game, says, "Game page", Page(earned.Game));

            async Task Badge()
            {
                try { if (earned.What.Icon is { } icon && await ImageLoader.LoadAsync(icon, (int)Math.Ceiling(K(96) * PageLayout.Raster)) is { } picture) badge.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill }; }
                catch (Exception ex) { CrashLog.Write("Achievement icon", ex); }
            }
        }
        if (line.Count > 0) _lines.Add(line);
    }

    // ------------------------------------------------------------------ Power by game, and Device health

    private void DrawDevice(YouShown you, double wide)
    {
        const double gap = 24;
        var each = (wide - gap) / 2;
        var hasBattery = _input?.Battery is not null;
        var line = new List<Spot>();
        var x = Left;
        Border Panel(UIElement content) => new()
        {
            CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(CardFill), Padding = new Thickness(K(16), K(14), K(16), K(12)), Child = content,
        };
        if (hasBattery || you.Power.Count > 0)
        {
            var head = Beside(Words("Power by game", 36, TypeScale.Primary, title: true), Words(Narrow ? "On battery, 30 days" : "Whole device, on battery, 30 days", 28, Second));
            head.Margin = new Thickness(K(8), 0, K(8), K(4));
            var says = new StackPanel { Children = { head } };
            foreach (var p in you.Power)
            {
                var row = new Grid { ColumnSpacing = K(16), Padding = new Thickness(K(8), K(4), K(8), K(4)), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(Cover(p.Game, 32, 48, 4));
                var words = new StackPanel { Spacing = K(4), VerticalAlignment = VerticalAlignment.Center, Children = { Beside(Words(p.Game.Title, 28, TypeScale.Primary), Words(p.Draw, 28, TypeScale.Primary), Words(p.Lasts, 28, Second)), Meter(p.PercentPerHour / you.Power[0].PercentPerHour, 8) } };
                Grid.SetColumn(words, 1);
                row.Children.Add(words);
                var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(10)), Child = row }, 10);
                view.Margin = new Thickness(0, 0, 0, K(2));
                says.Children.Add(view);
                line.Add(Reach(new Spot("power", p.Game.Id, $"Power by game: {p.Game.Title}, {p.Draw}, a full charge lasts {p.Lasts}", view, paint)
                {
                    Game = p.Game, Does = "Game page", Open = () => { App.Services.Sounds.Play(UiSound.Open); OptionsRequested?.Invoke(p.Game); },
                }));
            }
            if (you.Power.Count == 0)
            {
                var none = Words("Nothing here yet. Play a game on battery for 30 minutes in all, and it shows here.", 28, Second);
                (none.TextWrapping, none.Margin) = (TextWrapping.WrapWholeWords, new Thickness(K(8), K(12), K(8), 0));
                says.Children.Add(none);
            }
            At(Panel(says), x, 776, each, 308);
            x += each + gap;
        }
        if (you.Figures.Count > 0)
        {
            var grid = new Grid { ColumnSpacing = K(Narrow ? 16 : 40), RowSpacing = K(12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (var i = 0; i < you.Figures.Count; i++)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition());
                var figure = Figure(you.Figures[i]);
                Grid.SetColumn(figure, i % 2);
                Grid.SetRow(figure, i / 2);
                grid.Children.Add(figure);
            }
            var panel = Panel(grid);
            panel.Padding = new Thickness(K(Narrow ? 20 : 28), K(18), K(Narrow ? 16 : 28), K(18));
            var spoken = "Device health: " + string.Join(", ", you.Figures.Select(f => $"{f.Name} {f.Value} {f.More}".Trim()));
            var (view, paint) = Ringed(panel, 14);
            At(view, x, 776, each, 308);
            if (hasBattery)
                line.Add(Reach(new Spot("health", "it", spoken, view, paint) { Does = "Battery details", Open = () => { App.Services.Sounds.Play(UiSound.Open); BatteryRequested?.Invoke(); } }));
            else AutomationProperties.SetName(view, spoken);
        }
        if (line.Count > 0) _lines.Add(line);
    }

    /// <summary>A 16:10 screen: less width for the same height.</summary>
    private static bool Narrow => Wide < 2000;

    private static StackPanel Figure(DeviceFigure f)
    {
        var icon = LineIcon(FigureIcons[f.Kind], K(34), Second);
        var figure = new StackPanel { Spacing = K(4), VerticalAlignment = VerticalAlignment.Center };
        figure.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(12), Children = { icon, Words(f.Name, 28, Second) } });
        var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(Narrow ? 10 : 14), Children = { Words(f.Value, Narrow ? 34 : 40, TypeScale.Primary, title: true) } };
        if (f.More is { } more) value.Children.Add(Words(more, 28, Second));
        figure.Children.Add(value);
        if (f.Share is { } share) figure.Children.Add(Meter(share, 10));
        return figure;
    }

    /// <summary>The games are in a column, with Device health beside them.</summary>
    private Spot? MoveInDevice(GameAction way, int line, int at)
    {
        var games = _lines[line].Where(s => s.Zone == "power").ToList();
        var above = line > 0 ? InRow(_lines[line - 1]) : null;
        if (_now!.Zone == "health") return way switch { GameAction.Up => above, GameAction.Left => InRow(games), _ => null };
        return way switch
        {
            GameAction.Up => at > 0 ? games[at - 1] : above,
            GameAction.Down => games.ElementAtOrDefault(at + 1),
            GameAction.Right => _lines[line].FirstOrDefault(s => s.Zone == "health"),
            _ => null,
        };
    }
}
