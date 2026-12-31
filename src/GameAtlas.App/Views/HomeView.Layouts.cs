using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// #331: Home's three layouts, picked in Settings › Appearance › Home screen. The same games, tiles and buttons in each:
/// <list type="bullet">
/// <item>Top Shelf (default): the row on top, the focused game's details under it.</item>
/// <item>Footlights: the details at the top (larger), the row along the bottom above the hint bar, on the smoke.</item>
/// <item>Wall of Fame: a poster grid of every Home game, recently played first then A–Z, under a slim strip with the
/// focused game's name, last session and play time; the backdrop blurred and dimmed (MainWindow).</item>
/// <item>#348 Stage Left: the focused game's details on the left 1/3 (logo, facts, the description, Play and
/// Options, then #459's lines and week), and the Wall of Fame's grid filling the right 2/3 (about 5 posters across).</item>
/// </list>
/// Switching keeps the focused game, cross-fades in 250 ms (at once with Reduce motion), and each layout keeps its own
/// place: the row its index, the wall its scroll position.
/// </summary>
public sealed partial class HomeView
{
    /// <summary>#447: from the tile size, each time the wall is laid out.</summary>
    private int WallColumns = 6;

    private HomeLayout _layout = HomeLayout.TopShelf;
    private HomeLayout _layoutTarget = HomeLayout.TopShelf;
    private IReadOnlyList<Game> _wall = [];
    private readonly List<GameTile> _wallTiles = [];
    private int _wallIndex;
    private bool _wallDirty = true;
    /// <summary>#460: the wall was built for Stage Left, with games to install in this many spots.</summary>
    private bool _wallForStage;
    private int _stageSpots;

    /// <summary>#460: owned games to install, at most this many.</summary>
    internal Func<int, IReadOnlyList<Game>> InstallPicks { get; set; } = _ => [];
    private bool _wallSizeHooked;
    private double _wallTile = 224, _wallGap = 16, _wallPad = 16;
    /// <summary>#360: Stage Left's scroller reaches up to the top bar; the grid starts this far down inside it.</summary>
    private double _wallTop;

    /// <summary>True while Home shows the poster grid (the mouse wheel scrolls it rather than moving along a row).</summary>
    internal bool IsWall => _layout is HomeLayout.WallOfFame or HomeLayout.StageLeft;

    /// <summary>#348: Stage Left, the grid on the right 2/3 and the details on the left 1/3.</summary>
    private bool IsStage => _layout == HomeLayout.StageLeft;

    /// <summary>Switch layout, keeping the focused game. <paramref name="animate"/>: cross-fade unless Reduce motion.</summary>
    public void SetLayout(HomeLayout layout, bool animate)
    {
        CrashLog.Note("Home layout", $"Asked for {layout} (shown {_layout}, wanted {_layoutTarget}, visible {Visibility}, width {ActualWidth:0})");
        if (layout == _layoutTarget) return;
        _layoutTarget = layout;
        // #333: at once while Home is hidden (behind Settings) or there's nothing to fade.
        if (!animate || !Motion.Allowed || _games.Count == 0 || Visibility != Visibility.Visible || ActualWidth <= 0)
        {
            ApplyLayout(layout);
            return;
        }
        // #333: compositor fades, not XAML opacity transitions: the details panel's entrance already drives its
        // visual, and a XAML transition on it threw, which left the row invisible and the layout never applied.
        UIElement[] parts = [RowHost, DetailsPanel, ScrimLayer, WallStrip, WallScroller, StageInfos];
        if (!Fade(parts, 0))
        {
            ApplyLayout(layout);
            return;
        }
        var timer = _dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(125);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try { if (_layoutTarget == layout) ApplyLayout(layout); }
            catch (Exception ex) { CrashLog.Write("Home layout", ex); }
            if (!Fade(parts, 1)) foreach (var p in parts) ElementCompositionPreview.GetElementVisual(p).Opacity = 1;
        };
        timer.Start();
    }

    /// <summary>Fades the parts' visuals to <paramref name="to"/> over 125 ms. False if the compositor refused.</summary>
    private static bool Fade(UIElement[] parts, float to)
    {
        try
        {
            foreach (var p in parts)
            {
                var visual = ElementCompositionPreview.GetElementVisual(p);
                var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(1, to);
                fade.Duration = TimeSpan.FromMilliseconds(125);
                visual.StartAnimation("Opacity", fade);
            }
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Home layout fade", ex);
            return false;
        }
    }

    /// <summary>
    /// #333: the element that holds the row in Home's grid. The edge fade (#117) wraps the row in grids of its own, so
    /// its row, alignment and visibility are set on the outermost of those, never on the row itself.
    /// </summary>
    private FrameworkElement RowHost
    {
        get
        {
            FrameworkElement e = CarouselHost;
            while (e.Parent is FrameworkElement p && !ReferenceEquals(p, Root)) e = p;
            return e.Parent is null ? CarouselHost : e;
        }
    }

    /// <summary>#351: the element that holds the wall in Home's grid: the edge fade wraps the scroller in grids of its own.</summary>
    private FrameworkElement WallHost
    {
        get
        {
            FrameworkElement e = WallScroller;
            while (e.Parent is FrameworkElement p && !ReferenceEquals(p, Root)) e = p;
            return e.Parent is null ? WallScroller : e;
        }
    }

    private void ApplyLayout(HomeLayout layout)
    {
        var focused = Selected?.Id;
        _layout = layout;
        CrashLog.Note("Home layout", $"Applying {layout}");
        if (IsWall)
        {
            if (_wallDirty || _wallForStage != IsStage) BuildWall();
            var i = focused is null ? -1 : _wall.ToList().FindIndex(g => g.Id == focused);
            if (i >= 0) _wallIndex = i;
        }
        else
        {
            var i = focused is null ? -1 : _recent.ToList().FindIndex(g => g.Id == focused);
            if (i >= 0) _index = i;
        }
        Layout();
        UpdateEmpty();
        UpdateSelection();
        if (IsWall) BringWallIntoView(animate: false);
        CrashLog.Note("Home layout", $"Applied {layout}: row host {RowHost.GetType().Name} in row {Grid.GetRow(RowHost)}, {RowHost.Visibility}; " +
            $"details row {Grid.GetRow(DetailsPanel)}, {DetailsPanel.Visibility}; wall {WallScroller.Visibility}, {_wallTiles.Count} tiles");
    }

    /// <summary>Puts the row, details and wall where the layout wants them. Called from <see cref="Layout"/>.</summary>
    private void ArrangeLayout(double vw)
    {
        var wall = IsWall;
        var row = RowHost;
        row.Visibility = wall ? Visibility.Collapsed : Visibility.Visible;
        ScrimLayer.Visibility = wall && !IsStage ? Visibility.Collapsed : Visibility.Visible;
        WallStrip.Visibility = wall && !IsStage && _games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        WallScroller.Visibility = wall && _games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRowSpan(DetailsPanel, IsStage ? 2 : 1);
        Grid.SetRowSpan(WallHost, IsStage ? 2 : 1);
        Grid.SetRow(WallHost, IsStage ? 0 : 1);
        // #348: the grid has no shade of its own. #351: its dark background had a hard top edge just under the top bar;
        // the main window dims the whole backdrop for Stage Left instead (MainWindow.DimForHome), with no edge anywhere.
        WallScroller.Background = null;
        if (IsStage)
        {
            Grid.SetRow(DetailsPanel, 0);
        }
        else if (_layout == HomeLayout.Footlights)
        {
            // The details from the content line (164 px at 1080p), the row resting on the bottom smoke above the prompts.
            Grid.SetRow(DetailsPanel, 0);
            Grid.SetRow(row, 1);
            row.VerticalAlignment = VerticalAlignment.Bottom;
        }
        else
        {
            Grid.SetRow(DetailsPanel, 1);
            Grid.SetRow(row, 0);
            row.VerticalAlignment = VerticalAlignment.Top;
        }
        if (wall) LayoutWall(vw);
    }

    /// <summary>The details are bigger in Footlights, where they have the top of the screen to themselves.</summary>
    private double DetailsBoost => _layout == HomeLayout.Footlights ? 1.15 : 1;

    // ----- Wall of Fame -----

    private void BuildWall()
    {
        _wallDirty = false;
        var before = GameAtlas.Core.Navigation.SelectionFollow.At(_wall, _wallIndex)?.Id;
        var s = App.Services.CurrentSettings;
        _wallForStage = IsStage;
        var wall = GameAtlas.Core.Navigation.HomeRow.Wall(_games, s.HiddenFromHome);
        // #460: the free spots of the rows that fit get games to install. They never make the page scroll.
        if (IsStage && wall.Count > 0 && _stageSpots > wall.Count) wall = [.. wall, .. InstallPicks(_stageSpots - wall.Count)];
        _wall = wall;
        WallCanvas.Children.Clear();
        _wallTiles.Clear();
        foreach (var g in _wall) AddWallTile(g);
        var i = before is null ? -1 : _wall.ToList().FindIndex(g => g.Id == before);
        _wallIndex = Math.Clamp(i < 0 ? _wallIndex : i, 0, Math.Max(0, _wallTiles.Count - 1));
        if (XamlRoot is not null) LayoutWall(PageLayout.Board.Width);
    }

    private void AddWallTile(Game game)
    {
        var index = _wallTiles.Count;
        var tile = new GameTile
        {
            FocusScale = FocusScale, Width = _wallTile, Height = WallTileHeight, DecodeWidth = (int)_wallTile,
            Shape = TileShape.Poster,
            DimsUnselected = true, // #461
            ShowStoreIcon = App.Services.CurrentSettings.StoreIconsOnHome, // #309
        };
        tile.SetGame(game);
        tile.Tapped += (_, _) =>
        {
            App.Services.Sounds.Play(UiSound.Move);
            if (index == _wallIndex) LaunchRequested?.Invoke(game);
            else { _wallIndex = index; UpdateSelection(); }
        };
        tile.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast) return;
            if (index == _wallIndex) return;
            _wallIndex = index;
            UpdateSelection(scroll: false);
        };
        tile.RightTapped += (_, e) =>
        {
            e.Handled = true;
            if (index != _wallIndex) { _wallIndex = index; UpdateSelection(scroll: false); }
            App.Services.Sounds.Play(UiSound.Open);
            MenuRequested?.Invoke(game);
        };
        _wallTiles.Add(tile);
        WallCanvas.Children.Add(tile);
    }

    private double WallTileHeight => TileGrid.PosterHeight(_wallTile);

    /// <summary>#447: 2:3 columns filling the page, 24 design px apart both ways, with room for the focus glow.</summary>
    private void LayoutWall(double vw)
    {
        var raster = PageLayout.Raster;
        _wallPad = TileGrid.Pad(_scale) + Math.Round(TileGrid.Glow * _scale);
        // Stage Left: the covers fill the height and end at the right margin; the scroller starts a glow's room before them.
        var plan = PageLayout.Stage;
        var gridWidth = plan.Columns * plan.Tile + (plan.Columns - 1) * TileGrid.Gap;
        var split = IsStage ? vw - _right - gridWidth - _wallPad : 0;
        var x0 = IsStage ? _wallPad : _left;
        var inner = Math.Max(200, vw - split - x0 - _right);
        WallColumns = IsStage ? plan.Columns : GameAtlas.Core.Navigation.TileSizes.Columns(TileGrid.Size);
        (_wallTile, _wallGap) = (IsStage ? plan.Tile : TileGrid.Fit(inner, WallColumns), TileGrid.Gap);
        var h = WallTileHeight;
        var (fits, over) = (false, 0.0);
        _wallTop = 0;
        var view = Root.ActualHeight - Hints.ActualHeight;
        if (IsStage)
        {
            _stageRows = plan.Rows;
            var spots = WallColumns * _stageRows;
            if (spots != _stageSpots)
            {
                _stageSpots = spots;
                var focused = Selected?.Id;
                BuildWall(); // comes back here with the same spots
                if (Selected?.Id != focused) _dispatcher.TryEnqueue(() => UpdateSelection(scroll: false));
                return;
            }
            fits = _wallTiles.Count <= spots;
            x0 += GameAtlas.Core.ForYou.StageFit.Across(_wallTiles.Count, WallColumns, inner, _wallTile, _wallGap);
            // #360: the scroller starts at the top bar, or a little above it where the first row's glow needs the room.
            _wallTop = Math.Round(GameAtlas.Core.ForYou.StageFit.Start(_wallTiles.Count, plan, PageLayout.Highest, PageLayout.SidebarBottom, PageLayout.Middle, h, _wallGap)) - _wallPad;
            (over, _wallTop) = (Math.Min(0, _wallTop), Math.Max(0, _wallTop));
            // The fade under the tiles starts below the last whole row, so at rest only the next one is in it.
            if (view > 0) _bottomFade = Math.Clamp(view - PageLayout.SidebarBottom, 0, EdgeFade.GridFade);
        }
        for (var i = 0; i < _wallTiles.Count; i++)
        {
            var t = _wallTiles[i];
            t.Width = _wallTile;
            t.Height = h;
            t.SetDecodeWidth((int)Math.Round(_wallTile * FocusScale * raster));
            Canvas.SetLeft(t, x0 + i % WallColumns * (_wallTile + _wallGap));
            Canvas.SetTop(t, _wallTop + _wallPad + i / WallColumns * (h + _wallGap));
        }
        var rows = (_wallTiles.Count + WallColumns - 1) / WallColumns;
        WallCanvas.Width = vw - split;
        WallCanvas.Height = _wallTop + 2 * _wallPad + rows * h + Math.Max(0, rows - 1) * _wallGap + Math.Round(32 * _scale);
        if (fits && view > 0) WallCanvas.Height = Math.Min(WallCanvas.Height, view); // #460: nothing to scroll
        // The strip sits on the content line; the grid starts just under it.
        WallStrip.Margin = new Thickness(_left, PageLayout.ContentY, _right, 0);
        // #360: Stage Left's scroll area reaches up to the top bar, so tiles are fully faded before they meet it.
        WallScroller.Margin = IsStage ? new Thickness(split, over, 0, 0) : new Thickness(0, Math.Round(8 * _scale), 0, 0);
        TypeScale.Style(WallTitle, TypeScale.DisplayToken);
        WallTitle.FontSize = TypeScale.Scaled(34);
        WallTitle.MaxWidth = Math.Round(vw * 0.5);
        WallFacts.FontFamily = TypeScale.UiFont;
        WallFacts.FontSize = TypeScale.Scaled(20);
        WallFacts.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
    }

    private FrameworkElement? _wallLogo;
    /// <summary>#469: the whole rows Stage Left shows at rest.</summary>
    private int _stageRows = 1;
    private double _bottomFade = EdgeFade.GridFade;
    private double BottomFade => IsStage ? _bottomFade : EdgeFade.GridFade;

    /// <summary>#349: the game's name, then the same facts as Home's facts line: genre · play time, then the store's logo.</summary>
    private void UpdateWallStrip(Game? game)
    {
        WallTitle.Text = game?.Title ?? "";
        WallFacts.Text = game is null ? "" : HomeFacts.WallLine(App.Services.Synopses.Genre(game), game.PlaytimeMinutes, game.Other?.Platform);
        if (_wallLogo is not null) WallStrip.Children.Remove(_wallLogo);
        _wallLogo = null;
        if (game is { Other: null } && !App.Services.CurrentSettings.StoreIconsOnHome) // #471: else it's on the tile
        {
            // Other platforms show the platform as text (in the line), never a logo (#307).
            _wallLogo = StoreIcons.Logo(game.Store, Math.Round(26 * _scale));
            _wallLogo.VerticalAlignment = VerticalAlignment.Center;
            WallStrip.Children.Add(_wallLogo);
        }
        AutomationProperties.SetName(WallStrip, game is null ? "" : game.Other is null ? $"{game.Title}, {game.Store.Display()}. {WallFacts.Text}" : $"{game.Title}. {WallFacts.Text}");
    }

    /// <summary>Scrolls only as far as needed to show the focused poster with its focus glow; the top row scrolls to 0.</summary>
    private void BringWallIntoView(bool animate)
    {
        if (_wallIndex >= _wallTiles.Count) return;
        var h = WallTileHeight;
        var row = _wallIndex / WallColumns;
        var top = _wallTop + row * (h + _wallGap); // the tile's top minus the pad above it
        var bottom = top + h + 2 * _wallPad;
        var offset = WallScroller.VerticalOffset;
        var view = WallScroller.ViewportHeight;
        // #351/#359: the focused tile and its glow stay clear of the 120 px soft edges (they show only while there's more
        // to scroll), unless that can't fit.
        var lastRow = row == (_wallTiles.Count - 1) / WallColumns;
        var fadeTop = EdgeFade.GridFade + EdgeFade.Clearance - _wallPad;
        var fadeBottom = lastRow ? 0 : BottomFade + EdgeFade.Clearance - _wallPad;
        if (bottom - top + fadeTop + fadeBottom > view) fadeTop = fadeBottom = 0;
        top -= fadeTop;
        bottom += fadeBottom;
        // #469: the whole rows Stage Left shows at rest are all on the first screen.
        var first = IsStage ? _stageRows : 1;
        double? to = row < first || WallCanvas.Height <= view ? 0 : top < offset ? top : bottom > offset + view ? bottom - view : null;
        if (to is { } y) WallScroller.ChangeView(null, Math.Max(0, y), null, !(animate && Motion.Allowed));
    }

    /// <summary>The grid's D-pad: Left from the first column opens the sidebar (#382), B goes back to the first game.</summary>
    private void WallAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _wallTiles.Count - 1;
        switch (action)
        {
            case GameAction.Left when _wallIndex % WallColumns > 0: WallMove(_wallIndex - 1); break;
            case GameAction.Right when _wallIndex % WallColumns < WallColumns - 1 && _wallIndex < last: WallMove(_wallIndex + 1); break;
            case GameAction.Left: SidebarFocus.Request(); break;
            case GameAction.Right: sounds.Play(UiSound.Bump); break;
            case GameAction.Up when _wallIndex >= WallColumns: WallMove(_wallIndex - WallColumns); break;
            case GameAction.Up: sounds.Play(UiSound.Bump); break;
            case GameAction.Down when _wallIndex < last && (_wallIndex / WallColumns) < (last / WallColumns): WallMove(Math.Min(last, _wallIndex + WallColumns)); break;
            case GameAction.Down: sounds.Play(UiSound.Bump); break;
            case GameAction.A when Selected is { } game: Motion.PressFeedback(_wallTiles[_wallIndex]); LaunchRequested?.Invoke(game); break;
            case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
            case GameAction.B:
                sounds.Play(_wallIndex == 0 ? UiSound.Bump : UiSound.Back);
                _wallIndex = 0;
                UpdateSelection();
                break;
        }
    }

    private void WallMove(int next)
    {
        App.Services.Sounds.Play(UiSound.Move);
        _wallIndex = next;
        UpdateSelection();
    }
}
