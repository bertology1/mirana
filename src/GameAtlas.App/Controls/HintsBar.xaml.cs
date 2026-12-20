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
/// Bottom bar showing what the controller buttons do on the current screen (#19): 30 px button glyphs in the
/// controller's own colours and labels (Xbox letters or PlayStation shapes), labels in Inter 19/500. A label is
/// shown once even if two buttons are given it.
/// </summary>
public sealed partial class HintsBar : UserControl
{
    private (string Button, string Label)[] _hints = [];

    /// <summary>Library sync progress (#64), shared by every screen's hint bar. Null when no sync is running.</summary>
    public sealed record SyncState(string? Game, int Done, int Total);

    /// <summary>#237: every activity running now, by key, shared by every screen's bar. UI thread only.</summary>
    private static readonly Dictionary<string, ActivityItem> Activities = [];
    private static event Action? ActivitiesChanged;

    /// <summary>Shows (or, with null, hides) the library sync as an activity on the left of every hint bar. UI thread only.</summary>
    public static void SetSync(SyncState? s) => SetActivity("sync", s is null ? null : new ActivityItem("sync", ActivityKind.Sync,
        s.Game is null ? "Syncing library…" : $"Syncing library · artwork for {s.Game}",
        s.Total > 0 ? $"{s.Done} of {s.Total}" : "A few seconds", s.Total > 0 ? Math.Clamp((double)s.Done / s.Total, 0, 1) : null));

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
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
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
        _hints = hints.DistinctBy(h => h.Label).ToArray();
        Render();
    }

    private void Render()
    {
        LeftText.FontSize = TypeScale.Scaled(16);
        Bar.MinHeight = Math.Round(64 * Math.Max(1, TypeScale.Factor * 0.9));
        Hints.Children.Clear();
        foreach (var (button, label) in _hints)
        {
            if (button.Length == 0)
            {
                // #307: words with no button, before the prompts ("Opens with Retroloft").
                var words = TypeScale.Text(label, TypeScale.HintToken);
                words.VerticalAlignment = VerticalAlignment.Center;
                words.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
                words.Margin = new Thickness(0, 0, 8, 0);
                Hints.Children.Add(words);
                continue;
            }
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            item.Children.Add(ButtonGlyph(button));
            item.Children.Add(TypeScale.Text(label, TypeScale.HintToken));
            ((TextBlock)item.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            // #293: "Play, Enter" with keyboard and mouse; the controller's as before.
            AutomationProperties.SetName(item, ControllerGlyphs.Keyboard ? $"{label}, {ControllerGlyphs.Spoken(button)}" : $"{ControllerGlyphs.Spoken(button)}: {label}");
            Hints.Children.Add(item);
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
    /// The glyph for a button in the set in use (#293): the controller's, or with keyboard and mouse its keycap, plus
    /// the mouse button when the action has one (Enter + left click, F + right-click). For every screen's hints.
    /// </summary>
    public static FrameworkElement ButtonGlyph(string button)
    {
        if (!ControllerGlyphs.Keyboard) return Glyph(button);
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var keycap = new Border
        {
            MinWidth = size, Height = size, Padding = new Thickness(9, 0, 9, 0), CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x1E, 0x23, 0x2C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0xC9, 0xD0, 0xDA)),
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 3.5), // the heavier bottom edge of a key
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = GameAtlas.Core.Input.KeyboardGlyphs.Key(button), FontFamily = TypeScale.UiFont, FontSize = Math.Round(size * 0.46),
                FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromArgb(255, 0xF4, 0xF7, 0xFA)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1),
            },
        };
        if (GameAtlas.Core.Input.KeyboardGlyphs.Mouse(button) is var mouse && mouse == GameAtlas.Core.Input.MouseButton.None) return keycap;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(keycap);
        row.Children.Add(MouseGlyph(size, mouse == GameAtlas.Core.Input.MouseButton.Left));
        return row;
    }

    /// <summary>A mouse outline the glyph's height with its left or right button filled.</summary>
    private static FrameworkElement MouseGlyph(double height, bool left)
    {
        var width = Math.Round(height * 0.68);
        var ink = Color.FromArgb(255, 0xC9, 0xD0, 0xDA);
        var body = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.45, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.55, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var radius = width / 2;
        var button = new Border
        {
            Background = new SolidColorBrush(ink), Margin = new Thickness(left ? 1.5 : 0.75, 1.5, left ? 0.75 : 1.5, 0.75),
            CornerRadius = left ? new CornerRadius(radius - 1.5, 0, 0, 0) : new CornerRadius(0, radius - 1.5, 0, 0),
        };
        Grid.SetColumn(button, left ? 0 : 1);
        body.Children.Add(button);
        var outline = new Border
        {
            BorderBrush = new SolidColorBrush(ink), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(radius),
        };
        Grid.SetRowSpan(outline, 2);
        Grid.SetColumnSpan(outline, 2);
        body.Children.Add(outline);
        var split = new Border { Width = 1.5, Background = new SolidColorBrush(ink), HorizontalAlignment = HorizontalAlignment.Center };
        Grid.SetColumnSpan(split, 2);
        body.Children.Add(split);
        return body;
    }

    /// <summary>A 30 px button: a filled circle for face buttons, a pill for bumpers, View and the d-pad.</summary>
    private static Border Glyph(string button)
    {
        var face = button is "A" or "B" or "X" or "Y";
        var ps = ControllerGlyphs.Kind == ControllerKind.PlayStation;
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var (fill, ink) = face
            ? ps ? (Color.FromArgb(255, 0x1E, 0x23, 0x2C), PlayStationColor(button)) : (ButtonColor(button), Color.FromArgb(255, 0x0B, 0x0E, 0x13))
            : (Color.FromArgb(255, 0xE3, 0xE8, 0xEE), Color.FromArgb(255, 0x0B, 0x0E, 0x13));
        var icon = button switch { "⧉" => "", _ => null };
        UIElement content = icon is not null
            ? new FontIcon { Glyph = icon, FontSize = Math.Round(size * 0.5), Foreground = new SolidColorBrush(ink) }
            : new TextBlock
            {
                Text = face ? ControllerGlyphs.Label(button) : button,
                FontFamily = TypeScale.UiFont,
                FontSize = Math.Round(size * (face ? 0.56 : 0.46)),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
            };
        return new Border
        {
            MinWidth = size,
            Height = size,
            Padding = new Thickness(face ? 0 : 9, 0, face ? 0 : 9, 0),
            CornerRadius = new CornerRadius(face ? size / 2 : 8),
            Background = new SolidColorBrush(fill),
            BorderBrush = ps && face ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) : null,
            BorderThickness = new Thickness(ps && face ? 1 : 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    /// <summary>Xbox face-button colours (#19).</summary>
    private static Color ButtonColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
        "B" => Color.FromArgb(255, 0xE5, 0x53, 0x3D),
        "X" => Color.FromArgb(255, 0x3A, 0x8D, 0xDE),
        "Y" => Color.FromArgb(255, 0xE8, 0xB9, 0x31),
        _ => Color.FromArgb(255, 0xE3, 0xE8, 0xEE),
    };

    /// <summary>PlayStation shape colours: cross blue, circle red, square pink, triangle green.</summary>
    private static Color PlayStationColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x8C, 0xB4, 0xF0),
        "B" => Color.FromArgb(255, 0xF0, 0x6E, 0x6E),
        "X" => Color.FromArgb(255, 0xE9, 0x9B, 0xD6),
        _ => Color.FromArgb(255, 0x5F, 0xD6, 0xB4),
    };
}
