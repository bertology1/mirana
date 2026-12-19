using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #284: "Your sessions" under the chips, in place of the synopsis: the last session, the totals, a chart of the last
/// seven sessions and a caption. It plays once per focus, after the 120 ms dwell, and only when the selection had been
/// still for 250 ms before it moved: holding the D-pad shows the final values with no animation, and so does the game
/// the hold stops on. Reduce motion shows the final state. The bars grow as composition scale, never layout.
/// </summary>
public sealed partial class HomeView
{
    private static readonly TimeSpan SessionsRest = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan CountUp = TimeSpan.FromMilliseconds(500);
    private static readonly Color BarColor = Color.FromArgb(255, 0x3A, 0x42, 0x52);
    private static readonly Color PlaceholderColor = Color.FromArgb(255, 0x4A, 0x52, 0x62);
    private static readonly Color CaptionColor = Color.FromArgb(255, 0x9A, 0xA4, 0xB2);

    private readonly Stopwatch _sinceMove = Stopwatch.StartNew();
    private readonly Stopwatch _countClock = new();
    private readonly Dictionary<string, string?> _installLines = [];
    private DispatcherQueueTimer? _sessionsDwell;
    private DispatcherQueueTimer? _countTimer;
    private SessionsSummary? _sessions;
    private string? _sessionsFor;
    private string? _sessionsAnimatedFor;
    private TextBlock? _headline, _totals;
    private readonly List<FrameworkElement> _barViews = [];
    private FrameworkElement? _glow;
    private TextBlock? _caption;
    /// <summary>#342: the seven-session bars; left out before the description when Home is short.</summary>
    private FrameworkElement? _chart;

    /// <summary>The play log Home reads; the demo replaces it with its made-up sessions.</summary>
    internal Func<IReadOnlyList<PlaySession>> SessionSource { get; set; } = () => App.Services.Analytics.Sessions.All;

    /// <summary>
    /// The selection moved (or the same game was drawn again). Animates only a fresh focus after a rest; anything else
    /// shows the final state at once.
    /// </summary>
    private void UpdateSessions(Game? game)
    {
        var rested = _sinceMove.Elapsed >= SessionsRest;
        var moved = game?.Id != _sessionsFor;
        if (moved) _sinceMove.Restart();
        _sessionsFor = game?.Id;
        _sessionsDwell?.Stop();
        _countTimer?.Stop();

        _sessions = game is null ? null : Summary(game);
        BuildSessions();
        if (_sessions is null || game is null) return;

        var animate = moved && rested && Motion.Allowed && _sessionsAnimatedFor != game.Id;
        if (!animate)
        {
            if (moved) _sessionsAnimatedFor = game.Id;
            ShowFinal();
            return;
        }
        ShowStart();
        _sessionsDwell ??= CreateDwell();
        _sessionsDwell.Start();
    }

    private DispatcherQueueTimer CreateDwell()
    {
        var t = _dispatcher.CreateTimer();
        t.Interval = Motion.HeroDwell;
        t.IsRepeating = false;
        t.Tick += (_, _) =>
        {
            if (Selected?.Id is not { } id || id != _sessionsFor) return;
            _sessionsAnimatedFor = id;
            PlaySessions();
        };
        return t;
    }

    private SessionsSummary? Summary(Game game)
    {
        IReadOnlyList<PlaySession> log;
        try { log = SessionSource(); }
        catch (Exception ex) { CrashLog.Write("Home sessions", ex); log = []; }
        var line = game.IsInstalled ? InstallLineFor(game) : null;
        return YourSessions.For(game.Id, log, game.PlaytimeMinutes, game.LastPlayed, game.IsInstalled, DateTime.Now, line);
    }

    /// <summary>
    /// "Installed 3 days ago · 38.4 GB on Internal SSD" for a game never played: measured once per game in the
    /// background (10 s at most), then the panel is drawn again in its final state.
    /// </summary>
    private string? InstallLineFor(Game game)
    {
        if (_installLines.TryGetValue(game.Id, out var known)) return known;
        _installLines[game.Id] = null;
        var dir = game.InstallDir;
        if (string.IsNullOrEmpty(dir)) return null;
        _ = Task.Run(() =>
        {
            if (!Directory.Exists(dir)) return null;
            DateTimeOffset? at = null;
            try { at = Directory.GetCreationTime(dir); } catch (Exception) { }
            long? bytes = null;
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try { bytes = GameManage.FolderSize(dir, cts.Token); } catch (Exception) { }
            }
            string? drive = null;
            try
            {
                var root = System.IO.Path.GetPathRoot(dir);
                if (!string.IsNullOrEmpty(root))
                {
                    var info = new DriveInfo(root);
                    drive = string.IsNullOrWhiteSpace(info.VolumeLabel) ? root.TrimEnd('\\', '/') : info.VolumeLabel;
                }
            }
            catch (Exception) { }
            return YourSessions.InstallLine(at, bytes, drive, DateTime.Now);
        }).ContinueWith(t => _dispatcher.TryEnqueue(() =>
        {
            var line = t.IsCompletedSuccessfully ? t.Result : null;
            _installLines[game.Id] = line;
            if (line is null || Selected?.Id != game.Id) return;
            _sessions = Summary(game);
            _sessionsDwell?.Stop();
            _countTimer?.Stop();
            BuildSessions();
            ShowFinal();
        }));
        return null;
    }

    /// <summary>Builds the block for <see cref="_sessions"/>; hidden when there's nothing to show.</summary>
    private void BuildSessions()
    {
        SessionsBlock.Children.Clear();
        _barViews.Clear();
        _glow = null;
        _headline = _totals = _caption = null;
        _chart = null;
        if (_sessions is not { } s)
        {
            SessionsBlock.Visibility = Visibility.Collapsed;
            return;
        }
        SessionsBlock.Visibility = Visibility.Visible;
        SessionsBlock.Spacing = Math.Round(6 * _scale);
        var store = Selected?.Store;

        _headline = Line(TypeScale.Scaled(21), FontWeights.SemiBold, ChipText);
        SessionsBlock.Children.Add(WithMark(_headline, s.StoreMark ? store : null));
        if (s.Totals is not null)
        {
            _totals = Line(TypeScale.Scaled(18), FontWeights.Normal, DescriptionColor);
            SessionsBlock.Children.Add(WithMark(_totals, s.StoreMark ? store : null));
        }

        // The chart: seven columns, bars from the bottom. Real bars are relative to the longest (6 px at least); the
        // newest is the accent with a soft glow. Dashed placeholders fill the rest and never animate.
        var height = Math.Round(56 * _scale);
        var width = Math.Round(22 * _scale);
        var chart = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Math.Round(8 * _scale),
            Height = height,
            Margin = new Thickness(0, Math.Round(8 * _scale), 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        for (var i = 0; i < s.Bars.Count; i++)
        {
            var newest = i == s.Bars.Count - 1;
            var h = Math.Max(Math.Round(6 * _scale), Math.Round(height * s.Bars[i]));
            var cell = new Grid { Width = width, Height = height };
            if (newest)
            {
                var glow = new Border
                {
                    Width = width + Math.Round(10 * _scale),
                    Height = h + Math.Round(10 * _scale),
                    Margin = new Thickness(-Math.Round(5 * _scale), 0, -Math.Round(5 * _scale), -Math.Round(5 * _scale)),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(Math.Round(8 * _scale)),
                    Background = new SolidColorBrush(Accent.FillAt(0x40)),
                    IsHitTestVisible = false,
                };
                cell.Children.Add(glow);
                _glow = glow;
            }
            var bar = new Border
            {
                Width = width,
                Height = h,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(Math.Round(4 * _scale)),
                Background = new SolidColorBrush(newest ? Accent.Fill : BarColor),
            };
            cell.Children.Add(bar);
            chart.Children.Add(cell);
            _barViews.Add(bar);
        }
        for (var i = 0; i < s.Placeholders; i++)
        {
            chart.Children.Add(new Rectangle
            {
                Width = width,
                Height = Math.Round(28 * _scale),
                VerticalAlignment = VerticalAlignment.Bottom,
                RadiusX = Math.Round(4 * _scale),
                RadiusY = Math.Round(4 * _scale),
                Stroke = new SolidColorBrush(PlaceholderColor),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 3, 2 },
            });
        }
        SessionsBlock.Children.Add(chart);
        _chart = chart;

        _caption = Line(TypeScale.Scaled(15), FontWeights.Normal, CaptionColor);
        _caption.Text = s.Caption;
        SessionsBlock.Children.Add(_caption);

        var name = s.Headline.Final + (s.StoreMark ? $" {store}" : "");
        if (s.Totals is { } t) name += ". " + t.Final + (s.StoreMark ? $" {store}" : "");
        AutomationProperties.SetName(SessionsBlock, $"Your sessions. {name}. {s.Caption}.");
    }

    private TextBlock Line(double size, Windows.UI.Text.FontWeight weight, Color color)
    {
        var t = new TextBlock
        {
            FontFamily = TypeScale.UiFont,
            FontSize = size,
            FontWeight = weight,
            Foreground = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        TypeScale.Tabular(t);
        AutomationProperties.SetAccessibilityView(t, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return t;
    }

    /// <summary>A line followed by the store's logo when it ends with "on" (stores are shown by logo, never by name).</summary>
    private FrameworkElement WithMark(TextBlock line, StoreId? store)
    {
        if (store is not { } id) return line;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Math.Round(8 * _scale) };
        row.Children.Add(line);
        var logo = StoreIcons.Logo(id, Math.Round(line.FontSize * 1.15));
        logo.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(logo);
        return row;
    }

    private IEnumerable<UIElement> Lines()
    {
        // The rows that hold the headline and totals (with their logos), so a logo fades with its text.
        if (SessionsBlock.Children.Count > 0) yield return SessionsBlock.Children[0];
        if (_totals is not null && SessionsBlock.Children.Count > 1) yield return SessionsBlock.Children[1];
    }

    /// <summary>The final state. The elements are new each time the block is built, so nothing needs undoing.</summary>
    private void ShowFinal()
    {
        if (_sessions is not { } s) return;
        if (_headline is not null) _headline.Text = s.Headline.Final;
        if (_totals is not null && s.Totals is { } t) _totals.Text = t.Final;
    }

    /// <summary>What shows during the 120 ms dwell: the numbers at 0, the lines hidden, the bars flat.</summary>
    private void ShowStart()
    {
        if (_sessions is not { } s) return;
        if (_headline is not null) _headline.Text = s.Headline.Render(0);
        if (_totals is not null && s.Totals is { } t) _totals.Text = t.Render(0);
        try
        {
            foreach (var e in Lines()) ElementCompositionPreview.GetElementVisual(e).Opacity = 0;
            foreach (var b in _barViews)
            {
                var v = ElementCompositionPreview.GetElementVisual(b);
                v.CenterPoint = new Vector3((float)(b.Width / 2), (float)b.Height, 0);
                v.Scale = new Vector3(1, 0, 1);
            }
            if (_glow is not null) ElementCompositionPreview.GetElementVisual(_glow).Opacity = 0;
            if (_caption is not null) ElementCompositionPreview.GetElementVisual(_caption).Opacity = 0;
        }
        catch (Exception ex) { CrashLog.Write("Home sessions", ex); }
    }

    /// <summary>
    /// 0 ms: the headline rises 6 px and fades in (250 ms) while its numbers count up (500 ms, ease-out); 80 ms: the
    /// totals do the same; 300 ms: the bars grow from the bottom, 450 ms each, 50 ms apart; then the glow and caption.
    /// </summary>
    private void PlaySessions()
    {
        if (_sessions is null) return;
        try
        {
            var lines = Lines().ToList();
            for (var i = 0; i < lines.Count; i++) FadeUp(lines[i], TimeSpan.FromMilliseconds(80 * i));
            for (var i = 0; i < _barViews.Count; i++)
            {
                var v = ElementCompositionPreview.GetElementVisual(_barViews[i]);
                var c = v.Compositor;
                var grow = c.CreateVector3KeyFrameAnimation();
                grow.InsertKeyFrame(0, new Vector3(1, 0, 1));
                grow.InsertKeyFrame(1, Vector3.One, Motion.Ease(c));
                grow.Duration = TimeSpan.FromMilliseconds(450);
                grow.DelayTime = TimeSpan.FromMilliseconds(300 + 50 * i);
                grow.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                v.StartAnimation("Scale", grow);
            }
            var last = TimeSpan.FromMilliseconds(300 + 50 * Math.Max(0, _barViews.Count - 1) + 250);
            if (_glow is not null) Fade(_glow, last);
            if (_caption is not null) Fade(_caption, _barViews.Count == 0 ? TimeSpan.FromMilliseconds(300) : last);
        }
        catch (Exception ex) { CrashLog.Write("Home sessions", ex); ShowFinal(); return; }
        _countClock.Restart();
        _countTimer ??= CreateCountTimer();
        _countTimer.Start();
    }

    private DispatcherQueueTimer CreateCountTimer()
    {
        var t = _dispatcher.CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(16);
        t.IsRepeating = true;
        t.Tick += (_, _) =>
        {
            if (_sessions is not { } s) { t.Stop(); return; }
            var ms = _countClock.Elapsed.TotalMilliseconds;
            if (_headline is not null) _headline.Text = s.Headline.Render(EaseOut(ms / CountUp.TotalMilliseconds));
            if (_totals is not null && s.Totals is { } line) _totals.Text = line.Render(EaseOut((ms - 80) / CountUp.TotalMilliseconds));
            if (ms >= CountUp.TotalMilliseconds + 80) t.Stop();
        };
        return t;
    }

    private static double EaseOut(double x)
    {
        var p = Math.Clamp(x, 0, 1);
        return 1 - Math.Pow(1 - p, 3);
    }

    private static void FadeUp(UIElement e, TimeSpan delay)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        var rise = c.CreateVector3KeyFrameAnimation();
        rise.InsertKeyFrame(0, new Vector3(0, 6, 0));
        rise.InsertKeyFrame(1, Vector3.Zero, Motion.Ease(c));
        rise.Duration = TimeSpan.FromMilliseconds(250);
        rise.DelayTime = delay;
        rise.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        v.StartAnimation("Translation", rise);
        Fade(e, delay);
    }

    private static void Fade(UIElement e, TimeSpan delay)
    {
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, Motion.Ease(c));
        fade.Duration = TimeSpan.FromMilliseconds(250);
        fade.DelayTime = delay;
        fade.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        v.StartAnimation("Opacity", fade);
    }
}
