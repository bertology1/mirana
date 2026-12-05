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
        Root.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) };
        Root.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(180) };
        SizeChanged += (_, e) =>
        {
            Root.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            BottomShade.Height = Math.Round(e.NewSize.Height * 0.3);
            ChipMark.Width = ChipMark.Height = Math.Round(Math.Clamp(e.NewSize.Width * 0.075, 18, 30));
            SizeShadow(e.NewSize);
        };
        Loaded += (_, _) => SetupShadow();
        DataContextChanged += (_, e) => { if (e.NewValue is Game g) SetGame(g); };
    }

    /// <summary>Carousel mode: unselected tiles shrink and fade slightly.</summary>
    public bool DimWhenUnselected { get; set; }

    /// <summary>Scale of an unselected tile in carousel mode.</summary>
    public float UnselectedScale { get; set; } = 0.9f;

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
            SelectionRing.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            // Every tile is fully opaque (#14); the selected one is bigger, ringed and lifted by a deeper shadow.
            var small = DimWhenUnselected && !value;
            Root.Scale = small ? new Vector3(UnselectedScale, UnselectedScale, 1) : Vector3.One;
            LiftShadow(value);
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
            _shadowShape.CornerRadius = new Vector2(14, 14);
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

    /// <summary>Resting: offset 8, blur 24, 50 %. Selected: offset 14, blur 36, 60 %, over the same 180 ms as the scale.</summary>
    private void LiftShadow(bool lifted, bool animate = true)
    {
        if (_shadow is null) return;
        var offset = new Vector3(0, lifted ? 14 : 8, 0);
        var blur = lifted ? 36f : 24f;
        var opacity = lifted ? 0.6f : 0.5f;
        if (!animate)
        {
            _shadow.Offset = offset;
            _shadow.BlurRadius = blur;
            _shadow.Opacity = opacity;
            return;
        }
        var c = _shadow.Compositor;
        var duration = TimeSpan.FromMilliseconds(180);
        var o = c.CreateVector3KeyFrameAnimation(); o.InsertKeyFrame(1, offset); o.Duration = duration;
        var b = c.CreateScalarKeyFrameAnimation(); b.InsertKeyFrame(1, blur); b.Duration = duration;
        var a = c.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, opacity); a.Duration = duration;
        _shadow.StartAnimation(nameof(_shadow.Offset), o);
        _shadow.StartAnimation(nameof(_shadow.BlurRadius), b);
        _shadow.StartAnimation(nameof(_shadow.Opacity), a);
    }

    /// <summary>Shows or hides the "LS" badge (Lossless Scaling on for this game).</summary>
    public void RefreshBadges() =>
        LsBadge.Visibility = _game is not null && App.Services.IsLosslessEnabled(_game.Id) ? Visibility.Visible : Visibility.Collapsed;

    public void ShowAllGames(int count)
    {
        _game = null;
        CoverImage.Source = null;
        BlurImage.Source = null;
        LsBadge.Visibility = Visibility.Collapsed;
        FallbackTitle.Visibility = Visibility.Collapsed;
        Chip.Visibility = Visibility.Collapsed;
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
        FallbackTitle.FontSize = Math.Clamp(Width is > 0 and var w ? w * 0.09 : 20, 13, 28);
        ShowStore(game.Store);
        Chip.Visibility = Visibility.Visible;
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

    /// <summary>The store's official mark when it's packaged, else a glyph and the name; the name is always the accessible name.</summary>
    private void ShowStore(StoreId store)
    {
        var name = store.Display();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Chip, name);
        var mark = StoreIcons.Mark(store);
        ChipMark.Source = mark;
        ChipMark.Visibility = mark is null ? Visibility.Collapsed : Visibility.Visible;
        ChipFallback.Visibility = mark is null ? Visibility.Visible : Visibility.Collapsed;
        ChipText.Text = name;
        ChipGlyph.Glyph = StoreIcons.FallbackGlyph(store);
        var color = new SolidColorBrush(StoreColor(store));
        ChipText.Foreground = color;
        ChipGlyph.Foreground = color;
    }

    private static Color StoreColor(StoreId store) => store switch
    {
        StoreId.Steam => Color.FromArgb(255, 0x66, 0xC0, 0xF4),
        StoreId.Xbox => Color.FromArgb(255, 0x6F, 0xD2, 0x6F),
        StoreId.Gog => Color.FromArgb(255, 0xC6, 0x9C, 0xFF),
        _ => Colors.WhiteSmoke,
    };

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
