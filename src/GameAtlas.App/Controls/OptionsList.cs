using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Ui;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>One row in an <see cref="OptionsList"/>.</summary>
public sealed record OptionRow(string Key, string Label)
{
    public string? Section { get; init; }
    /// <summary>Second line under the label. On a disabled row it says why (#23).</summary>
    public string? Detail { get; init; }
    /// <summary>Shown under the list while the row has focus.</summary>
    public string? Help { get; init; }
    public string? Value { get; init; }
    public bool Enabled { get; init; } = true;
    /// <summary>A button.</summary>
    public Action? Activate { get; init; }
    /// <summary>Left/right (±1) and LB/RB (±10) for choices and sliders.</summary>
    public Action<int>? Adjust { get; init; }
    /// <summary>A round picture before the label (e.g. a profile picture preview).</summary>
    public string? Image { get; init; }
    /// <summary>Shown in the round picture's place when there's no image.</summary>
    public string? Initials { get; init; }
    /// <summary>A Segoe Fluent Icons glyph before the label (the drawers give every entry one).</summary>
    public string? Glyph { get; init; }
    /// <summary>Shows a chevron: activating opens a submenu.</summary>
    public bool Opens { get; init; }
    /// <summary>Differs from the default: a teal dot and "Modified" (#23). Y runs <see cref="Reset"/>.</summary>
    public bool Modified { get; init; }
    /// <summary>Y: back to the default value.</summary>
    public Action? Reset { get; init; }
    /// <summary>X: a second action (e.g. Wi-Fi details while A toggles).</summary>
    public Action? Secondary { get; init; }
    /// <summary>Something needs fixing: amber icon and label; the fix is the next row.</summary>
    public bool Warning { get; init; }
    /// <summary>0–1: draws a slider track under the label (brightness, volume).</summary>
    public double? Slider { get; init; }
    /// <summary>A segmented choice under the label; the selected one has a check mark.</summary>
    public IReadOnlyList<string>? Choices { get; init; }
    public int SelectedChoice { get; init; }
}

/// <summary>
/// A controller-navigable settings list: Up/Down move, Left/Right and LB/RB change the focused value,
/// A activates, Y resets a modified value, X runs a row's second action. Rows are rebuilt from scratch on every
/// change, so dependent rows show and hide at once. A fade and a thin thumb show there is more below (#23).
/// </summary>
public sealed partial class OptionsList : UserControl
{
    private readonly ScrollViewer _scroller;
    private readonly StackPanel _rows;
    private readonly TextBlock _help;
    private readonly Rectangle _fade;
    private readonly Border _thumb;
    private readonly List<(OptionRow Row, Border Element)> _items = [];
    private string? _focusedKey;
    private int _index;
    private bool _compact;

    public OptionsList()
    {
        _rows = new StackPanel { MaxWidth = 900, Margin = new Thickness(48, 0, 48, 24) };
        _scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _rows };
        _help = new TextBlock
        {
            FontSize = UiStyle.Size(TextRole.Secondary),
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiStyle.Brush("TextSecondaryBrush"),
            MaxWidth = 900,
            Margin = new Thickness(48, 4, 48, 12),
            MinHeight = 40,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        _fade = new Rectangle
        {
            Height = 56,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Opacity = 0,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) },
        };
        _thumb = new Border
        {
            Width = 4,
            CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 4, 0),
            IsHitTestVisible = false,
            Opacity = 0,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) },
        };
        SetFadeColor(Color.FromArgb(255, 0x10, 0x16, 0x1E));
        var listArea = new Grid();
        listArea.Children.Add(_scroller);
        listArea.Children.Add(_fade);
        listArea.Children.Add(_thumb);
        _scroller.ViewChanged += (_, _) => UpdateScrollCue();
        _scroller.SizeChanged += (_, _) => UpdateScrollCue();
        _rows.SizeChanged += (_, _) => UpdateScrollCue();

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(listArea);
        Grid.SetRow(_help, 1);
        grid.Children.Add(_help);
        Content = grid;
    }

    internal OptionRow? Focused => _items.ElementAtOrDefault(_index).Row;

    /// <summary>The colour the bottom fade blends into (the surface behind the list).</summary>
    public void SetFadeColor(Color color) => _fade.Fill = new LinearGradientBrush
    {
        StartPoint = new Windows.Foundation.Point(0, 0),
        EndPoint = new Windows.Foundation.Point(0, 1),
        GradientStops =
        {
            new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 0 },
            new GradientStop { Color = color, Offset = 1 },
        },
    };

    /// <summary>Narrow layout for the drawers: full width, smaller margins, left-aligned help.</summary>
    public void UseCompactLayout()
    {
        _compact = true;
        _rows.MaxWidth = double.PositiveInfinity;
        _rows.Margin = new Thickness(20, 4, 20, 16);
        _help.MaxWidth = double.PositiveInfinity;
        _help.Margin = new Thickness(28, 6, 28, 12);
        _help.HorizontalAlignment = HorizontalAlignment.Stretch;
        _help.TextAlignment = TextAlignment.Left;
        _help.MinHeight = 0;
    }

    /// <summary>Replaces the rows, keeping focus on the same key when it is still there.</summary>
    public void SetRows(IEnumerable<OptionRow> rows, bool resetFocus = false)
    {
        _help.FontSize = UiStyle.Size(TextRole.Secondary);
        _rows.Children.Clear();
        _items.Clear();
        string? section = null;
        foreach (var row in rows)
        {
            if (row.Section is not null && row.Section != section)
            {
                section = row.Section;
                _rows.Children.Add(new TextBlock
                {
                    Text = section.ToUpperInvariant(),
                    FontSize = UiStyle.Size(TextRole.Overline),
                    CharacterSpacing = 120,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiStyle.Brush("OverlineBrush"),
                    Margin = new Thickness(6, _compact ? 18 : 24, 0, 8),
                });
            }
            var element = CreateRow(row, _compact);
            var index = _items.Count;
            element.Tapped += (_, _) => { Select(index); if (row.Enabled) row.Activate?.Invoke(); };
            _items.Add((row, element));
            _rows.Children.Add(element);
        }
        var keep = resetFocus || _focusedKey is null ? -1 : _items.FindIndex(i => i.Row.Key == _focusedKey);
        Select(keep >= 0 ? keep : resetFocus ? FirstEnabled() : Math.Clamp(_index, 0, Math.Max(0, _items.Count - 1)), scroll: resetFocus);
    }

    private int FirstEnabled() => Math.Max(0, _items.FindIndex(i => i.Row.Enabled));

    /// <summary>Moves focus to the row with this key (or the first whose key starts with it).</summary>
    public void FocusKey(string key)
    {
        var i = _items.FindIndex(x => x.Row.Key == key);
        if (i < 0) i = _items.FindIndex(x => x.Row.Key.StartsWith(key, StringComparison.Ordinal));
        if (i >= 0) Select(i);
    }

    /// <summary>Returns true when the action was used.</summary>
    public bool HandleAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var row = Focused;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_index + (action == GameAction.Up ? -1 : 1), 0, _items.Count - 1);
                sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
                Select(next);
                return true;
            case GameAction.Left or GameAction.Right or GameAction.LB or GameAction.RB:
                if (row is not { Enabled: true, Adjust: { } adjust }) { sounds.Play(UiSound.Bump); return action is GameAction.Left or GameAction.Right; }
                var delta = action switch { GameAction.Left => -1, GameAction.Right => 1, GameAction.LB => -10, _ => 10 };
                sounds.Play(Math.Abs(delta) > 1 ? UiSound.Page : UiSound.Move);
                adjust(delta);
                return true;
            case GameAction.A:
                if (row is { Enabled: true, Activate: { } activate }) { sounds.Play(UiSound.Confirm); activate(); }
                else if (row is { Enabled: true, Adjust: { } step }) { sounds.Play(UiSound.Move); step(1); }
                else sounds.Play(UiSound.Bump);
                return true;
            case GameAction.Y:
                if (row is { Enabled: true, Modified: true, Reset: { } reset }) { sounds.Play(UiSound.Back); reset(); }
                else sounds.Play(UiSound.Bump);
                return true;
            case GameAction.X:
                if (row is { Enabled: true, Secondary: { } secondary }) { sounds.Play(UiSound.Open); secondary(); return true; }
                return false;
        }
        return false;
    }

    private void Select(int index, bool scroll = true)
    {
        if (_items.Count == 0) { _help.Text = ""; return; }
        index = Math.Clamp(index, 0, _items.Count - 1);
        for (var i = 0; i < _items.Count; i++) Highlight(_items[i].Element, i == index);
        _index = index;
        _focusedKey = _items[index].Row.Key;
        _help.Text = _items[index].Row.Help ?? "";
        if (scroll)
            _items[index].Element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = !UiStyle.ReduceMotion });
    }

    /// <summary>Bottom fade while there's more below; a thumb sized and placed like a scrollbar's.</summary>
    private void UpdateScrollCue()
    {
        var viewport = _scroller.ViewportHeight;
        var extent = _scroller.ExtentHeight;
        var more = extent > viewport + 1;
        _fade.Opacity = more && _scroller.VerticalOffset < _scroller.ScrollableHeight - 1 ? 1 : 0;
        _thumb.Opacity = more ? 1 : 0;
        if (!more || viewport <= 0) return;
        var height = Math.Max(32, viewport * viewport / extent);
        _thumb.Height = height;
        var top = _scroller.ScrollableHeight <= 0 ? 0 : _scroller.VerticalOffset / _scroller.ScrollableHeight * (viewport - height);
        _thumb.Translation = new Vector3(0, (float)top, 0);
    }

    private static Border CreateRow(OptionRow row, bool compact)
    {
        var interactive = row.Activate is not null || row.Adjust is not null || row.Value is not null || row.Slider is not null || row.Choices is not null;
        var muted = !row.Enabled || !interactive;
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock
        {
            Text = row.Label,
            FontSize = UiStyle.Size(TextRole.Body),
            FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiStyle.Brush(row.Warning ? "WarningBrush" : !row.Enabled ? "DisabledBrush" : muted ? "TextSecondaryBrush" : "TextPrimaryBrush"),
        };
        text.Children.Add(label);
        if (row.Modified && row.Enabled)
        {
            var modified = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            modified.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = UiStyle.Brush("AccentBrush"), VerticalAlignment = VerticalAlignment.Center });
            modified.Children.Add(new TextBlock { Text = "Modified", FontSize = UiStyle.Size(TextRole.Overline), Foreground = UiStyle.Brush("AccentBrush") });
            text.Children.Add(modified);
        }
        if (row.Detail is not null)
            text.Children.Add(new TextBlock
            {
                Text = row.Detail,
                FontSize = UiStyle.Size(TextRole.Overline),
                Foreground = UiStyle.Brush(!row.Enabled ? "DisabledBrush" : "TextSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap,
            });

        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = row.Warning ? "" : row.Glyph;
        if (row.Image is not null || row.Initials is not null)
        {
            var picture = Avatar(row.Image, row.Initials, 44);
            picture.Margin = new Thickness(0, 0, 16, 0);
            grid.Children.Add(Leading(picture, text));
        }
        else if (glyph is not null)
        {
            var icon = new FontIcon
            {
                Glyph = glyph,
                FontSize = 22,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0),
                Foreground = UiStyle.Brush(row.Warning ? "WarningBrush" : !row.Enabled ? "DisabledBrush" : "TextPrimaryBrush"),
            };
            grid.Children.Add(Leading(icon, text));
        }
        else grid.Children.Add(text);

        if (row.Opens && row.Value is null)
            AddRight(new FontIcon { Glyph = "", FontSize = 16, Foreground = UiStyle.Brush("TextSecondaryBrush"), VerticalAlignment = VerticalAlignment.Center });
        if (row.Value is not null)
            AddRight(ValueView(row));

        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(grid);
        if (row.Slider is { } fraction) body.Children.Add(SliderView(fraction, row.Enabled));
        if (row.Choices is { Count: > 0 } choices) body.Children.Add(ChoicesView(choices, row.SelectedChoice));

        var border = new Border
        {
            MinHeight = compact ? 60 : 64,
            Padding = new Thickness(18, 10, 18, 10),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = new CornerRadius(10),
            Background = UiStyle.Brush("SurfaceBrush"),
            BorderBrush = UiStyle.Brush("FocusRingBrush"),
            Child = body,
            ScaleTransition = new Vector3Transition { Duration = UiStyle.Move(Motion.FocusMove) },
        };
        border.SizeChanged += (_, e) => border.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(border,
            string.Join(", ", new[] { row.Label, row.Value, row.Modified ? "Modified" : null, row.Detail }.Where(s => !string.IsNullOrEmpty(s))));
        return border;

        void AddRight(FrameworkElement e)
        {
            Grid.SetColumn(e, 1);
            grid.Children.Add(e);
        }
    }

    /// <summary>The value at 18/600; adjustable values get big ‹ › arrows either side.</summary>
    private static FrameworkElement ValueView(OptionRow row)
    {
        var adjustable = row.Enabled && row.Adjust is not null;
        var color = !row.Enabled ? "DisabledBrush" : row.Value == "Off" ? "TextSecondaryBrush" : "AccentBrush";
        var value = new TextBlock
        {
            Text = row.Value,
            FontSize = UiStyle.Size(TextRole.Value),
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = UiStyle.Brush(color),
        };
        if (!adjustable) return value;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Arrow(""));
        panel.Children.Add(value);
        panel.Children.Add(Arrow(""));
        return panel;

        static FontIcon Arrow(string glyph) => new()
        {
            Glyph = glyph,
            FontSize = 18,
            Foreground = UiStyle.Brush("TextSecondaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private static Grid SliderView(double fraction, bool enabled)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        var track = new Grid { Height = 6, Margin = new Thickness(38, 0, 0, 4) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star) });
        var back = new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)) };
        Grid.SetColumnSpan(back, 2);
        track.Children.Add(back);
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = UiStyle.Brush(enabled ? "AccentBrush" : "DisabledBrush") });
        return track;
    }

    /// <summary>A 2–4 way choice: equal segments, the selected one filled with a check mark.</summary>
    private static Grid ChoicesView(IReadOnlyList<string> choices, int selected)
    {
        var grid = new Grid { ColumnSpacing = 4, Margin = new Thickness(38, 0, 0, 2) };
        for (var i = 0; i < choices.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var on = i == selected;
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            if (on) content.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = UiStyle.Brush("BgBrush"), VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock
            {
                Text = choices[i],
                FontSize = UiStyle.Size(TextRole.Overline),
                FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = UiStyle.Brush(on ? "BgBrush" : "TextSecondaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var segment = new Border
            {
                Padding = new Thickness(6, 7, 6, 7),
                CornerRadius = new CornerRadius(8),
                Background = on ? UiStyle.Brush("AccentBrush") : new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255)),
                Child = content,
            };
            Grid.SetColumn(segment, i);
            grid.Children.Add(segment);
        }
        return grid;
    }

    /// <summary>
    /// An icon or picture before the text. A grid, not a horizontal StackPanel: the text column gets the remaining
    /// width, so long labels and details wrap instead of being cut off (narrow drawers).
    /// </summary>
    private static Grid Leading(FrameworkElement lead, FrameworkElement text)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(lead);
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        return g;
    }

    /// <summary>A round picture, or initials on a plain circle while it loads or when there's none.</summary>
    internal static Border Avatar(string? image, string? initials, double size)
    {
        var circle = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = UiStyle.Brush("PanelBrush"),
            Child = new TextBlock
            {
                Text = initials ?? "",
                FontSize = size * 0.4,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        if (image is not null) _ = LoadAvatarAsync(circle, image, (int)size * 2);
        return circle;
    }

    private static async Task LoadAvatarAsync(Border circle, string image, int decode)
    {
        var bitmap = await ImageLoader.LoadAsync(image, decode);
        if (bitmap is not null) circle.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
    }

    /// <summary>The one focus state (#18): 3 px white ring and 1.04x; the ring alone with Reduce motion.</summary>
    private static void Highlight(Border b, bool selected)
    {
        b.BorderThickness = new Thickness(selected ? 3 : 0);
        b.Background = UiStyle.Brush(selected ? "PanelBrush" : "SurfaceBrush");
        var scale = selected && !UiStyle.ReduceMotion ? Motion.FocusScaleSmall : 1f;
        b.Scale = new Vector3(scale, scale, 1);
        Canvas.SetZIndex(b, selected ? 1 : 0);
    }
}
