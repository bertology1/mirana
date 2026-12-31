using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #459: under Stage Left's details, one line for the latest update (or how far an install or update is), one for the
/// achievements, and the last seven days of play down to the sidebar's end. To be read only: nothing takes the
/// focus. What's kept shows at once; Steam is asked once the player has rested on a game. A line without data is left out.
/// </summary>
public sealed partial class HomeView
{
    private static readonly TimeSpan InfosRest = TimeSpan.FromMilliseconds(500), InfosWait = TimeSpan.FromSeconds(2);
    private static readonly Color InfoText = Color.FromArgb(255, 0xE3, 0xE8, 0xEE), InfoSoft = Color.FromArgb(255, 0xAE, 0xB9, 0xC6),
        InfoFaint = Color.FromArgb(255, 0x7D, 0x89, 0x99), InfoTrack = Color.FromArgb(255, 0x2A, 0x32, 0x42), InfoNought = Color.FromArgb(255, 0x3A, 0x43, 0x54);
    /// <summary>The outlines' heights without play. They stand for nothing, so they are the same for every game.</summary>
    private static readonly double[] Outlines = [44, 69, 56, 88, 62, 100, 75];

    private Game? _infosFor;
    private bool _infosWaited;
    private DispatcherQueueTimer? _infosRest, _infosWait;

    private void SetupInfos()
    {
        _infosRest = _dispatcher.CreateTimer();
        (_infosRest.Interval, _infosRest.IsRepeating) = (InfosRest, false);
        _infosRest.Tick += async (_, _) =>
        {
            if (_infosFor is not { } game || Visibility != Visibility.Visible) return;
            try { await Task.WhenAll(AskNewsAsync(game), AskAchievementsAsync(game)); }
            catch (Exception ex) { CrashLog.Write("Stage Left lines", ex); }
        };
        _infosWait = _dispatcher.CreateTimer();
        (_infosWait.Interval, _infosWait.IsRepeating) = (InfosWait, false);
        _infosWait.Tick += (_, _) => { _infosWaited = true; ShowInfos(); };
        GameTile.LiveChanged += id => { if (IsStage && _infosFor?.Id == id) BuildInfos(); };
    }

    private void UpdateInfos(Game? game)
    {
        _infosRest?.Stop();
        if (_infosFor?.Id != game?.Id || game is null) { _infosWaited = false; _infosWait?.Stop(); }
        _infosFor = IsStage ? game : null;
        BuildInfos();
        if (_infosFor is null) return;
        _infosRest?.Start();
        if (!_infosWaited) _infosWait?.Start();
    }

    private async Task AskNewsAsync(Game game)
    {
        if (SteamStore.AppId(game) is not { } app || !App.Services.News.Needs(app, DateTimeOffset.Now)) return;
        var before = App.Services.News.Kept(app)?.News;
        var news = await App.Services.News.GetAsync(app, DateTimeOffset.Now);
        if (_infosFor?.Id != game.Id) return; // the player moved on: never another game's
        _infosWaited = true;
        if (news != before) BuildInfos(); else ShowInfos();
    }

    private async Task AskAchievementsAsync(Game game)
    {
        if (await App.Services.Analytics.RefreshAchievementsAsync(game) && _infosFor?.Id == game.Id) BuildInfos();
    }

    /// <summary>What's below the first line would move when it comes, so it all waits a moment to know.</summary>
    private void ShowInfos() =>
        StageInfos.Opacity = _infosFor is { } g && (_infosWaited || Live(g) is not null || SteamStore.AppId(g) is not { } app || App.Services.News.Kept(app) is not null) ? 1 : 0;

    private static Game? Live(Game game) => GameTile.WithLiveProgress(game) is { Install: InstallState.Installing or InstallState.Updating } g ? g : null;

    private void BuildInfos()
    {
        StageInfos.Children.Clear();
        StageInfos.RowDefinitions.Clear();
        StageInfos.Visibility = _infosFor is null || !IsStage || _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_infosFor is not { } game || !IsStage) return;
        var spoken = new List<string>();
        void Add(FrameworkElement e, GridLength height)
        {
            StageInfos.RowDefinitions.Add(new RowDefinition { Height = height });
            Grid.SetRow(e, StageInfos.RowDefinitions.Count - 1);
            StageInfos.Children.Add(e);
        }

        if (Live(game) is { } live)
        {
            var (verb, percent) = (live.Install == InstallState.Installing ? "Installing" : "Updating", live.InstallProgress is { } p ? $"{Math.Round(p * 100)}%" : "");
            Add(InfoLine(live.Install == InstallState.Installing ? "\uE896" : "\uE895", InfoWords(verb, InfoText), InfoWords(percent, InfoText)), GridLength.Auto);
            spoken.Add($"{verb} {percent}".TrimEnd());
        }
        else if (SteamStore.AppId(game) is { } app && App.Services.News.Kept(app)?.News is { } news)
        {
            var age = UpdateNews.Age(news.At, DateTime.Now);
            Add(InfoLine("\uE895", InfoWords(news.Title, InfoText), InfoWords(age, InfoSoft)), GridLength.Auto);
            spoken.Add($"Latest update: {news.Title}, {age}");
        }
        if (App.Services.Analytics.KeptAchievements(game) is { Total: > 0 } all)
        {
            var thick = Math.Round(10 * _scale);
            var bar = new Grid { Height = thick, CornerRadius = new CornerRadius(thick / 2), Background = new SolidColorBrush(InfoTrack), VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(all.Unlocked, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(all.Total - all.Unlocked, GridUnitType.Star) });
            bar.Children.Add(new Border { Background = new SolidColorBrush(Accent.Fill), CornerRadius = new CornerRadius(thick / 2) });
            Add(InfoLine("\uE734", bar, InfoWords($"{all.Unlocked}/{all.Total}", InfoText)), GridLength.Auto);
            spoken.Add($"Achievements: {all.Unlocked} of {all.Total}");
        }
        Add(Week(game, spoken), new GridLength(1, GridUnitType.Star));
        AutomationProperties.SetName(StageInfos, string.Join(". ", spoken) + ".");
        ShowInfos();
        PlaceInfos();
    }

    private static double InfoSize => TypeScale.Scaled(TypeScale.Smallest);
    private static double InfoLineHeight => Math.Round(InfoSize * 1.6);

    /// <summary>#475: an icon, and the height of a line with one.</summary>
    private double InfoIcon => Math.Round(36 * _scale * Math.Max(1, TypeScale.Factor));
    private double InfoLineGap => Math.Round(StageGap * _scale);

    private static TextBlock InfoWords(string text, Color color)
    {
        var t = new TextBlock
        {
            Text = text, FontFamily = TypeScale.UiFont, FontSize = InfoSize, Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, TextLineBounds = TextLineBounds.Tight,
        };
        TypeScale.Tabular(t);
        AutomationProperties.SetAccessibilityView(t, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return t;
    }

    private FontIcon InfoGlyph(string glyph) => new()
    {
        Glyph = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = InfoIcon, Foreground = new SolidColorBrush(InfoSoft),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Grid InfoLine(string glyph, FrameworkElement wide, FrameworkElement end)
    {
        var line = new Grid { Height = InfoIcon, ColumnSpacing = Math.Round(16 * _scale), Margin = new Thickness(0, 0, 0, InfoLineGap) };
        foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) line.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        line.Children.Add(InfoGlyph(glyph));
        Grid.SetColumn(wide, 1);
        line.Children.Add(wide);
        Grid.SetColumn(end, 2);
        line.Children.Add(end);
        return line;
    }

    /// <summary>A bar for each day, today's in the full accent; without play dashed outlines, so they can't be taken for play, and one line why.</summary>
    private Grid Week(Game game, List<string> spoken)
    {
        IReadOnlyList<PlaySession> log;
        try { log = SessionSource(); }
        catch (Exception ex) { CrashLog.Write("Last 7 days", ex); log = []; }
        var days = PlayWeek.Days(game.Id, log, DateTime.Now);
        var most = days.Max(d => d.Minutes);
        var total = PlayWeek.Time(days.Sum(d => d.Minutes));
        var why = most == 0 ? PlayWeek.Why(game.PlaytimeMinutes, game.LastPlayed, DateTime.Now) : null;
        spoken.Add(why is null ? $"Last 7 days: {total}" : $"Last 7 days: {why}");

        var week = new Grid { Tag = "week" };
        week.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        week.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        week.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        week.Children.Add(InfoWords("Last 7 days", InfoSoft));
        if (why is null)
        {
            var sum = InfoWords(total, InfoText);
            sum.HorizontalAlignment = HorizontalAlignment.Right;
            week.Children.Add(sum);
        }
        else
        {
            var because = InfoWords(why, InfoText);
            because.Margin = new Thickness(0, Math.Round(20 * _scale), 0, 0);
            Grid.SetRow(because, 1);
            week.Children.Add(because);
        }

        // The tallest bar's hours stay clear of the heading above them.
        var chart = new Grid { Margin = new Thickness(0, Math.Round(WeekGap * _scale), 0, 0) };
        Grid.SetRow(chart, 2);
        var best = days.ToList().FindIndex(d => d.Minutes == most);
        for (var i = 0; i < days.Count; i++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var share = why is not null ? Outlines[i] : days[i].Minutes == 0 ? 0 : Math.Max(4, 100.0 * days[i].Minutes / most);
            var day = new Grid();
            Grid.SetColumn(day, i);
            day.RowDefinitions.Add(new RowDefinition { Height = new GridLength(why is null ? InfoLineHeight : Math.Round(12 * _scale)) });
            day.RowDefinitions.Add(new RowDefinition { Height = new GridLength(100 - share, GridUnitType.Star) });
            day.RowDefinitions.Add(new RowDefinition { Height = share > 0 ? new GridLength(share, GridUnitType.Star) : GridLength.Auto });
            day.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var width = Math.Round(42 * _scale);
            var round = Math.Round(6 * _scale);
            FrameworkElement bar = why is not null
                ? new Rectangle { Width = width, RadiusX = round, RadiusY = round, Stroke = new SolidColorBrush(PlaceholderColor), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 3, 2 } }
                : share > 0 ? new Border { Width = width, CornerRadius = new CornerRadius(round, round, 0, 0), Background = new SolidColorBrush(days[i].Today ? Accent.Fill : Accent.FillAt(0x99)) }
                : new Border { Width = width, Height = 2, Background = new SolidColorBrush(InfoNought) };
            Grid.SetRow(bar, 2);
            day.Children.Add(bar);
            if (why is null && i == best)
            {
                var top = InfoWords(PlayWeek.Time(most), InfoText);
                (top.HorizontalAlignment, top.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom);
                (top.TextTrimming, top.Margin) = (TextTrimming.None, new Thickness(-40, 0, -40, Math.Round(12 * _scale)));
                day.Children.Add(top);
            }
            var letter = InfoWords(days[i].Letter, why is not null ? InfoFaint : days[i].Today ? InfoText : InfoSoft);
            (letter.HorizontalAlignment, letter.Margin) = (HorizontalAlignment.Center, new Thickness(0, Math.Round(14 * _scale), 0, 0));
            Grid.SetRow(letter, 3);
            day.Children.Add(letter);
            chart.Children.Add(day);
        }
        week.Children.Add(chart);
        return week;
    }

    private double InfosGap => InfoLineGap;
    /// <summary>From "Last 7 days" to the chart under it, in design px.</summary>
    private const double WeekGap = 24;
    private double WeekLeast => Math.Round(InfoSize * 4 + (64 + WeekGap) * _scale);
    private double LinesHeight => StageInfos.Children.Count(c => c is not Grid { Tag: "week" }) * (InfoIcon + InfoLineGap);
    /// <summary>What the details leave free for the lines and the week, counting both lines so nothing moves when one comes.</summary>
    private double InfosLeast => InfosGap + 2 * (InfoIcon + InfoLineGap) + WeekLeast;

    /// <summary>The week takes the height that's left. Without room for it only the lines show, and without room for those nothing: never over the details.</summary>
    private void PlaceInfos()
    {
        if (!IsStage || StageInfos.Visibility != Visibility.Visible) return;
        var room = PageLayout.SidebarBottom - PageLayout.SidebarFirst - DetailsPanel.ActualHeight - InfosGap;
        var lines = LinesHeight;
        foreach (var c in StageInfos.Children)
            c.Visibility = room >= lines + (c is Grid { Tag: "week" } ? WeekLeast : 0) ? Visibility.Visible : Visibility.Collapsed;
        StageInfos.Width = PageLayout.StageInfo;
        StageInfos.Height = Math.Max(0, room);
        StageInfos.Margin = new Thickness(PageLayout.Left, 0, 0, Math.Round(Root.ActualHeight - PageLayout.SidebarBottom)) /* level with the sidebar's end */;
    }
}
