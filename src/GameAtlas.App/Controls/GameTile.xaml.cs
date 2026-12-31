using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>How a tile shows focus (#18): exactly one element on screen is Focused.</summary>
public enum TileFocus
{
    None,
    /// <summary>The row's remembered tile while focus is elsewhere (a drawer, the buttons): a faint 1 px outline.</summary>
    Current,
    /// <summary>White ring, dark halo, art-coloured glow, scaled up.</summary>
    Focused,
}

/// <summary>A tile's shape on the shared grid (#61): square on Home, a 2:3 store poster in the Library (#63).</summary>
public enum TileShape { Square, Poster }

public sealed partial class GameTile : UserControl
{
    /// <summary>Glow when the art has no clear colour: the app accent.</summary>
    private static Color DefaultGlow => Accent.Fill; // #232

    private Game? _game;
    private TileFocus _focus;
    private Color? _accent;

    public GameTile()
    {
        InitializeComponent();
        // #237: live install progress; only while the tile is on screen.
        Loaded += (_, _) => { LiveChanged -= OnLiveChanged; LiveChanged += OnLiveChanged; };
        Unloaded += (_, _) => LiveChanged -= OnLiveChanged;
        // Scale changes are animated by the compositor, off the UI thread (#25: focus 150 ms).
        Root.ScaleTransition = new Vector3Transition { Duration = Motion.Focus };
        SizeChanged += (_, e) =>
        {
            Root.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            BottomShade.Height = Math.Round(e.NewSize.Height * 0.3);
            SizeBadges(e.NewSize.Width);
            SizeShadow(e.NewSize);
            PlaceCrop();
            UpdateProgress();
        };
        Loaded += (_, _) => SetupShadow();
        DataContextChanged += (_, e) => { if (e.NewValue is Game g) SetGame(g); };
    }

    /// <summary>Scale of the focused tile: the grid rule's 1.04 (#61); Home's row sets its own (#29: 1.08).</summary>
    public float FocusScale
    {
        get => _focusScale;
        set
        {
            _focusScale = value;
            if (_focus == TileFocus.Focused) Root.Scale = new Vector3(value, value, 1);
        }
    }
    private float _focusScale = TileGrid.Focus;

    /// <summary>
    /// Square (Home) or Poster (Library, #63). A poster shows the store's own 2:3 poster, the user's pick first; art of
    /// any other shape is never stretched or letterboxed: the tile shows the title on the art's colour instead.
    /// </summary>
    public TileShape Shape
    {
        get => _shape;
        set
        {
            if (_shape == value) return;
            _shape = value;
            FallbackTitle.HorizontalAlignment = value == TileShape.Poster ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            FallbackTitle.VerticalAlignment = value == TileShape.Poster ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            FallbackTitle.TextAlignment = value == TileShape.Poster ? TextAlignment.Left : TextAlignment.Center;
            FallbackTitle.Margin = value == TileShape.Poster ? new Thickness(16, 16, 16, 18) : new Thickness(20);
            if (_game is not null) Render();
        }
    }

    private TileShape _shape;

    /// <summary>Width the artwork is decoded at (logical pixels).</summary>
    public int DecodeWidth { get; set; } = 360;

    /// <summary>Re-decodes the art when the tile size changes (window resize), so it is never decoded bigger than shown.</summary>
    public void SetDecodeWidth(int width)
    {
        if (width <= 0 || Math.Abs(width - DecodeWidth) < 8) return;
        DecodeWidth = width;
        if (_game is not null) Render();
    }

    /// <summary>The decoded cover shown now, so the launch splash can carry the same image (#32), and the fallback fill.</summary>
    internal ImageSource? CoverSource => CoverImage.Source;
    internal Brush? CardFill => Card.Background;

    /// <summary>Internal (set via <see cref="SetGame"/>) so the XAML compiler's generated type info never tries to construct a Game.</summary>
    internal Game? Game => _game;

    /// <summary>
    /// #237: install and update progress as the store reports it now, by game id, ahead of the next library sync: each
    /// tile for that game shows it. UI thread only.
    /// </summary>
    private static readonly Dictionary<string, (InstallState State, double? Progress)> Live = [];
    internal static event Action<string>? LiveChanged;

    public static void SetLive(string gameId, InstallState? state, double? progress)
    {
        if (state is { } s)
        {
            if (Live.TryGetValue(gameId, out var old) && old == (s, progress)) return;
            Live[gameId] = (s, progress);
        }
        else if (!Live.Remove(gameId)) return;
        LiveChanged?.Invoke(gameId);
    }

    public static IReadOnlyCollection<string> LiveIds => Live.Keys;

    /// <summary>#310: the game with its live install state and progress from the activity poll, if any.</summary>
    internal static Game WithLiveProgress(Game game) => WithLive(game);

    /// <summary>The game as the tile shows it: with its live progress, if the store is installing or updating it.</summary>
    private static Game WithLive(Game game) =>
        Live.TryGetValue(game.Id, out var live) ? game with { Install = live.State, InstallProgress = live.Progress } : game;

    private void OnLiveChanged(string id)
    {
        if (_game?.Id == id) ShowStatus(_game);
    }

    public void SetGame(Game? game)
    {
        if (ReferenceEquals(_game, game)) return;
        _game = game;
        Render();
    }

    /// <summary>Shorthand for <see cref="FocusLevel"/> Focused / None.</summary>
    public bool IsSelected
    {
        get => _focus == TileFocus.Focused;
        set => FocusLevel = value ? TileFocus.Focused : TileFocus.None;
    }

    public TileFocus FocusLevel
    {
        get => _focus;
        set
        {
            var changed = _focus != value;
            _focus = value;
            var focused = value == TileFocus.Focused;
            // #93/#94: the 3 px white ring and a soft glow (the lifted shadow); no hard second ring.
            FocusRing.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
            GlowRing.Visibility = Visibility.Collapsed;
            FaintRing.Visibility = value == TileFocus.Current ? Visibility.Visible : Visibility.Collapsed;
            if (Root.ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
            Root.Scale = focused ? new Vector3(FocusScale, FocusScale, 1) : Vector3.One;
            ShowTitle();
            if (_dims) ShowDim();
            Canvas.SetZIndex(this, focused ? 1 : 0); // #350: the focused tile draws on top of its neighbours
            if (changed) LiftShadow(focused);
        }
    }

    /// <summary>#461: Home: 45 % black over every tile that isn't the selected one, so the selected game stands out.</summary>
    public bool DimsUnselected { get => _dims; set { _dims = value; ShowDim(); } }
    private bool _dims;

    private void ShowDim()
    {
        IdleDim.OpacityTransition = Motion.Allowed ? DimFade : null;
        IdleDim.Opacity = _dims && _focus == TileFocus.None ? 0.45 : 0;
    }

    private ScalarTransition DimFade => _dimFade ??= new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) };
    private ScalarTransition? _dimFade;

    /// <summary>#447: at Small a tile without artwork is too narrow for its name, so it shows only on the selected one.</summary>
    private void ShowTitle() => FallbackTitle.Opacity = TileGrid.Size != GameAtlas.Core.Navigation.TileSize.Small || _focus == TileFocus.Focused ? 1 : 0;

    private Microsoft.UI.Composition.DropShadow? _shadow;
    private Microsoft.UI.Composition.CompositionRoundedRectangleGeometry? _shadowShape;
    private Microsoft.UI.Composition.ShapeVisual? _shadowVisual;
    private Microsoft.UI.Composition.LayerVisual? _shadowLayer;

    /// <summary>A soft shadow under the card that follows its rounded corners. Built once per tile.</summary>
    private void SetupShadow()
    {
        if (_shadow is not null) return;
        try
        {
            var c = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(ShadowHost).Compositor;
            _shadowShape = c.CreateRoundedRectangleGeometry();
            _shadowShape.CornerRadius = new Vector2(14, 14);
            var fill = c.CreateSpriteShape(_shadowShape);
            // Only its shape counts for the shadow. In the page's own colour, because at 150 % scaling it can be drawn a
            // little above the card, where black showed as a block.
            fill.FillBrush = c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 0x0B, 0x0E, 0x13));
            _shadowVisual = c.CreateShapeVisual();
            _shadowVisual.Shapes.Add(fill);
            _shadowLayer = c.CreateLayerVisual();
            _shadowLayer.Children.InsertAtTop(_shadowVisual);
            _shadow = c.CreateDropShadow();
            _shadow.Color = Colors.Black;
            // Cast from the card's rounded shape, not the layer's bounds: the layer is bigger than the card (#72), and the
            // default policy would cast a hard-edged rectangle the size of the whole layer.
            _shadow.SourcePolicy = Microsoft.UI.Composition.CompositionDropShadowSourcePolicy.InheritFromVisualContent;
            _shadowLayer.Shadow = _shadow;
            Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.SetElementChildVisual(ShadowHost, _shadowLayer);
            SizeShadow(new Windows.Foundation.Size(ActualWidth, ActualHeight));
            LiftShadow(_focus == TileFocus.Focused, animate: false);
        }
        catch (Exception ex) { _shadow = null; CrashLog.Write("Tile shadow", ex); } // cosmetic only
    }

    /// <summary>
    /// How far the shadow reaches past the card on each side: the largest offset (8) plus blur (28), rounded up. A
    /// LayerVisual clips its shadow to its own bounds (#72), so the layer is this much bigger than the card on every
    /// side, and the card's shape sits inside it at the same place as the card.
    /// </summary>
    public const float ShadowReach = 40;

    private void SizeShadow(Windows.Foundation.Size size)
    {
        if (_shadowShape is null || _shadowVisual is null || _shadowLayer is null) return;
        var v = new Vector2((float)size.Width, (float)size.Height);
        _shadowShape.Size = v;
        _shadowVisual.Size = v;
        _shadowVisual.Offset = new Vector3(ShadowReach, ShadowReach, 0);
        _shadowLayer.Size = v + new Vector2(2 * ShadowReach);
        _shadowLayer.Offset = new Vector3(-ShadowReach, -ShadowReach, 0);
    }

    /// <summary>
    /// Resting: a black shadow, offset 8, blur 24, 50 %. Focused (#93, #94): a soft glow in the art's colour all round,
    /// 28 px blur with a 2 px spread, over the same 150 ms as the scale. It replaces the old 6 px hard glow ring.
    /// </summary>
    private void LiftShadow(bool lifted, bool animate = true)
    {
        if (_shadow is null) return;
        // The glow and the shadow don't spill onto the next tile.
        var shrink = TileGrid.GlowFactor;
        var offset = new Vector3(0, lifted ? 0 : 8 * shrink, 0);
        var blur = (lifted ? (float)TileGrid.Glow : 24f) * shrink; // #354: a tight 22 px glow
        var opacity = lifted ? 0.85f : 0.5f;
        // The 2 px spread: the shape the glow is cast from grows 2 px on every side while focused.
        if (_shadowShape is not null && _shadowVisual is not null)
        {
            var spread = lifted ? TileGrid.GlowSpread : 0f;
            _shadowShape.Offset = new Vector2(-spread);
            _shadowShape.Size = _shadowVisual.Size + new Vector2(2 * spread);
        }
        var color = lifted ? Accent.Fill : Colors.Black; // #354: the accent purple, never the art's (a white cover bloomed)
        if (!animate || !Motion.Allowed)
        {
            _shadow.Offset = offset;
            _shadow.BlurRadius = blur;
            _shadow.Opacity = opacity;
            _shadow.Color = color;
            return;
        }
        var c = _shadow.Compositor;
        var ease = Motion.Ease(c);
        var o = c.CreateVector3KeyFrameAnimation(); o.InsertKeyFrame(1, offset, ease); o.Duration = Motion.Focus;
        var b = c.CreateScalarKeyFrameAnimation(); b.InsertKeyFrame(1, blur, ease); b.Duration = Motion.Focus;
        var a = c.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, opacity, ease); a.Duration = Motion.Focus;
        var k = c.CreateColorKeyFrameAnimation(); k.InsertKeyFrame(1, color, ease); k.Duration = Motion.Focus;
        _shadow.StartAnimation(nameof(_shadow.Offset), o);
        _shadow.StartAnimation(nameof(_shadow.BlurRadius), b);
        _shadow.StartAnimation(nameof(_shadow.Opacity), a);
        _shadow.StartAnimation(nameof(_shadow.Color), k);
    }

    /// <summary>#456: the accent colour changed while this tile was on a page.</summary>
    public void RefreshAccent()
    {
        PaintGlow();
        if (_shadow is null || _focus != TileFocus.Focused) return;
        _shadow.StopAnimation(nameof(_shadow.Color));
        _shadow.Color = Accent.Fill;
    }

    /// <summary>The 6 px glow ring in the art's colour (#61), at 55 % so the white ring stays the brightest edge.</summary>
    private void PaintGlow()
    {
        var c = _accent ?? DefaultGlow;
        GlowRing.BorderBrush = new SolidColorBrush(Color.FromArgb(0x8C, c.R, c.G, c.B));
    }

    /// <summary>
    /// The store's logo is designed for a ~300 px tile and shrinks and grows with it a little. #464: on a narrow tile it's
    /// as small as the state badge, so the two never touch.
    /// </summary>
    private void SizeBadges(double width)
    {
        var store = width < 150 ? 30 : Math.Round(40 * Math.Clamp(width / 300, 0.8, 1.2));
        StoreBadge.Width = StoreBadge.Height = store;
        StoreMark.Width = StoreMark.Height = Math.Round(store * 0.6);
        StoreLetter.FontSize = Math.Round(store * 0.55);
        StoreGlyph.FontSize = Math.Round(store * 0.5);
        StoreBadge.Margin = new Thickness(8);
        FallbackTitle.FontSize = Math.Clamp(width * (_shape == TileShape.Poster ? 0.12 : 0.1), TypeScale.Smallest, 40);
        if (_game is not null) ShowStatus(_game);
    }

    /// <summary>
    /// A tile is exactly the size it's given (#34). Its content (badges, fallback title) never asks for more, so a
    /// grid that sizes items from their desired size can't grow a column, re-size the badges and loop.
    /// </summary>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize);
        var w = double.IsFinite(Width) ? Width : double.IsFinite(availableSize.Width) ? availableSize.Width : desired.Width;
        var h = double.IsFinite(Height) ? Height : double.IsFinite(availableSize.Height) ? availableSize.Height : desired.Height;
        return new Windows.Foundation.Size(w, h);
    }

    private async void Render()
    {
        try { await RenderAsync(); }
        catch (Exception ex) { CrashLog.Write("Tile render", ex); } // a bad image never takes the app down (#34)
    }

    /// <summary>
    /// Counts renders, so only the latest one applies its image. A tile can render twice in a row (its data arrives,
    /// then the Library sets it to a poster), and the first render's image may finish loading last (#63).
    /// </summary>
    private int _render;

    private async Task RenderAsync()
    {
        var game = _game;
        if (game is null) return;
        var render = ++_render;
        // #339: the Library's "Add a game" tile: a dashed outline with + and its name, no art.
        var add = GameAtlas.Core.OtherPlatforms.AddedGames.IsAddTile(game);
        ShowAddTile(add);
        if (add) return;

        FallbackTitle.Text = game.Title;
        FallbackTitle.FontFamily = TypeScale.DisplayFont;
        FallbackTitle.Visibility = Visibility.Visible;
        ShowTitle();
        // #309: the store is part of the tile's name, also when its icon is hidden ("Starfall Tactics, Steam").
        AutomationProperties.SetName(this, game.Other is null ? $"{game.Title}, {game.Store.Display()}" : game.Title);
        ShowStore(game.Store);
        ShowOther(game);
        ShowStatus(game);
        Card.Background = _shape == TileShape.Poster ? PosterBrush(Hsl(TileHue(game), 0.55, 0.38)) : FallbackBrush(game);
        _accent = null;
        PaintGlow();

        CoverImage.Source = null;
        BlurImage.Source = null;
        CoverImage.Visibility = Visibility.Visible;
        _cropAspect = null;
        PlaceCrop();
        // Posters (#63): the user's pick, then the store's poster (Steam's own on this PC first)
        // square art. Squares (Home): the square version when there is one, otherwise the cover.
        var source = _shape == TileShape.Poster ? game.Art.Cover : game.Art.Tile;
        var loading = System.Diagnostics.Stopwatch.StartNew();
        var art = await ImageLoader.LoadAsync(source, DecodeWidth);
        if (art is null || render != _render) return; // recycled or re-rendered meanwhile
        // #109: the title stays until the art has really opened. Web art returns before it's downloaded and decoded;
        // hiding the title then left a bare colour tile whenever the image failed, stalled or was a cached failure.
        void Opened()
        {
            if (render != _render) return;
            CoverImage.Source = art;
            // Art that had to be read or decoded fades in over 150 ms instead of popping in (#101); cached art is just there.
            if (loading.ElapsedMilliseconds > 30) Motion.Entrance([CoverImage], EntranceKind.Fade, TimeSpan.Zero, TimeSpan.FromMilliseconds(150));
            FallbackTitle.Visibility = Visibility.Collapsed;
            _ = FitAsync(art, source, game, render);
            _ = SharpenAsync(source, game, render);
        }
        void Failed()
        {
            ImageLoader.Forget(source, DecodeWidth);
            if (render != _render) return;
            CoverImage.Source = null;
            BlurImage.Source = null;
            Card.Background = _shape == TileShape.Poster ? PosterBrush(Hsl(TileHue(game), 0.55, 0.38)) : FallbackBrush(game);
            FallbackTitle.Visibility = Visibility.Visible;
        }
        if (ImageLoader.HasFailed(art)) { Failed(); return; }
        if (art.PixelWidth > 0) Opened();
        else
        {
            art.ImageOpened += (_, _) => Opened();
            art.ImageFailed += (_, _) => Failed();
            // Setting the source starts the download; the image stays hidden behind the title until it opens.
            CoverImage.Source = art;
        }

        // The focus glow takes the art's colour (#18), read from a tiny decode once per image.
        var accent = await ArtSampler.AccentAsync(source);
        if (render != _render) return;
        _accent = accent;
        PaintGlow();
    }

    /// <summary>Fills the tile with square art; crops portrait art from the top and landscape art from the centre (#287).</summary>
    private async Task FitAsync(Microsoft.UI.Xaml.Media.Imaging.BitmapImage art, string? source, Game game, int render)
    {
        if (render != _render || !ReferenceEquals(game, _game) || art.PixelHeight == 0) return;
        var aspect = (double)art.PixelWidth / art.PixelHeight;
        if (_shape == TileShape.Poster)
        {
            BlurImage.Source = null;
            CoverImage.Stretch = Stretch.UniformToFill;
            if (IsPoster(aspect)) return;
            // Not a poster: the generated fallback, the title in the display face on the art's own colour.
            var accent = await ArtSampler.AccentAsync(source);
            if (render != _render) return;
            CoverImage.Visibility = Visibility.Collapsed;
            Card.Background = PosterBrush(accent ?? Hsl(TileHue(game), 0.55, 0.38));
            FallbackTitle.Visibility = Visibility.Visible;
            return;
        }
        // #287: a square tile is always filled, never letterboxed on a backdrop. Portrait art (a poster) is cropped from
        // the top centre, where titles and faces usually are; landscape art from the centre.
        BlurImage.Source = null;
        CoverImage.Stretch = Stretch.UniformToFill;
        _cropAspect = GameAtlas.Core.Art.ImageSize.IsSquare(aspect) ? null : aspect;
        _cropTop = null;
        PlaceCrop();
        // #336: centre the crop on the main subject (on-device AI, cached), never on the player's own pick.
        if (_cropAspect is < 1 && !GameAtlas.Core.Ai.ArtAi.IsUserPick(game, GameAtlas.Core.Models.ArtKind.Cover)
            && !GameAtlas.Core.Ai.ArtAi.IsUserPick(game, GameAtlas.Core.Models.ArtKind.Square)
            && await AiArtwork.CropTopAsync(source, art.PixelWidth, art.PixelHeight) is { } top
            && render == _render && ReferenceEquals(game, _game))
        {
            _cropTop = top / art.PixelHeight;
            PlaceCrop();
        }
    }

    /// <summary>
    /// #336: a cover smaller than the tile is upscaled once with on-device AI (up to the tile's size, cached) and swapped
    /// in; the player's own pick is never altered.
    /// </summary>
    private async Task SharpenAsync(string? source, Game game, int render)
    {
        var kind = _shape == TileShape.Poster ? GameAtlas.Core.Models.ArtKind.Cover : (game.Art.Square is not null ? GameAtlas.Core.Models.ArtKind.Square : GameAtlas.Core.Models.ArtKind.Cover);
        if (GameAtlas.Core.Ai.ArtAi.IsUserPick(game, kind) || DecodeWidth <= 0) return;
        try
        {
            if (await AiArtwork.SharperAsync(source, DecodeWidth) is not { } sharp || render != _render) return;
            if (await ImageLoader.LoadAsync(sharp, DecodeWidth) is { } better && render == _render && !ImageLoader.HasFailed(better))
                CoverImage.Source = better;
        }
        catch (Exception ex) { CrashLog.Write("AI sharpen", ex); }
    }

    /// <summary>#336: where the square crop starts, as a share of the image's height; null: the top.</summary>
    private double? _cropTop;

    /// <summary>#287: portrait art's aspect while a square tile crops it from the top; null otherwise.</summary>
    private double? _cropAspect;

    /// <summary>Sizes the image so a portrait crop keeps its top edge: as wide as the tile, its own height, top-aligned.</summary>
    private void PlaceCrop()
    {
        var width = double.IsFinite(Width) ? Width : ActualWidth;
        if (_cropAspect is { } a && a < 1 && width > 0)
        {
            CoverImage.Stretch = Stretch.Uniform;
            CoverImage.Width = width;
            CoverImage.Height = Math.Ceiling(width / a);
            CoverImage.VerticalAlignment = VerticalAlignment.Top;
            CoverImage.Margin = new Thickness(0, -Math.Round((_cropTop ?? 0) * CoverImage.Height), 0, 0);
        }
        else
        {
            CoverImage.Width = double.NaN;
            CoverImage.Height = double.NaN;
            CoverImage.VerticalAlignment = VerticalAlignment.Stretch;
            CoverImage.Margin = new Thickness(0);
        }
    }

    /// <summary>2:3 within a little: Steam's 600 × 900, the Microsoft Store's 720 × 1080.</summary>
    private static bool IsPoster(double aspect) => aspect is >= 0.6 and <= 0.75;

    /// <summary>The poster fallback (#63): the colour at the top, darkening towards the title at the bottom.</summary>
    private static Brush PosterBrush(Color c) => new LinearGradientBrush
    {
        StartPoint = new Windows.Foundation.Point(0.5, 0),
        EndPoint = new Windows.Foundation.Point(0.5, 1),
        GradientStops =
        {
            new GradientStop { Color = c, Offset = 0 },
            new GradientStop { Color = Mix(c, 0.55), Offset = 0.6 },
            new GradientStop { Color = Mix(c, 0.22), Offset = 1 },
        },
    };

    private static Color Mix(Color c, double k) => Color.FromArgb(255, (byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));

    /// <summary>#307: a generated tile takes its platform's colour (Other platforms), otherwise one from the title.</summary>
    private static uint TileHue(Game game) =>
        game.Other is { } o ? (uint)GameAtlas.Core.OtherPlatforms.Platforms.HueOf(o.Platform) : Hue(game.Title);

    private bool _showStoreIcon = true;

    /// <summary>
    /// #309: the store's icon in the tile's top-right corner. Home turns it off with Settings › Appearance › Store icons
    /// on tiles; the Library always shows it. Other platforms' text badges stay either way.
    /// </summary>
    public bool ShowStoreIcon
    {
        get => _showStoreIcon;
        set
        {
            if (_showStoreIcon == value) return;
            _showStoreIcon = value;
            StoreBadge.Visibility = value && Game?.Other is null or { IsAdded: true } ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// #307/#308: a game from Other platforms: its platform badge bottom-left instead of a store logo; "2 discs" top-right;
    /// dimmed with an amber ! when its file or program is missing.
    /// </summary>
    private void ShowOther(Game game)
    {
        var o = game.Other;
        var missing = o is { FileMissing: true } or { ProgramMissing: true } || game.Shortcut is { ProgramMissing: true, Aumid: null }; // #343
        var added = o is { IsAdded: true }; // #339: ▣ (added by you) in the store's corner, no platform badge
        StoreBadge.Visibility = (o is null || added) && _showStoreIcon ? Visibility.Visible : Visibility.Collapsed;
        if (added)
        {
            StoreMark.Visibility = Visibility.Collapsed;
            StoreGlyph.Visibility = Visibility.Collapsed;
            StoreLetter.Text = "▣";
            StoreLetter.Visibility = Visibility.Visible;
            AutomationProperties.SetName(StoreBadge, "Added by you");
            ToolTipService.SetToolTip(StoreBadge, "Added by you");
        }
        PlatformBadge.Visibility = o is null || added ? Visibility.Collapsed : Visibility.Visible;
        PlatformText.Text = o?.Platform ?? "";
        PlatformText.FontFamily = TypeScale.UiFont;
        MissingDim.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
        MissingMark.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
        DiscTag.Visibility = o is { HasSeveralDiscs: true } && !missing ? Visibility.Visible : Visibility.Collapsed;
        DiscText.Text = o is null ? "" : $"{o.Discs.Count}"; // #354: "PS2 · ◎ 2" in the one pill
        DiscText.FontFamily = TypeScale.UiFont;
        if (o is null) return;
        if (added) { AutomationProperties.SetName(this, $"{game.Title}, added by you{(missing ? ", program not found" : "")}"); return; }
        AutomationProperties.SetName(this, $"{game.Title}, {o.Platform}{(o.HasSeveralDiscs ? $", {o.Discs.Count} discs" : "")}{(missing ? ", game files not found" : "")}");
    }

    private Grid? _addOverlay;

    /// <summary>#339: the "Add a game" tile (same style as Apps' Add app): shown instead of the card, or hidden again.</summary>
    private void ShowAddTile(bool on)
    {
        Card.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        ShadowHost.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (!on) { if (_addOverlay is not null) _addOverlay.Visibility = Visibility.Collapsed; return; }
        if (_addOverlay is null)
        {
            _addOverlay = new Grid { IsHitTestVisible = false };
            _addOverlay.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromArgb(0x47, 0xFF, 0xFF, 0xFF)), StrokeThickness = 2,
                StrokeDashArray = [4, 3], RadiusX = 14, RadiusY = 14,
            });
            var stack = new StackPanel { Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 40, Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center });
            stack.Children.Add(new TextBlock { Text = "Add a game", FontFamily = TypeScale.UiFont, FontSize = TypeScale.Smallest,
                Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center });
            _addOverlay.Children.Add(stack);
            Root.Children.Insert(1, _addOverlay);
        }
        _addOverlay.Visibility = Visibility.Visible;
        AutomationProperties.SetName(this, "Add a game");
    }

    private static uint Hue(string title)
    {
        uint h = 0;
        foreach (var ch in title) h = unchecked(h * 31 + ch);
        return h % 360;
    }

    /// <summary>The store's logo in a dark pill (#21); a monogram until the official file is packaged. No visible text.</summary>
    private void ShowStore(StoreId store)
    {
        AutomationProperties.SetName(StoreBadge, store.Display());
        ToolTipService.SetToolTip(StoreBadge, store.Display());
        var mark = StoreIcons.Mark(store);
        StoreMark.Source = mark;
        StoreMark.Visibility = mark is null ? Visibility.Collapsed : Visibility.Visible;
        var letter = mark is null ? StoreIcons.Monogram(store) : null;
        StoreLetter.Text = letter ?? "";
        StoreLetter.FontFamily = TypeScale.DisplayFont;
        StoreLetter.Visibility = letter is null ? Visibility.Collapsed : Visibility.Visible;
        StoreGlyph.Glyph = StoreIcons.FallbackGlyph(store);
        StoreGlyph.Visibility = mark is null && letter is null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>#464: the state badge (not installed, an update, or the percentage) and the progress bar (#21).</summary>
    private void ShowStatus(Game game)
    {
        game = WithLive(game);
        var words = _showState ? GameAtlas.Core.Navigation.GameMenu.State(game) : null;
        StatusBadge.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
        if (words is not null)
        {
            AutomationProperties.SetName(StatusBadge, words);
            var percent = game is { Install: InstallState.Updating or InstallState.Installing, InstallProgress: { } p } ? $"{Math.Round(p * 100)}%"
                : game.Install == InstallState.Installing ? "Installing" : ""; // #460
            StatusText.Text = percent;
            StatusText.Visibility = percent.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            StatusGlyph.Visibility = percent.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            StatusGlyph.Glyph = game.Install is InstallState.NotInstalled or InstallState.Installing ? "\uE896" : "\uE895";
            StatusText.FontFamily = TypeScale.UiFont;
            // As large as the text size asks for, but never into the store's logo.
            var room = Math.Max(30, (Width > 0 ? Width : ActualWidth) - (StoreBadge.Visibility == Visibility.Visible ? StoreBadge.Width + 24 : 16) - 18);
            StatusText.FontSize = Math.Max(14, Math.Min(TypeScale.Scaled(TypeScale.Smallest), room / (percent.Length * 0.66 + 0.01)));
            StatusBadge.Height = Math.Max(29.333, Math.Ceiling(StatusText.FontSize * 1.45));
            StatusBadge.CornerRadius = new CornerRadius(StatusBadge.Height / 2);
            TypeScale.Tabular(StatusText);
            PadGlyph.Centre(StatusText); // #470
        }
        UpdateProgress();
    }

    /// <summary>#464: the state badge; off where the words are beside the tile (the game menu).</summary>
    public bool ShowState { get => _showState; set { _showState = value; if (_game is not null) ShowStatus(_game); } }
    private bool _showState = true;

    private void UpdateProgress()
    {
        var progress = _game is { } g && WithLive(g) is { Install: InstallState.Updating or InstallState.Installing, InstallProgress: { } p } ? p : (double?)null;
        ProgressBar.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
        if (progress is { } value) ProgressFill.Width = Math.Max(0, ActualWidth * value);
    }

    /// <summary>A deterministic gradient per title, so games without art still look intentional.</summary>
    private static Brush FallbackBrush(Game game)
    {
        uint h = 0;
        foreach (var c in game.Title) h = unchecked(h * 31 + c);
        var a = game.Other is null ? h % 360 : TileHue(game) % 360; // #307: on the platform colour
        var b = (a + 40 + (h >> 8) % 80) % 360;
        return new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = Hsl(a, 0.55, 0.38), Offset = 0 },
                new GradientStop { Color = Hsl(b, 0.60, 0.22), Offset = 1 },
            },
        };
    }

    private static Color Hsl(double h, double s, double l)
    {
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromArgb(255, (byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
