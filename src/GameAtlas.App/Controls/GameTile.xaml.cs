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
        SizeChanged += (_, e) => Root.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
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
            var dim = DimWhenUnselected && !value;
            Root.Scale = dim ? new Vector3(UnselectedScale, UnselectedScale, 1) : Vector3.One;
            Root.Opacity = dim ? 0.72 : 1;
        }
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
        ChipText.Text = game.Store.Display();
        ChipText.Foreground = new SolidColorBrush(StoreColor(game.Store));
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
