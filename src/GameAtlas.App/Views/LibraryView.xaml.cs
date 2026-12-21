using Microsoft.UI;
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
/// X opens the game's options, Y changes the sort (recently played, A–Z, play time), LT/RT switch the view pill
/// (All, Installed, each store; #152) and B goes Home. The pills are never in the D-pad's way. The filter and the
/// focused game are kept for next time.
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
    /// <summary>#307: the platform chosen on the Other platforms pill's filter row; null for all of them.</summary>
    private string? _platform;
    private IReadOnlyList<(string? Platform, string Label, int Count)> _platforms = [];
    private int _index;
    private bool _covered;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;
    /// <summary>#310: A on a game in Library › Updates: update it without starting it.</summary>
    public event Action<Game>? UpdateRequested;
    /// <summary>#310: Y in Library › Updates: update every game there.</summary>
    public event Action<IReadOnlyList<Game>>? UpdateAllRequested;
    /// <summary>#339: A on the "Add a game" tile at the end of Installed.</summary>
    public event Action? AddGameRequested;

    private static bool IsAdd(Game g) => GameAtlas.Core.OtherPlatforms.AddedGames.IsAddTile(g);

    /// <summary>#310: on the Updates pill, A updates the focused game and Y updates them all.</summary>
    private bool OnUpdates => _filterKey == LibraryFilter.Updates.Key;

    public LibraryView()
    {
        InitializeComponent();
        EdgeFade.Attach(Scroller, top: EdgeFade.GridFade, bottom: EdgeFade.GridFade, eased: true); // soft edges instead of hard cuts (#108); 120 px like Home's wall (#359)
        Pills.Requested += i => { if (i < _filters.Count) ShowFilter(i); };
        PageLayout.Changed += PlaceRows;
        Loaded += (_, _) => PlaceRows();
        // Sized after the layout pass, never inside it (#34): changing the grid's item size from SizeChanged can
        // start a layout cycle, which WinUI ends with a fail-fast.
        Scroller.SizeChanged += (_, e) => { var w = e.NewSize.Width; DispatcherQueue.TryEnqueue(() => SizeTiles(w)); };
        ApplyType();
        TypeScale.Changed += ApplyType;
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

    /// <summary>The highlighted game (Game options apply to it).</summary>
    internal Game? Selected => SelectionFollow.At(_shown, _index) is { } g && !IsAdd(g) ? g : null;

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
            case GameAction.Up:
                if (_index - Columns >= 0) Move(_index - Columns); else TopBarFocus.Request(); // #164
                break;
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            case GameAction.LT: StepFilter(-1); break;
            case GameAction.RT: StepFilter(+1); break;
            // LB/RB switch sections (MainWindow). X: the game's options (#62, #63).
            case GameAction.X when _index <= last && last >= 0 && IsAdd(_shown[_index]):
                sounds.Play(UiSound.Bump);
                break;
            case GameAction.X when _index <= last && last >= 0:
                sounds.Play(UiSound.Open);
                OptionsRequested?.Invoke(_shown[_index]);
                break;
            case GameAction.Y when OnUpdates:
                sounds.Play(UiSound.Confirm);
                UpdateAllRequested?.Invoke(_shown);
                break;
            case GameAction.Y: CycleSort(); break;
            case GameAction.A when _index <= last && last >= 0:
                if (Repeater.TryGetElement(_index) is GameTile pressed) Motion.PressFeedback(pressed);
                Activate(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    /// <summary>A (or a tap on the focused tile): Play, or on the Updates pill (#310) update a game whose update waits.</summary>
    private void Activate(Game game)
    {
        if (IsAdd(game)) { App.Services.Sounds.Play(UiSound.Open); AddGameRequested?.Invoke(); return; }
        if (OnUpdates && game.Install == InstallState.UpdateAvailable) { App.Services.Sounds.Play(UiSound.Confirm); UpdateRequested?.Invoke(game); }
        else LaunchRequested?.Invoke(game);
    }

    private void CycleSort()
    {
        App.Services.Sounds.Play(UiSound.Page);
        _sort = Sorts[(Array.IndexOf(Sorts, _sort) + 1) % Sorts.Length];
        Apply(keepSelection: true);
    }

    /// <summary>LT/RT (#152): the previous or next view pill, shown at once; a bump at either end.</summary>
    private void StepFilter(int step)
    {
        // #307: on Other platforms, LT/RT go through its platforms first (All → PS1 → SNES…), then on to the next pill.
        if (_filterKey == LibraryGrid.OtherKey && _platforms.Count > 1)
        {
            var at = Math.Max(0, _platforms.ToList().FindIndex(p => p.Platform == _platform));
            var to = at + step;
            if (to >= 0 && to < _platforms.Count) { ShowPlatform(_platforms[to].Platform); return; }
        }
        if (Pills.Step(step) is not { } next || next >= _filters.Count) { App.Services.Sounds.Play(UiSound.Bump); return; }
        ShowFilter(next);
    }

    private void ShowPlatform(string? platform)
    {
        App.Services.Sounds.Play(UiSound.Page);
        _platform = platform;
        Apply(keepSelection: false);
    }

    private void ShowFilter(int index)
    {
        App.Services.Sounds.Play(UiSound.Page);
        var key = _filters[index].Filter.Key;
        // Coming to Other platforms with LT from the pill after it starts on its last platform, so LT keeps going back.
        if (key == LibraryGrid.OtherKey && key != _filterKey)
        {
            var platforms = GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.PlatformFilters(_games);
            var cameBack = _filters.ToList().FindIndex(f => f.Filter.Key == _filterKey) > index;
            _platform = cameBack && platforms.Count > 0 ? platforms[^1].Platform : null;
        }
        _filterKey = key;
        Apply(keepSelection: true);
    }

    /// <summary>#152: the pills 24 px under the tabs and the first row of posters 24 px under the pills (164 px at 1080p).</summary>
    private void PlaceRows()
    {
        PillRow.Margin = new Thickness(PageLayout.Margin, PageLayout.PillsY, PageLayout.Margin, 0);
        PillRow.Height = PageLayout.PillHeight;
        Repeater.Margin = new Thickness(PageLayout.Margin, PageLayout.Gap, PageLayout.Margin, 32);
        PlatformRow.Margin = new Thickness(PageLayout.Margin, 16, PageLayout.Margin, 0);
        UpdatesLine.Margin = new Thickness(PageLayout.Margin, 14, PageLayout.Margin, 0);
        if (Scroller.ActualWidth > 0) SizeTiles(Scroller.ActualWidth);
    }

    private void Move(int index)
    {
        var next = Math.Clamp(index, 0, Math.Max(0, _shown.Count - 1));
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        if (next != _index) Select(next, scroll: true);
    }

    private void ApplyType()
    {
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        TypeScale.Style(UpdatesLine, TypeScale.BodyToken);
        UpdatesLine.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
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
        _platforms = filter.Key == LibraryGrid.OtherKey
            ? GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.PlatformFilters(_games)
            : [];
        if (_platform is not null && !_platforms.Any(p => p.Platform == _platform)) _platform = null;
        _shown = LibraryGrid.Apply(_games, filter, _sort, filter.Key == LibraryGrid.OtherKey ? _platform : null);
        var empty = _shown.Count == 0;
        // #339: Installed ends with the "Add a game" tile.
        if (filter.Key == LibraryFilter.Installed.Key) _shown = [.. _shown, GameAtlas.Core.OtherPlatforms.AddedGames.AddTile];
        BuildPlatformRow();
        UpdatesLine.Text = filter.UpdatesOnly ? LibraryGrid.UpdatesLine(_shown) : "";
        UpdatesLine.Visibility = filter.UpdatesOnly ? Visibility.Visible : Visibility.Collapsed;

        // #318: a List<Game> by its own type, so CsWinRT can generate its WinRT interface ahead of time; behind
        // IReadOnlyList<Game> a Native AOT build can't hand it to XAML, and the grid (and everything after) stays empty.
        List<Game> items = [.. _shown];
        Repeater.ItemsSource = items;
        // A new filter crossfades the grid in 150 ms (#101).
        if (changed) Motion.Entrance([Repeater], EntranceKind.Fade, TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
        EmptyText.Visibility = empty && _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BuildFilters();

        var keep = before.Count == 0 ? -1 : SelectionFollow.IndexAfter(before, beforeIndex, _shown.Select(g => g.Id).ToList());
        _index = Math.Max(0, keep);
        if (keep < 0) Scroller.ChangeView(null, 0, null, true);
        Select(_index, scroll: keep >= 0);
    }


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
        if (_index < _shown.Count && IsAdd(_shown[_index]))
        {
            Hints.SetHints(("Y", $"Sort: {LibraryGrid.Label(_sort)}"), ("B", "Home"), ("A", "Add a game"));
            return;
        }
        // As in the mockup (#63): LT/RT (the view pills) show on the pill row, not here.
        var hints = new List<(string, string)>();
        // #307: a game from Other platforms says which program it opens with.
        if (_index < _shown.Count && _shown[_index].Other is { } other)
            hints.Add(("", GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.OpensWith(other)));
        if (OnUpdates)
        {
            // #310: as in the mockup: A Update, Y Update all, X Game options, B Back.
            var updating = _index < _shown.Count && _shown[_index].Install == InstallState.Updating;
            hints.AddRange([("X", "Game options"), ("Y", "Update all"), ("B", "Home"), ("A", updating ? "Progress" : "Update")]);
        }
        else hints.AddRange([("X", "Game options"), ("Y", $"Sort: {LibraryGrid.Label(_sort)}"), ("B", "Home"), ("A", install ? "Install" : "Play")]);
        Hints.SetHints([.. hints]);
    }

    /// <summary>
    /// #307: the platform chips under the Other platforms pill: "All 169", "PS1 42"… Platforms are text, never a
    /// console logo. The chosen chip is outlined in the accent.
    /// </summary>
    private void BuildPlatformRow()
    {
        PlatformRow.Children.Clear();
        PlatformRow.Visibility = _platforms.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_platforms.Count <= 1) return;
        foreach (var (platform, label, count) in _platforms)
        {
            var on = platform == _platform;
            var text = new TextBlock { FontFamily = TypeScale.UiFont, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
            text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = label, FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"  {count}", Foreground = new SolidColorBrush(TypeScale.SecondaryColor) });
            var chip = new Border
            {
                Padding = new Thickness(14, 6, 14, 7),
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(on ? (byte)0x33 : (byte)0x1A, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(on ? Accent.Line : Colors.Transparent),
                BorderThickness = new Thickness(1.5),
                Child = text,
            };
            AutomationProperties.SetName(chip, $"{label}, {count} games");
            var chosen = platform;
            chip.Tapped += (_, e) => { e.Handled = true; if (chosen != _platform) ShowPlatform(chosen); };
            PlatformRow.Children.Add(chip);
        }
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
        tile.FocusScale = GridFocusScale;
        tile.Shape = TileShape.Poster;
        if (_tileSize > 0) SizeTile(tile);
        tile.SetGame(_shown[index]);
        tile.FocusLevel = FocusFor(index == _index);
        tile.Tapped -= OnTileTapped;
        tile.Tapped += OnTileTapped;
        tile.PointerEntered -= OnTileHovered;
        tile.PointerEntered += OnTileHovered;
        tile.RightTapped -= OnTileRightTapped;
        tile.RightTapped += OnTileRightTapped;
    }

    /// <summary>#292: the mouse moves the focus (only after it moved, never as the grid scrolls under a still pointer).</summary>
    private void OnTileHovered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast) return;
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index >= 0 && index != _index) Select(index, scroll: false);
    }

    /// <summary>#292: right-click opens Game options for that game.</summary>
    private void OnTileRightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0 || index >= _shown.Count || IsAdd(_shown[index])) return;
        e.Handled = true;
        if (index != _index) Select(index, scroll: false);
        App.Services.Sounds.Play(UiSound.Open);
        OptionsRequested?.Invoke(_shown[index]);
    }

    private void OnTileTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        if (index == _index) Activate(_shown[index]);
        else Select(index, scroll: true);
    }

    private double _tileSize;

    /// <summary>Focused tiles grow by the grid rule's 1.04 (#61); #350: less when Tile spacing is Tight.</summary>
    private static float GridFocusScale => TileGrid.Focus;

    /// <summary>
    /// #350: Settings › Appearance › Tile spacing changed: the grid takes the new gaps and tile size at once. The
    /// focused game stays focused and is kept in view.
    /// </summary>
    public void SetSpacing()
    {
        for (var i = 0; i < _shown.Count; i++)
            if (Repeater.TryGetElement(i) is GameTile tile) tile.FocusScale = GridFocusScale;
        _tileSize = 0; // size again even if the tile width rounds the same
        if (Scroller.ActualWidth > 0) SizeTiles(Scroller.ActualWidth);
        if (Repeater.TryGetElement(_index) is FrameworkElement focused)
            focused.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = false });
    }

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

    /// <summary>
    /// The view pills (#152): one per filter with its count, on the shared <see cref="ViewPills"/>. Stores are shown by
    /// their logo only, never their name (the name is the pill's accessible name).
    /// </summary>
    private void BuildFilters()
    {
        var selected = Math.Max(0, _filters.ToList().FindIndex(f => f.Filter.Key == _filterKey));
        Pills.SetItems(_filters.Select(f => new ViewPill(f.Filter.Label, f.Count,
            f.Filter.Store is StoreId.Other ? null : f.Filter.Store)).ToList(), selected);
    }
}
