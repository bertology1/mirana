using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// The Library section: the stores' own 2:3 posters, six to a row (five on a TV or monitor), with the rail of
/// categories on the left (#371): All games, Installed, Updates, Favourites, each store, Other platforms and the
/// player's collections (#372). The Library never asks SteamGridDB for anything: posters come from the user's pick,
/// the store's files on this PC, or the art saved by the last sync, and otherwise the title on a generated colour.
/// X opens the game's options, Y changes the sort, LT/RT step to the previous or next category and B goes Home.
/// ▲ from the first row goes to the platforms (Other platforms only), then the chips, then the top bar. A new ◀ from
/// the first column opens the rail; a held one stops there. The category and the focused game are kept for next time.
/// </summary>
public sealed partial class LibraryView : UserControl, IInputView
{
    private static readonly LibrarySort[] Sorts = [LibrarySort.RecentlyPlayed, LibrarySort.Title, LibrarySort.PlayTime];

    /// <summary>What has the focus. Only one does; B goes from the chips, platforms and rail back to the grid.</summary>
    private enum Zone { Grid, Platforms, Chips, AddGames, Rail }

    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _shown = [];
    private IReadOnlyList<RailItem> _items = [];
    private IReadOnlyDictionary<string, PlayStatus> _statuses = new Dictionary<string, PlayStatus>();
    private IReadOnlyDictionary<LibraryChip, int> _chipCounts = new Dictionary<LibraryChip, int>();
    private string _filterKey = LibraryFilter.All.Key;
    private LibrarySort _sort = LibrarySort.RecentlyPlayed;
    private LibraryChip _chip = LibraryChip.All;
    /// <summary>#307: the platform chosen in Other platforms; null for all of them.</summary>
    private string? _platform;
    private IReadOnlyList<(string? Platform, string Label, int Count)> _platforms = [];
    private Zone _zone = Zone.Grid;
    private int _chipFocus, _platformFocus;
    private int _index;
    private bool _covered;
    private LibraryLayout _layout = LibraryLayout.Handheld;
    private double _scale = 1;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;
    /// <summary>#310: A on a game in Library › Updates: update it without starting it.</summary>
    public event Action<Game>? UpdateRequested;
    /// <summary>#310: Y in Library › Updates: update every game there.</summary>
    public event Action<IReadOnlyList<Game>>? UpdateAllRequested;
    /// <summary>#339: A on the "Add a game" tile at the end of Installed.</summary>
    public event Action? AddGameRequested;
    /// <summary>#372: + in the rail.</summary>
    public event Action? CreateCollectionRequested;
    /// <summary>#372: X on one of the player's collections in the rail (its id).</summary>
    public event Action<string>? EditCollectionRequested;
    /// <summary>#372: Add games in an empty collection (its id).</summary>
    public event Action<string>? AddToCollectionRequested;

    private static bool IsAdd(Game g) => GameAtlas.Core.OtherPlatforms.AddedGames.IsAddTile(g);

    private int Columns => _layout.Columns;

    private RailItem? Current => _items.Count == 0 ? null : _items[LibraryRail.IndexOf(_items, _filterKey)];

    /// <summary>#310: in Updates, A updates the focused game and Y updates them all.</summary>
    private bool OnUpdates => _filterKey == LibraryFilter.Updates.Key;

    public LibraryView()
    {
        InitializeComponent();
        EdgeFade.Attach(Scroller, top: EdgeFade.GridFade, bottom: EdgeFade.GridFade, eased: true); // soft edges instead of hard cuts (#108); like Home's wall (#359)
        Scrim.OpacityTransition = new ScalarTransition { Duration = LibraryRailView.OpenTime };
        Rail.Chosen += i => ShowCategory(_items[i].Key, focusFirst: true);
        Rail.CreateRequested += () => { if (_zone != Zone.Rail) OpenRail(); Rail.FocusOn(LibraryRailView.Plus); UpdateHints(); Create(); };
        Rail.EditRequested += i => { if (_zone != Zone.Rail) OpenRail(); Rail.FocusOn(i); UpdateHints(); EditFocused(); };
        PageLayout.Changed += PlaceRows;
        DockState.Changed += PlaceRows;
        Loaded += (_, _) => PlaceRows();
        // Sized after the layout pass, never inside it (#34): changing the grid's item size from SizeChanged can
        // start a layout cycle, which WinUI ends with a fail-fast.
        Scroller.SizeChanged += (_, e) => { if (e.NewSize.Width != e.PreviousSize.Width) DispatcherQueue.TryEnqueue(PlaceRows); };
        ApplyType();
        TypeScale.Changed += () => { ApplyType(); _tileSize = 0; PlaceRows(); BuildChips(); BuildPlatformRow(); BuildHeading(); };
        ControllerGlyphs.Changed += () => { BuildHeading(); if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection(); };
        UpdateHints();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        _games = games;
        Apply(keepSelection: true);
    }

    /// <summary>#371: each game's progress, for the chips (Not played, In progress, Beaten).</summary>
    public void SetStatuses(IReadOnlyDictionary<string, PlayStatus> statuses)
    {
        _statuses = statuses;
        Apply(keepSelection: true);
    }

    /// <summary>Favourites or a collection changed: the rail, the count and the games shown.</summary>
    public void RefreshCategories() => Apply(keepSelection: true);

    /// <summary>#372: opens a category from outside, with the focus on its first game (or Add games).</summary>
    public void OpenCollection(string id) => ShowCategory(LibraryRail.CollectionPrefix + id, focusFirst: true, sound: false);

    /// <summary>#372: after a collection is deleted, the focus is on the tile above it, in the open rail.</summary>
    public string? KeyAbove(string id) => _items.Count == 0 ? null : LibraryRail.KeyAbove(_items, LibraryRail.CollectionPrefix + id);

    public void FocusRail(string? key)
    {
        if (_zone != Zone.Rail) OpenRail();
        Rail.FocusOn(key is null ? LibraryRailView.Plus : LibraryRail.IndexOf(_items, key));
        UpdateHints();
    }

    public void OnShown()
    {
        if (_zone == Zone.Rail) CloseRail(); // back from another section: the grid, not a menu left open
        PlaceRows();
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

    private LibraryCell? CellAt(int index) => index >= 0 && index < _shown.Count ? Repeater.TryGetElement(index) as LibraryCell : null;

    /// <summary>The tile a launch flies out of (#32), when it's on screen.</summary>
    internal GameTile? TileFor(Game game) => CellAt(_shown.ToList().FindIndex(g => g.Id == game.Id))?.Tile;

    /// <summary>The highlighted game (Game options apply to it).</summary>
    internal Game? Selected => SelectionFollow.At(_shown, _index) is { } g && !IsAdd(g) ? g : null;

    /// <summary>A drawer is open: the focused tile drops to a faint outline (#18).</summary>
    public void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        SetTileFocus(_index, true);
        BuildChips();
        BuildPlatformRow();
        if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection();
    }

    // ---- Input ----------------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        // LT/RT: the previous or next category from anywhere, in one press (#371). LB/RB switch sections (MainWindow).
        if (action is GameAction.LT or GameAction.RT) { StepCategory(action == GameAction.LT ? -1 : +1); return; }
        switch (_zone)
        {
            case Zone.Rail: OnRail(action); break;
            case Zone.Chips: OnChips(action, LibraryRail.Chips.Count, ref _chipFocus, () => ShowChip(LibraryRail.Chips[_chipFocus])); break;
            case Zone.Platforms: OnChips(action, _platforms.Count, ref _platformFocus, () => ShowPlatform(_platforms[_platformFocus].Platform)); break;
            case Zone.AddGames: OnEmptyCollection(action); break;
            default: OnGrid(action); break;
        }
    }

    private void OnGrid(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _shown.Count - 1;
        switch (action)
        {
            case GameAction.Left when _index % Columns == 0:
                SidebarFocus.Request(); // #382; a held press stops at the first column
                break;
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up: if (_index - Columns >= 0) Move(_index - Columns); else UpFromGrid(); break;
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            // X: the game's options (#62, #63).
            case GameAction.X when Selected is { } g:
                sounds.Play(UiSound.Open);
                OptionsRequested?.Invoke(g);
                break;
            case GameAction.X: sounds.Play(UiSound.Bump); break;
            case GameAction.Y when OnUpdates:
                sounds.Play(UiSound.Confirm);
                UpdateAllRequested?.Invoke(_shown);
                break;
            case GameAction.Y: CycleSort(); break;
            case GameAction.A when _index <= last && last >= 0:
                if (CellAt(_index) is { } pressed) Motion.PressFeedback(pressed.Tile);
                Activate(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    /// <summary>The platforms when there are any, then the chips.</summary>
    private void UpFromGrid()
    {
        if (InputRouter.IsRepeat) return; // holding ▲ to get to the top of a long list stops at the first row
        if (_platforms.Count > 1) { _platformFocus = Math.Max(0, _platforms.ToList().FindIndex(p => p.Platform == _platform)); SetZone(Zone.Platforms); }
        else FocusChips();
    }

    private void FocusChips()
    {
        _chipFocus = Math.Max(0, LibraryRail.Chips.ToList().IndexOf(_chip));
        SetZone(Zone.Chips);
    }

    /// <summary>The chips and the platforms: ◀▶ move, A chooses, ▼ and B go back down.</summary>
    private void OnChips(GameAction action, int count, ref int focus, Action choose)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Left when focus == 0: SidebarFocus.Request(); break; // #382
            case GameAction.Left or GameAction.Right:
                var next = Math.Clamp(focus + (action == GameAction.Left ? -1 : 1), 0, count - 1);
                sounds.Play(next == focus ? UiSound.Bump : UiSound.Move);
                focus = next;
                BuildChips();
                BuildPlatformRow();
                break;
            case GameAction.A: choose(); break;
            case GameAction.Up when _zone == Zone.Platforms: sounds.Play(UiSound.Move); FocusChips(); break;
            case GameAction.Up: if (!InputRouter.IsRepeat) sounds.Play(UiSound.Bump); break;
            case GameAction.Down when _zone == Zone.Chips && _platforms.Count > 1:
                sounds.Play(UiSound.Move);
                _platformFocus = Math.Max(0, _platforms.ToList().FindIndex(p => p.Platform == _platform));
                SetZone(Zone.Platforms);
                break;
            case GameAction.Down when _shown.Count == 0: sounds.Play(UiSound.Bump); break;
            case GameAction.Down: sounds.Play(UiSound.Move); SetZone(Zone.Grid); break;
            case GameAction.Y when !OnUpdates: CycleSort(); break;
            case GameAction.B when _shown.Count > 0: sounds.Play(UiSound.Back); SetZone(Zone.Grid); break;
            case GameAction.B when _chip != LibraryChip.All: sounds.Play(UiSound.Back); ShowChip(LibraryChip.All); break; // nothing under this chip
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    private void OnEmptyCollection(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.A: AddGames(); break;
            case GameAction.X when Current?.CollectionId is { } id: sounds.Play(UiSound.Open); EditCollectionRequested?.Invoke(id); break;
            case GameAction.Left: SidebarFocus.Request(); break; // #382
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: sounds.Play(UiSound.Bump); break;
        }
    }

    private void OnRail(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                sounds.Play(Rail.Move(action == GameAction.Up ? -1 : 1) ? UiSound.Move : UiSound.Bump);
                UpdateHints();
                break;
            case GameAction.A when Rail.Index == LibraryRailView.Plus: Create(); break;
            case GameAction.A: ShowCategory(_items[Rail.Index].Key, focusFirst: true); break;
            case GameAction.X: EditFocused(); break;
            case GameAction.B or GameAction.Right: CloseRail(); break;
            default: break;
        }
    }

    private void Create()
    {
        App.Services.Sounds.Play(UiSound.Open);
        CreateCollectionRequested?.Invoke();
    }

    private void EditFocused()
    {
        if (Rail.Index >= 0 && _items[Rail.Index].CollectionId is { } id) { App.Services.Sounds.Play(UiSound.Open); EditCollectionRequested?.Invoke(id); }
        else App.Services.Sounds.Play(UiSound.Bump);
    }

    private void AddGames()
    {
        if (Current?.CollectionId is not { } id) return;
        App.Services.Sounds.Play(UiSound.Open);
        AddToCollectionRequested?.Invoke(id);
    }

    /// <summary>#383: the categories, the collections and +, over the dimmed grid: A on Library in the sidebar, or a tap on the heading.</summary>
    public void OpenCategories() { if (_zone != Zone.Rail) OpenRail(); }

    private void HeadingRow_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; OpenCategories(); }
    private void PreviousGlyph_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; StepCategory(-1); }
    private void NextGlyph_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; StepCategory(+1); }

    private void OpenRail()
    {
        App.Services.Sounds.Play(UiSound.Open);
        SetZone(Zone.Rail);
    }

    private void CloseRail()
    {
        App.Services.Sounds.Play(UiSound.Back);
        SetZone(Home());
    }

    private void Scrim_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; CloseRail(); }

    /// <summary>Where the focus belongs with what's shown: the games, Add games, or the chips when a chip has none.</summary>
    private Zone Home() => IsEmptyCollection ? Zone.AddGames : _shown.Count > 0 ? Zone.Grid : Zone.Chips;

    private bool IsEmptyCollection => Current is { Kind: RailKind.Collection, Count: 0 };

    private void SetZone(Zone zone)
    {
        _zone = zone;
        var open = zone == Zone.Rail;
        Scrim.OpacityTransition = Motion.Allowed ? new ScalarTransition { Duration = LibraryRailView.OpenTime } : null;
        Scrim.Opacity = open ? 1 : 0;
        Scrim.IsHitTestVisible = open;
        SidebarFocus.Cover(this, open); // the panel opens where the sidebar is
        if (Rail.IsOpen != open) Rail.Open(open, LibraryRail.IndexOf(_items, _filterKey));
        SetTileFocus(_index, true);
        BuildChips();
        BuildPlatformRow();
        if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection();
        UpdateHints();
    }

    /// <summary>A (or a tap on the focused tile): Play, or in Updates (#310) update a game whose update waits.</summary>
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

    private void SortText_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; CycleSort(); }

    // ---- Categories -------------------------------------------------------------------------------------------------------

    /// <summary>LT/RT (#152, #371): the previous or next category, shown at once; a bump at either end.</summary>
    private void StepCategory(int by)
    {
        if (LibraryRail.Step(_items, _filterKey, by) is not { } next) { App.Services.Sounds.Play(UiSound.Bump); return; }
        ShowCategory(_items[next].Key, focusFirst: false);
        if (_zone == Zone.Rail) { Rail.FocusOn(next); UpdateHints(); }
    }

    /// <param name="focusFirst">Chosen in the rail: the rail closes and the first game has the focus.</param>
    private void ShowCategory(string key, bool focusFirst, bool sound = true)
    {
        if (sound) App.Services.Sounds.Play(UiSound.Page);
        var changed = key != _filterKey;
        _filterKey = key;
        if (changed) { _chip = LibraryChip.All; _platform = null; }
        Apply(keepSelection: !focusFirst);
        if (focusFirst || _zone != Zone.Rail) SetZone(Home());
    }

    private void ShowChip(LibraryChip chip)
    {
        App.Services.Sounds.Play(UiSound.Page);
        _chip = chip;
        _chipFocus = LibraryRail.Chips.ToList().IndexOf(chip);
        Apply(keepSelection: false);
    }

    private void ShowPlatform(string? platform)
    {
        App.Services.Sounds.Play(UiSound.Page);
        _platform = platform;
        Apply(keepSelection: false);
    }

    /// <summary>#371: the sidebar at 56 (#382), the chips at 96 from the window's top, the heading at 164 and the grid at 244.</summary>
    private void PlaceRows()
    {
        var width = Scroller.ActualWidth;
        if (width <= 0) return;
        _layout = DockState.Docked ? LibraryLayout.Docked : LibraryLayout.Handheld;
        // A 16:10 screen is taller, not wider: the same sizes as 16:9, with more rows.
        _scale = Math.Min(PageLayout.Scale, width / 1920);
        double K(double px) => Math.Round(px * _scale);
        var left = K(_layout.Left);
        var right = K(_layout.Margin);
        ChipRow.Margin = new Thickness(left - 7, PageLayout.PillsY - 7, right, 0); // 7: the chips' focus ring
        HeadingRow.Margin = new Thickness(left, K(17), right, 0);
        HeadingName.MaxWidth = Math.Max(120, width - left - right - K(560));
        PlatformScroller.Margin = new Thickness(left - 7, K(9), right, 0);
        Rail.Margin = new Thickness(K(_layout.RailLeft), PageLayout.PillsY, 0, K(8));
        Repeater.Margin = new Thickness(left, PageLayout.Gap, 0, 32);
        Rail.SetItems(_items, _filterKey, _scale);
        SizeTiles(width);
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
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        TypeScale.Style(SortText, TypeScale.HintToken);
        SortText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        TypeScale.Style(HeadingName, TypeScale.TitleToken);
        TypeScale.Style(HeadingCount, TypeScale.BodyToken);
        HeadingCount.Foreground = new SolidColorBrush(Color.FromArgb(255, 0x9A, 0xA3, 0xB2));
    }

    private string? _lastFilter;

    private void Apply(bool keepSelection)
    {
        // #119: the highlight follows the game by id, not its old position in a list that has since changed.
        List<string> before = keepSelection ? _shown.Select(g => g.Id).ToList() : new();
        var beforeIndex = _index;
        var settings = App.Services.CurrentSettings;
        _items = LibraryRail.Items(_games, settings.Favourites, settings.Collections);
        var item = Current!;
        _filterKey = item.Key;
        var changed = _shown.Count > 0 && _lastFilter is not null && item.Key != _lastFilter;
        _lastFilter = item.Key;
        var other = item.Kind == RailKind.OtherPlatforms;
        _platforms = other ? GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.PlatformFilters(_games) : [];
        if (_platform is not null && !_platforms.Any(p => p.Platform == _platform)) _platform = null;
        var all = LibraryGrid.Apply(_games, item.Filter, _sort, other ? _platform : null);
        _chipCounts = LibraryRail.Chips.ToDictionary(c => c, c => LibraryRail.Narrow(all, c, _statuses).Count);
        _shown = LibraryRail.Narrow(all, _chip, _statuses);
        // #339: Installed ends with the "Add a game" tile.
        if (item.Kind == RailKind.Installed && _chip == LibraryChip.All) _shown = [.. _shown, GameAtlas.Core.OtherPlatforms.AddedGames.AddTile];

        // #318: a List<Game> by its own type, so CsWinRT can generate its WinRT interface ahead of time; behind
        // IReadOnlyList<Game> a Native AOT build can't hand it to XAML, and the grid (and everything after) stays empty.
        List<Game> shown = [.. _shown];
        Repeater.ItemsSource = shown;
        // A new category crossfades the grid in 150 ms (#101).
        if (changed) Motion.Entrance([Repeater], EntranceKind.Fade, TimeSpan.Zero, TimeSpan.FromMilliseconds(150));

        var emptyCollection = IsEmptyCollection;
        EmptyText.Text = _chip == LibraryChip.All ? "No games here." : $"No games under {LibraryRail.Label(_chip)}.";
        if (item.Kind == RailKind.Favourites && _chip == LibraryChip.All) EmptyText.Text = "Nothing here yet. Add favourites from Game options.";
        EmptyText.Visibility = _shown.Count == 0 && !emptyCollection ? Visibility.Visible : Visibility.Collapsed;
        EmptyCollection.Visibility = emptyCollection ? Visibility.Visible : Visibility.Collapsed;
        if (emptyCollection) BuildEmptyCollection();
        ChipHost.Visibility = emptyCollection ? Visibility.Collapsed : Visibility.Visible;
        SortText.Visibility = emptyCollection || OnUpdates ? Visibility.Collapsed : Visibility.Visible;
        SortText.Text = $"Sort: {LibraryGrid.Label(_sort)}";
        Rail.SetItems(_items, _filterKey, _scale);

        var keep = before.Count == 0 ? -1 : SelectionFollow.IndexAfter(before, beforeIndex, _shown.Select(g => g.Id).ToList());
        _index = Math.Max(0, keep);
        if (keep < 0) Scroller.ChangeView(null, 0, null, true);
        // The focus never stays on something that's gone: an emptied grid, or platforms that were left.
        if (_zone == Zone.Platforms && _platforms.Count <= 1 || _zone is Zone.Grid or Zone.AddGames || _zone == Zone.Chips && emptyCollection) _zone = Home();
        BuildHeading();
        BuildChips();
        BuildPlatformRow();
        Select(_index, scroll: keep >= 0);
        UpdateHints();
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
            try { ScrollToRow(target / Columns, Motion.Allowed); }
            catch (Exception ex) { CrashLog.Write("Library scroll", ex); }
        });
    }

    /// <summary>
    /// Every row is the same height, so where a row is follows from its number. Asking the repeater for the tile and
    /// bringing that into view could leave the grid with only that tile drawn, when a second move came during the scroll.
    /// </summary>
    private void ScrollToRow(int row, bool animate)
    {
        if (_tileSize <= 0) return;
        Scroller.UpdateLayout(); // the games may have just changed: the scroll can't go past the old end
        var height = GridLayout.MinItemHeight;
        var top = Repeater.Margin.Top + row * (height + GridLayout.MinRowSpacing);
        var offset = Math.Clamp(top - 0.4 * (Scroller.ViewportHeight - height), 0, Scroller.ScrollableHeight);
        Scroller.ChangeView(null, offset, null, disableAnimation: !animate);
    }

    /// <summary>The prompts for what has the focus. A on a game that isn't installed hands off to its store's installer (#27).</summary>
    private void UpdateHints()
    {
        const string sidebar = "Sidebar";
        var sort = $"Sort: {LibraryGrid.Label(_sort)}";
        switch (_zone)
        {
            case Zone.Rail when Rail.Index == LibraryRailView.Plus: Hints.SetHints(("B", "Back to games"), ("A", "New collection")); return;
            case Zone.Rail when Rail.Index < _items.Count && _items[Rail.Index].CanEdit: Hints.SetHints(("X", "Edit collection"), ("B", "Back to games"), ("A", "Open")); return;
            case Zone.Rail: Hints.SetHints(("B", "Back to games"), ("A", "Open")); return;
            case Zone.AddGames: Hints.SetHints(("◀", sidebar), ("X", "Edit collection"), ("B", "Home"), ("A", "Add games")); return;
            case Zone.Chips or Zone.Platforms:
                if (OnUpdates) Hints.SetHints(("◀▶", "Move"), ("B", "Back to games"), ("A", "Show"));
                else Hints.SetHints(("◀▶", "Move"), ("Y", sort), ("B", "Back to games"), ("A", "Show"));
                return;
        }
        if (_index < _shown.Count && IsAdd(_shown[_index]))
        {
            Hints.SetHints(("◀", sidebar), ("Y", sort), ("B", "Home"), ("A", "Add a game"));
            return;
        }
        var install = _index < _shown.Count && !_shown[_index].IsInstalled;
        var hints = new List<(string, string)>();
        // #307: a game from Other platforms says which program it opens with.
        if (_index < _shown.Count && _shown[_index].Other is { } other)
            hints.Add(("", GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.OpensWith(other)));
        hints.Add(("◀", sidebar));
        if (OnUpdates)
        {
            // #310: as in the mockup: A Update, Y Update all, X Game options, B Back.
            var updating = _index < _shown.Count && _shown[_index].Install == InstallState.Updating;
            hints.AddRange([("X", "Game options"), ("Y", "Update all"), ("B", "Home"), ("A", updating ? "Progress" : "Update")]);
        }
        else hints.AddRange([("X", "Game options"), ("Y", sort), ("B", "Home"), ("A", install ? "Install" : "Play")]);
        Hints.SetHints([.. hints]);
    }

    // ---- Heading, chips and the empty collection ----------------------------------------------------------------------------

    private void BuildHeading()
    {
        if (Current is not { } item) return;
        PreviousGlyph.Content = PadGlyph.Create("LT");
        NextGlyph.Content = PadGlyph.Create("RT");
        // A store is its logo, never its name.
        var store = item.Kind == RailKind.Store ? item.Filter.Store : null;
        HeadingLogo.Content = store is { } s ? StoreIcons.Logo(s, TypeScale.Title) : null;
        HeadingLogo.Visibility = store is null ? Visibility.Collapsed : Visibility.Visible;
        HeadingName.Visibility = store is null ? Visibility.Visible : Visibility.Collapsed;
        HeadingName.Text = item.Name;
        var shown = _shown.Count(g => !IsAdd(g));
        HeadingCount.Text = item.Filter.UpdatesOnly ? LibraryGrid.UpdatesLine(_shown)
            : shown == item.Count ? item.CountText : $"{shown:N0} of {item.CountText}";
        AutomationProperties.SetName(HeadingRow, $"{item.Name}, {HeadingCount.Text}");
    }

    private void BuildChips() => FillChips(ChipHost, LibraryRail.Chips.Select(c => (LibraryRail.Label(c), _chipCounts.GetValueOrDefault(c))).ToList(),
        LibraryRail.Chips.ToList().IndexOf(_chip), _zone == Zone.Chips && !_covered ? _chipFocus : -1, 20, i => { _zone = Zone.Chips; ShowChip(LibraryRail.Chips[i]); SetZone(Home()); });

    /// <summary>#307: "All 169", "PS1 42"… Platforms are text, never a console logo.</summary>
    private void BuildPlatformRow()
    {
        PlatformScroller.Visibility = _platforms.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_platforms.Count <= 1) { PlatformRow.Children.Clear(); return; }
        FillChips(PlatformRow, _platforms.Select(p => (p.Label, p.Count)).ToList(), Math.Max(0, _platforms.ToList().FindIndex(p => p.Platform == _platform)),
            _zone == Zone.Platforms && !_covered ? _platformFocus : -1, 17, i => { ShowPlatform(_platforms[i].Platform); SetZone(Home()); });
    }

    /// <summary>A row of chips: the chosen one is light, the focused one has the white ring with the accent round it.</summary>
    private static void FillChips(StackPanel host, IReadOnlyList<(string Label, int Count)> chips, int selected, int focused, double size, Action<int> tapped)
    {
        host.Children.Clear();
        for (var i = 0; i < chips.Count; i++)
        {
            var (label, count) = chips[i];
            var ink = i == selected ? Color.FromArgb(255, 0x0B, 0x0F, 0x14) : Color.FromArgb(255, 0xE3, 0xE8, 0xEE);
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            var font = TypeScale.Scaled(size);
            words.Children.Add(new TextBlock { Text = label, FontFamily = TypeScale.UiFont, FontSize = font, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(ink) });
            words.Children.Add(new TextBlock { Text = $"{count:N0}", FontFamily = TypeScale.UiFont, FontSize = font, Opacity = 0.65, Foreground = new SolidColorBrush(ink) });
            var pill = new Border
            {
                MinHeight = Math.Round(font * 2.2), Padding = new Thickness(18, 0, 18, 0), CornerRadius = new CornerRadius(Math.Round(font * 1.1)),
                Background = new SolidColorBrush(i == selected ? Color.FromArgb(255, 0xF4, 0xF7, 0xFA) : Color.FromArgb(255, 0x1C, 0x23, 0x30)),
                Child = words,
            };
            var on = i == focused;
            var ring = new Border { Child = pill, Padding = new Thickness(1), CornerRadius = new CornerRadius(Math.Round(font * 1.1) + 4), BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(on ? Colors.White : Colors.Transparent) };
            var chip = new Border { Child = ring, CornerRadius = new CornerRadius(Math.Round(font * 1.1) + 7), BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(on ? Accent.FillAt(0x73) : Colors.Transparent) };
            AutomationProperties.SetName(chip, $"{label}, {count} {(count == 1 ? "game" : "games")}{(i == selected ? ", selected" : "")}");
            var index = i;
            chip.Tapped += (_, e) => { e.Handled = true; tapped(index); };
            host.Children.Add(chip);
            if (on) chip.Loaded += (_, _) => chip.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        }
    }

    /// <summary>#372: "Nothing here yet", where games come from, and one button.</summary>
    private void BuildEmptyCollection()
    {
        EmptyCollection.Children.Clear();
        EmptyCollection.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 64, Foreground = new SolidColorBrush(Accent.Line) });
        TextBlock Line(string text, TypeToken token, Color color)
        {
            var t = TypeScale.Text(text, token);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.TextAlignment = TextAlignment.Center;
            t.TextWrapping = TextWrapping.WrapWholeWords;
            t.Foreground = new SolidColorBrush(color);
            return t;
        }
        EmptyCollection.Children.Add(Line("Nothing here yet", TypeScale.TitleToken, TypeScale.Primary));
        EmptyCollection.Children.Add(Line("Add games here, or from Game options › Add to collection.", TypeScale.BodyToken, TypeScale.SecondaryColor));
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PadGlyph.Create("A"));
        var label = TypeScale.Text("Add games", TypeScale.SectionToken);
        label.Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14));
        words.Children.Add(label);
        var focused = _zone == Zone.AddGames && !_covered;
        var button = new Border
        {
            Child = new Border { Child = words, Background = new SolidColorBrush(Color.FromArgb(255, 0xF4, 0xF7, 0xFA)), CornerRadius = new CornerRadius(32), Padding = new Thickness(32, 14, 32, 14) },
            CornerRadius = new CornerRadius(38), BorderThickness = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
            BorderBrush = new SolidColorBrush(focused ? Accent.Fill : Colors.Transparent),
        };
        AutomationProperties.SetName(button, "Add games");
        button.Tapped += (_, e) => { e.Handled = true; AddGames(); };
        EmptyCollection.Children.Add(button);
    }

    // ---- Tiles ------------------------------------------------------------------------------------------------------------

    private void SetTileFocus(int index, bool focused) => CellAt(index)?.Focus(FocusFor(focused));

    /// <summary>With the focus on the chips or the rail, the game it goes back to keeps a faint outline (#18).</summary>
    private TileFocus FocusFor(bool mine) => !mine ? TileFocus.None : _covered || _zone != Zone.Grid ? TileFocus.Current : TileFocus.Focused;

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not LibraryCell cell || args.Index >= _shown.Count) return;
        var tile = cell.Tile;
        tile.FocusScale = GridFocusScale;
        tile.Shape = TileShape.Poster;
        if (_tileSize > 0) SizeTile(cell);
        tile.SetGame(_shown[args.Index]);
        cell.SetTitle(_shown[args.Index].Title);
        cell.Focus(FocusFor(args.Index == _index));
        cell.Tapped -= OnTileTapped;
        cell.Tapped += OnTileTapped;
        cell.PointerEntered -= OnTileHovered;
        cell.PointerEntered += OnTileHovered;
        cell.RightTapped -= OnTileRightTapped;
        cell.RightTapped += OnTileRightTapped;
    }

    /// <summary>#292: the mouse moves the focus (only after it moved, never as the grid scrolls under a still pointer).</summary>
    private void OnTileHovered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast) return;
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index >= 0 && _zone != Zone.Rail && (index != _index || _zone != Zone.Grid)) { _zone = Zone.Grid; BuildChips(); BuildPlatformRow(); Select(index, scroll: false); }
    }

    /// <summary>#292: right-click opens Game options for that game.</summary>
    private void OnTileRightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0 || index >= _shown.Count || IsAdd(_shown[index])) return;
        e.Handled = true;
        if (index != _index) Select(index, scroll: false);
        SetZone(Zone.Grid);
        App.Services.Sounds.Play(UiSound.Open);
        OptionsRequested?.Invoke(_shown[index]);
    }

    private void OnTileTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        SetZone(Zone.Grid);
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
            if (CellAt(i) is { } cell) cell.Tile.FocusScale = GridFocusScale;
        _tileSize = 0; // size again even if the tile width rounds the same
        PlaceRows();
        if (_shown.Count > 0) ScrollToRow(_index / Columns, animate: false);
    }

    /// <summary>
    /// #371: six columns of 238 × 357 with 40 px gaps at 1080p (five of 280 × 420 on a TV or monitor), scaled with the
    /// window; closer tiles are bigger ones (#350). Only applied when it changes, and set on the tiles themselves, so the
    /// grid never measures them bigger than this (#34).
    /// </summary>
    private void SizeTiles(double width)
    {
        // The grid runs to the window's edge, so rounding can't drop a column; the sizes keep it off the right margin.
        var (size, gap) = _layout.Grid(width, _scale, TileGrid.Spacing, XamlRoot?.RasterizationScale ?? 1);
        if (Math.Abs(size - _tileSize) < 0.5 && GridLayout.MinColumnSpacing == gap && GridLayout.MaximumRowsOrColumns == Columns) return;
        _tileSize = size;
        GridLayout.MaximumRowsOrColumns = Columns;
        GridLayout.MinColumnSpacing = gap;
        // The title's line is part of the row, so the space under it is a little less than between bare posters.
        GridLayout.MinRowSpacing = Math.Max(10, TileGrid.RowGapFor(gap) - Math.Round(16 * _scale));
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = TileGrid.PosterHeight(size) + LibraryCell.CaptionHeight;
        for (var i = 0; i < _shown.Count; i++)
            if (CellAt(i) is { } cell) { SizeTile(cell); cell.SetTitle(_shown[i].Title); }
    }

    private void SizeTile(LibraryCell cell)
    {
        cell.SetSize(_tileSize, TileGrid.PosterHeight(_tileSize));
        cell.Tile.SetDecodeWidth((int)Math.Round(_tileSize * GridFocusScale * (XamlRoot?.RasterizationScale ?? 1)));
    }
}
