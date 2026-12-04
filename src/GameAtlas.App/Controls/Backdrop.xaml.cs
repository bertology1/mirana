using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Full-screen artwork of the highlighted game behind the home screen (and the launch splash).
/// Power: images load only once the selection has been still for 150 ms, are decoded at screen size
/// and cached, crossfade with a one-off compositor transition, and nothing runs while idle.
/// The fallback for games without a hero is the cover decoded tiny and stretched, which looks
/// blurred without any live blur effect.
/// </summary>
public sealed partial class Backdrop : UserControl
{
    private const int FallbackDecodeWidth = 40;
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherQueueTimer _debounce;
    private Game? _pending;
    private string? _shownKey;
    private bool _useA = true;
    private BackdropMode _mode = BackdropMode.On;

    public Backdrop()
    {
        InitializeComponent();
        LayerA.OpacityTransition = new ScalarTransition { Duration = Fade };
        LayerB.OpacityTransition = new ScalarTransition { Duration = Fade };
        Tint.OpacityTransition = new ScalarTransition { Duration = Fade };
        _debounce = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(150);
        _debounce.IsRepeating = false;
        _debounce.Tick += async (_, _) => await LoadAsync(_pending);
    }

    public BackdropMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            Visibility = value == BackdropMode.Off ? Visibility.Collapsed : Visibility.Visible;
            if (value == BackdropMode.Off) Clear();
            else ApplyOpacity();
        }
    }

    /// <summary>Shows the game's art after the selection settles. Null clears it.</summary>
    public void Show(Game? game, bool immediately = false)
    {
        _pending = game;
        _debounce.Stop();
        if (_mode == BackdropMode.Off) return;
        if (immediately) _ = LoadAsync(game);
        else _debounce.Start();
    }

    public void Clear()
    {
        _debounce.Stop();
        _shownKey = null;
        LayerA.Opacity = LayerB.Opacity = Tint.Opacity = 0;
    }

    private double Strength => _mode == BackdropMode.Dimmed ? 0.4 : 0.85;

    private async Task LoadAsync(Game? game)
    {
        if (_mode == BackdropMode.Off) return;
        var key = game?.Id + "|" + game?.Art.Hero + "|" + game?.Art.Cover;
        if (key == _shownKey) return;
        _shownKey = key;

        if (game is null) { Clear(); return; }

        var width = (int)Math.Clamp(ActualWidth > 0 ? ActualWidth : 1280, 640, 2560);
        BitmapImage? image = await ImageLoader.LoadAsync(game.Art.Hero, width);
        var blurred = false;
        if (image is null && game.Art.Cover is not null)
        {
            image = await ImageLoader.LoadAsync(game.Art.Cover, FallbackDecodeWidth);
            blurred = image is not null;
        }
        if (key != _shownKey) return; // the selection moved on while loading

        Tint.Fill = StoreGradient(game.Store);
        var (show, hide) = _useA ? (LayerA, LayerB) : (LayerB, LayerA);
        if (image is null)
        {
            show.Opacity = hide.Opacity = 0;
            Tint.Opacity = Strength;
            return;
        }
        _useA = !_useA;
        show.Source = image;
        show.Tag = blurred;
        Canvas.SetZIndex(show, 2);
        Canvas.SetZIndex(hide, 1);
        show.Opacity = blurred ? Strength * 0.7 : Strength;
        hide.Opacity = 0;
        Tint.Opacity = 0;

        // A remote image that fails (e.g. a Steam CDN hero that doesn't exist) falls back to the tint.
        image.ImageFailed += (_, _) =>
        {
            if (key != _shownKey) return;
            show.Opacity = 0;
            Tint.Opacity = Strength;
        };
    }

    private void ApplyOpacity()
    {
        foreach (var layer in new[] { LayerA, LayerB })
            if (layer.Opacity > 0) layer.Opacity = layer.Tag is true ? Strength * 0.7 : Strength;
        if (Tint.Opacity > 0) Tint.Opacity = Strength;
    }

    private static Brush StoreGradient(StoreId store)
    {
        var c = store switch
        {
            StoreId.Steam => Color.FromArgb(255, 0x1B, 0x3B, 0x5C),
            StoreId.Xbox => Color.FromArgb(255, 0x10, 0x4A, 0x1E),
            StoreId.Gog => Color.FromArgb(255, 0x3E, 0x1E, 0x5C),
            _ => Color.FromArgb(255, 0x2E, 0x2E, 0x36),
        };
        return new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = c, Offset = 0 },
                new GradientStop { Color = Color.FromArgb(255, 0x10, 0x12, 0x18), Offset = 1 },
            },
        };
    }
}
