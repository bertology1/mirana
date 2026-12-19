using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>One row in an <see cref="OptionsList"/>.</summary>
public sealed record OptionRow(string Key, string Label)
{
    public string? Section { get; init; }
    /// <summary>#279: the main action (Play, Install, Resume game): a full-width button in the fill accent.</summary>
    public bool Primary { get; init; }
    public string? Detail { get; init; }
    /// <summary>Shown under the list while the row has focus.</summary>
    public string? Help { get; init; }
    public string? Value { get; init; }
    public bool Enabled { get; init; } = true;
    /// <summary>Why the row is disabled, shown with a warning icon (#23). Disabled rows should always say why.</summary>
    public string? Reason { get; init; }
    /// <summary>A button.</summary>
    public Action? Activate { get; init; }
    /// <summary>Left/right (±1) and LB/RB (±10) for choices and sliders.</summary>
    public Action<int>? Adjust { get; init; }
    /// <summary>X: a second action, e.g. Wi-Fi's details (#24).</summary>
    public Action? Secondary { get; init; }
    /// <summary>#306: the hint bar's words for X while the row has focus ("Launcher options").</summary>
    public string? SecondaryHint { get; init; }
    /// <summary>#306: the hint bar's words for A while the row has focus ("Rescan", "Choose folder").</summary>
    public string? ActivateHint { get; init; }
    /// <summary>A round picture before the label (e.g. a profile picture preview).</summary>
    public string? Image { get; init; }
    /// <summary>Shown in the round picture's place when there's no image.</summary>
    public string? Initials { get; init; }
    /// <summary>A store's logo before the label. With an empty label, the logo stands for the store on its own (no text).</summary>
    public StoreId? Store { get; init; }
    /// <summary>A Segoe Fluent Icons glyph before the label (the drawers give every entry one).</summary>
    public string? Glyph { get; init; }
    /// <summary>#310: the glyph's colour when it isn't the text colour (Update now's ↻ in the update yellow).</summary>
    public Color? GlyphColor { get; init; }
    /// <summary>Shows a chevron: activating opens a submenu.</summary>
    public bool Opens { get; init; }
    /// <summary>0–1: an inline slider under the label (brightness, volume, #24).</summary>
    public double? Fraction { get; init; }
    /// <summary>A segmented choice (power mode, #24): the options, and which is chosen (with a check mark and fill).</summary>
    public IReadOnlyList<string>? Choices { get; init; }
    public int ChoiceIndex { get; init; }
    /// <summary>#331: picture cards (a small preview, the name, a radio dot) in place of the segments; Choices names them.</summary>
    public Func<int, FrameworkElement>? CardPreview { get; init; }
    /// <summary>#331: the card looked at with ◀ ▶ (outlined in the accent line); ChoiceIndex is the chosen one (filled dot).</summary>
    public int CardLook { get; init; } = -1;
    /// <summary>#331: a card was tapped: choose it.</summary>
    public Action<int>? CardTapped { get; init; }
    /// <summary>Differs from the default: an Ultraviolet dot and "Modified"; Y puts it back (#23).</summary>
    public bool Modified { get; init; }
    public Action? Reset { get; init; }
    /// <summary>0–1: a ring that fills while A is held (#128: turning on frame generation for a Not recommended game).</summary>
    public double? HoldProgress { get; init; }
    /// <summary>A spinner on the right while something is being saved (#128).</summary>
    public bool Busy { get; init; }
    /// <summary>#287: a dashed accent outline round the row while a change waits on work in the background.</summary>
    public bool Pending { get; init; }
    /// <summary>A store's logo at the end of the label, in place of its name (#129: "…sold separately on [logo]").</summary>
    public StoreId? TrailingStore { get; init; }
}

/// <summary>
/// A controller-navigable settings list: Up/Down move, Left/Right and LB/RB change the focused value, A activates,
/// X runs the row's second action and Y resets a modified row. Rows are rebuilt from scratch on every change, so
/// dependent rows show and hide at once. The focused row gets a white ring and grows to 1.04 (#18); a fade and a
/// thin thumb show when there is more to scroll (#23).
/// </summary>
public sealed partial class OptionsList : UserControl
{
    private static readonly Color Amber = Color.FromArgb(255, 0xE8, 0xB9, 0x31);

    private readonly ScrollViewer _scroller;
    private readonly StackPanel _rows;
    private readonly TextBlock _help;
    private readonly Rectangle _fade;
    private readonly Rectangle _thumb;
    private readonly Canvas _track;
    private readonly List<(OptionRow Row, Border Element)> _items = [];
    private string? _focusedKey;
    private int _index;
    private bool _compact;
    private bool _focusVisible = true;
    /// <summary>Settings' pane: wide rows don't grow on focus, or they'd spill past the pane's edge.</summary>
    private bool _noGrow;

    public OptionsList()
    {
        _rows = new StackPanel { MaxWidth = 900, Margin = new Thickness(48, 0, 48, 24) };
        _scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _rows };
        EdgeFade.Attach(_scroller); // soft edges instead of hard cuts (#108)
        _help = new TextBlock
        {
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(16),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(TypeScale.SecondaryColor),
            MaxWidth = 900,
            Margin = new Thickness(48, 4, 48, 12),
            MinHeight = 40,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        // Scroll cue: the last rows fade out and a thin thumb shows where you are, only when there is more.
        _fade = new Rectangle
        {
            Height = 56,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0.5, 0),
                EndPoint = new Windows.Foundation.Point(0.5, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(0, 0x16, 0x19, 0x21), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0xF0, 0x16, 0x19, 0x21), Offset = 1 },
                },
            },
            Visibility = Visibility.Collapsed,
        };
        _thumb = new Rectangle { Width = 4, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)) };
        _track = new Canvas { Width = 4, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 4, 8), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _track.Children.Add(_thumb);
        _scroller.ViewChanged += (_, _) => UpdateScrollCue();
        _scroller.SizeChanged += (_, _) => UpdateScrollCue();
        _rows.SizeChanged += (_, _) => UpdateScrollCue();

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(_scroller);
        grid.Children.Add(_fade);
        grid.Children.Add(_track);
        Grid.SetRow(_help, 1);
        grid.Children.Add(_help);
        Content = grid;
    }

    internal OptionRow? Focused => _items.ElementAtOrDefault(_index).Row;

    /// <summary>Narrow layout for the drawers: full width, smaller margins, left-aligned help.</summary>
    public void UseCompactLayout()
    {
        _compact = true;
        _noGrow = true; // full-width rows (#75): growing would push the focused row past the drawer's edge
        _rows.MaxWidth = double.PositiveInfinity;
        _rows.Margin = new Thickness(12, 0, 12, 12);
        _help.MaxWidth = double.PositiveInfinity;
        _help.Margin = new Thickness(24, 4, 24, 12);
        _help.HorizontalAlignment = HorizontalAlignment.Stretch;
        _help.TextAlignment = TextAlignment.Left;
        _help.MinHeight = 0;
    }

    /// <summary>
    /// Settings' right-hand pane (#57): rows fill the pane from its left edge, help is left-aligned, and the scroll
    /// fade matches the page's darker background.
    /// </summary>
    public void UsePaneLayout()
    {
        _rows.MaxWidth = double.PositiveInfinity;
        _rows.Margin = new Thickness(6, 4, 6, 24);
        _noGrow = true;
        _help.MaxWidth = double.PositiveInfinity;
        _help.Margin = new Thickness(6, 4, 6, 12);
        _help.HorizontalAlignment = HorizontalAlignment.Stretch;
        _help.TextAlignment = TextAlignment.Left;
        if (_fade.Fill is LinearGradientBrush fade)
        {
            fade.GradientStops[0].Color = Color.FromArgb(0, 0x0B, 0x0F, 0x14);
            fade.GradientStops[1].Color = Color.FromArgb(0xF0, 0x0B, 0x0F, 0x14);
        }
    }

    /// <summary>False while focus is elsewhere on the page (Settings' category rail): no row shows the focus ring.</summary>
    public bool FocusVisible
    {
        get => _focusVisible;
        set
        {
            _focusVisible = value;
            for (var i = 0; i < _items.Count; i++) Highlight(_items[i].Element, value && i == _index, _noGrow, _compact);
            _help.Opacity = value ? 1 : 0;
        }
    }

    /// <summary>#306: focus moved to another row (the page's hint bar follows it).</summary>
    public event Action? FocusChanged;

    /// <summary>Replaces the rows, keeping focus on the same key when it is still there.</summary>
    public void SetRows(IEnumerable<OptionRow> rows, bool resetFocus = false)
    {
        _rows.Children.Clear();
        _items.Clear();
        _help.FontSize = TypeScale.Scaled(16);
        string? section = null;
        foreach (var row in rows)
        {
            if (row.Section is not null && row.Section != section)
            {
                section = row.Section;
                var header = TypeScale.Text(section, TypeScale.OverlineToken);
                header.Margin = new Thickness(_compact ? 16 : 6, _compact ? 20 : 26, 0, _compact ? 8 : 10);
                _rows.Children.Add(header);
            }
            var element = CreateRow(row, _compact);
            var index = _items.Count;
            element.Tapped += (_, _) => { Select(index); if (row.Enabled) row.Activate?.Invoke(); };
            // #292: the mouse moves the focus to the row under it (only after the mouse moved).
            element.PointerEntered += (_, e) =>
            {
                if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Mouse && PointerCursor.MovedLast && index != _index)
                    Select(index, scroll: false);
            };
            _items.Add((row, element));
            _rows.Children.Add(element);
        }
        var keep = resetFocus || _focusedKey is null ? -1 : _items.FindIndex(i => i.Row.Key == _focusedKey);
        Select(keep >= 0 ? keep : resetFocus ? 0 : Math.Clamp(_index, 0, Math.Max(0, _items.Count - 1)), scroll: resetFocus);
        if (resetFocus) _scroller.ChangeView(null, 0, null, disableAnimation: true);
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
            case GameAction.X when row is { Enabled: true, Secondary: { } secondary }:
                sounds.Play(UiSound.Open);
                secondary();
                return true;
            case GameAction.Y when row is { Modified: true, Reset: { } reset }:
                sounds.Play(UiSound.Back);
                reset();
                return true;
        }
        return false;
    }

    private void Select(int index, bool scroll = true)
    {
        if (_items.Count == 0) { _help.Text = ""; return; }
        index = Math.Clamp(index, 0, _items.Count - 1);
        for (var i = 0; i < _items.Count; i++) Highlight(_items[i].Element, _focusVisible && i == index, _noGrow, _compact);
        var moved = _index != index || _focusedKey != _items[index].Row.Key;
        _index = index;
        _focusedKey = _items[index].Row.Key;
        var row = _items[index].Row;
        _help.Text = row.Help ?? "";
        if (moved) FocusChanged?.Invoke();
        if (scroll)
            _items[index].Element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
    }

    private void UpdateScrollCue()
    {
        var extent = _scroller.ExtentHeight;
        var viewport = _scroller.ViewportHeight;
        var more = extent > viewport + 4;
        _track.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
        _fade.Visibility = more && _scroller.VerticalOffset < extent - viewport - 4 ? Visibility.Visible : Visibility.Collapsed;
        if (!more) return;
        var trackHeight = Math.Max(0, _scroller.ActualHeight - 16);
        _track.Height = trackHeight;
        _thumb.Height = Math.Max(24, trackHeight * viewport / extent);
        Canvas.SetTop(_thumb, (trackHeight - _thumb.Height) * (_scroller.VerticalOffset / Math.Max(1, extent - viewport)));
    }

    private static TextBlock Ui(string text, double size, ushort weight, Color color) => new()
    {
        Text = text,
        FontFamily = TypeScale.UiFont,
        FontSize = TypeScale.Scaled(size),
        FontWeight = new Windows.UI.Text.FontWeight { Weight = weight },
        Foreground = new SolidColorBrush(color),
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>The label with a store's logo after its last word, wrapping as text does.</summary>
    private static RichTextBlock LabelWithLogo(string label, StoreId store, double size, Color color)
    {
        var block = new RichTextBlock
        {
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(size),
            FontWeight = new Windows.UI.Text.FontWeight { Weight = 500 },
            Foreground = new SolidColorBrush(color),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = false,
        };
        var paragraph = new Microsoft.UI.Xaml.Documents.Paragraph();
        paragraph.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = label + " " });
        var logo = StoreIcons.Logo(store, TypeScale.Scaled(size * 1.3));
        logo.Margin = new Thickness(0, 0, 0, -TypeScale.Scaled(size * 0.3));
        paragraph.Inlines.Add(new Microsoft.UI.Xaml.Documents.InlineUIContainer { Child = logo });
        block.Blocks.Add(paragraph);
        return block;
    }

    private static Border CreateRow(OptionRow row, bool compact)
    {
        var dim = !row.Enabled || (row.Activate is null && row.Adjust is null && row.Value is null && row.Fraction is null);
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrEmpty(row.Label) && row.TrailingStore is { } trailing)
            text.Children.Add(LabelWithLogo(row.Label, trailing, compact ? 19 : 20, dim ? TypeScale.Disabled : TypeScale.Primary));
        else if (!string.IsNullOrEmpty(row.Label))
            text.Children.Add(Ui(row.Label, compact ? 19 : 20, 500, dim ? TypeScale.Disabled : TypeScale.Primary));
        if (row.Modified)
        {
            var mark = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            mark.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Accent.Line), VerticalAlignment = VerticalAlignment.Center });
            mark.Children.Add(Ui("Modified", 15, 600, Accent.Line));
            text.Children.Add(mark);
        }
        if (row.Detail is not null) text.Children.Add(Ui(row.Detail, 16, 400, TypeScale.SecondaryColor));
        if (!row.Enabled && row.Reason is not null)
        {
            var why = new Grid { ColumnSpacing = 8 };
            why.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            why.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            why.Children.Add(new FontIcon { Glyph = "", FontSize = TypeScale.Scaled(16), Foreground = new SolidColorBrush(Amber), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) });
            var reason = Ui(row.Reason, 16, 500, TypeScale.SecondaryColor);
            Grid.SetColumn(reason, 1);
            why.Children.Add(reason);
            text.Children.Add(why);
        }
        if (row.Fraction is { } fraction) text.Children.Add(Slider(fraction, row.Enabled));
        if (row.Choices is { Count: > 0 } choices)
            text.Children.Add(row.CardPreview is { } preview ? Cards(choices, row.ChoiceIndex, row.CardLook, preview, row.CardTapped) : Segments(choices, row.ChoiceIndex));

        var grid = new Grid { ColumnSpacing = 20 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (row.Store is { } store)
        {
            var logo = StoreIcons.Logo(store, TypeScale.Scaled(44));
            logo.Margin = new Thickness(0, 0, 16, 0);
            if (dim) logo.Opacity = 0.5;
            if (row.Image is not null || row.Initials is not null)
            {
                // A picture from a store (the profile picture, #38): the picture, then the store's logo for its name.
                var picture = Avatar(row.Image, row.Initials, 44);
                picture.Margin = new Thickness(0, 0, 16, 0);
                var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                both.Children.Add(picture);
                both.Children.Add(logo);
                grid.Children.Add(Leading(both, text));
            }
            else grid.Children.Add(Leading(logo, text));
        }
        else if (row.Image is not null || row.Initials is not null)
        {
            var picture = Avatar(row.Image, row.Initials, 44);
            picture.Margin = new Thickness(0, 0, 16, 0);
            grid.Children.Add(Leading(picture, text));
        }
        else if (row.Glyph is not null)
        {
            var icon = new FontIcon
            {
                Glyph = row.Glyph,
                FontSize = TypeScale.Scaled(22),
                Foreground = new SolidColorBrush(dim ? TypeScale.Disabled : row.GlyphColor ?? TypeScale.Primary),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0),
            };
            grid.Children.Add(Leading(icon, text));
        }
        else grid.Children.Add(text);
        if (row.Opens && row.Value is null)
        {
            var chevron = new FontIcon { Glyph = "", FontSize = TypeScale.Scaled(16), Foreground = new SolidColorBrush(TypeScale.OverlineColor), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(chevron, 1);
            grid.Children.Add(chevron);
        }
        if (row.Value is not null)
        {
            var adjustable = row.Enabled && row.Adjust is not null && row.Choices is null;
            var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            var off = row.Value == "Off";
            if (adjustable) value.Children.Add(Ui("‹", 26, 500, TypeScale.OverlineColor));
            var v = Ui(row.Value, 18, 600, !row.Enabled || off ? TypeScale.SecondaryColor : TypeScale.Primary);
            v.TextWrapping = TextWrapping.NoWrap;
            TypeScale.Tabular(v);
            value.Children.Add(v);
            if (adjustable) value.Children.Add(Ui("›", 26, 500, TypeScale.OverlineColor));
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
        }
        if (row.HoldProgress is not null || row.Busy)
        {
            var ring = new ProgressRing
            {
                IsIndeterminate = row.Busy,
                Minimum = 0,
                Maximum = 1,
                Value = row.HoldProgress ?? 0,
                Width = TypeScale.Scaled(28),
                Height = TypeScale.Scaled(28),
                Foreground = new SolidColorBrush(Accent.Fill),
                Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            if (grid.Children.OfType<StackPanel>().FirstOrDefault(c => Grid.GetColumn(c) == 1) is { } values) values.Children.Insert(0, ring);
            else
            {
                Grid.SetColumn(ring, 1);
                grid.Children.Add(ring);
            }
        }
        var border = new Border
        {
            // Drawers (#75): one continuous list. Rows have no fill at rest and sit 2 px apart; only focus fills one.
            MinHeight = compact ? 62 : 64,
            Padding = compact ? new Thickness(16, 10, 16, 10) : new Thickness(22, 14, 22, 14),
            Margin = new Thickness(0, 0, 0, compact ? 2 : 8),
            CornerRadius = new CornerRadius(compact ? 10 : 12),
            Background = new SolidColorBrush(compact ? Microsoft.UI.Colors.Transparent : Color.FromArgb(255, 0x1C, 0x20, 0x29)),
            BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
            Child = grid,
            ScaleTransition = new Vector3Transition { Duration = Motion.Focus },
            Tag = row.Primary ? PrimaryTag : null,
        };
        if (row.Primary) border.Margin = new Thickness(0, 0, 0, compact ? 10 : 12);
        if (row.Pending)
        {
            // The outline sits on the row's own edge, under the focus ring, so the padding moves inside it.
            var inner = border.Padding;
            border.Padding = new Thickness(0);
            grid.Margin = inner;
            border.Child = null;
            var radius = border.CornerRadius.TopLeft;
            var holder = new Grid();
            holder.Children.Add(new Rectangle
            {
                RadiusX = radius, RadiusY = radius,
                Stroke = new SolidColorBrush(Accent.Fill), StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false,
            });
            holder.Children.Add(grid);
            border.Child = holder;
        }
        border.SizeChanged += (_, e) => border.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        var label = string.IsNullOrEmpty(row.Label) ? row.Store?.Display() ?? "" : row.Store is { } s ? $"{s.Display()}, {row.Label}" : row.Label;
        if (row.TrailingStore is { } spoken) label += " " + spoken.Display(); // the logo, read out by name
        var name = row.Value is null ? label : $"{label}, {row.Value}";
        if (!row.Enabled) name += row.Reason is null ? ", unavailable" : $", unavailable: {row.Reason}";
        if (row.Modified) name += ", modified";
        AutomationProperties.SetName(border, name);
        return border;
    }

    /// <summary>A 6 px bar under the label, filled to the value (◀▶ change it, #24).</summary>
    private static Grid Slider(double fraction, bool enabled)
    {
        var bar = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 2), CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)) };
        var fill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(enabled ? Accent.Fill : TypeScale.Disabled),
        };
        bar.SizeChanged += (_, e) => fill.Width = Math.Clamp(fraction, 0, 1) * e.NewSize.Width;
        bar.Children.Add(fill);
        return bar;
    }

    /// <summary>A three-way (or more) choice; the chosen one is filled and checked, so it never relies on colour alone.</summary>
    /// <summary>
    /// #331: picture cards side by side: a preview of each choice, its name and a radio dot. The chosen one has a
    /// filled dot; the one looked at with ◀ ▶ is outlined in the accent line.
    /// </summary>
    private static Grid Cards(IReadOnlyList<string> choices, int chosen, int look, Func<int, FrameworkElement> preview, Action<int>? tapped)
    {
        var g = new Grid { ColumnSpacing = 14, Margin = new Thickness(0, 12, 0, 2) };
        for (var i = 0; i < choices.Count; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var on = i == chosen;
            var looked = i == (look < 0 ? chosen : look);
            var stack = new StackPanel { Spacing = 10 };
            var art = preview(i);
            stack.Children.Add(new Viewbox { Child = art, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both });
            var label = new Grid { ColumnSpacing = 8 };
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var dot = new Grid { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
            dot.Children.Add(new Ellipse { Stroke = new SolidColorBrush(on ? Accent.Fill : TypeScale.SecondaryColor), StrokeThickness = 2 });
            if (on) dot.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Microsoft.UI.Colors.White) });
            if (on) ((Ellipse)dot.Children[0]).Fill = new SolidColorBrush(Accent.Fill);
            label.Children.Add(dot);
            var name = Ui(choices[i], 16, 600, on || looked ? TypeScale.Primary : TypeScale.SecondaryColor);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(name, 1);
            label.Children.Add(name);
            stack.Children.Add(label);
            var card = new Border
            {
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(looked ? Accent.Line : Microsoft.UI.Colors.Transparent),
                Background = new SolidColorBrush(Color.FromArgb(on ? (byte)0x24 : (byte)0x12, 0xFF, 0xFF, 0xFF)),
                Child = stack,
            };
            AutomationProperties.SetName(card, on ? $"{choices[i]}, chosen" : choices[i]);
            if (tapped is not null)
            {
                var index = i;
                card.Tapped += (_, e) => { e.Handled = true; tapped(index); };
            }
            Grid.SetColumn(card, i);
            g.Children.Add(card);
        }
        return g;
    }

    private static Grid Segments(IReadOnlyList<string> choices, int chosen)
    {
        var g = new Grid { ColumnSpacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        for (var i = 0; i < choices.Count; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var on = i == chosen;
            // The fill and white text mark the chosen one; no check mark, so "Performance" fits in a narrow drawer.
            var t = Ui(choices[i], 14, 600, on ? Microsoft.UI.Colors.White : TypeScale.SecondaryColor); // white on the fill accent (#232)
            t.TextWrapping = TextWrapping.NoWrap;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var content = t;
            var cell = new Border
            {
                Padding = new Thickness(2, 8, 2, 9),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(on ? Accent.Fill : Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
                Child = content,
            };
            Grid.SetColumn(cell, i);
            g.Children.Add(cell);
        }
        return g;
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

    /// <summary>
    /// A round picture. While it loads or when there's none: the standard blank user image with <paramref name="blank"/>
    /// (the profile, #84), otherwise initials on a plain circle.
    /// </summary>
    internal static Border Avatar(string? image, string? initials, double size, bool blank = false)
    {
        var circle = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = Brush("PanelBrush"),
            Child = blank ? BlankUser.Create(size) : new TextBlock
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

    /// <summary>Focus (#18): a white 3 px ring, a lighter surface and 1.04 scale.</summary>
    private const string PrimaryTag = "primary";

    /// <summary>Which row has focus (0 is the first).</summary>
    public int FocusedIndex => _index;

    private static void Highlight(Border b, bool selected, bool noGrow = false, bool compact = false)
    {
        b.BorderThickness = new Thickness(selected ? 3 : 0);
        if (b.Tag is PrimaryTag)
        {
            // #279: the main action is always filled in the accent; focus adds the white ring and the grow.
            b.Background = new SolidColorBrush(selected ? Accent.Fill : Accent.FillAt(0xD9));
            if (b.ScaleTransition is { } pt) pt.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
            b.Scale = selected && !noGrow ? new Vector3(1.02f, 1.02f, 1) : Vector3.One;
            return;
        }
        b.Background = new SolidColorBrush(compact
            ? selected ? Color.FromArgb(255, 0x1B, 0x26, 0x33) : Microsoft.UI.Colors.Transparent
            : selected ? Color.FromArgb(255, 0x2A, 0x30, 0x3C) : Color.FromArgb(255, 0x1C, 0x20, 0x29));
        if (b.ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
        b.Scale = selected && !noGrow ? new Vector3(1.04f, 1.04f, 1) : Vector3.One;
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
