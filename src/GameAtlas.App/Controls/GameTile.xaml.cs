using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

public sealed partial class GameTile : UserControl
{
    private Game? _game;
    private bool _selected;

    public GameTile()
    {
        InitializeComponent();
        // Scale/opacity changes are animated by the compositor, off the UI thread.
        ApplyMotion();
        SizeChanged += (_, e) =>
        {
            Root.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            BottomShade.Height = Math.Round(e.NewSize.Height * 0.3);
            UpdateProgress();
            SizeShadow(e.NewSize);
        };
        Loaded += (_, _) => SetupShadow();
        DataContextChanged += (_, e) => { if (e.NewValue is Game g) SetGame(g); };
    }

    /// <summary>Unfocused tiles are drawn at <see cref="UnselectedScale"/>, so the focused one is 1.1x their size.</summary>
    public bool DimWhenUnselected { get; set; }

    /// <summary>Scale of an unfocused tile: 1 / 1.1, so focus reads as a 1.1x lift (#18).</summary>
    public float UnselectedScale { get; set; } = 1f / GameAtlas.Core.Ui.Motion.FocusScale;

    /// <summary>The focus glow's colour, sampled from the highlighted game's art.</summary>
    public Color GlowColor
    {
        get => _glow;
        set { _glow = value; LiftShadow(_selected && !_memory, animate: false); }
    }

    private Color _glow = Color.FromArgb(255, 0x5E, 0xE6, 0xD0);
    private bool _memory;

    /// <summary>
    /// Focus is elsewhere (the buttons, a drawer), but this is the tile it returns to: a faint 1 px outline and
    /// the lifted size, without the ring and glow, so only one thing on screen looks focused.
    /// </summary>
    public bool IsFocusMemory
    {
        get => _memory;
        set { _memory = value; IsSelected = _selected; }
    }

    /// <summary>Transitions follow Reduce motion (150 ms focus moves, or none).</summary>
    public void ApplyMotion()
    {
        Root.ScaleTransition = new Vector3Transition { Duration = UiStyle.Move(GameAtlas.Core.Ui.Motion.FocusMove) };
        if (_game is not null || AllGamesPanel.Visibility == Visibility.Visible) IsSelected = _selected;
    }

    /// <summary>Width the artwork is decoded at (logical pixels).</summary>
    public int DecodeWidth { get; set; } = 360;

    /// <summary>Re-decodes the art when the tile size changes (window resize), so it is never decoded bigger than shown.</summary>
    public void SetDecodeWidth(int width)
    {
        if (width <= 0 || Math.Abs(width - DecodeWidth) < 8) return;
        DecodeWidth = width;
        if (_game is not null) Render();
    }

    /// <summary>Internal (set via <see cref="SetGame"/>) so the XAML compiler's generated type info never tries to construct a Game.</summary>
    internal Game? Game => _game;

    public void SetGame(Game? game)
    {
        if (ReferenceEquals(_game, game)) return;
        _game = game;
        Render();
    }

    public bool IsSelected
    {
        get => _selected;
        set
        {
            _selected = value;
            var focused = value && !_memory;
            SelectionRing.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
            MemoryRing.Visibility = value && _memory ? Visibility.Visible : Visibility.Collapsed;
            // Every tile is fully opaque (#14). The focused one is 1.1x, ringed and glowing; with Reduce motion
            // nothing scales and the ring alone shows focus.
            var small = DimWhenUnselected && (!value || UiStyle.ReduceMotion);
            Root.Scale = small ? new Vector3(UnselectedScale, UnselectedScale, 1) : Vector3.One;
            Canvas.SetZIndex(this, value ? 1 : 0);
            LiftShadow(focused);
        }
    }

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
            _shadowShape.CornerRadius = new Vector2(12, 12);
            var fill = c.CreateSpriteShape(_shadowShape);
            fill.FillBrush = c.CreateColorBrush(Colors.Black);
            _shadowVisual = c.CreateShapeVisual();
            _shadowVisual.Shapes.Add(fill);
            _shadowLayer = c.CreateLayerVisual();
            _shadowLayer.Children.InsertAtTop(_shadowVisual);
            _shadow = c.CreateDropShadow();
            _shadow.Color = Colors.Black;
            _shadowLayer.Shadow = _shadow;
            Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.SetElementChildVisual(ShadowHost, _shadowLayer);
            SizeShadow(new Windows.Foundation.Size(ActualWidth, ActualHeight));
            LiftShadow(_selected, animate: false);
        }
        catch (Exception ex) { _shadow = null; CrashLog.Write("Tile shadow", ex); } // cosmetic only
    }

    private void SizeShadow(Windows.Foundation.Size size)
    {
        if (_shadowShape is null || _shadowVisual is null || _shadowLayer is null) return;
        var v = new Vector2((float)size.Width, (float)size.Height);
        _shadowShape.Size = v;
        _shadowVisual.Size = v;
        _shadowLayer.Size = v;
    }

    /// <summary>
    /// Resting: a dark shadow (offset 8, blur 24, 50 %). Focused: a glow in the art's colour around the tile
    /// (offset 4, blur 40, 85 %), over the same 150 ms as the scale.
    /// </summary>
    private void LiftShadow(bool lifted, bool animate = true)
    {
        if (_shadow is null) return;
        var offset = new Vector3(0, lifted ? 4 : 8, 0);
        var blur = lifted ? 40f : 24f;
        var opacity = lifted ? 0.85f : 0.5f;
        _shadow.Color = lifted ? _glow : Colors.Black;
        if (!animate || UiStyle.ReduceMotion)
        {
            _shadow.Offset = offset;
            _shadow.BlurRadius = blur;
            _shadow.Opacity = opacity;
            return;
        }
        var c = _shadow.Compositor;
        var duration = TimeSpan.FromMilliseconds(GameAtlas.Core.Ui.Motion.FocusMove);
        var o = c.CreateVector3KeyFrameAnimation(); o.InsertKeyFrame(1, offset); o.Duration = duration;
        var b = c.CreateScalarKeyFrameAnimation(); b.InsertKeyFrame(1, blur); b.Duration = duration;
        var a = c.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, opacity); a.Duration = duration;
        _shadow.StartAnimation(nameof(_shadow.Offset), o);
        _shadow.StartAnimation(nameof(_shadow.BlurRadius), b);
        _shadow.StartAnimation(nameof(_shadow.Opacity), a);
    }

    /// <summary>The "LS" badge (Lossless Scaling on for this game) and the install/update status (#21).</summary>
    public void RefreshBadges()
    {
        LsBadge.Visibility = _game is not null && App.Services.IsLosslessEnabled(_game.Id) ? Visibility.Visible : Visibility.Collapsed;
        var state = _game?.State;
        StatusBadge.Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Text = state?.Badge ?? "";
        StatusText.Foreground = UiStyle.Brush(state?.Status == GameAtlas.Core.Models.InstallStatus.UpdateAvailable ? "WarningBrush" : "TextPrimaryBrush");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, _game is null ? "" : state is null ? _game.Title : $"{_game.Title}, {state.Badge}");
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (_game?.State is { ShowsProgress: true, Progress: { } p })
        {
            ProgressTrack.Visibility = Visibility.Visible;
            ProgressFill.Width = Math.Max(0, ActualWidth * Math.Clamp(p, 0, 1));
        }
        else ProgressTrack.Visibility = Visibility.Collapsed;
    }

    public void ShowAllGames(int count)
    {
        _game = null;
        CoverImage.Source = null;
        BlurImage.Source = null;
        LsBadge.Visibility = Visibility.Collapsed;
        StatusBadge.Visibility = Visibility.Collapsed;
        ProgressTrack.Visibility = Visibility.Collapsed;
        FallbackTitle.Visibility = Visibility.Collapsed;
        AllGamesPanel.Visibility = Visibility.Visible;
        AllGamesCount.Text = count == 1 ? "1 game" : $"{count} games";
        Card.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops = { new GradientStop { Color = Color.FromArgb(255, 38, 43, 55), Offset = 0 }, new GradientStop { Color = Color.FromArgb(255, 26, 29, 37), Offset = 1 } },
        };
    }

    private async void Render()
    {
        var game = _game;
        AllGamesPanel.Visibility = Visibility.Collapsed;
        if (game is null) return;

        FallbackTitle.Text = game.Title;
        FallbackTitle.Visibility = Visibility.Visible;
        FallbackTitle.FontSize = Math.Clamp(Width is > 0 and var w ? w * 0.1 : 22, 18, 34);
        RefreshBadges();
        Card.Background = FallbackBrush(game.Title);

        CoverImage.Source = null;
        BlurImage.Source = null;
        var source = game.Art.Tile;
        var art = await ImageLoader.LoadAsync(source, DecodeWidth);
        if (art is null || !ReferenceEquals(game, _game)) return; // tile was recycled meanwhile
        CoverImage.Source = art;
        FallbackTitle.Visibility = Visibility.Collapsed;
        if (art.PixelWidth > 0) _ = FitAsync(art, source, game);
        else art.ImageOpened += (_, _) => _ = FitAsync(art, source, game);
        art.ImageFailed += (_, _) =>
        {
            ImageLoader.Forget(source, DecodeWidth);
            if (!ReferenceEquals(game, _game)) return;
            CoverImage.Source = null;
            BlurImage.Source = null;
            Card.Background = FallbackBrush(game.Title);
            FallbackTitle.Visibility = Visibility.Visible;
        };
    }

    /// <summary>Fills the tile with square art; shows portrait or landscape art whole, over a blurred copy of itself.</summary>
    private async Task FitAsync(Microsoft.UI.Xaml.Media.Imaging.BitmapImage art, string? source, Game game)
    {
        if (!ReferenceEquals(game, _game) || art.PixelHeight == 0) return;
        var aspect = (double)art.PixelWidth / art.PixelHeight;
        if (GameAtlas.Core.Art.ImageSize.IsSquare(aspect))
        {
            CoverImage.Stretch = Stretch.UniformToFill;
            BlurImage.Source = null;
            return;
        }
        CoverImage.Stretch = Stretch.Uniform;
        // A tiny decode stretched to fill looks blurred, without any live blur effect.
        var blur = await ImageLoader.LoadAsync(source, 24);
        if (ReferenceEquals(game, _game)) BlurImage.Source = blur;
    }

    /// <summary>A deterministic gradient per title, so games without art still look intentional.</summary>
    private static Brush FallbackBrush(string title)
    {
        uint h = 0;
        foreach (var c in title) h = unchecked(h * 31 + c);
        var a = h % 360;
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
