using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;

namespace GameAtlas.App.Controls;

/// <summary>One row in an <see cref="OptionsList"/>.</summary>
public sealed record OptionRow(string Key, string Label)
{
    public string? Section { get; init; }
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
}

/// <summary>
/// A controller-navigable settings list: Up/Down move, Left/Right and LB/RB change the focused value,
/// A activates. Rows are rebuilt from scratch on every change, so dependent rows show and hide at once.
/// </summary>
public sealed partial class OptionsList : UserControl
{
    private readonly ScrollViewer _scroller;
    private readonly StackPanel _rows;
    private readonly TextBlock _help;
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
            FontSize = 15,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("MutedBrush"),
            MaxWidth = 900,
            Margin = new Thickness(48, 4, 48, 12),
            MinHeight = 40,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(_scroller);
        Grid.SetRow(_help, 1);
        grid.Children.Add(_help);
        Content = grid;
    }

    internal OptionRow? Focused => _items.ElementAtOrDefault(_index).Row;

    /// <summary>Narrow layout for the drawers: full width, smaller margins, left-aligned help.</summary>
    public void UseCompactLayout()
    {
        _compact = true;
        _rows.MaxWidth = double.PositiveInfinity;
        _rows.Margin = new Thickness(16, 0, 16, 12);
        _help.MaxWidth = double.PositiveInfinity;
        _help.Margin = new Thickness(20, 4, 20, 12);
        _help.HorizontalAlignment = HorizontalAlignment.Stretch;
        _help.TextAlignment = TextAlignment.Left;
        _help.MinHeight = 0;
    }

    /// <summary>Replaces the rows, keeping focus on the same key when it is still there.</summary>
    public void SetRows(IEnumerable<OptionRow> rows, bool resetFocus = false)
    {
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
                    FontSize = 15,
                    CharacterSpacing = 100,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("MutedBrush"),
                    Margin = new Thickness(4, _compact ? 16 : 24, 0, 8),
                });
            }
            var element = CreateRow(row, _compact);
            var index = _items.Count;
            element.Tapped += (_, _) => { Select(index); if (row.Enabled) row.Activate?.Invoke(); };
            _items.Add((row, element));
            _rows.Children.Add(element);
        }
        var keep = resetFocus || _focusedKey is null ? -1 : _items.FindIndex(i => i.Row.Key == _focusedKey);
        Select(keep >= 0 ? keep : resetFocus ? 0 : Math.Clamp(_index, 0, Math.Max(0, _items.Count - 1)), scroll: resetFocus);
    }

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
            _items[index].Element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
    }

    private static Border CreateRow(OptionRow row, bool compact)
    {
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = row.Label, FontSize = compact ? 17 : 19, TextWrapping = TextWrapping.Wrap };
        if (!row.Enabled || (row.Activate is null && row.Adjust is null && row.Value is null)) label.Foreground = Brush("MutedBrush");
        text.Children.Add(label);
        if (row.Detail is not null)
            text.Children.Add(new TextBlock { Text = row.Detail, FontSize = 15, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap });

        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (row.Image is not null || row.Initials is not null)
        {
            var picture = Avatar(row.Image, row.Initials, 44);
            picture.Margin = new Thickness(0, 0, 16, 0);
            grid.Children.Add(Leading(picture, text));
        }
        else if (row.Glyph is not null)
        {
            var icon = new FontIcon { Glyph = row.Glyph, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            grid.Children.Add(Leading(icon, text));
        }
        else grid.Children.Add(text);
        if (row.Opens && row.Value is null)
        {
            var chevron = new FontIcon { Glyph = "\uE76C", FontSize = 14, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(chevron, 1);
            grid.Children.Add(chevron);
        }
        if (row.Value is not null)
        {
            var adjustable = row.Enabled && row.Adjust is not null;
            var value = new TextBlock
            {
                Text = adjustable ? $"‹  {row.Value}  ›" : row.Value,
                FontSize = compact ? 15 : 16,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush(!row.Enabled || row.Value == "Off" ? "MutedBrush" : "AccentBrush"),
            };
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
        }
        return new Border
        {
            Padding = compact ? new Thickness(16, 12, 16, 12) : new Thickness(20, 14, 20, 14),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = new CornerRadius(10),
            Background = Brush("SurfaceBrush"),
            BorderBrush = Brush("AccentBrush"),
            Opacity = row.Enabled ? 1 : 0.7,
            Child = grid,
        };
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
            Background = Brush("PanelBrush"),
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

    private static void Highlight(Border b, bool selected)
    {
        b.BorderThickness = new Thickness(selected ? 3 : 0);
        b.Background = Brush(selected ? "PanelBrush" : "SurfaceBrush");
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
