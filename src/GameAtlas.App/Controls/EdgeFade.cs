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
/// #154: the copy is captured from a box that reaches <see cref="GameTile.ShadowReach"/> (40 px) past the element on
/// every side, and drawn back at the same offset, so a tile shadow that crosses the element's edge is captured whole
/// (a layer cut at the capture border used to show its black source shape as a hard band).
/// One helper for every scroller: <c>EdgeFade.Attach(scroller)</c>; <c>EdgeFade.AttachRow</c> for a row that
/// slides without a scroller (the Home row).
/// </summary>
public static class EdgeFade
{
    public const double Top = 88, Bottom = 96, Side = 48, Clearance = 16;
    /// <summary>
    /// #359/#360: tile grids (Home's wall and Stage Left, the Library and For You) fade over 160 px at both edges on an
    /// eased (S-shaped) curve; the focused tile is kept this far inside either edge.
    /// </summary>
    public const double GridFade = 160;

    /// <summary>The default curve: transparent at the edge, 35 % at 28 of 88 px, solid inside (position, opacity).</summary>
    private static readonly (double At, double Alpha)[] Knee = [(0, 0), (KneeAt, KneeAlpha), (1, 1)];

    /// <summary>#360: smoothstep in 9 stops, so the fade has no visible start or end.</summary>
    private static readonly (double At, double Alpha)[] Eased =
        Enumerable.Range(0, 9).Select(i => { var t = i / 8.0; return (t, t * t * (3 - 2 * t)); }).ToArray();
    /// <summary>Opacity at 28 of the top's 88 px (the mockup's rgba(0,0,0,.35) 28px stop).</summary>
    private const double KneeAlpha = 0.35, KneeAt = 28.0 / 88.0;
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);
    /// <summary>The most of a list's own length that one fade takes.</summary>
    private const double MostOfLength = 0.2;

    /// <summary>
    /// Adds the fades once the scroller is in the tree. Horizontal: left and right instead of top and bottom.
    /// <paramref name="bottomNow"/>: the bottom fade's height where it changes with the layout (#469).
    /// </summary>
    public static void Attach(ScrollViewer scroller, bool horizontal = false, double top = Top, double bottom = Bottom, bool eased = false,
        Func<double>? bottomNow = null)
    {
        var attached = false;
        scroller.Loaded += (_, _) =>
        {
            if (attached) return;
            attached = true;
            try
            {
                var mask = Mask.Create(scroller, horizontal, horizontal ? Side : top, horizontal ? Side : bottom,
                    overflowX: GameTile.ShadowReach, overflowY: GameTile.ShadowReach, curve: eased ? Eased : Knee, endNow: horizontal ? null : bottomNow);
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
            if (r.IsEmpty) return; // an element that has no size yet: its negative width can't be made into a new Rect
            args.TargetRect = horizontal
                ? new Rect(r.X - Side - Clearance, r.Y, r.Width + 2 * (Side + Clearance), r.Height)
                : new Rect(r.X, r.Y - top - Clearance, r.Width, r.Height + top + bottom + 2 * Clearance);
        };
    }

    /// <summary>
    /// A row that slides on its own (no scroller): left and right fades that the owner switches with the returned
    /// action (more before, more after). <paramref name="overflow"/> keeps room above and below for focus glows; the
    /// sides get <paramref name="sides"/>, at least the shadows' reach (#154). <paramref name="lead"/>: how far in from the
    /// element's left edge the fade starts, with nothing drawn before it (#384: tiles never pass behind the sidebar).
    /// </summary>
    public static Action<bool, bool> AttachRow(FrameworkElement row, double overflow, double sides = GameTile.ShadowReach, Func<double>? lead = null)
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
                mask = Mask.Create(row, horizontal: true, Side, Side, overflowX: Math.Max(sides, GameTile.ShadowReach), overflowY: overflow, startLead: lead);
                mask?.Show(wanted.Item1, wanted.Item2);
            }
            catch (Exception ex) { CrashLog.Write("EdgeFade (row)", ex); }
        };
        return (before, after) =>
        {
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
        private readonly (double At, double Alpha)[] _curve;
        private bool? _startOn, _endOn;

        private Mask(Compositor compositor, CompositionColorGradientStop[] start, CompositionColorGradientStop[] end, (double At, double Alpha)[] curve)
        {
            _compositor = compositor;
            _curve = curve;
            _start = start;
            _end = end;
        }

        public static Mask? Create(FrameworkElement source, bool horizontal, double startPx, double endPx, double overflowX, double overflowY,
            (double At, double Alpha)[]? curve = null, Func<double>? startLead = null, Func<double>? endNow = null)
        {
            curve ??= Knee;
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
            // Room for focus glows and tile shadows past the element (#117, #154): the copy is taken from a box that
            // reaches past the element by that much on each side, as a visual surface can't start outside its source.
            var capture = source;
            if (overflowX > 0 || overflowY > 0)
            {
                var box = new Grid
                {
                    Padding = new Thickness(overflowX, overflowY, overflowX, overflowY),
                    Margin = new Thickness(-overflowX, -overflowY, -overflowX, -overflowY),
                };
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
            // The start edge runs transparent → solid along the curve; the end edge the same, mirrored.
            var start = curve.Select(c => Stop(0, c.Alpha)).ToArray();
            var end = Enumerable.Reverse(curve).Select(c => Stop(1, c.Alpha)).ToArray();

            var mask = compositor.CreateMaskBrush();
            mask.Source = surfaceBrush;
            mask.Mask = gradient;
            var sprite = compositor.CreateSpriteVisual();
            sprite.Brush = mask;
            ElementCompositionPreview.SetElementChildVisual(copyHost, sprite);

            var innerVisual = ElementCompositionPreview.GetElementVisual(inner);
            var placed = (W: -1f, H: -1f, X: float.NaN, Y: float.NaN, Lead: float.NaN, End: double.NaN);
            void Layout()
            {
                // XAML can write the element visual's opacity back (re-parenting, a re-render): keep the original hidden.
                if (innerVisual.Opacity != 0)
                {
                    innerVisual.Opacity = 0;
                }
                var w = (float)capture.ActualWidth;
                var h = (float)capture.ActualHeight;
                if (w <= 0 || h <= 0) return;
                // Where the element sits in the wrapper (its margin and alignment), so the copy lands exactly on it.
                var p = capture.TransformToVisual(copyHost).TransformPoint(new Point(0, 0));
                var now = (W: w, H: h, X: (float)p.X, Y: (float)p.Y, Lead: (float)(startLead?.Invoke() ?? 0), End: endNow?.Invoke() ?? endPx);
                if (now == placed) return;
                placed = now;
                surface.SourceSize = new Vector2(w, h);
                sprite.Offset = new Vector3(now.X, now.Y, 0);
                sprite.Size = new Vector2(w, h);
                // Absolute stops along the fading axis, in the sprite's own pixels.
                var length = horizontal ? w : h;
                // The fade starts at the element's own edge, not the capture box's.
                var lead = (float)(horizontal ? overflowX : overflowY);
                gradient.StartPoint = Vector2.Zero;
                gradient.EndPoint = horizontal ? new Vector2(length, 0) : new Vector2(0, length);
                float O(double px) => (float)Math.Clamp(px / length, 0, 1);
                // On a short list (a handheld at 150 %) the fades keep to its edges, so the focused row stays clear.
                var room = Math.Max(0, length - 2 * lead) * MostOfLength;
                var (startFade, endFade) = (Math.Min(startPx, room), Math.Min(now.End, room));
                for (var i = 0; i < curve.Length; i++)
                {
                    start[i].Offset = O(lead + now.Lead + startFade * curve[i].At);
                    end[i].Offset = O(length - lead - endFade * curve[curve.Length - 1 - i].At);
                }
            }
            capture.SizeChanged += (_, _) => Layout();
            capture.LayoutUpdated += (_, _) => Layout(); // a margin change moves it without resizing it
            Layout();

            // The original stays in the tree for input and focus, but isn't drawn: its own grid is see-through on the
            // compositor (XAML still lays it out and renders it). The surface still draws it, as a visual surface
            // renders its source visual's tree, not the parents above it.
            innerVisual.Opacity = 0;
            return new Mask(compositor, start, end, curve);
        }

        /// <summary>Fades an edge in where there's more content beyond it, out where there isn't (150 ms).</summary>
        public void Show(bool start, bool end)
        {
            if (_startOn != start) { _startOn = start; Animate(_start, start, reversed: false); }
            if (_endOn != end) { _endOn = end; Animate(_end, end, reversed: true); }
        }

        private void Animate(CompositionColorGradientStop[] stops, bool on, bool reversed)
        {
            // Off: every stop of that edge is solid. On: the curve, transparent at the edge and solid inside.
            var alphas = (reversed ? Enumerable.Reverse(_curve) : _curve).Select(c => c.Alpha).ToArray();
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
