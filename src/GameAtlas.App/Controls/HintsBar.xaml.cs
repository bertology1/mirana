using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Bottom bar showing what the controller buttons do on the current screen (#19): button glyphs in the
/// controller's own colours and labels (Xbox letters or PlayStation shapes), labels in Inter 19/500. A label is
/// shown once even if two buttons are given it.
/// </summary>
public sealed partial class HintsBar : UserControl
{
    private (string Button, string Label)[] _hints = [];

    /// <summary>#237: every activity running now, by key, shared by every screen's bar. UI thread only.</summary>
    private static readonly Dictionary<string, ActivityItem> Activities = [];
    private static event Action? ActivitiesChanged;

    /// <summary>Shows or hides the library sync as an activity on the left of every hint bar. UI thread only.</summary>
    public static void SetSyncing(bool on) => SetActivity("sync", on ? new ActivityItem("sync", ActivityKind.Sync, "Syncing library…", "A few seconds", null) : null);

    /// <summary>Adds, changes or (with null) ends one activity. UI thread only.</summary>
    public static void SetActivity(string key, ActivityItem? item)
    {
        if (item is null ? !Activities.Remove(key) : Activities.TryGetValue(key, out var old) && old == item) return;
        if (item is not null) Activities[key] = item;
        ActivitiesChanged?.Invoke();
    }

    /// <summary>Replaces every activity whose key starts with <paramref name="prefix"/> (one source's, e.g. Steam's).</summary>
    public static void SetActivities(string prefix, IEnumerable<ActivityItem> items)
    {
        var next = items.ToDictionary(i => i.Key);
        var gone = Activities.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && !next.ContainsKey(k)).ToList();
        var changed = gone.Count > 0;
        foreach (var k in gone) Activities.Remove(k);
        foreach (var (k, v) in next)
        {
            if (Activities.TryGetValue(k, out var old) && old == v) continue;
            Activities[k] = v;
            changed = true;
        }
        if (changed) ActivitiesChanged?.Invoke();
    }

    public static IReadOnlyCollection<ActivityItem> Current => Activities.Values;

    private static bool _covered;
    private static event Action? CoveredChanged;

    /// <summary>
    /// #149: the bar has no fill, so while a drawer or Game options (each with its own hints) is open over a section,
    /// the section's prompts would show through under them. Sections' bars set <see cref="HidesWhenCovered"/>; while
    /// <see cref="SetCovered"/> is on, their prompts fade out and only the soft scrim stays.
    /// </summary>
    public static void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        CoveredChanged?.Invoke();
    }

    /// <summary>A section's own bar: its prompts hide while a drawer's hints are shown over it (#149).</summary>
    public bool HidesWhenCovered { get; set; }

    private void ApplyCovered()
    {
        var hide = HidesWhenCovered && _covered;
        Bar.Opacity = hide ? 0 : 1;
        Hints.IsHitTestVisible = !hide;
        AutomationProperties.SetAccessibilityView(Bar, hide ? Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw : Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content);
    }

    public HintsBar()
    {
        InitializeComponent();
        Loaded += (_, _) => { CoveredChanged -= ApplyCovered; CoveredChanged += ApplyCovered; ApplyCovered(); };
        Unloaded += (_, _) => CoveredChanged -= ApplyCovered;
        LeftText.FontFamily = TypeScale.UiFont;
        TypeScale.Tabular(LeftText);
        ControllerGlyphs.Changed += Render;
        ControllerGlyphs.ModeChanged += _ => CrossFade();
        TypeScale.Changed += Render;
        PageLayout.Changed += Render; // #472: the touch area is in screen px
        ActivityTitle.FontFamily = ActivityDetail.FontFamily = ActivityMoreText.FontFamily = TypeScale.UiFont;
        TypeScale.Tabular(ActivityDetail);
        ActivitiesChanged += ShowActivity;
        // #276: the icon's soft shadow, as on Home's tiles (a theme shadow lifted 16 px; static, no work per frame).
        ActivityFront.Shadow = new ThemeShadow();
        ActivityFront.Translation = new System.Numerics.Vector3(0, 0, 16);
        ActivityTrack.SizeChanged += (_, _) => { ActivityTrack.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, ActivityTrack.ActualWidth, ActivityTrack.ActualHeight) }; _sweepWidth = -1; ShowActivity(); };
        // #352: the value is shortened ("of 74 GB" goes) before it ends in "…"; the title is never cut.
        ActivityDetail.IsTextTrimmedChanged += ShortenValue;
        TickerDetail.IsTextTrimmedChanged += ShortenValue;
        Unloaded += (_, _) => StopSweep();
        SizeChanged += (_, e) => ActivityPanel.Width = Math.Round(Math.Clamp(e.NewSize.Width * 0.32, 280, 620));
        InitTicker();
        ShowActivity();
    }

    private string? _announced;

    /// <summary>#237: the most important activity, "+N" for the rest, and its bar; the left side is empty when idle.</summary>
    private void ShowActivity()
    {
        var (first, more) = ActivityBoard.Summary(Activities.Values);
        ActivityPanel.Visibility = first is null ? Visibility.Collapsed : Visibility.Visible;
        LeftText.Visibility = first is null ? Visibility.Visible : Visibility.Collapsed;
        // Announced when an activity starts or ends, not at every percent.
        var heading = first is null ? null : $"{first.Title}{(more is null ? "" : $", and {more[1..]} more")}";
        if (heading != _announced)
        {
            _announced = heading;
            AutomationProperties.SetName(ActivityPanel, heading ?? "");
        }
        ApplyTicker();
        if (first is null) return;
        var problem = first.Kind == ActivityKind.Problem;
        var amber = Color.FromArgb(255, 0xE8, 0xB9, 0x31);
        ActivityIcon.Glyph = first.Glyph ?? ActivityBoard.Glyph(first.Kind);
        ActivityIcon.Foreground = new SolidColorBrush(problem ? amber : Accent.Line);
        ShowActivityArt(first, ActivityBoard.Front(Activities.Values).Second, problem ? amber : Accent.Fill);
        ActivityTitle.Foreground = new SolidColorBrush(problem ? amber : Color.FromArgb(255, 0xF4, 0xF7, 0xFA));
        ActivityTitle.Text = first.Title;
        SetLineValue(ActivityDetail, first.Detail ?? "");
        ActivityDetail.Visibility = string.IsNullOrEmpty(first.Detail) ? Visibility.Collapsed : Visibility.Visible;
        ActivityMore.Visibility = more is null ? Visibility.Collapsed : Visibility.Visible;
        ActivityMoreText.Text = more ?? "";
        // #282: installs and updates always have a bar; with no figure yet it's the moving segment.
        var busy = first.Progress is null && first.Kind is ActivityKind.Install or ActivityKind.Update;
        ActivityTrack.Visibility = first.Progress is null && !busy ? Visibility.Collapsed : Visibility.Visible;
        ActivityFill.Width = first.Progress is { } p ? Math.Max(0, ActivityTrack.ActualWidth * p) : 0;
        if (busy) StartSweep(); else StopSweep();
    }

    /// <summary>#352: the line's value in full; <see cref="ShortenValue"/> swaps in the short form if it doesn't fit.</summary>
    private static void SetLineValue(TextBlock block, string value)
    {
        block.Tag = GameAtlas.Core.HomeInfo.TickerLine.Short(value);
        block.Text = value;
    }

    /// <summary>#352: a value that's cut loses its sizes first ("of 1 TB"); only then does it end in "…".</summary>
    private static void ShortenValue(TextBlock block, IsTextTrimmedChangedEventArgs _)
    {
        if (block.IsTextTrimmed && block.Tag is string shorter && shorter.Length < block.Text.Length) block.Text = shorter;
    }

    private Microsoft.UI.Xaml.Media.Animation.Storyboard? _sweep;
    private double _sweepWidth = -1;

    /// <summary>
    /// The moving segment: 96 px sliding across the track every 1.6 s, on the compositor (a render transform), and
    /// still with Reduce motion (it's shown at the start of the track instead).
    /// </summary>
    private void StartSweep()
    {
        ActivitySweep.Visibility = Visibility.Visible;
        var width = ActivityTrack.ActualWidth;
        if (Motion.Reduced || width <= 0) { _sweep?.Stop(); _sweep = null; ActivitySweepMove.X = 0; return; }
        if (_sweep is not null && width == _sweepWidth) return;
        _sweep?.Stop();
        _sweepWidth = width;
        var move = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = -ActivitySweep.Width,
            To = width,
            Duration = new Duration(TimeSpan.FromSeconds(1.6)),
            EasingFunction = new Microsoft.UI.Xaml.Media.Animation.SineEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseInOut },
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(move, ActivitySweepMove);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(move, "X");
        _sweep = new Microsoft.UI.Xaml.Media.Animation.Storyboard { RepeatBehavior = Microsoft.UI.Xaml.Media.Animation.RepeatBehavior.Forever };
        _sweep.Children.Add(move);
        _sweep.Begin();
    }

    private void StopSweep()
    {
        _sweep?.Stop();
        _sweep = null;
        _sweepWidth = -1;
        ActivitySweep.Visibility = Visibility.Collapsed;
    }

    /// <summary>#276: finds an activity's game (set by the main window), for its picture.</summary>
    public static Func<string, Game?>? FindGame { get; set; }

    private string? _artKey;

    /// <summary>
    /// #276: the game's icon (or square art, or its cover cropped from the top, or the store's logo on a dark tile)
    /// with a badge for the kind of activity, and the next game's icon behind it. Decoded once at 44 px (the loader
    /// caches it); nothing animates. Library sync and other activities without a game keep the plain icon.
    /// </summary>
    private void ShowActivityArt(ActivityItem first, ActivityItem? second, Color badge)
    {
        var game = first.GameId is { } id ? FindGame?.Invoke(id) : null;
        ActivityArt.Visibility = game is null ? Visibility.Collapsed : Visibility.Visible;
        ActivityIcon.Visibility = game is null ? Visibility.Visible : Visibility.Collapsed;
        if (game is null) { _artKey = null; return; }
        ActivityBadge.Background = new SolidColorBrush(badge);
        ActivityBadgeGlyph.Glyph = first.Kind == ActivityKind.Problem ? "\uE7BA" : ActivityBoard.Glyph(first.Kind);
        var next = second?.GameId is { } id2 ? FindGame?.Invoke(id2) : null;
        var key = $"{game.Id}|{game.Art.Icon}|{game.Art.Square}|{game.Art.Cover}|{next?.Id}";
        if (key == _artKey) return;
        _artKey = key;
        ActivityStoreMark.Source = StoreIcons.Mark(game.Store);
        _ = LoadPictureAsync(ActivityImage, game, key);
        // #352: the next in line is the "+N" on the line now, not an icon peeking out behind.
        ActivityPeek.Visibility = Visibility.Collapsed;
        ActivityPeekImage.Source = null;
    }

    private async Task LoadPictureAsync(Image target, Game game, string key)
    {
        target.Source = null;
        if (ActivityBoard.Picture(game.Art) is not { } picture) return; // the store's logo stays
        target.VerticalAlignment = picture.Crop ? VerticalAlignment.Top : VerticalAlignment.Center;
        var scale = PageLayout.Raster;
        var image = await ImageLoader.LoadAsync(picture.Source, (int)Math.Ceiling(32 * scale)); // #352: 32 px
        if (key == _artKey) target.Source = image;
    }

    public string Status
    {
        get => LeftText.Text;
        set => LeftText.Text = value;
    }

    /// <summary>
    /// #277: on Home the bottom fade is part of the backdrop (baked under the film grain), so the bar's own scrim is
    /// hidden there. Other pages keep it, in the page colour #0B0F14.
    /// </summary>
    public bool BackdropShades
    {
        set => Scrim.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The prompts, in order. A hint with no button ("") is shown as words alone (#307).</summary>
    public void SetHints(params (string Button, string Label)[] hints)
    {
        _hints = hints.Where(h => h.Label.Length > 0).DistinctBy(h => h.Label).ToArray();
        Render();
    }

    private void Render()
    {
        LeftText.FontSize = TypeScale.Scaled(16);
        Bar.MinHeight = Math.Round(GameAtlas.Core.Navigation.AppSidebar.Prompts * PageLayout.Scale * Math.Max(1, TypeScale.Factor * 0.9)); // #469
        Hints.Children.Clear();
        foreach (var (button, label) in _hints)
        {
            if (button.Length == 0)
            {
                // #307: words with no button, before the prompts ("Opens with Retroloft").
                var note = TypeScale.Text(label, TypeScale.HintToken);
                note.VerticalAlignment = VerticalAlignment.Center;
                note.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
                note.Margin = new Thickness(0, 0, 16, 0);
                Hints.Children.Add(note);
                continue;
            }
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            item.Children.Add(ButtonGlyph(button));
            var words = TypeScale.Text(label, TypeScale.HintToken);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.TextLineBounds = TextLineBounds.Tight; // #470: its capitals level with the mark's
            item.Children.Add(words);
            // #293: "Play, Enter" with keyboard and mouse; the controller's as before.
            AutomationProperties.SetName(item, ControllerGlyphs.Keyboard ? $"{label}, {ControllerGlyphs.Spoken(button)}" : $"{ControllerGlyphs.Spoken(button)}: {label}");
            // #472: the whole prompt can be pressed. On a small window it reaches up out of the bar, never over its height.
            var area = HintTouch.Wrap(button, label, item, Bar.MinHeight);
            area.Margin = new Thickness(0, Bar.MinHeight - area.Height, 0, 0);
            Hints.Children.Add(area);
        }
    }

    /// <summary>#293: when the glyph set changes, the hints come in over 120 ms (at once with Reduce motion).</summary>
    private void CrossFade()
    {
        if (!Motion.Allowed) return;
        try
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(Hints);
            var c = visual.Compositor;
            var fade = c.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, Motion.Ease(c));
            fade.Duration = TimeSpan.FromMilliseconds(120);
            visual.StartAnimation("Opacity", fade);
        }
        catch (Exception ex) { CrashLog.Write("Hint fade", ex); }
    }

    /// <summary>
    /// The glyph for a button in the set in use (#293, #362): the controller's, or with keyboard and mouse its keycap
    /// (plus the mouse button). One shared control, so every screen shows the same set.
    /// </summary>
    public static FrameworkElement ButtonGlyph(string button) => PadGlyph.Create(button);
}
