using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// The standard blank user picture (#84): a grey head-and-shoulders silhouette (#8592A1) on #26313E. Shown when there's
/// no Windows or store picture, and while a picture loads, instead of initials. Drawn with shapes, so it's sharp at any
/// display scale.
/// </summary>
public static class BlankUser
{
    public static readonly Color Figure = Color.FromArgb(255, 0x85, 0x92, 0xA1);
    public static readonly Color Ground = Color.FromArgb(255, 0x26, 0x31, 0x3E);

    /// <summary>The silhouette, filling a <paramref name="size"/> square; put it in a circle that clips to its corners.</summary>
    public static FrameworkElement Create(double size)
    {
        var canvas = new Canvas { Width = size, Height = size, Background = new SolidColorBrush(Ground), IsHitTestVisible = false };
        var head = size * 0.38;
        var headShape = new Ellipse { Width = head, Height = head, Fill = new SolidColorBrush(Figure) };
        Canvas.SetLeft(headShape, (size - head) / 2);
        Canvas.SetTop(headShape, size * 0.17);
        var shoulders = new Ellipse { Width = size * 0.76, Height = size * 0.56, Fill = new SolidColorBrush(Figure) };
        Canvas.SetLeft(shoulders, size * 0.12);
        Canvas.SetTop(shoulders, size * 0.62);
        canvas.Children.Add(headShape);
        canvas.Children.Add(shoulders);
        return canvas;
    }
}
