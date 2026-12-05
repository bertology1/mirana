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
/// The Library section, "All games" (#26): a six-column grid of square tiles, 24 px apart. X changes the filter
/// (All, Installed, each store, with counts), Y the sort (recently played, A–Z, play time), LT/RT page through the
/// grid, B goes Home; the filter and the focused game are kept for next time.
/// </summary>
public sealed partial class LibraryView : UserControl, IInputView
{
    private const int Columns = 6;
    private static readonly LibrarySort[] Sorts = [LibrarySort.RecentlyPlayed, LibrarySort.Title, LibrarySort.PlayTime];

    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _shown = [];
    private IReadOnlyList<(LibraryFilter Filter, int Count)> _filters = [];
    private string _filterKey = LibraryFilter.All.Key;
    private LibrarySort _sort = LibrarySort.RecentlyPlayed;
    private int _index;
    private bool _covered;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;

    public LibraryView()
    {
        InitializeComponent();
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

    public void OnShown() => Select(_index, scroll: true);

    /// <summary>The highlighted game (the Game drawer applies to it).</summary>
    internal Game? Selected => _index >= 0 && _index < _shown.Count ? _shown[_index] : null;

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
        switch (action)
        {
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up: if (_index - Columns >= 0) Move(_index - Columns); else sounds.Play(UiSound.Bump); break;
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            case GameAction.LT: Page(-1); break;
            case GameAction.RT: Page(1); break;
            // LB/RB switch sections (MainWindow); the game's options are in the Game drawer (Menu).
            case GameAction.X when _filters.Count > 1:
                sounds.Play(UiSound.Page);
                var i = _filters.ToList().FindIndex(f => f.Filter.Key == _filterKey);
                _filterKey = _filters[(i + 1) % _filters.Count].Filter.Key;
                Apply(keepSelection: true);
                break;
            case GameAction.Y:
                sounds.Play(UiSound.Page);
                _sort = Sorts[(Array.IndexOf(Sorts, _sort) + 1) % Sorts.Length];
                Apply(keepSelection: true);
                break;
            case GameAction.A when _index <= last && last >= 0:
                if (Repeater.TryGetElement(_index) is GameTile pressed) Motion.PressFeedback(pressed);
                LaunchRequested?.Invoke(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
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
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
    }

    private void Apply(bool keepSelection)
    {
        var selectedId = keepSelection ? Selected?.Id : null;
        _filters = LibraryGrid.Filters(_games);
        var filter = _filters.FirstOrDefault(f => f.Filter.Key == _filterKey).Filter ?? LibraryFilter.All;
        _filterKey = filter.Key;
        _shown = LibraryGrid.Apply(_games, filter, _sort);

        Repeater.ItemsSource = _shown;
        EmptyText.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var installed = _games.Count(g => g.IsInstalled);
        MetaText.Text = $"{Count(_games.Count)} · {installed} installed";
        BuildFilters();
        BuildSort();

        var keep = selectedId is null ? -1 : _shown.ToList().FindIndex(g => g.Id == selectedId);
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
        var install = _index < _shown.Count && !_shown[_index].IsInstalled;
        Hints.SetHints(("☰", "Menu"), ("X", "Filter"), ("Y", "Sort"), ("B", "Home"), ("A", install ? "Install" : "Play"));
    }

    private void SetTileFocus(int index, bool focused)
    {
        if (Repeater.TryGetElement(index) is GameTile tile) tile.FocusLevel = FocusFor(focused);
    }

    private TileFocus FocusFor(bool mine) => !mine ? TileFocus.None : _covered ? TileFocus.Current : TileFocus.Focused;

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not GameTile tile) return;
        var index = args.Index;
        if (_tileSize > 0) { tile.Width = tile.Height = _tileSize; tile.SetDecodeWidth((int)Math.Round(_tileSize * 1.08)); }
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

    /// <summary>
    /// Exactly six square columns at any window size and display scale (about 279 px at 1080p). The size is rounded to
    /// whole device pixels, only applied when it changes, and set on the tiles themselves, so the grid never measures
    /// them bigger than this (#34).
    /// </summary>
    private void SizeTiles(double width)
    {
        if (width <= 0) return;
        var scale = XamlRoot?.RasterizationScale ?? 1;
        // 2 px of slack, so rounding can't drop the grid to five columns.
        var inner = width - Repeater.Margin.Left - Repeater.Margin.Right - 2;
        var size = Math.Floor((inner - (Columns - 1) * GridLayout.MinColumnSpacing) / Columns * scale) / scale;
        if (size <= 0 || Math.Abs(size - _tileSize) < 0.5) return;
        _tileSize = size;
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = size;
        for (var i = 0; i < _shown.Count; i++)
            if (Repeater.TryGetElement(i) is GameTile tile) { tile.Width = tile.Height = size; tile.SetDecodeWidth((int)Math.Round(size * 1.08)); }
    }

    /// <summary>X glyph, then one pill per filter: the store's logo where there is one, the name and the count.</summary>
    private void BuildFilters()
    {
        FilterRow.Children.Clear();
        FilterRow.Children.Add(Glyph("X", Color.FromArgb(255, 0x3A, 0x8D, 0xDE)));
        foreach (var (filter, count) in _filters)
        {
            var active = filter.Key == _filterKey;
            var ink = active ? Color.FromArgb(255, 0x0B, 0x0E, 0x13) : TypeScale.SecondaryColor;
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (filter.Store is { } store && StoreIcons.Mark(store) is { } mark && !active)
                content.Children.Add(new Image { Source = mark, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(PillText(filter.Label, ink, FontWeights.SemiBold));
            content.Children.Add(PillText(count.ToString(), active ? ink : TypeScale.OverlineColor, FontWeights.Normal));
            var key = filter.Key;
            var pill = new Border
            {
                Padding = new Thickness(18, 8, 18, 9),
                CornerRadius = new CornerRadius(999),
                Background = active
                    ? (Brush)Application.Current.Resources["AccentBrush"]
                    : new SolidColorBrush(Color.FromArgb(0xCC, 0x16, 0x19, 0x21)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(active ? 0 : 1),
                Child = content,
            };
            AutomationProperties.SetName(pill, $"{filter.Label}, {count} games{(active ? ", selected" : "")}");
            pill.Tapped += (_, _) => { _filterKey = key; Apply(keepSelection: true); };
            FilterRow.Children.Add(pill);
        }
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
