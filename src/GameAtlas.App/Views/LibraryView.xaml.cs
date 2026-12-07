using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// The Library section, "All games" (#26): seven columns of the stores' own 2:3 posters on the shared 224 / 32 tile
/// grid (#61, #63). The Library never asks SteamGridDB for anything: posters come from the user's pick, the store's
/// files on this PC, or the art saved by the last sync, and otherwise the title on a generated colour.
/// X opens the game's options, Y changes the sort (recently played, A–Z, play time), LT/RT page through the grid and
/// B goes Home. Up from the top row reaches the filter pills, where Left and Right change the filter. The filter and
/// the focused game are kept for next time.
/// </summary>
public sealed partial class LibraryView : UserControl, IInputView
{
    /// <summary>Seven 224 px columns with 40 px gaps fill the 1808 px inside the 56 px margins at 1080p (#93).</summary>
    private const int Columns = 7;
    private static readonly LibrarySort[] Sorts = [LibrarySort.RecentlyPlayed, LibrarySort.Title, LibrarySort.PlayTime];

    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _shown = [];
    private IReadOnlyList<(LibraryFilter Filter, int Count)> _filters = [];
    private string _filterKey = LibraryFilter.All.Key;
    private LibrarySort _sort = LibrarySort.RecentlyPlayed;
    private int _index;
    private bool _covered;
    /// <summary>Focus is on the filter pills (Up from the top row), not the grid.</summary>
    private bool _inFilters;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;

    public LibraryView()
    {
        InitializeComponent();
        EdgeFade.Attach(Scroller); // soft edges instead of hard cuts (#108)
        // Sized after the layout pass, never inside it (#34): changing the grid's item size from SizeChanged can
        // start a layout cycle, which WinUI ends with a fail-fast.
        Scroller.SizeChanged += (_, e) => { var w = e.NewSize.Width; DispatcherQueue.TryEnqueue(() => SizeTiles(w)); };
        ApplyType();
        TypeScale.Changed += () => { ApplyType(); BuildFilters(); BuildSort(); };
        ControllerGlyphs.Changed += () => { BuildFilters(); BuildSort(); };
        UpdateHints();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        _games = games;
        Apply(keepSelection: true);
    }

    public void OnShown()
    {
        Select(_index, scroll: true);
        if (Motion.FirstVisit("library"))
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    /// <summary>
    /// The Library's entrance (#101): posters rise 14 px over 260 ms, row by row (80 ms a row, 25 ms a tile). Only the
    /// first screen (three rows); the rest appear as you scroll.
    /// </summary>
    private void PlayEntrance()
    {
        var tiles = new List<UIElement>();
        for (var i = 0; i < Math.Min(_shown.Count, Columns * 3); i++)
            if (Repeater.TryGetElement(i) is { } e) tiles.Add(e);
        Motion.Entrance(tiles, EntranceKind.Rise, TimeSpan.Zero, TimeSpan.FromMilliseconds(260), distance: 14,
            delay: i => TimeSpan.FromMilliseconds(80 * (i / Columns) + 25 * (i % Columns)));
    }

    /// <summary>The tile a launch flies out of (#32), when it's on screen.</summary>
    internal GameTile? TileFor(Game game)
    {
        var i = _shown.ToList().FindIndex(g => g.Id == game.Id);
        return i >= 0 && Repeater.TryGetElement(i) is GameTile tile ? tile : null;
    }

    /// <summary>The highlighted game (the Game drawer applies to it).</summary>
    internal Game? Selected => SelectionFollow.At(_shown, _index);

    /// <summary>A drawer is open: the focused tile drops to a faint outline (#18).</summary>
    public void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        SetTileFocus(_index, true);
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _shown.Count - 1;
        if (_inFilters)
        {
            switch (action)
            {
                case GameAction.Left: StepFilter(-1); break;
                case GameAction.Right: StepFilter(+1); break;
                case GameAction.Y: CycleSort(); break;
                case GameAction.Down or GameAction.A or GameAction.B:
                    sounds.Play(action == GameAction.B ? UiSound.Back : UiSound.Move);
                    SetFilterFocus(false);
                    break;
                case GameAction.Up: sounds.Play(UiSound.Bump); break;
                default: break;
            }
            return;
        }
        switch (action)
        {
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up:
                if (_index - Columns >= 0) Move(_index - Columns);
                else if (_filters.Count > 1) { sounds.Play(UiSound.Move); SetFilterFocus(true); }
                else sounds.Play(UiSound.Bump);
                break;
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            case GameAction.LT: Page(-1); break;
            case GameAction.RT: Page(1); break;
            // LB/RB switch sections (MainWindow). X: the game's options (#62, #63).
            case GameAction.X when _index <= last && last >= 0:
                sounds.Play(UiSound.Open);
                OptionsRequested?.Invoke(_shown[_index]);
                break;
            case GameAction.Y: CycleSort(); break;
            case GameAction.A when _index <= last && last >= 0:
                if (Repeater.TryGetElement(_index) is GameTile pressed) Motion.PressFeedback(pressed);
                LaunchRequested?.Invoke(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    private void CycleSort()
    {
        App.Services.Sounds.Play(UiSound.Page);
        _sort = Sorts[(Array.IndexOf(Sorts, _sort) + 1) % Sorts.Length];
        Apply(keepSelection: true);
    }

    /// <summary>Left/Right on the filter row: the next filter, shown at once.</summary>
    private void StepFilter(int step)
    {
        var i = _filters.ToList().FindIndex(f => f.Filter.Key == _filterKey);
        var next = i + step;
        if (next < 0 || next >= _filters.Count) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Page);
        _filterKey = _filters[next].Filter.Key;
        Apply(keepSelection: true);
    }

    /// <summary>Exactly one focused element (#18): the selected pill gets the ring and the tile drops to a faint outline.</summary>
    private void SetFilterFocus(bool on)
    {
        _inFilters = on;
        SetTileFocus(_index, true);
        BuildFilters();
        UpdateHints();
    }

    private void Move(int index)
    {
        var next = Math.Clamp(index, 0, Math.Max(0, _shown.Count - 1));
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        if (next != _index) Select(next, scroll: true);
    }

    /// <summary>LT/RT: a screenful of rows up or down, keeping the column.</summary>
    private void Page(int direction)
    {
        var step = GridLayout.MinItemHeight + GridLayout.MinRowSpacing;
        var rows = step > 0 ? Math.Max(1, (int)Math.Floor(Scroller.ViewportHeight / step)) : 2;
        var target = _index + direction * rows * Columns;
        if (target < 0) target = _index % Columns;
        if (target > _shown.Count - 1) target = _shown.Count - 1;
        App.Services.Sounds.Play(target == _index ? UiSound.Bump : UiSound.Page);
        if (target != _index) Select(target, scroll: true);
    }

    /// <summary>Re-renders visible tiles (e.g. the LS badge after a settings change).</summary>
    public void RefreshTiles()
    {
        for (var i = 0; i < _shown.Count; i++)
            if (Repeater.TryGetElement(i) is GameTile tile) tile.RefreshBadges();
    }

    private void ApplyType()
    {
        TypeScale.Style(TitleText, TypeScale.TitleToken);
        TypeScale.Style(MetaText, TypeScale.SecondaryToken);
        MetaText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        TypeScale.Tabular(MetaText);
        // Line the count up with the title's baseline: the difference between their descents.
        MetaText.Margin = new Thickness(0, 0, 0, Math.Max(0, Math.Round((TitleText.FontSize - MetaText.FontSize) * 0.22)));
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
    }

    private LibraryFilter? _lastFilter;

    private void Apply(bool keepSelection)
    {
        // #119: the highlight follows the game by id, not its old position in a list that has since changed.
        List<string> before = keepSelection ? _shown.Select(g => g.Id).ToList() : new();
        var beforeIndex = _index;
        _filters = LibraryGrid.Filters(_games);
        var filter = _filters.FirstOrDefault(f => f.Filter.Key == _filterKey).Filter ?? LibraryFilter.All;
        _filterKey = filter.Key;
        var changed = _shown.Count > 0 && _lastFilter is not null && filter.Key != _lastFilter.Key;
        _lastFilter = filter;
        _shown = LibraryGrid.Apply(_games, filter, _sort);

        Repeater.ItemsSource = _shown;
        // A new filter crossfades the grid in 150 ms (#101).
        if (changed) Motion.Entrance([Repeater], EntranceKind.Fade, TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
        EmptyText.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var installed = _games.Count(g => g.IsInstalled);
        MetaText.Text = $"{Count(_games.Count)} · {installed} installed";
        BuildFilters();
        BuildSort();

        var keep = before.Count == 0 ? -1 : SelectionFollow.IndexAfter(before, beforeIndex, _shown.Select(g => g.Id).ToList());
        _index = Math.Max(0, keep);
        if (keep < 0) Scroller.ChangeView(null, 0, null, true);
        Select(_index, scroll: keep >= 0);
    }

    private static string Count(int n) => n == 1 ? "1 game" : $"{n} games";

    private void Select(int index, bool scroll)
    {
        if (_shown.Count == 0) return;
        SetTileFocus(_index, false);
        _index = Math.Clamp(index, 0, _shown.Count - 1);
        SetTileFocus(_index, true);
        UpdateHints();
        if (!scroll) return;
        // After the current layout pass (#34): the grid may not be laid out yet when the Library is first shown.
        var target = _index;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (target != _index || target >= _shown.Count || !IsLoaded) return;
            try
            {
                var element = Repeater.GetOrCreateElement(target);
                element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = Motion.Allowed });
            }
            catch (Exception ex) { CrashLog.Write("Library scroll", ex); }
        });
    }

    /// <summary>A on a game you own but haven't installed hands off to its store's installer (#27).</summary>
    private void UpdateHints()
    {
        if (_inFilters) { Hints.SetHints(("◀▶", "Filter"), ("Y", "Sort"), ("B", "Back to games")); return; }
        var install = _index < _shown.Count && !_shown[_index].IsInstalled;
        // As in the mockup (#63): LT/RT still page, but aren't listed.
        Hints.SetHints(("≡", "Menu"), ("X", "Game options"), ("Y", "Sort"), ("B", "Home"), ("A", install ? "Install" : "Play"));
    }

    private void SetTileFocus(int index, bool focused)
    {
        if (Repeater.TryGetElement(index) is GameTile tile) tile.FocusLevel = FocusFor(focused);
    }

    private TileFocus FocusFor(bool mine) => !mine ? TileFocus.None : _covered || _inFilters ? TileFocus.Current : TileFocus.Focused;

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not GameTile tile) return;
        var index = args.Index;
        tile.FocusScale = GridFocusScale;
        tile.Shape = TileShape.Poster;
        if (_tileSize > 0) SizeTile(tile);
        tile.SetGame(_shown[index]);
        tile.FocusLevel = FocusFor(index == _index);
        tile.Tapped -= OnTileTapped;
        tile.Tapped += OnTileTapped;
    }

    private void OnTileTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        if (index == _index) LaunchRequested?.Invoke(_shown[index]);
        else Select(index, scroll: true);
    }

    private double _tileSize;

    /// <summary>Focused tiles grow by the grid rule's 1.04 (#61).</summary>
    private const float GridFocusScale = TileGrid.FocusScale;

    /// <summary>
    /// Seven columns that fill the width exactly, at the shared grid's 224 : 32 ratio (#61): 224 × 336 posters 32 px apart at
    /// 1080p, both scaling with the window. The size is rounded to whole device pixels, only applied when it changes,
    /// and set on the tiles themselves, so the grid never measures them bigger than this (#34).
    /// </summary>
    private void SizeTiles(double width)
    {
        if (width <= 0) return;
        var scale = XamlRoot?.RasterizationScale ?? 1;
        // 2 px of slack, so rounding can't drop the grid to six columns.
        var inner = width - Repeater.Margin.Left - Repeater.Margin.Right - 2;
        var (size, gap) = TileGrid.Fit(inner, Columns, scale);
        if (size <= 0 || (Math.Abs(size - _tileSize) < 0.5 && GridLayout.MinColumnSpacing == gap)) return;
        _tileSize = size;
        GridLayout.MinColumnSpacing = gap;
        GridLayout.MinRowSpacing = TileGrid.RowGapFor(gap);
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = TileGrid.PosterHeight(size);
        for (var i = 0; i < _shown.Count; i++)
            if (Repeater.TryGetElement(i) is GameTile tile) SizeTile(tile);
    }

    /// <summary>A 2:3 poster on the grid's column (#63): 224 × 336 at 1080p.</summary>
    private void SizeTile(GameTile tile)
    {
        tile.Width = _tileSize;
        tile.Height = TileGrid.PosterHeight(_tileSize);
        tile.SetDecodeWidth((int)Math.Round(_tileSize * GridFocusScale * (XamlRoot?.RasterizationScale ?? 1)));
    }

    private static readonly Color PillSelected = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);
    private static readonly Color PillInk = Color.FromArgb(255, 0x0B, 0x0E, 0x13);

    /// <summary>
    /// One pill per filter (#35), as in the mockup: a 48 px rounded rectangle (22 px corners, measured against the mockup; never more than half the
    /// height, which WinUI draws as an ellipse), 20 px in from each side, 12 px apart. Store pills lead with the
    /// store's mark in a 26 px rounded square (the official file when packaged, else the same monogram as the tiles). The selected
    /// pill is white with dark text; teal stays for focus and the primary action. Counts are the label's colour at
    /// 75 %. X is in the hint bar, not the row.
    /// </summary>
    private void BuildFilters()
    {
        FilterRow.Children.Clear();
        foreach (var (filter, count) in _filters)
        {
            var active = filter.Key == _filterKey;
            var ink = active ? PillInk : TypeScale.Primary;
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            if (filter.Store is { } store)
            {
                // Stores are shown by their logo only, never their name (the name is the accessible name).
                content.Children.Add(StoreSquare(store, active));
            }
            else content.Children.Add(PillText(filter.Label, ink, FontWeights.SemiBold));
            var countText = PillText(count.ToString(), ink, FontWeights.Normal);
            countText.Opacity = 0.75;
            content.Children.Add(countText);
            var key = filter.Key;
            var height = Math.Round(48 * Math.Max(1, TypeScale.Factor * 0.9));
            var radius = Math.Min(Math.Round(height * 22 / 48), height / 2);
            var pill = new Border
            {
                Height = height,
                Padding = new Thickness(20, 0, 20, 0), // + the 1 px border: 21 px, as in the mockup
                CornerRadius = new CornerRadius(radius),
                Background = new SolidColorBrush(active ? PillSelected : Color.FromArgb(255, 0x1C, 0x1F, 0x23)),
                BorderBrush = new SolidColorBrush(active ? PillSelected : Color.FromArgb(255, 0x3C, 0x3F, 0x41)),
                BorderThickness = new Thickness(1),
                Child = content,
            };
            UIElement item = pill;
            if (active && _inFilters)
            {
                // Focused pill (Up from the grid): the same 3 px ring as a focused tile, just outside the pill.
                item = new Grid
                {
                    Children =
                    {
                        pill,
                        new Border
                        {
                            Margin = new Thickness(-5), CornerRadius = new CornerRadius(radius + 5),
                            BorderThickness = new Thickness(TileGrid.Ring), BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                            IsHitTestVisible = false,
                        },
                    },
                };
            }
            AutomationProperties.SetName(pill, $"{filter.Label}, {Count(count)}{(active ? ", selected" : "")}");
            pill.Tapped += (_, _) => { _filterKey = key; Apply(keepSelection: true); };
            FilterRow.Children.Add(item);
        }
    }

    /// <summary>The store's mark in a 26 px rounded square: grey, or dark on the selected (white) pill.</summary>
    private static Border StoreSquare(StoreId store, bool onLight)
    {
        var size = Math.Round(26 * Math.Max(1, TypeScale.Factor * 0.9));
        // The store's own logo when it's packaged: shown as is, a little larger, with no square behind it.
        if (StoreIcons.Mark(store) is not null)
        {
            var logo = StoreIcons.Logo(store, Math.Round(size * 1.08));
            return new Border { Child = logo, VerticalAlignment = VerticalAlignment.Center };
        }
        var markColor = TypeScale.Primary; // light on both: the square is dark on the white pill, translucent otherwise
        UIElement mark;
        if (StoreIcons.Monogram(store) is { } letter)
            mark = new TextBlock
            {
                Text = letter,
                FontFamily = TypeScale.DisplayFont,
                FontWeight = FontWeights.Bold,
                FontSize = Math.Round(size * 0.58),
                Foreground = new SolidColorBrush(markColor),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
            };
        else
            mark = new FontIcon { Glyph = StoreIcons.FallbackGlyph(store), FontSize = Math.Round(size * 0.55), Foreground = new SolidColorBrush(markColor) };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(Math.Round(size / 4)),
            Background = new SolidColorBrush(onLight ? Color.FromArgb(255, 0x14, 0x17, 0x1E) : Color.FromArgb(255, 0x3C, 0x3F, 0x41)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = mark,
        };
    }

    private void BuildSort()
    {
        SortPanel.Children.Clear();
        SortPanel.Children.Add(Glyph("Y", Color.FromArgb(255, 0xE8, 0xB9, 0x31)));
        SortPanel.Children.Add(PillText("Sort:", TypeScale.SecondaryColor, FontWeights.Medium));
        SortPanel.Children.Add(PillText(LibraryGrid.Label(_sort), TypeScale.Primary, FontWeights.SemiBold));
    }

    private static TextBlock PillText(string text, Color color, Windows.UI.Text.FontWeight weight)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(18),
            FontWeight = weight,
            Foreground = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
        };
        TypeScale.Tabular(t);
        return t;
    }

    private static Border Glyph(string button, Color fill)
    {
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var ps = ControllerGlyphs.Kind == ControllerKind.PlayStation;
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(ps ? Color.FromArgb(255, 0x1E, 0x23, 0x2C) : fill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = ControllerGlyphs.Label(button),
                FontFamily = TypeScale.UiFont,
                FontSize = Math.Round(size * 0.56),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ps ? TypeScale.Primary : Color.FromArgb(255, 0x0B, 0x0E, 0x13)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }
}
