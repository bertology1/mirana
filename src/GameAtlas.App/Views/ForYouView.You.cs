using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Details;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>For You › You (#453): games to start and games to buy, three cards, and the power by game with the device's health. All of it is worked out on this device.</summary>
public sealed partial class ForYouView
{
    private const string Trophy = "M7 3h10v2h4v2a5 5 0 0 1-4.3 5A5 5 0 0 1 13 15.9V18h3v3H8v-3h3v-2.1A5 5 0 0 1 7.3 12 5 5 0 0 1 3 7V5h4zm0 4H5a3 3 0 0 0 2 2.8zm10 0v2.8A3 3 0 0 0 19 7z";
    private const string Download = "M12 4v11M7 10.5l5 5 5-5M5 20h14";
    private static readonly Dictionary<string, string> FigureIcons = new()
    {
        ["battery"] = "M3 8h15v8H3zM21 11v2M6 11v2M9 11v2M12 11v2",
        ["cycles"] = "M20 12a8 8 0 0 1-14 5.3M4 12a8 8 0 0 1 14-5.3M18 3v4h-4M6 21v-4h4",
        ["drive"] = "M4 6h16v12H4zM4 13h16M7 15.5h.01M10 15.5h.01",
        ["card"] = "M9 3h9v18H6V6zM10 6v3M13 6v3M16 6v3",
    };

    /// <param name="Few">Too few games were played to suggest any.</param>
    private sealed record YouShown(IReadOnlyList<Game> Own, IReadOnlyList<Like> Likes, bool Few, Game? Again, int AgainMinutes, DateTimeOffset? AgainAt, IReadOnlyList<(Game Game, double Hours)> Most,
        (Game Game, Achievement What)? Earned, IReadOnlyList<GamePower> Power, IReadOnlyList<DeviceFigure> Figures)
    {
        /// <summary>Everything that shows, to see whether there's anything to draw anew.</summary>
        public string Says => string.Join('|', Own.Select(g => $"{g.Id}{g.Install}").Append($"/{Few}").Concat(Likes.Select(l => $"{l.Game.AppId}{l.Of.Id}")).Append($"/{Again?.Id}{Again?.Install}{AgainMinutes}{AgainAt:d}").Concat(Most.Select(m => $"{m.Game.Id}{YouTab.Hours(m.Hours)}"))
            .Append($"/{Earned?.Game.Id}{Earned?.What.Id}").Concat(Power.Select(p => $"{p.Game.Id}{p.Draw}{p.Lasts}")).Concat(Figures.Select(f => $"{f.Name}{f.Value}{f.More}")));
    }

    private AnalyticsInput? _input;
    private YouShown? _you;
    private TextBlock? _beside;
    private StackPanel? _likeOf;
    /// <summary>The suggestions' pictures, so they're kept with the others. Read from another thread.</summary>
    internal IReadOnlyList<string> LikesArt { get; private set; } = [];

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
            var byId = progress.GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First());
            var likes = Likes.For(input, byId, settings.Favourites, settings.ForYou.NotForMe, _store?.Popular ?? [], TagsOf);
            if (!fresh && _you is { } was)
            {
                var gone = settings.ForYou.NotForMe.Select(n => InstallPicks.Key(n.Title)).Concat(input.Games.Select(g => InstallPicks.Key(g.Title))).ToHashSet();
                likes = Likes.Keep(was.Likes, likes, g => !gone.Contains(InstallPicks.Key(g.Name)));
            }
            LikesArt = [.. likes.Select(l => l.Game.Art)];
            var again = YouTab.PickUpAgain(input, progress);
            var games = input.Games.DistinctBy(g => g.Id).ToDictionary(g => g.Id);
            var earned = input.Achievements.Where(a => games.ContainsKey(a.Key)).SelectMany(a => a.Value.List.Where(x => x is { Unlocked: true, UnlockedAt: not null }).Select(x => (Game: games[a.Key], What: x)))
                .OrderByDescending(x => x.What.UnlockedAt).Take(1).ToList();
            _you = new YouShown(own, likes, Likes.Basis(input, byId, settings.Favourites).Count < Recommender.MinQualifying, again, again is null ? 0 : Math.Max(again.PlaytimeMinutes ?? 0, progress.FirstOrDefault(p => p.GameId == again.Id)?.Minutes ?? 0),
                again is null ? null : YouTab.LastPlayed(input).GetValueOrDefault(again.Id), YouTab.MostPlayed(input), earned.Count > 0 ? earned[0] : null,
                YouTab.Power(input, TypeScale.Factor >= 1.25 ? 3 : YouTab.MostPower), YouTab.Device(input.Battery, Drives?.Invoke() ?? []));
        }
        catch (Exception ex) { CrashLog.Write("For You › You", ex); }
    }

    /// <summary>All of a game's tags, from Steam's files; for another store's game what the store said it is.</summary>
    private static IReadOnlyList<int> TagsOf(Game g) => g.Tags ?? App.Services.Synopses.Genres(g);

    private void DrawYou()
    {
        if (_you is not { } you) return;
        var wide = Wide - Left - Right;
        const double gap = 24;
        var half = (wide - gap) / 2;
        List<Spot> line = [.. DrawOwn(you.Own, half), .. DrawLikes(you, Left + half + gap, half)];
        if (line.Count > 0) _lines.Add(line);
        DrawCards(you, wide);
        DrawDevice(you, wide);
    }

    /// <summary>In place of a row's games, or under a card's title, when there's nothing to show.</summary>
    private static TextBlock Why(string text)
    {
        var why = Words(text, 28, Second);
        why.TextWrapping = TextWrapping.WrapWholeWords;
        return why;
    }

    /// <summary>A row's name and what's beside it, no wider than the row.</summary>
    private void Heading(string name, FrameworkElement beside, double x, double wide)
    {
        var row = new Grid { ColumnSpacing = K(24), Children = { Words(name, 36, TypeScale.Primary, title: true) } };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(beside, 1);
        row.Children.Add(beside);
        At(row, x, 130, wide);
    }

    private List<Spot> DrawOwn(IReadOnlyList<Game> own, double wide)
    {
        _beside = Words("", 28, Second);
        Heading("Owned, not played yet", _beside, Left, wide);
        if (own.Count == 0)
        {
            At(Why("You’ve played every game you own, or marked it Not for me."), Left, 212, wide);
            return [];
        }
        var line = own.Select(g =>
        {
            var tile = new GameTile { Width = K(184), Height = K(276), DecodeWidth = (int)Math.Ceiling(K(184) * PageLayout.Raster), Shape = TileShape.Poster, FocusScale = 1.04f };
            tile.SetGame(g);
            Spot? spot = null;
            spot = new Spot("own", g.Id, $"{g.Title}{(g.IsInstalled ? "" : ", not installed")}", tile, on => tile.FocusLevel = on ? TileFocus.Focused : TileFocus.None)
            {
                Does = g.IsInstalled ? "Play" : "Install", Game = g, Open = () => LaunchRequested?.Invoke(g),
                Hide = () => Hide(spot!, g.Store == StoreId.Steam && int.TryParse(g.StoreGameId, out var id) ? id : 0, g.Title, TagsOf(g)),
            };
            return Reach(spot);
        }).ToList();
        Row(line.Select(s => s.View), Left, 212, wide, 276, 16, side: 16);
        return line;
    }

    /// <summary>Not for me: it goes at once and its neighbour takes the focus.</summary>
    private void Hide(Spot spot, int steam, string title, IReadOnlyList<int> tags)
    {
        App.Services.Sounds.Play(UiSound.Confirm);
        HandOver(spot);
        NotForMeRequested?.Invoke(new NotForMe(steam, title, [], [.. tags.Select(t => $"{t}")]));
    }

    /// <summary>You might like: games to buy, each with the kind of game it is, its discount, and beside the title the player's game it's like.</summary>
    private List<Spot> DrawLikes(YouShown you, double x, double wide)
    {
        _likeOf = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(10) };
        Heading("You might like", _likeOf, x, wide);
        if (you.Likes.Count == 0)
        {
            At(Why(you.Few ? $"Games show here once you’ve played {Recommender.MinQualifying} for 2 hours or more, beaten them, or marked them as favourites." : Shop.LikesSays()), x, 212, wide);
            return [];
        }
        var line = you.Likes.Select(LikeSpot).ToList();
        ShowLike(you.Likes.FirstOrDefault(l => $"{l.Game.AppId}" == _inRow.GetValueOrDefault("likes")) ?? you.Likes[0]);
        Row(line.Select(s => s.View), x, 212, wide, 276, 16, side: 16);
        return line;
    }

    private Spot LikeSpot(Like like)
    {
        var g = like.Game;
        var price = _store?.Prices.GetValueOrDefault(g.AppId);
        var name = Words(g.Name, 32, TypeScale.Primary, title: true);
        (name.TextWrapping, name.VerticalAlignment, name.Margin) = (TextWrapping.WrapWholeWords, VerticalAlignment.Bottom, new Thickness(K(16)));
        var picture = new Border();
        var poster = new Grid { Children = { name, picture } };
        if (price is not null)
            poster.Children.Add(new Border
            {
                Background = new SolidColorBrush(Good), CornerRadius = new CornerRadius(K(10)), Padding = new Thickness(K(10), K(4), K(10), K(6)), Margin = new Thickness(K(10)),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Words($"-{price.Off}%", 28, Dark),
            });
        var kind = GameGenres.Icons(GameGenres.Of(g.Tags)) is [var tag, ..] ? tag : (int?)null;
        if (kind is { } k)
            poster.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE0, 8, 11, 16)), CornerRadius = new CornerRadius(K(10)), Width = K(48), Height = K(48), Margin = new Thickness(K(10)),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = GenreIcon.Create(k, K(32), TypeScale.Primary),
            });
        _ = Picture(picture, g.Art, K(184));
        var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(C(0x222836)), Child = poster }, 14, grow: 1.04f);
        (view.Width, view.Height) = (K(184), K(276));
        var spoken = string.Join(", ", new[] { g.Name, kind is { } of ? GameGenres.Name(of) : null, price is null ? null : $"{price.Off}% off, {price.Price}", $"like {like.Of.Title}" }.Where(t => t is not null));
        Spot? spot = null;
        spot = new Spot("likes", $"{g.AppId}", spoken, view, on => { paint(on); if (on) ShowLike(like); })
        {
            Does = "Store page", Open = () => OpenStore(g.AppId), Hide = () => Hide(spot!, g.AppId, g.Name, g.Tags),
        };
        return Reach(spot);
    }

    /// <summary>"Like" and the game of the player's, for the suggestion selected last.</summary>
    private void ShowLike(Like like)
    {
        if (_likeOf is not { } line || Equals(line.Tag, like.Of.Id)) return;
        line.Tag = like.Of.Id;
        line.Children.Clear();
        line.Children.Add(Words("Like", 28, Second));
        line.Children.Add(Cover(like.Of, 30, 42, 6));
        line.Children.Add(Words(like.Of.Title, 28, Second));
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
        var place = 0;
        Border Panel(UIElement content) => new() { CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(CardFill), Padding = new Thickness(K(20), K(14), K(20), K(14)), Child = content };
        // One without data keeps its place and says what fills it. A does nothing there, so it's never focused.
        void Empty(string title, string why)
        {
            var panel = Panel(new StackPanel { Spacing = K(12), Children = { Words(title, 28, Second), Why(why) } });
            AutomationProperties.SetName(panel, $"{title}. {why}");
            At(panel, Left + place++ * (each + gap), 524, each, 232);
        }
        void Card(string key, string spoken, Game game, UIElement content, string does, Action open)
        {
            var (view, paint) = Ringed(Panel(content), 14);
            At(view, Left + place++ * (each + gap), 524, each, 232);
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
            var cover = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { Cover(again, 134, 200, 10) } };
            if (!again.IsInstalled) cover.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE0, 8, 11, 16)), CornerRadius = new CornerRadius(K(10)), Width = K(44), Height = K(44), Margin = new Thickness(K(8)),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = LineIcon(Download, K(28), TypeScale.Primary),
            });
            row.Children.Add(cover);
            Grid.SetColumn(says, 1);
            row.Children.Add(says);
            Card("again", $"Pick up again: {again.Title}, {played}. {last}{(again.IsInstalled ? "" : ". Not installed")}", again, row, again.IsInstalled ? "Play" : "Install", () => LaunchRequested?.Invoke(again));
        }
        else Empty("Pick up again", "A game you played for an hour or more and left for two weeks shows here.");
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
        else Empty("Most played, last 2 weeks", "Play a game, and your hours show here.");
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
        else Empty("Latest achievement", App.Services.Analytics.Problem is null ? "Unlock one in a Steam game, and it shows here." : "Set Game details to Public in your Steam profile’s privacy settings.");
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

    /// <summary>The two rows are side by side, with the three cards under them: down and up stay on the same side.</summary>
    private Spot? MoveInYou(GameAction way, int line, int at)
    {
        List<Spot> Of(int l, params string[] zones) => l < 0 || l >= _lines.Count ? [] : [.. _lines[l].Where(s => zones.Contains(s.Zone))];
        var row = _lines[line];
        var games = _now!.Zone is "own" or "likes";
        switch (way)
        {
            case GameAction.Left or GameAction.Right:
                var next = row.ElementAtOrDefault(at + (way == GameAction.Right ? 1 : -1));
                return next is not null && next.Zone != _now.Zone ? InRow(Of(line, next.Zone)) : next; // where the other row was left
            case GameAction.Up:
                if (line == 0) return null;
                return (_now.Key == "earned" || _now.Key == "most" && _inRow.GetValueOrDefault("top") == "likes" ? InRow(Of(line - 1, "likes")) : null) ?? InRow(Of(line - 1, "own")) ?? InRow(_lines[line - 1]);
            default:
                if (games) _inRow["top"] = _now.Zone;
                if (line + 1 >= _lines.Count) return null;
                var below = _lines[line + 1];
                if (below[0].Zone == "card") return _now.Zone == "likes" ? below[^1] : below[0];
                return (_now.Key == "earned" || _now.Zone == "likes" ? below.FirstOrDefault(s => s.Zone == "health") : null) ?? InRow(Of(line + 1, below[0].Zone));
        }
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
