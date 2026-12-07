using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using Windows.Foundation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Soft edges on scrolling areas instead of hard cuts (#108). A gradient in the colour behind the scroller sits over
/// each edge (64 px at the top, 80 px at the bottom, 48 px left and right on horizontal rows) and shows only while
/// content continues past that edge, fading in and out over 150 ms. Stops 1 / .88 / .45 / 0 so there's no band.
/// The overlays never take input, and anything brought into view is kept the fade's height plus 16 px clear of it.
/// One helper for every scroller: <c>EdgeFade.Attach(scroller)</c>.
/// </summary>
public static class EdgeFade
{
    public const double Top = 64, Bottom = 80, Side = 48, Clearance = 16;

    private static readonly Color Fallback = Color.FromArgb(255, 0x0B, 0x0E, 0x13);

    /// <summary>Adds the fades once the scroller is in the tree. Horizontal: left and right instead of top and bottom.</summary>
    public static void Attach(ScrollViewer scroller, bool horizontal = false, double top = Top, double bottom = Bottom)
    {
        var attached = false;
        scroller.Loaded += (_, _) =>
        {
            if (attached) return;
            attached = true;
            try { Build(scroller, horizontal, top, bottom); }
            catch (Exception ex) { CrashLog.Write("EdgeFade", ex); }
        };
    }

    private static void Build(ScrollViewer scroller, bool horizontal, double top, double bottom)
    {
        if (scroller.Parent is not Panel host)
        {
            // Not in a panel (a Border's child, a ContentControl's content): wrap it in a Grid so the fades can sit over it.
            host = new Grid();
            switch (scroller.Parent)
            {
                case Border border: border.Child = null; border.Child = host; break;
                case ContentControl cc: cc.Content = null; cc.Content = host; break;
                case UserControl uc: uc.Content = null; uc.Content = host; break;
                default: return;
            }
            host.Children.Add(scroller);
        }

        var colour = BackgroundBehind(scroller);
        var start = Strip(colour, horizontal ? new Point(0, 0.5) : new Point(0.5, 0), horizontal ? new Point(1, 0.5) : new Point(0.5, 1));
        var end = Strip(colour, horizontal ? new Point(1, 0.5) : new Point(0.5, 1), horizontal ? new Point(0, 0.5) : new Point(0.5, 0));
        foreach (var strip in new[] { start, end })
        {
            Grid.SetRow(strip, Grid.GetRow(scroller));
            Grid.SetColumn(strip, Grid.GetColumn(scroller));
            Grid.SetRowSpan(strip, Grid.GetRowSpan(scroller));
            Grid.SetColumnSpan(strip, Grid.GetColumnSpan(scroller));
            Canvas.SetZIndex(strip, Canvas.GetZIndex(scroller) + 1);
        }
        // Inside the scroller's own margin, so the fade starts exactly at its edge.
        var m = scroller.Margin;
        if (horizontal)
        {
            start.Width = Side; start.HorizontalAlignment = HorizontalAlignment.Left; start.Margin = new Thickness(m.Left, m.Top, 0, m.Bottom);
            end.Width = Side; end.HorizontalAlignment = HorizontalAlignment.Right; end.Margin = new Thickness(0, m.Top, m.Right, m.Bottom);
        }
        else
        {
            start.Height = top; start.VerticalAlignment = VerticalAlignment.Top; start.Margin = new Thickness(m.Left, m.Top, m.Right, 0);
            end.Height = bottom; end.VerticalAlignment = VerticalAlignment.Bottom; end.Margin = new Thickness(m.Left, 0, m.Right, m.Bottom);
        }
        var at = host.Children.IndexOf(scroller);
        host.Children.Insert(at + 1, end);
        host.Children.Insert(at + 1, start);

        void Update()
        {
            double offset, max;
            if (horizontal) { offset = scroller.HorizontalOffset; max = scroller.ScrollableWidth; }
            else { offset = scroller.VerticalOffset; max = scroller.ScrollableHeight; }
            var visible = scroller.Visibility == Visibility.Visible;
            start.Opacity = visible && offset > 1 ? 1 : 0;
            end.Opacity = visible && offset < max - 1 ? 1 : 0;
        }
        scroller.ViewChanging += (_, _) => Update();
        scroller.ViewChanged += (_, _) => Update();
        scroller.SizeChanged += (_, _) => Update();
        scroller.LayoutUpdated += (_, _) => Update();
        scroller.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Update());
        Update();

        // Bring-into-view keeps the focused item the fade's height + 16 px clear of each edge.
        scroller.BringIntoViewRequested += (_, args) =>
        {
            var r = args.TargetRect;
            args.TargetRect = horizontal
                ? new Rect(r.X - Side - Clearance, r.Y, r.Width + 2 * (Side + Clearance), r.Height)
                : new Rect(r.X, r.Y - top - Clearance, r.Width, r.Height + top + bottom + 2 * Clearance);
        };
    }

    private static Rectangle Strip(Color colour, Point from, Point to)
    {
        var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (alpha, at) in new[] { (1.0, 0.0), (0.88, 0.3), (0.45, 0.65), (0.0, 1.0) })
            brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb((byte)Math.Round(alpha * 255), colour.R, colour.G, colour.B), Offset = at });
        return new Rectangle
        {
            Fill = brush, IsHitTestVisible = false, Opacity = 0,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) },
        };
    }

    /// <summary>The first solid background behind the scroller: the panel, border or drawer it sits on.</summary>
    private static Color BackgroundBehind(FrameworkElement element)
    {
        for (var e = element.Parent as FrameworkElement; e is not null; e = (e.Parent ?? VisualTreeHelper.GetParent(e)) as FrameworkElement)
        {
            var brush = e switch
            {
                Panel p => p.Background,
                Border b => b.Background,
                Control c => c.Background,
                _ => null,
            };
            if (brush is SolidColorBrush { Color.A: >= 0xC0 } solid)
                return Color.FromArgb(255, solid.Color.R, solid.Color.G, solid.Color.B);
        }
        return Application.Current.Resources.TryGetValue("BgBrush", out var bg) && bg is SolidColorBrush s
            ? Color.FromArgb(255, s.Color.R, s.Color.G, s.Color.B)
            : Fallback;
    }
}
