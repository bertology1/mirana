using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #331: the small pictures on the Home layout cards: a 160 × 90 screen drawn in blocks. Posters are the accent-tinted
/// tiles, the details are a logo bar and two chips, and the hint bar is the thin line at the bottom.
/// </summary>
internal static class HomeLayoutPreview
{
    private const double W = 160, H = 90;

    public static FrameworkElement Draw(HomeLayout layout)
    {
        var canvas = new Canvas { Width = W, Height = H };
        var screen = new Rectangle
        {
            Width = W, Height = H, RadiusX = 6, RadiusY = 6,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 0x2A, 0x24, 0x3E), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(255, 0x10, 0x12, 0x18), Offset = 1 },
                },
            },
        };
        canvas.Children.Add(screen);
        Box(canvas, 10, H - 7, W - 20, 2, 0x40); // the hint bar
        switch (layout)
        {
            case HomeLayout.TopShelf:
                Row(canvas, 14);
                Details(canvas, 52, small: true);
                break;
            case HomeLayout.Footlights:
                Details(canvas, 14, small: false);
                Row(canvas, 52);
                break;
            case HomeLayout.StageLeft:
                // #348: the details on the left 1/3, a grid of five posters across on the right 2/3.
                Details(canvas, 14, small: true);
                Box(canvas, 10, 46, 20, 7, 0xC0); // Play
                Box(canvas, 33, 46, 20, 7, 0x50); // Options
                for (var r = 0; r < 3; r++)
                    for (var c = 0; c < 5; c++)
                        Poster(canvas, 64 + c * 19, 10 + r * 25, 15, 21, r == 0 && c == 0);
                break;
            default:
                Box(canvas, 10, 10, 70, 4, 0x80); // the slim strip: name, last session, play time
                for (var r = 0; r < 3; r++)
                    for (var c = 0; c < 7; c++)
                        Poster(canvas, 10 + c * 20.5, 20 + r * 26, 16, 22, r == 0 && c == 0);
                break;
        }
        return canvas;
    }

    private static void Row(Canvas canvas, double top)
    {
        for (var i = 0; i < 6; i++) Poster(canvas, 10 + i * 24, top, i == 0 ? 20 : 18, i == 0 ? 30 : 27, i == 0);
    }

    private static void Details(Canvas canvas, double top, bool small)
    {
        Box(canvas, 10, top, small ? 50 : 64, small ? 8 : 11, 0xE0); // logo
        Box(canvas, 10, top + (small ? 13 : 17), 16, 5, 0x60);
        Box(canvas, 30, top + (small ? 13 : 17), 16, 5, 0x60);
        Box(canvas, 10, top + (small ? 22 : 27), small ? 44 : 56, 3, 0x40);
    }

    private static void Poster(Canvas canvas, double x, double y, double w, double h, bool focused)
    {
        var tile = new Rectangle
        {
            Width = w, Height = h, RadiusX = 2, RadiusY = 2,
            Fill = new SolidColorBrush(focused ? Accent.Line : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            Stroke = focused ? new SolidColorBrush(Microsoft.UI.Colors.White) : null,
            StrokeThickness = focused ? 1 : 0,
        };
        Canvas.SetLeft(tile, x);
        Canvas.SetTop(tile, y);
        canvas.Children.Add(tile);
    }

    private static void Box(Canvas canvas, double x, double y, double w, double h, byte alpha)
    {
        var box = new Rectangle { Width = w, Height = h, RadiusX = h / 2, RadiusY = h / 2, Fill = new SolidColorBrush(Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF)) };
        Canvas.SetLeft(box, x);
        Canvas.SetTop(box, y);
        canvas.Children.Add(box);
    }
}
