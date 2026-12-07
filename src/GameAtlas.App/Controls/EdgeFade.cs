using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using GameAtlas.App.Services;
using Windows.Foundation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Soft edges on scrolling areas (#108, #117): the content itself fades out at an edge, through an opacity mask, so
/// whatever is behind it (the backdrop art, a drawer) shows through unchanged: no strip in a guessed colour, no band
/// and no line. The scroller is drawn through a <see cref="CompositionVisualSurface"/> into a sprite whose brush is a
/// <see cref="CompositionMaskBrush"/> (source: the surface; mask: a linear gradient), and the original is clipped
/// away on the compositor only, so input, focus and scrolling still go to it.
/// The mask, as in the mockup: top transparent at the edge, 35 % at 28 px, solid at 88 px; bottom fades over the last
/// 96 px; 48 px left and right on horizontal rows. An edge fades only while there's more content beyond it, in and
/// out over 150 ms. Anything brought into view is kept the fade's height + 16 px clear of it.
/// One helper for every scroller: <c>EdgeFade.Attach(scroller)</c>; <c>EdgeFade.AttachRow</c> for a row that
/// slides without a scroller (the Home row).
/// </summary>
public static class EdgeFade
{
    public const double Top = 88, Bottom = 96, Side = 48, Clearance = 16;
    /// <summary>Opacity at 28 of the top's 88 px (the mockup's rgba(0,0,0,.35) 28px stop).</summary>
    private const double KneeAlpha = 0.35, KneeAt = 28.0 / 88.0;
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);
    private static readonly List<object> Keep = [];

    /// <summary>Adds the fades once the scroller is in the tree. Horizontal: left and right instead of top and bottom.</summary>
    public static void Attach(ScrollViewer scroller, bool horizontal = false, double top = Top, double bottom = Bottom)
    {
        var attached = false;
        scroller.Loaded += (_, _) =>
        {
            if (attached) return;
            attached = true;
            try
            {
                var mask = Mask.Create(scroller, horizontal, horizontal ? Side : top, horizontal ? Side : bottom, overflow: 0);
                if (mask is null) return;
                void Update()
                {
                    double offset, max;
                    if (horizontal) { offset = scroller.HorizontalOffset; max = scroller.ScrollableWidth; }
                    else { offset = scroller.VerticalOffset; max = scroller.ScrollableHeight; }
                    mask.Show(offset > 1, offset < max - 1);
                }
                scroller.ViewChanging += (_, _) => Update();
                scroller.ViewChanged += (_, _) => Update();
                scroller.SizeChanged += (_, _) => Update();
                scroller.LayoutUpdated += (_, _) => Update();
                Update();
            }
            catch (Exception ex) { CrashLog.Write("EdgeFade", ex); }
        };

        // Bring-into-view keeps the focused item the fade's height + 16 px clear of each edge.
        scroller.BringIntoViewRequested += (_, args) =>
        {
            var r = args.TargetRect;
            args.TargetRect = horizontal
                ? new Rect(r.X - Side - Clearance, r.Y, r.Width + 2 * (Side + Clearance), r.Height)
                : new Rect(r.X, r.Y - top - Clearance, r.Width, r.Height + top + bottom + 2 * Clearance);
        };
    }

    /// <summary>
    /// A row that slides on its own (no scroller): left and right fades that the owner switches with the returned
    /// action (more before, more after). <paramref name="overflow"/> keeps room above and below for focus glows.
    /// </summary>
    public static Action<bool, bool> AttachRow(FrameworkElement row, double overflow)
    {
        Mask? mask = null;
        (bool, bool) wanted = (false, false);
        var attached = false;
        row.Loaded += (_, _) =>
        {
            if (attached) return;
            attached = true;
            try
            {
                mask = Mask.Create(row, horizontal: true, Side, Side, overflow);
                CrashLog.Note("EdgeFade row", mask is null ? "not attached" : $"attached, {row.ActualWidth:0}x{row.ActualHeight:0}");
                mask?.Show(wanted.Item1, wanted.Item2);
            }
            catch (Exception ex) { CrashLog.Write("EdgeFade (row)", ex); }
        };
        return (before, after) =>
        {
            if (wanted != (before, after)) CrashLog.Note("EdgeFade row", $"edges {before}/{after}, mask {(mask is null ? "pending" : "on")}");
            wanted = (before, after);
            mask?.Show(before, after);
        };
    }

    /// <summary>The masked copy of one element and the gradient that fades its edges.</summary>
    private sealed class Mask
    {
        private readonly Compositor _compositor;
        private readonly CompositionColorGradientStop[] _start;
        private readonly CompositionColorGradientStop[] _end;
        private bool? _startOn, _endOn;

        private Mask(Compositor compositor, CompositionColorGradientStop[] start, CompositionColorGradientStop[] end)
        {
            _compositor = compositor;
            _start = start;
            _end = end;
        }

        public static Mask? Create(FrameworkElement source, bool horizontal, double startPx, double endPx, double overflow)
        {
            // The element gets a grid of its own (so hiding it hides nothing else) and a sibling above it for the copy.
            if (source.Parent is not Panel parent)
            {
                // Not in a panel (a Border's child, a ContentControl's content): give it a grid first.
                parent = new Grid();
                switch (source.Parent)
                {
                    case Border border: border.Child = null; border.Child = parent; break;
                    case UserControl uc: uc.Content = null; uc.Content = parent; break;
                    case ContentControl cc: cc.Content = null; cc.Content = parent; break;
                    default: return null;
                }
                parent.Children.Add(source);
            }
            var at = parent.Children.IndexOf(source);
            // The element keeps its own size, margin and alignment inside the wrapper; the wrapper takes its place in
            // the parent's grid.
            var wrapper = new Grid();
            Grid.SetRow(wrapper, Grid.GetRow(source));
            Grid.SetColumn(wrapper, Grid.GetColumn(source));
            Grid.SetRowSpan(wrapper, Grid.GetRowSpan(source));
            Grid.SetColumnSpan(wrapper, Grid.GetColumnSpan(source));
            Canvas.SetZIndex(wrapper, Canvas.GetZIndex(source));
            parent.Children.RemoveAt(at);
            var inner = new Grid();
            // Room for focus glows above and below (the Home row): the copy is taken from a box that reaches past the
            // element by that much, as a visual surface can't start above its source.
            var capture = source;
            if (overflow > 0)
            {
                var box = new Grid { Padding = new Thickness(0, overflow, 0, overflow), Margin = new Thickness(0, -overflow, 0, -overflow) };
                box.Children.Add(source);
                inner.Children.Add(box);
                capture = box;
            }
            else inner.Children.Add(source);
            wrapper.Children.Add(inner);
            var copyHost = new Grid { IsHitTestVisible = false };
            wrapper.Children.Add(copyHost);
            parent.Children.Insert(at, wrapper);

            var visual = ElementCompositionPreview.GetElementVisual(capture);
            var compositor = visual.Compositor;
            var surface = compositor.CreateVisualSurface();
            surface.SourceVisual = visual;
            var surfaceBrush = compositor.CreateSurfaceBrush(surface);
            surfaceBrush.Stretch = CompositionStretch.None;
            surfaceBrush.HorizontalAlignmentRatio = 0;
            surfaceBrush.VerticalAlignmentRatio = 0;

            var gradient = compositor.CreateLinearGradientBrush();
            gradient.MappingMode = CompositionMappingMode.Absolute;
            CompositionColorGradientStop Stop(float offset, double alpha)
            {
                var stop = compositor.CreateColorGradientStop(offset, Color.FromArgb((byte)Math.Round(alpha * 255), 0, 0, 0));
                gradient.ColorStops.Add(stop);
                return stop;
            }
            var start = new[] { Stop(0, 0), Stop(0, KneeAlpha), Stop(0, 1) };
            var end = new[] { Stop(1, 1), Stop(1, KneeAlpha), Stop(1, 0) };

            var mask = compositor.CreateMaskBrush();
            mask.Source = surfaceBrush;
            mask.Mask = gradient;
            var sprite = compositor.CreateSpriteVisual();
            sprite.Brush = mask;
            ElementCompositionPreview.SetElementChildVisual(copyHost, sprite);

            var innerVisual = ElementCompositionPreview.GetElementVisual(inner);
            var resets = 0;
            var placed = (W: -1f, H: -1f, X: float.NaN, Y: float.NaN);
            void Layout()
            {
                // XAML can write the element visual's opacity back (re-parenting, a re-render): keep the original hidden.
                if (innerVisual.Opacity != 0)
                {
                    innerVisual.Opacity = 0;
                    if (resets++ < 3) CrashLog.Note("EdgeFade", $"original shown again ({source.Name}), hidden");
                }
                var w = (float)capture.ActualWidth;
                var h = (float)capture.ActualHeight;
                if (w <= 0 || h <= 0) return;
                // Where the element sits in the wrapper (its margin and alignment), so the copy lands exactly on it.
                var p = capture.TransformToVisual(copyHost).TransformPoint(new Point(0, 0));
                var now = (W: w, H: h, X: (float)p.X, Y: (float)p.Y);
                if (now == placed) return;
                placed = now;
                surface.SourceSize = new Vector2(w, h);
                sprite.Offset = new Vector3(now.X, now.Y, 0);
                sprite.Size = new Vector2(w, h);
                // Absolute stops along the fading axis, in the sprite's own pixels.
                var length = horizontal ? w : h;
                var lead = horizontal || overflow <= 0 ? 0 : (float)overflow;
                gradient.StartPoint = Vector2.Zero;
                gradient.EndPoint = horizontal ? new Vector2(length, 0) : new Vector2(0, length);
                float O(double px) => (float)Math.Clamp(px / length, 0, 1);
                start[0].Offset = O(lead);
                start[1].Offset = O(lead + startPx * KneeAt);
                start[2].Offset = O(lead + startPx);
                end[0].Offset = O(length - lead - endPx);
                end[1].Offset = O(length - lead - endPx * KneeAt);
                end[2].Offset = O(length - lead);
            }
            capture.SizeChanged += (_, _) => Layout();
            capture.LayoutUpdated += (_, _) => Layout(); // a margin change moves it without resizing it
            Layout();

            // The original stays in the tree for input and focus, but isn't drawn: its own grid is see-through on the
            // compositor (XAML still lays it out and renders it). The surface still draws it, as a visual surface
            // renders its source visual's tree, not the parents above it.
            innerVisual.Opacity = 0;
            // Diagnostics for #117 (the Home row): what the mask looks like once the screen has settled.
            var check = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
            check.Interval = TimeSpan.FromSeconds(4);
            check.IsRepeating = false;
            check.Tick += (_, _) => CrashLog.Note("EdgeFade", $"{source.Name}: capture {capture.ActualWidth:0}x{capture.ActualHeight:0}, "
                + $"sprite {sprite.Size.X:0}x{sprite.Size.Y:0} at {sprite.Offset.X:0},{sprite.Offset.Y:0}, surface {surface.SourceSize.X:0}x{surface.SourceSize.Y:0}, "
                + $"original opacity {innerVisual.Opacity}, copy host {copyHost.ActualWidth:0}x{copyHost.ActualHeight:0}, in tree {wrapper.XamlRoot is not null}, "
                + $"stops {string.Join(" ", gradient.ColorStops.Select(c => $"{c.Offset:0.00}/{c.Color.A}"))}, end {gradient.EndPoint.X:0},{gradient.EndPoint.Y:0}");
            Keep.Add(check);
            check.Start();
            return new Mask(compositor, start, end);
        }

        /// <summary>Fades an edge in where there's more content beyond it, out where there isn't (150 ms).</summary>
        public void Show(bool start, bool end)
        {
            if (_startOn != start) { _startOn = start; Animate(_start, start, reversed: false); }
            if (_endOn != end) { _endOn = end; Animate(_end, end, reversed: true); }
        }

        private void Animate(CompositionColorGradientStop[] stops, bool on, bool reversed)
        {
            // Off: every stop of that edge is solid. On: transparent at the edge, 35 % at the knee, solid inside.
            double[] alphas = reversed ? [1, KneeAlpha, 0] : [0, KneeAlpha, 1];
            var duration = Motion.Allowed ? Fade : TimeSpan.FromMilliseconds(1);
            for (var i = 0; i < stops.Length; i++)
            {
                var target = Color.FromArgb((byte)Math.Round((on ? alphas[i] : 1) * 255), 0, 0, 0);
                var animation = _compositor.CreateColorKeyFrameAnimation();
                animation.InsertKeyFrame(1f, target);
                animation.Duration = duration;
                stops[i].StartAnimation("Color", animation);
            }
        }
    }
}
