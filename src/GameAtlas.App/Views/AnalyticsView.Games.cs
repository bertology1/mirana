using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;
using Colors = Microsoft.UI.Colors;
using GameAtlas.App.Controls;

namespace GameAtlas.App.Views;

/// <summary>Analytics › Games (#77): status filters, one row per game, and the focused game's details on the right.</summary>
public sealed partial class AnalyticsView
{
    private static readonly PlayStatus?[] Filters =
        [null, PlayStatus.Playing, PlayStatus.NotStarted, PlayStatus.Beaten, PlayStatus.Completed, PlayStatus.Abandoned, PlayStatus.NotTracked];

    private int _chip;
    private int _gameIndex;
    private bool _inChips;
    private string? _focusGameId;
    private ScrollViewer? _gamesScroller;

    private IReadOnlyList<GameProgress> Shown =>
        Filters[_chip] is { } f ? _progress.Where(p => p.Status == f).ToList() : _progress
            .OrderBy(p => p.Status switch { PlayStatus.Playing => 0, PlayStatus.Beaten => 1, PlayStatus.Completed => 2, PlayStatus.NotStarted => 4, PlayStatus.NotTracked => 5, _ => 3 })
            .ThenByDescending(p => p.Minutes).ToList();

    private GameProgress? FocusedProgress() => Shown.ElementAtOrDefault(_gameIndex);

    private void FocusGame(string id)
    {
        _chip = 0;
        _focusGameId = id;
    }

    private static Color StatusColor(PlayStatus s) => s switch
    {
        PlayStatus.Beaten => Amber,
        PlayStatus.Completed => Green,
        PlayStatus.Playing => Blue,
        PlayStatus.Abandoned => Purple,
        _ => Color.FromArgb(255, 0x8A, 0x95, 0xA3),
    };

    private UIElement BuildGames()
    {
        var shown = Shown;
        if (_focusGameId is { } id)
        {
            _gameIndex = Math.Max(0, shown.ToList().FindIndex(p => p.GameId == id));
            _focusGameId = null;
        }
        _gameIndex = Math.Clamp(_gameIndex, 0, Math.Max(0, shown.Count - 1));

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 24) };
        for (var i = 0; i < Filters.Length; i++)
        {
            var f = Filters[i];
            var count = f is null ? _progress.Count : _progress.Count(p => p.Status == f);
            var on = i == _chip;
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var name = Plain(f?.Display() ?? "All", 18, semibold: true);
            name.Foreground = new SolidColorBrush(on ? Color.FromArgb(255, 0x0B, 0x0E, 0x13) : TypeScale.Primary);
            label.Children.Add(name);
            var n = Plain($"{count}", 18);
            n.Foreground = new SolidColorBrush(on ? Color.FromArgb(255, 0x3A, 0x44, 0x50) : TypeScale.OverlineColor);
            label.Children.Add(n);
            var chip = new Border
            {
                Child = label, Padding = new Thickness(16, 8, 16, 9), CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(on ? Color.FromArgb(255, 0xF4, 0xF7, 0xFA) : Color.FromArgb(255, 0x1C, 0x22, 0x2C)),
                BorderBrush = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(on && _inChips ? 3 : 0),
            };
            var index = i;
            chip.Tapped += (_, _) => { _chip = index; _gameIndex = 0; Render(); };
            AutomationProperties.SetName(chip, $"{f?.Display() ?? "All"}, {count}");
            chips.Children.Add(chip);
        }

        var rows = new StackPanel { Spacing = 12 };
        for (var i = 0; i < shown.Count; i++) rows.Children.Add(GameRow(shown[i], i == _gameIndex && !_inChips));
        if (shown.Count == 0) rows.Children.Add(Muted("No games here yet."));
        _gamesScroller = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Padding = new Thickness(3) };
        EdgeFade.Attach(_gamesScroller); // soft edges instead of hard cuts (#108)

        // #153: the list spans three columns of the page grid and the focused game's details the fourth.
        var body = PageGrid(0);
        body.VerticalAlignment = VerticalAlignment.Stretch;
        Place(body, _gamesScroller, 0, span: 3);
        if (shown.ElementAtOrDefault(_gameIndex) is { } focused) Place(body, GameDetail(focused), 3);

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(chips);
        Grid.SetRow(body, 1);
        page.Children.Add(body);
        if (rows.Children.ElementAtOrDefault(_gameIndex) is FrameworkElement target)
            target.Loaded += (_, _) => target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = false });
        return page;
    }

    private Game? GameFor(string id) => _input?.Games.FirstOrDefault(g => g.Id == id);

    /// <summary>
    /// One game (#77). Flat like the For You cards (#153): #141A22, a faint 1 px edge, 14 px corners. Focused: a
    /// slightly lighter fill and a 3 px white ring drawn over the edge, so the row's content never moves.
    /// </summary>
    private FrameworkElement GameRow(GameProgress p, bool focused)
    {
        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        grid.Children.Add(Cover(GameFor(p.GameId), 52, 76));

        var titleStack = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var title = Plain(p.Title, 21, semibold: true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        titleStack.Children.Add(title);
        var badgeText = new TextBlock { Text = p.Status.Display(), FontSize = TypeScale.Scaled(14), FontWeight = FontWeights.SemiBold, FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0E, 0x13)) };
        titleStack.Children.Add(new Border { Child = badgeText, Padding = new Thickness(8, 2, 8, 3), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(StatusColor(p.Status)), HorizontalAlignment = HorizontalAlignment.Left });
        Grid.SetColumn(titleStack, 1);
        grid.Children.Add(titleStack);

        // Middle: what's next, with a bar or ending dots; detail text on the right of it.
        var middle = new Grid { VerticalAlignment = VerticalAlignment.Center, RowSpacing = 10 };
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var (text, detail) = RowText(p);
        middle.Children.Add(Plain(text, 19));
        var side = Muted(detail, 17);
        side.HorizontalAlignment = HorizontalAlignment.Right;
        side.TextWrapping = TextWrapping.NoWrap;
        middle.Children.Add(side);
        UIElement? progress = p switch
        {
            { Status: PlayStatus.NotTracked } => null,
            { EndingsFound: > 0, EndingsTotal: > 0 } => Dots(p.EndingsFound, p.EndingsTotal),
            { ToFirstEnding: { } f } => Bar(f, p.Estimated ? Color.FromArgb(255, 0x8A, 0x95, 0xA3) : Amber),
            { Status: PlayStatus.NotStarted } => Bar(0, Amber),
            _ => null,
        };
        if (progress is FrameworkElement pe)
        {
            Grid.SetRow(pe, 1);
            middle.Children.Add(pe);
        }
        Grid.SetColumn(middle, 2);
        grid.Children.Add(middle);

        var completion = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        var cl = Muted("Completion", 16);
        cl.HorizontalAlignment = HorizontalAlignment.Right;
        completion.Children.Add(cl);
        var cv = Big(p.Status == PlayStatus.NotTracked ? "—" : p.Completion is { } c ? $"{Math.Round(c * 100):0}%" : p.Status == PlayStatus.NotStarted ? "0%" : "—", 24, TypeScale.Primary);
        cv.HorizontalAlignment = HorizontalAlignment.Right;
        completion.Children.Add(cv);
        Grid.SetColumn(completion, 3);
        grid.Children.Add(completion);

        var row = new Grid();
        row.Children.Add(new Border
        {
            Child = grid, Padding = new Thickness(18, 14, 22, 14), CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(focused ? Color.FromArgb(255, 0x1B, 0x26, 0x33) : GridCardFill),
            BorderBrush = new SolidColorBrush(GridCardLine), BorderThickness = new Thickness(1),
        });
        if (focused)
            row.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(14), BorderBrush = new SolidColorBrush(Colors.White),
                BorderThickness = new Thickness(3), IsHitTestVisible = false,
            });
        AutomationProperties.SetName(row, $"{p.Title}, {p.Status.Display()}, {text}");
        return row;
    }

    /// <summary>The row's main line and the grey detail beside it (#77).</summary>
    private static (string Text, string Detail) RowText(GameProgress p) => p switch
    {
        { Status: PlayStatus.NotTracked } => ("Multiplayer only, not counted", "X › Track anyway"),
        { Status: PlayStatus.Completed, EndingsTotal: > 1 } => ($"All {p.EndingsTotal} endings · every achievement", "100%"),
        { Status: PlayStatus.Completed } => ("Every achievement", "100%"),
        { EndingsFound: > 0, EndingsTotal: > 1 } => ($"Ending {p.EndingsFound} of {p.EndingsTotal}", "Beaten when an ending unlocked"),
        { EndingsFound: > 0 } => ("Reached the ending", "Beaten when an ending unlocked"),
        { Status: PlayStatus.NotStarted } => ("Not started yet", ""),
        { ToFirstEnding: { } f, Chapter: { } c, Chapters: { } n } => ($"{Math.Round(f * 100):0}% to the first ending", $"Chapter {c} of {n}"),
        { ToFirstEnding: { } f, Estimated: true } => ($"{Math.Round(f * 100):0}% to the first ending", "Estimated from play time"),
        { Status: PlayStatus.Abandoned } => ("Set aside", Hours(p.Minutes / 60.0) + " played"),
        _ => (p.Minutes > 0 ? $"{Hours(p.Minutes / 60.0)} played" : "Playing", p.AchievementsTotal > 0 ? $"{p.AchievementsUnlocked} of {p.AchievementsTotal} achievements" : ""),
    };

    private static StackPanel Dots(int found, int total)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        for (var i = 0; i < total; i++)
            sp.Children.Add(new Ellipse { Width = 13, Height = 13, Fill = new SolidColorBrush(i < found ? Amber : Track) });
        return sp;
    }

    private FrameworkElement GameDetail(GameProgress p)
    {
        var game = GameFor(p.GameId);
        var sp = new StackPanel { Spacing = 10 };
        var t = Heading(p.Title);
        t.TextWrapping = TextWrapping.WrapWholeWords;
        sp.Children.Add(t);
        sp.Children.Add(Muted($"{p.Status.Display()} · {Hours(p.Minutes / 60.0)}"));
        string big, under, explain;
        if (p.EndingsFound > 0)
        {
            big = p.EndingsTotal > 1 ? $"{p.EndingsFound} of {p.EndingsTotal}" : "Beaten";
            under = p.EndingsTotal > 1 ? "endings found" : "reached the ending";
            explain = "Beaten is set automatically when an ending achievement unlocks. Completed is kept for 100% of achievements.";
        }
        else if (p.ToFirstEnding is { } f)
        {
            big = $"{Math.Round(f * 100):0}%";
            under = p.Estimated ? "to the first ending · Estimated" : "to the first ending";
            explain = p.Chapter is { } c
                ? $"From chapter achievements: Chapter {c} of {p.Chapters}. Uses play time against the main-story length only when a game has no chapter achievements, and then says \"Estimated\"."
                : "Estimated from your play time against the main story's length, because this game has no chapter achievements in the curated list.";
        }
        else
        {
            big = p.Completion is { } c ? $"{Math.Round(c * 100):0}%" : "—";
            under = p.Completion is null ? "no achievement data yet" : "completion";
            explain = "Progress to the first ending needs this game in the curated list (chapter or ending achievements). Until then, Completion is the share of achievements.";
        }
        sp.Children.Add(Big(big, 72, p.EndingsFound > 0 ? Amber : p.Estimated ? TypeScale.Primary : Amber));
        sp.Children.Add(Plain(under, 20));
        sp.Children.Add(Muted(explain, 16));
        var facts = new Grid { RowSpacing = 10, Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(0, 16, 0, 0), BorderBrush = new SolidColorBrush(CardLine), BorderThickness = new Thickness(0, 1, 0, 0) };
        facts.ColumnDefinitions.Add(new ColumnDefinition());
        facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lines = new List<(string, string, Color?)>
        {
            ("Completion", p.AchievementsTotal > 0 ? $"{Math.Round(p.Completion!.Value * 100):0}% · {p.AchievementsUnlocked} of {p.AchievementsTotal} achievements" : "—", null),
            ("Endings", p.EndingsTotal > 0 ? $"{p.EndingsFound} of {p.EndingsTotal}" : "—", null),
        };
        if (game is not null && AnalyticsCalculator.SessionsLeft(game, _input!) is { } left)
            lines.Add(("On battery", $"~{left} {(left == 1 ? "session" : "sessions")} left", Blue));
        for (var i = 0; i < lines.Count; i++)
        {
            facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = Plain(lines[i].Item1, 18);
            k.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
            var v = Plain(lines[i].Item2, 18, semibold: true);
            v.HorizontalAlignment = HorizontalAlignment.Right;
            if (lines[i].Item3 is { } vc) v.Foreground = new SolidColorBrush(vc);
            Grid.SetRow(k, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            facts.Children.Add(k);
            facts.Children.Add(v);
        }
        sp.Children.Add(facts);
        if (lines.Count > 2) sp.Children.Add(Muted("Sessions left: battery now ÷ this game's drain × your usual session length.", 15));
        var card = Card(sp);
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    private void GamesAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var shown = Shown;
        if (_inChips)
        {
            switch (action)
            {
                case GameAction.Left when _chip == 0: SidebarFocus.Request(); break; // #382
                case GameAction.Left or GameAction.Right:
                    var next = Math.Clamp(_chip + (action == GameAction.Right ? 1 : -1), 0, Filters.Length - 1);
                    sounds.Play(next == _chip ? UiSound.Bump : UiSound.Move);
                    _chip = next;
                    _gameIndex = 0;
                    Render();
                    break;
                case GameAction.Down or GameAction.A:
                    sounds.Play(UiSound.Move);
                    _inChips = false;
                    Render();
                    break;
                case GameAction.Up: sounds.Play(UiSound.Bump); break;
            }
            return;
        }
        switch (action)
        {
            case GameAction.Up:
                sounds.Play(UiSound.Move);
                if (_gameIndex == 0) _inChips = true; else _gameIndex--;
                Render();
                break;
            case GameAction.Down:
                if (_gameIndex + 1 >= shown.Count) { sounds.Play(UiSound.Bump); break; }
                sounds.Play(UiSound.Move);
                _gameIndex++;
                Render();
                break;
            case GameAction.A when FocusedProgress() is { } p && GameFor(p.GameId) is { } g:
                LaunchRequested?.Invoke(g);
                break;
            case GameAction.Y when FocusedProgress() is { } p && GameFor(p.GameId) is { } g:
                ShareGame(g);
                break;
            case GameAction.X when FocusedProgress() is { } p:
                SetStatus(p);
                break;
            case GameAction.Left: SidebarFocus.Request(); break; // #382
            case GameAction.Right: sounds.Play(UiSound.Bump); break;
        }
    }

    /// <summary>
    /// X: Track anyway for a multiplayer-only game; otherwise cycle the status you set yourself: Abandoned, Playing,
    /// Not started, then back to automatic. Beaten and Completed come from achievements.
    /// </summary>
    private void SetStatus(GameProgress p)
    {
        App.Services.Sounds.Play(UiSound.Confirm);
        _focusGameId = p.GameId;
        if (p.Status == PlayStatus.NotTracked)
        {
            SettingsChange?.Invoke(s => s with { TrackAnyway = [.. s.TrackAnyway.Append(p.GameId).Distinct()] }, $"{p.Title} is tracked now");
            return;
        }
        var has = _input!.StatusOverrides.TryGetValue(p.GameId, out var current);
        PlayStatus? next = !has ? PlayStatus.Abandoned : current switch
        {
            PlayStatus.Abandoned => PlayStatus.Playing,
            PlayStatus.Playing => PlayStatus.NotStarted,
            _ => (PlayStatus?)null,
        };
        SettingsChange?.Invoke(s =>
        {
            var map = new Dictionary<string, PlayStatus>(s.StatusOverrides);
            if (next is { } n) map[p.GameId] = n; else map.Remove(p.GameId);
            var track = p.MultiplayerOnly && next is null ? s.TrackAnyway.Where(x => x != p.GameId).ToList() : s.TrackAnyway;
            return s with { StatusOverrides = map, TrackAnyway = track };
        }, next is { } st ? $"{p.Title}: {st.Display()}" : $"{p.Title}: status set automatically again");
    }
}
