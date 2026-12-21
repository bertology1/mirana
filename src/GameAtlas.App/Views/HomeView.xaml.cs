using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

public enum DockAction { Library }

/// <summary>What a game's action buttons on the home screen do.</summary>
public enum HomeAction { Play, Options }

/// <summary>
/// Home: the recent-games row at the top and the highlighted game's details below it (#22): logo or title, a line of
/// play facts and Your sessions (#284). Focus moves between the
/// profile picture (up), the row and the buttons; exactly one thing shows focus (#18). The Library is the next section
/// (RB), the drawers hold device and game settings, and Y searches.
/// Everything is sized from the window on resize only.
/// </summary>
public sealed partial class HomeView : UserControl, IInputView
{
    private enum Zone { Row, Actions }

    private const int RecentCount = 16;
    /// <summary>The focused tile's scale (#94): the grid's 1.04, down from 1.08. #350: less when Tile spacing is Tight.</summary>
    private static float FocusScale => TileGrid.Focus;
    /// <summary>Extra room either side of the focused tile at 1080p (#94), animated with the focus move.</summary>
    private const double FocusRoom = 16;
    /// <summary>The title shown when a game has no logo, at 1080p (#95).</summary>
    private const double TitleFallback = 92;

    private readonly List<GameTile> _tiles = [];
    private readonly List<(HomeAction Action, FrameworkElement Element)> _actions = [];
    private readonly DispatcherQueueTimer _detailsTimer;
    private readonly DispatcherQueue _dispatcher;
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _recent = [];
    private int _index;
    private int _actionIndex;
    private Zone _zone = Zone.Row;
    private bool _syncing;
    private bool _covered;
    private double _tile = 300;
    /// <summary>#287: the tile height: 1.5 × the width for posters (the default), the width for square artwork.</summary>
    private double _tileH = 450;
    /// <summary>#287: Settings › Square artwork on Home, once its sync has finished. Posters otherwise.</summary>
    private bool _square;
    /// <summary>What <see cref="_square"/> is becoming (during the cross-fade it's already the new value).</summary>
    private bool _squareTarget;
    private bool _shapeKnown;
    private double _left = 80;
    private double _scale = 1; // viewport factor for display sizes (logo box, title): 1 at 1080p
    private string? _logoSource;
    /// <summary>#336: the game whose logo is being cut out of its key art.</summary>
    private string? _logoFor;
    private Windows.Foundation.Size _logoBox = new(640, 170);
    private (double X0, double Y0, double X1, double Y1)? _logoBounds;
    private string? _detailsFor;
    private string? _staggeredFor;

    public event Action<Game>? LaunchRequested;
    public event Action<DockAction>? DockRequested;
    /// <summary>Game options (launch options, artwork, details match, the full description).</summary>
    public event Action<Game>? OptionsRequested;
    public event Action<Game>? ArtworkRequested;
    /// <summary>Y: search the library.</summary>
    public event Action? SearchRequested;
    /// <summary>The highlighted game changed (null when there are no games).</summary>
    public event Action<Game?>? SelectionChanged;
    /// <summary>The profile picture in the top bar gained (true) or lost focus.</summary>

    /// <summary>#277: true when the backdrop draws the bottom fade, so the bar's own scrim is hidden.</summary>
    public bool BackdropShades { set => Hints.BackdropShades = value; }

    public HomeView()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Track.TranslationTransition = new Vector3Transition { Duration = Motion.Section };
        _detailsTimer = _dispatcher.CreateTimer();
        _detailsTimer.Interval = TimeSpan.FromMilliseconds(150);
        _detailsTimer.IsRepeating = false;
        _detailsTimer.Tick += async (_, _) => await LoadDetailsAsync();
        SizeChanged += (_, _) => Layout();
        DetailsPanel.SizeChanged += (_, _) => { AnchorDetails(); PlaceScrim(); };
        // ~90 % near-black under the text, ~45 % at the panel's edge, clear well beyond it (times the 0.55–0.85 opacity).
        DetailsScrim.SetGradient(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            (0f, Color.FromArgb(0xE6, 0x0A, 0x0C, 0x10)),
            (0.55f, Color.FromArgb(0xD9, 0x0A, 0x0C, 0x10)),
            (0.8f, Color.FromArgb(0x73, 0x0A, 0x0C, 0x10)),
            (1f, Color.FromArgb(0x00, 0x0A, 0x0C, 0x10)));
        DetailsScrim.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(250) };
        Loaded += (_, _) => AttachLogoShadow();
        LogoImage.SizeChanged += (_, e) => { if (_logoShadowSprite is not null) _logoShadowSprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height); };
        ApplyType();
        TypeScale.Changed += () => { ApplyType(); Layout(); RenderFacts(); BuildSessions(); ShowFinal(); BuildActions(); UpdateFocus(); };
        ControllerGlyphs.Changed += () => { BuildActions(); UpdateFocus(); };
        UpdateHints();
        // Reported on 0.20 (after #154, #178): the tile hanging past the screen edge still showed a thick black band. Its
        // shadow layer reaches 40 px past the card, so with a 40 px capture margin a tile that crosses the edge had its
        // layer cut at the capture border. The sides now reach a whole tile (the largest, focused, plus its shadow) past
        // each end, so any tile that crosses the screen edge is captured whole; anything cut lies off the screen.
        _rowFade = EdgeFade.AttachRow(CarouselHost, overflow: 64, sides: RowCaptureSide);
        // #351: the wall's tiles fade out under the strip and above the hint bar while there's more to scroll, instead of
        // being cut by a hard line where Home meets the top and bottom bars.
        // #359: 120 px at both edges, the same at the top as at the bottom.
        EdgeFade.Attach(WallScroller, top: EdgeFade.GridFade, bottom: EdgeFade.GridFade, eased: true); // #360: shared eased 160 px
    }

    /// <summary>How far past each end of the row the fade's copy is captured: the largest tile, scaled for focus, plus
    /// its focus room and shadow on both sides.</summary>
    internal const double RowCaptureSide = 380 * 1.1 + 2 * FocusRoom * 1.4 + 2 * GameTile.ShadowReach;

    /// <summary>The highlighted game.</summary>
    internal Game? Selected => IsWall
        ? GameAtlas.Core.Navigation.SelectionFollow.At(_wall, _wallIndex)
        : GameAtlas.Core.Navigation.SelectionFollow.At(_recent, _index);

    /// <summary>The tile a launch flies out of (#32).</summary>
    internal GameTile? TileFor(Game game) => (IsWall ? _wallTiles : _tiles).FirstOrDefault(t => t.Game?.Id == game.Id);

    public void SetGames(IReadOnlyList<Game> games)
    {
        var before = _recent.Select(g => g.Id).ToList();
        var beforeIndex = _index;
        _games = games;
        // Home is for playing: games you own but haven't installed live in the Library (#27). Favourites lead and
        // games hidden from Home are left out (#62).
        var s = App.Services.CurrentSettings;
        // #287: the saved setting at start-up; later changes come through SetSquare (with its cross-fade).
        if (!_shapeKnown)
        {
            _shapeKnown = true;
            if (s.Artwork.SquareTiles != _square) { _squareTarget = _square = s.Artwork.SquareTiles; Layout(); }
        }
        _recent = GameAtlas.Core.Navigation.HomeRow.Pick(games, s.Favourites, s.HiddenFromHome, RecentCount);

        Track.Children.Clear();
        _tiles.Clear();
        foreach (var g in _recent) AddTile(g);

        // Keep the same game selected after a sync, unless it moved off the row.
        // #119: by id, so a game that moved off the row hands over to its neighbour, never to whatever now sits at the old index.
        var found = GameAtlas.Core.Navigation.SelectionFollow.IndexAfter(before, beforeIndex, _recent.Select(g => g.Id).ToList());
        _index = Math.Clamp(found, 0, Math.Max(0, _tiles.Count - 1));
        // #331: the wall is rebuilt now if it's showing, else the next time it is.
        _wallDirty = true;
        if (IsWall) BuildWall();
        _detailsFor = null;
        UpdateEmpty();
        Layout();
        UpdateSelection();
    }

    /// <summary>
    /// #287: posters or square artwork. Turning square on (its sync done) cross-fades the whole row in 250 ms, so a
    /// mix of shapes is never seen; turning it off (or Reduce motion) switches at once.
    /// </summary>
    /// <summary>#309: show or hide the store icon on every Home tile at once (Settings › Appearance › Store icons on tiles).</summary>
    public void SetStoreIcons(bool show)
    {
        foreach (var tile in _tiles.Concat(_wallTiles)) tile.ShowStoreIcon = show;
    }

    /// <summary>
    /// #350: Settings › Appearance › Tile spacing changed (TileGrid.Spacing already set): every tile takes the new focus
    /// growth and glow, and the row and wall lay out again at once. The focused game stays focused and the wall keeps
    /// its row in view.
    /// </summary>
    public void SetSpacing()
    {
        foreach (var tile in _tiles.Concat(_wallTiles)) tile.FocusScale = FocusScale;
        if (XamlRoot is null) return;
        Layout();
        if (IsWall) BringWallIntoView(animate: false);
    }

    public void SetSquare(bool square, bool animate)
    {
        _shapeKnown = true;
        if (square == _squareTarget) return;
        _squareTarget = square;
        if (!animate || !Motion.Allowed || _tiles.Count == 0 || IsWall) // #331: the wall changes at once
        {
            ApplyShape(square);
            return;
        }
        Track.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(125) };
        Track.Opacity = 0;
        var timer = _dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(125);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Track.Opacity = 1;
            if (_squareTarget != square) return; // changed again meanwhile; that change applied itself
            ApplyShape(square);
        };
        timer.Start();
    }

    private void ApplyShape(bool square)
    {
        _square = square;
        foreach (var t in _tiles) t.Shape = square ? TileShape.Square : TileShape.Poster;
        ApplyWallShape(); // #331
        Layout();
    }

    /// <summary>Re-renders the actions after a settings change.</summary>
    public void RefreshTiles()
    {
        BuildActions();
        UpdateFocus();
    }

    public void SetSyncing(bool syncing)
    {
        _syncing = syncing;
        Hints.Status = syncing ? "Syncing stores…" : "";
        UpdateEmpty();
    }

    public void OnShown()
    {
        Layout(); // #333: a layout switched while Home was hidden behind Settings is placed now
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Layout); // #338: and again once measured
        UpdateSelection();
        if ((IsWall ? _wallTiles : _tiles).Count > 0 && Motion.FirstVisit("home"))
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    /// <summary>
    /// Home's entrance (#101): the row's tiles slide in from 48 px to the right over 320 ms, 30 ms apart; the hero art
    /// fades in behind (the backdrop's own fade); the details rise 14 px last. The slow Ken Burns pan starts after.
    /// Only the tiles on screen.
    /// </summary>
    private void PlayEntrance()
    {
        var onScreen = (IsWall ? _wallTiles.Take(14) : _tiles.Take(7)).Cast<UIElement>().ToList();
        Motion.Entrance(onScreen, EntranceKind.Slide, TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(320), distance: 48);
        Motion.Entrance([DetailsPanel], EntranceKind.Rise, TimeSpan.Zero, TimeSpan.FromMilliseconds(260), distance: 14,
            delay: _ => TimeSpan.FromMilliseconds(220));
    }

    /// <summary>
    /// A drawer is open over Home: the remembered tile shows a faint outline and nothing else looks focused,
    /// so only the drawer's row does (#18).
    /// </summary>
    public void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        UpdateFocus();
    }

    /// <summary>The backdrop's brightness behind the details: brighter art gets a darker scrim (0.55–0.85).</summary>
    public void SetBackdropBrightness(double? luminance) =>
        DetailsScrim.Opacity = GameAtlas.Core.Art.Readability.ScrimOpacity(luminance);

    private void ApplyType()
    {
        TypeScale.Style(TitleText, TypeScale.DisplayToken);
        TitleText.FontSize = Math.Round(TitleFallback * _scale);
        TitleText.LineHeight = Math.Round(TitleText.FontSize * 1.05);
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
    }

    private static readonly Color ChipText = Color.FromArgb(255, 0xE3, 0xE8, 0xEE);
    private static readonly Color ChipIcon = Color.FromArgb(255, 0xC9, 0xD2, 0xDC);
    private static readonly Color DescriptionColor = Color.FromArgb(255, 0xC9, 0xD2, 0xDC);

    /// <summary>
    /// Centres the scrim ellipse on the whole details panel, padded so it fades out well beyond the text with no
    /// visible edge. Runs on resize and when the panel's size changes (a new game's description), never per frame.
    /// </summary>
    private void PlaceScrim()
    {
        if (XamlRoot is null || DetailsPanel.ActualWidth <= 0 || DetailsPanel.Visibility != Visibility.Visible)
        {
            DetailsScrim.Visibility = Visibility.Collapsed;
            return;
        }
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        var origin = DetailsPanel.TransformToVisual(ScrimLayer).TransformPoint(new Windows.Foundation.Point(0, 0));
        var padX = Math.Clamp(vw * 0.17, 220, 360);
        var padY = Math.Clamp(vh * 0.16, 110, 240);
        DetailsScrim.Width = DetailsPanel.ActualWidth + 2 * padX;
        DetailsScrim.Height = DetailsPanel.ActualHeight + 2 * padY;
        Canvas.SetLeft(DetailsScrim, origin.X - padX);
        Canvas.SetTop(DetailsScrim, origin.Y - padY * 0.6); // less above the logo, so the game row stays clear
        DetailsScrim.Visibility = Visibility.Visible;
    }

    private Microsoft.UI.Composition.SpriteVisual? _logoShadowSprite;

    /// <summary>A static shadow under the logo (#22), from the logo's own alpha, so light logos read on light art.</summary>
    private void AttachLogoShadow()
    {
        if (_logoShadowSprite is not null) return;
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(LogoShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 18;
            shadow.Offset = new Vector3(0, 3, 0);
            shadow.Color = Color.FromArgb(0xB3, 0, 0, 0);
            shadow.Mask = LogoImage.GetAlphaMask();
            _logoShadowSprite = compositor.CreateSpriteVisual();
            _logoShadowSprite.Shadow = shadow;
            _logoShadowSprite.Size = new Vector2((float)LogoImage.ActualWidth, (float)LogoImage.ActualHeight);
            ElementCompositionPreview.SetElementChildVisual(LogoShadow, _logoShadowSprite);
        }
        catch (Exception ex) { CrashLog.Write("Logo shadow", ex); } // cosmetic only
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (action == GameAction.Y && _games.Count > 0)
        {
            sounds.Play(UiSound.Open);
            SearchRequested?.Invoke();
            return;
        }
        if (IsWall) { WallAction(action); return; } // #331

        switch (_zone)
        {
            case Zone.Row:
                switch (action)
                {
                    case GameAction.Left: Move(-1); break;
                    case GameAction.Right: Move(1); break;
                    case GameAction.Down when _actions.Count > 0: sounds.Play(UiSound.Move); SetZone(Zone.Actions); break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.Up: TopBarFocus.Request(); break; // #164: the cog and the picture
                    case GameAction.A when Selected is { } game: Motion.PressFeedback(_tiles[_index]); LaunchRequested?.Invoke(game); break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
                    case GameAction.B:
                        sounds.Play(_index == 0 ? UiSound.Bump : UiSound.Back);
                        _index = 0;
                        UpdateSelection();
                        break;
                }
                break;

            case Zone.Actions:
                switch (action)
                {
                    case GameAction.Left or GameAction.Right:
                        var next = Math.Clamp(_actionIndex + (action == GameAction.Left ? -1 : 1), 0, _actions.Count - 1);
                        sounds.Play(next == _actionIndex ? UiSound.Bump : UiSound.Move);
                        _actionIndex = next;
                        UpdateFocus();
                        break;
                    case GameAction.Up or GameAction.B: sounds.Play(UiSound.Move); SetZone(Zone.Row); break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.A:
                        if (_actionIndex < Actions.Children.Count) Motion.PressFeedback(Actions.Children[_actionIndex]);
                        RunAction(_actions[_actionIndex].Action); break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
                }
                break;
        }
    }

    private void SetZone(Zone zone)
    {
        _zone = zone;
        if (zone == Zone.Actions) _actionIndex = Math.Clamp(_actionIndex, 0, Math.Max(0, _actions.Count - 1));
        UpdateFocus();
    }

    private void RunAction(HomeAction action)
    {
        if (Selected is not { } game) return;
        switch (action)
        {
            case HomeAction.Play: LaunchRequested?.Invoke(game); break; // MainWindow plays the launch sound
            case HomeAction.Options: App.Services.Sounds.Play(UiSound.Open); OptionsRequested?.Invoke(game); break;
        }
    }

    private void AddTile(Game game)
    {
        var index = _tiles.Count;
        var tile = new GameTile
        {
            FocusScale = FocusScale, Width = _tile, Height = _tileH, DecodeWidth = (int)_tile,
            Shape = _square ? TileShape.Square : TileShape.Poster,
            ShowStoreIcon = App.Services.CurrentSettings.StoreIconsOnHome, // #309
        };
        tile.TranslationTransition = new Vector3Transition { Duration = Motion.Focus };
        tile.SetGame(game);
        tile.Tapped += (_, _) =>
        {
            App.Services.Sounds.Play(UiSound.Move);
            if (index == _index && _zone == Zone.Row) LaunchRequested?.Invoke(game);
            else { _index = index; _zone = Zone.Row; UpdateSelection(); }
        };
        // #292: the mouse moves the focus (only after it moved, never as the row slides under a still pointer);
        // right-click opens Game options for that game.
        tile.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast) return;
            if (index == _index && _zone == Zone.Row) return;
            _index = index;
            _zone = Zone.Row;
            UpdateSelection();
        };
        tile.RightTapped += (_, e) =>
        {
            e.Handled = true;
            if (index != _index || _zone != Zone.Row) { _index = index; _zone = Zone.Row; UpdateSelection(); }
            App.Services.Sounds.Play(UiSound.Open);
            OptionsRequested?.Invoke(game);
        };
        _tiles.Add(tile);
        Track.Children.Add(tile);
    }

    private void Move(int delta)
    {
        var next = Math.Clamp(_index + delta, 0, Math.Max(0, _tiles.Count - 1));
        if (next == _index) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Move);
        _index = next;
        UpdateSelection();
    }

    /// <summary>
    /// Sizes from the window (#29): tile = min(28 % of the height, 16 % of the width), 140–340 (~300 at 1080p),
    /// 24 px apart at 1080p; the focused tile grows to 1.08 into room left for it. Details start ~46 px below the
    /// tile; the logo box is 640×170 at 1080p. Runs on resize only, never on selection changes.
    /// </summary>
    /// <summary>Home's left and right content margin: the shared page margin (#152), so the row lines up with the tabs.</summary>
    internal static double Inset(double width) => PageLayout.Margin;

    private void Layout()
    {
        if (ActualWidth <= 0 || XamlRoot is null)
        {
            if (_layout != HomeLayout.TopShelf) CrashLog.Note("Home layout", $"Layout skipped: width {ActualWidth:0}, root {(XamlRoot is null ? "none" : "set")}");
            return;
        }
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        PageLayout.Update(vh);
        _scale = Math.Clamp(vh / 1080, 0.7, 1.4);
        if (_square)
        {
            _tile = Math.Round(Math.Clamp(Math.Min(vh * 0.28, vw * 0.16), 140, 380));
            _tileH = _tile;
        }
        else
        {
            // #287: 2:3 posters, a little taller than the squares were; a little smaller at large text sizes, so the
            // details (logo, chips, Your sessions) still fit above the hint bar.
            var share = TypeScale.Factor > 1.2 ? 0.27 : 0.30;
            _tileH = Math.Round(Math.Clamp(Math.Min(vh * share, vw * 0.24), 180, 440));
            _tile = Math.Round(_tileH / 1.5);
        }
        _left = Inset(vw);
        ArrangeLayout(vw); // #331
        // Room round the tile for the focus scale, the ring and the soft glow (28 px blur + 2 px spread, #94), so the
        // row and the top bar never cut the glow off.
        var grow = Math.Ceiling(_tileH * (FocusScale - 1) / 2) + Math.Round((TileGrid.Glow + TileGrid.GlowSpread) * _scale);
        // Room below the row for the tiles' shadows (offset 8 + blur up to 28, #72), so nothing under the row covers them.
        var shadow = Math.Round(32 * _scale);
        CarouselHost.Height = _tileH + 2 * grow + shadow;
        // #152: the tiles start where every page's content starts (164 px from the top at 1080p); the room for the
        // focus growth and glow sits above that line.
        CarouselHost.Margin = _layout == HomeLayout.Footlights ? new Thickness(0) : new Thickness(0, Math.Max(0, PageLayout.ContentY - grow), 0, 0);
        Canvas.SetTop(Track, grow);
        Track.Spacing = Math.Round(32 * TileGrid.Spacing / TileGrid.Gap * _scale); // 32 px at 1080p (#94); #350: closer with Tile spacing
        foreach (var t in _tiles)
        {
            t.Width = _tile;
            t.Height = _tileH;
            t.SetDecodeWidth((int)Math.Round(_tile * FocusScale));
        }

        // #148: the details sit ~40 px under the row, measured from the focus ring and glow (the row's host also
        // holds the tiles' shadow room below that), and keep at least 32 px above the hint bar.
        _topGap = Math.Max(0, Math.Round(40 * _scale) - shadow);
        _bottomGap = Math.Round(32 * _scale);
        AnchorDetails();
        _detailsSpacing = Math.Round(22 * _scale);
        DetailsPanel.Spacing = _detailsSpacing;
        // #148: a 180 px logo area, the logo centred in it vertically.
        // #348: Stage Left's details have the left 1/3 less the margins.
        var detailsWidth = IsStage ? Math.Max(240, StageSplit(vw) - _left - Math.Round(32 * _scale)) : vw - 2 * _left;
        _logoBox = IsStage
            // #348: Stage Left's logo fits within 520 × 200 px (at 1080p).
            ? new Windows.Foundation.Size(Math.Round(Math.Min(520 * _scale * DetailsBoost, detailsWidth)), Math.Round(200 * _scale * DetailsBoost))
            : new Windows.Foundation.Size(Math.Round(Math.Min(Math.Min(736 * _scale * DetailsBoost, vw * 0.52), detailsWidth)), Math.Round(180 * _scale * DetailsBoost));
        _logoFull = _logoBox;
        LogoHost.MinHeight = _logoBox.Height;
        PlaceLogo();
        TitleText.FontSize = Math.Round(TitleFallback * _scale * DetailsBoost);
        TitleText.LineHeight = Math.Round(TitleText.FontSize * 1.05);
        TitleText.MaxWidth = Math.Round(Math.Min(vw * 0.6, detailsWidth));
        SessionsBlock.MaxWidth = Math.Min(820 * Math.Max(1, TypeScale.Factor * 0.9), detailsWidth);
        Position();
        PlaceScrim();
    }

    private double _topGap = 26, _bottomGap = 64;
    /// <summary>#342: the gap between the details' parts, before Home makes room for the description.</summary>
    private double _detailsSpacing = 22;
    /// <summary>#342: the logo area at its usual size, before Home makes room for the description.</summary>
    private Windows.Foundation.Size _logoFull = new(640, 170);

    /// <summary>#342: the logo area at a share of its usual height (1 = usual).</summary>
    private void SizeLogo(double share)
    {
        _logoBox = new Windows.Foundation.Size(_logoFull.Width, Math.Round(_logoFull.Height * share));
        LogoHost.MinHeight = _logoBox.Height;
        PlaceLogo();
    }

    /// <summary>
    /// #148 (replaces #40/#95's bottom anchoring): the details sit at the top, right under the row, so there's no
    /// empty band between the tiles and the logo. If the panel would come within 32 px of the hint bar, the sessions
    /// caption is left out.
    /// </summary>
    private void AnchorDetails()
    {
        if (DetailsPanel.Parent is not Grid root || root.RowDefinitions.Count < 2) return;
        DetailsPanel.VerticalAlignment = VerticalAlignment.Top;
        var footlights = _layout == HomeLayout.Footlights;
        // #331 Footlights: the details start on the content line and must stay clear of the row at the bottom.
        // #348 Stage Left: from the content line, on the left 1/3 (the grid has the rest).
        var stageRight = IsStage && XamlRoot is { } xr ? xr.Size.Width - StageSplit(xr.Size.Width) + Math.Round(32 * _scale) : _left;
        DetailsPanel.Margin = footlights || IsStage ? new Thickness(_left, PageLayout.ContentY, stageRight, 0) : new Thickness(_left, _topGap, _left, 0);
        // #284: on a short screen the sessions caption gives way rather than run into the hint bar.
        var room = IsStage
            ? root.RowDefinitions[0].ActualHeight + root.RowDefinitions[1].ActualHeight - PageLayout.ContentY - _bottomGap
            : footlights
            ? root.RowDefinitions[0].ActualHeight + root.RowDefinitions[1].ActualHeight - CarouselHost.Height - PageLayout.ContentY - _bottomGap
            : root.RowDefinitions[1].ActualHeight - _topGap - _bottomGap;
        if (room > 0 && DetailsPanel.ActualHeight > room && _caption is { Visibility: Visibility.Visible } caption)
            caption.Visibility = Visibility.Collapsed;
        // #332: then the synopsis, so the details never run into the hint bar (150 % text).
        // #342: room for the description: the session bars go first, then the gaps tighten, then the description
        // drops to one line of whole sentences (#357), and only then is it hidden, with a note in the log saying why.
        else if (room > 0 && DetailsPanel.ActualHeight > room && _chart is { Visibility: Visibility.Visible } chart)
            chart.Visibility = Visibility.Collapsed;
        else if (room > 0 && DetailsPanel.ActualHeight > room && DetailsPanel.Spacing > Math.Round(10 * _scale))
            DetailsPanel.Spacing = Math.Round(10 * _scale);
        else if (room > 0 && DetailsPanel.ActualHeight > room && SynopsisBlock.Visibility == Visibility.Visible && _logoBox.Height > _logoFull.Height * 0.7)
            SizeLogo(0.65);
        else if (room > 0 && DetailsPanel.ActualHeight > room && SynopsisBlock.Visibility == Visibility.Visible)
        {
            // #357: one line of whole sentences, never "…"; if not even one fits, nothing.
            if (SynopsisLine.MaxLines != 1 && FitLines(SynopsisLine.Text, SynopsisLine.MaxWidth, 1) is { Length: > 0 } one)
            {
                SynopsisLine.MaxLines = 1;
                SynopsisLine.Text = one;
            }
            else
            {
                SynopsisBlock.Visibility = Visibility.Collapsed;
                CrashLog.Note("Synopsis", $"hidden: no room (details {DetailsPanel.ActualHeight:0} px, room {room:0} px)");
            }
        }
    }

    /// <summary>
    /// The focused tile sits at the left inset while there are tiles beyond the right edge; near the end the row
    /// stops when the last tile reaches the right inset, and focus moves along it instead (#30).
    /// </summary>
    private void Position()
    {
        // #94: the focused tile gets 16 px of extra room on each side. The tiles after it move right by 32, the focused
        // tile by 16; each tile animates its own shift with the focus move (150 ms ease-out), so the row never jumps.
        var room = Math.Round(FocusRoom * _scale);
        var duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
        for (var i = 0; i < _tiles.Count; i++)
        {
            if (_tiles[i].TranslationTransition is { } tt) tt.Duration = duration;
            var shift = i < _index ? 0 : i == _index ? room : 2 * room;
            _tiles[i].Translation = new Vector3((float)shift, 0, 0);
        }
        var step = _tile + Track.Spacing;
        var visible = ActualWidth - 2 * _left;
        var content = _tiles.Count * step - Track.Spacing + 2 * room;
        var maxShift = Math.Max(0, content - visible);
        // The focused tile's own edge (not its extra room) lines up with the left inset.
        var x = _left - room - Math.Min(_index * step, maxShift - room);
        if (_index == 0 || maxShift <= room) x = _left - room;
        if (Track.TranslationTransition is { } t) t.Duration = Motion.Allowed ? Motion.Section : TimeSpan.FromMilliseconds(1);
        Track.Translation = new Vector3((float)x, 0, 0);
        // #117: the row's ends fade through a mask where more tiles run past the screen edge.
        var before = x < _left - room - 1;
        var after = x + content > ActualWidth + 1;
        _rowFade?.Invoke(before, after);
        // #178: every tile keeps its shadow, edge tiles too. The edge fade's copy reaches 40 px past each end
        // (GameTile.ShadowReach, #154 part 1), so no hard strip shows beside a faded tile.
    }

    private Action<bool, bool>? _rowFade;

    private void UpdateSelection(bool scroll = true)
    {
        if (IsWall) { if (scroll) BringWallIntoView(animate: true); }
        else Position();
        var game = Selected;
        UpdateWallStrip(game); // #331
        SelectionChanged?.Invoke(game);
        GameAtlas.App.Controls.HintsBar.Nudge(); // #334: with Reduce motion the ticker moves on with focus
        _ = UpdateLogoAsync(game);
        TitleText.Text = game?.Title ?? "";
        AutomationProperties.SetName(LogoImage, game?.Title ?? "");
        UpdateSessions(game);
        UpdateSynopsis(game); // #332
        if (game is null) _detailsFor = null;
        else
        {
            _detailsTimer.Stop();
            _detailsTimer.Start();
        }
        RenderFacts();
        BuildActions();
        UpdateFocus();
        Stagger(game?.Id);
    }

    private void UpdateFocus()
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            var mine = i == _index;
            _tiles[i].FocusLevel = !mine ? TileFocus.None
                : _zone == Zone.Row && !_covered ? TileFocus.Focused
                : TileFocus.Current;
        }
        for (var i = 0; i < _wallTiles.Count; i++) // #331
            _wallTiles[i].FocusLevel = i != _wallIndex ? TileFocus.None : !_covered ? TileFocus.Focused : TileFocus.Current;
        for (var i = 0; i < _actions.Count; i++)
            SetButtonFocus(_actions[i].Element, _zone == Zone.Actions && !_covered && i == _actionIndex);
        Hints.Status = _syncing ? "Syncing stores…" : "";
        UpdateHints();
    }

    private Task LoadDetailsAsync()
    {
        if (Selected is not { } game || _detailsFor == game.Id) return Task.CompletedTask;
        _detailsFor = game.Id;
        return Task.CompletedTask;
    }

    /// <summary>
    /// #148/#349: one row under the logo, each fact once: the main genre, the time played ("14 h played") and the
    /// store's logo (never its name). Last played is in Your sessions, not here. A missing value hides its chip. Each
    /// chip has a full name for Narrator.
    /// </summary>
    private void RenderFacts()
    {
        FactsBlock.Children.Clear();
        if (Selected is not { } game) return;

        if (App.Services.Synopses.Genre(game) is { } genre)
            FactsBlock.Children.Add(Chip(GenreGlyph, genre, $"Genre: {genre}"));
        if (HomeFacts.Played(game.PlaytimeMinutes) is { } played)
            FactsBlock.Children.Add(Chip(ClockGlyph, played, HomeFacts.PlaytimeName(game.PlaytimeMinutes)!));
        if (game.Other is { } other)
        {
            // #307: Other platforms show the platform as text, never a store or console logo.
            FactsBlock.Children.Add(Chip("\uE7FC", other.Platform, $"Platform: {other.Platform}"));
            return;
        }
        var logo = StoreIcons.Logo(game.Store, Math.Round(30 * _scale));
        logo.VerticalAlignment = VerticalAlignment.Center;
        logo.Margin = new Thickness(4, 0, 0, 0);
        FactsBlock.Children.Add(logo);
    }

    // Segoe Fluent Icons / MDL2 line icons, 20 px (#148).
    private const string ClockGlyph = "\uE121", GenreGlyph = "\uE8EC";

    /// <summary>A chip: 40 px tall, 20 px text, 14 px side padding, white 8 % fill with a 1 px inner outline (#148).</summary>
    private FrameworkElement Chip(string glyph, string text, string name)
    {
        var height = Math.Round(40 * _scale);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Math.Round(8 * _scale), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = Math.Round(20 * _scale),
            Foreground = new SolidColorBrush(ChipIcon),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var label = new TextBlock
        {
            Text = text,
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(20),
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(ChipText),
            VerticalAlignment = VerticalAlignment.Center,
            TextLineBounds = TextLineBounds.Tight,
        };
        TypeScale.Tabular(label);
        row.Children.Add(label);
        var chip = new Border
        {
            Height = height,
            Padding = new Thickness(Math.Round(14 * _scale), 0, Math.Round(14 * _scale), 0),
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            BackgroundSizing = BackgroundSizing.InnerBorderEdge,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        AutomationProperties.SetName(chip, name);
        return chip;
    }

    internal static string LastPlayedText(DateTimeOffset when)
    {
        var days = (DateTime.Now.Date - when.ToLocalTime().Date).Days;
        return days switch
        {
            <= 0 => "Played today",
            1 => "Played yesterday",
            < 7 => $"Played {days} days ago",
            _ => $"Played {when.ToLocalTime():d MMM yyyy}",
        };
    }

    /// <summary>
    /// #95: Home has no Play / Game options buttons any more; A and X in the hint bar are the only prompts, and the
    /// space goes to the game's details.
    /// </summary>
    private void BuildActions()
    {
        Actions.Children.Clear();
        _actions.Clear();
        Actions.Visibility = Visibility.Collapsed;
        if (_zone == Zone.Actions) _zone = Zone.Row;
        // #348 Stage Left: Play and Options under the details. Focus stays in the grid (A plays, X opens Game options);
        // the buttons say so and can be tapped.
        if (!IsStage || Selected is not { } game) return;
        Actions.Children.Add(StageButton("A", game.IsInstalled ? "Play" : "Install", primary: true, () => LaunchRequested?.Invoke(game)));
        Actions.Children.Add(StageButton("X", "Options", primary: false, () => OptionsRequested?.Invoke(game)));
        Actions.Visibility = Visibility.Visible;
    }

    private FrameworkElement StageButton(string button, string label, bool primary, Action tapped)
    {
        var height = Math.Round(48 * _scale);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Math.Round(10 * _scale), VerticalAlignment = VerticalAlignment.Center };
        var key = new Border
        {
            Width = Math.Round(26 * _scale), Height = Math.Round(26 * _scale), CornerRadius = new CornerRadius(Math.Round(13 * _scale)),
            Background = new SolidColorBrush(primary ? Microsoft.UI.Colors.White : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = button, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(14), FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(primary ? Accent.Fill : Microsoft.UI.Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        row.Children.Add(key);
        row.Children.Add(new TextBlock
        {
            Text = label, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(20), FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), VerticalAlignment = VerticalAlignment.Center,
        });
        var pill = new Border
        {
            Height = height,
            Padding = new Thickness(Math.Round(16 * _scale), 0, Math.Round(22 * _scale), 0),
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(primary ? Accent.Fill : Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(primary ? 0 : 1),
            Child = row,
        };
        pill.Tapped += (_, _) => { App.Services.Sounds.Play(UiSound.Open); tapped(); };
        AutomationProperties.SetName(pill, $"{label} (press {button})");
        return pill;
    }

    /// <summary>The controller button that also does this, inside the button (#22).</summary>
    private static FrameworkElement ButtonGlyph(string button, bool onAccent)
    {
        if (ControllerGlyphs.Keyboard) return HintsBar.ButtonGlyph(button); // #293: the keycap (and mouse button)
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var ps = ControllerGlyphs.Kind == ControllerKind.PlayStation;
        var (fill, ink) = onAccent
            ? (Color.FromArgb(255, 0x0B, 0x0E, 0x13), Accent.Line)
            : ps ? (Color.FromArgb(255, 0x1E, 0x23, 0x2C), Color.FromArgb(255, 0xE9, 0x9B, 0xD6))
            : (Color.FromArgb(255, 0x3A, 0x8D, 0xDE), Color.FromArgb(255, 0x0B, 0x0E, 0x13));
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(fill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = ControllerGlyphs.Label(button),
                FontFamily = TypeScale.UiFont,
                FontSize = Math.Round(size * 0.56),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
            },
        };
    }

    private static void SetButtonFocus(FrameworkElement holder, bool focused)
    {
        if (holder.Tag is (Border ring, Border halo))
            ring.Visibility = halo.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
        if (holder.ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
        holder.Scale = focused ? new Vector3(1.04f, 1.04f, 1) : Vector3.One;
    }

    /// <summary>Logo or title, never both (#22). The title shows until a logo has loaded.</summary>
    private async Task UpdateLogoAsync(Game? game)
    {
        var source = game?.Art.TitleLogo; // #330
        _logoFor = game?.Id;
        if (source is null && game?.Art.Hero is { } hero && AiArtwork.LogoCutouts)
        {
            // #336: no real logo: a title cut out of the key art, only if it's clearly a wordmark (cached after the
            // first time). Until then, and otherwise, the name in the display font; never cover art.
            if (_logoSource is not null)
            {
                _logoSource = null;
                LogoFrame.Visibility = Visibility.Collapsed;
                TitleText.Visibility = Visibility.Visible;
            }
            var id = game.Id;
            source = await AiArtwork.LogoCutoutAsync(hero);
            if (_logoFor != id) return; // the selection moved on meanwhile
        }
        if (source == _logoSource && game is not null) return;
        _logoSource = source;
        LogoFrame.Visibility = Visibility.Collapsed;
        TitleText.Visibility = Visibility.Visible;
        var image = await ImageLoader.LoadAsync(source, 1024);
        if (source != _logoSource || image is null) return; // selection moved on while loading
        var bounds = await ArtSampler.VisibleBoundsAsync(source);
        if (source != _logoSource) return;
        _logoBounds = bounds;
        LogoImage.Source = image;
        void Show()
        {
            if (source != _logoSource || image.PixelHeight == 0) return;
            PlaceLogo();
            LogoFrame.Visibility = Visibility.Visible;
            TitleText.Visibility = Visibility.Collapsed;
        }
        if (image.PixelHeight > 0) Show();
        else image.ImageOpened += (_, _) => Show();
        image.ImageFailed += (_, _) =>
        {
            if (source != _logoSource) return;
            LogoFrame.Visibility = Visibility.Collapsed;
            TitleText.Visibility = Visibility.Visible;
        };
    }

    /// <summary>
    /// Fits the logo's visible part (transparent margins trimmed) to the box, bottom-left: the whole image is drawn
    /// bigger and shifted so the visible part lands exactly in the Canvas. Runs on load and resize only.
    /// </summary>
    private void PlaceLogo()
    {
        if (LogoImage.Source is not Microsoft.UI.Xaml.Media.Imaging.BitmapImage image || image.PixelHeight == 0) return;
        var (x0, y0, x1, y1) = _logoBounds ?? (0, 0, 1, 1);
        var aspect = image.PixelWidth / (double)image.PixelHeight * (x1 - x0) / Math.Max(0.01, y1 - y0);
        double tw = _logoBox.Width, th = _logoBox.Width / aspect;
        if (th > _logoBox.Height) { th = _logoBox.Height; tw = th * aspect; }
        var fw = tw / (x1 - x0);
        var fh = th / Math.Max(0.01, y1 - y0);
        LogoFrame.Width = Math.Round(tw);
        LogoFrame.Height = Math.Round(th);
        foreach (var e in new FrameworkElement[] { LogoImage, LogoShadow })
        {
            e.Width = fw;
            e.Height = fh;
            Canvas.SetLeft(e, -x0 * fw);
            Canvas.SetTop(e, -y0 * fh);
        }
    }

    /// <summary>
    /// The details fade in and rise 12 px in turn, 220 ms each, 40 ms apart (#25), once per game. Compositor
    /// animations, so nothing runs on the UI thread; skipped with Reduce motion.
    /// </summary>
    private void Stagger(string? gameId)
    {
        if (gameId is null || gameId == _staggeredFor) return;
        _staggeredFor = gameId;
        if (!Motion.Allowed) return;
        try
        {
            UIElement[] parts = [LogoHost, FactsBlock, Actions]; // the sessions block has its own entrance (#284)
            for (var i = 0; i < parts.Length; i++)
            {
                ElementCompositionPreview.SetIsTranslationEnabled(parts[i], true);
                var visual = ElementCompositionPreview.GetElementVisual(parts[i]);
                var c = visual.Compositor;
                var ease = Motion.Ease(c);
                var delay = TimeSpan.FromTicks(Motion.DetailsStagger.Ticks * i);
                var rise = c.CreateVector3KeyFrameAnimation();
                rise.InsertKeyFrame(0, new Vector3(0, 12, 0));
                rise.InsertKeyFrame(1, Vector3.Zero, ease);
                rise.Duration = Motion.Details;
                rise.DelayTime = delay;
                rise.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                var fade = c.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0, 0);
                fade.InsertKeyFrame(1, 1, ease);
                fade.Duration = Motion.Details;
                fade.DelayTime = delay;
                fade.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                visual.StartAnimation("Translation", rise);
                visual.StartAnimation("Opacity", fade);
            }
        }
        catch (Exception ex) { CrashLog.Write("Details stagger", ex); }
    }

    /// <summary>#19, #164: ≡ Menu · Y Search · X Game options · A Play.</summary>
    private void UpdateHints()
    {
        if (_games.Count == 0) { Hints.SetHints(); return; }
        switch (_zone)
        {
            case Zone.Actions: Hints.SetHints(("Y", "Search"), ("B", "Back"), ("A", "Select")); break;
            // Not-installed games: A installs (#95).
            // #307: a game from Other platforms names its program first.
            case Zone.Row when Selected?.Other is { } other: Hints.SetHints(("", GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.OpensWith(other)),
                ("Y", "Search"), ("X", "Game options"), ("A", "Play")); break;
            default: Hints.SetHints(("Y", "Search"), ("X", "Game options"),
                ("A", Selected is { IsInstalled: false } ? "Install" : "Play")); break;
        }
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = _games.Count == 0 || (IsWall && !IsStage) ? Visibility.Collapsed : Visibility.Visible; // #331: the wall has its strip
        WallStrip.Visibility = _games.Count > 0 && IsWall && !IsStage ? Visibility.Visible : Visibility.Collapsed; // #348: Stage Left shows the details instead
        WallScroller.Visibility = _games.Count > 0 && IsWall ? Visibility.Visible : Visibility.Collapsed;
        PlaceScrim();
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Press View (⧉) › Device Settings › Sync library to look again.";
        UpdateHints();
    }
}
