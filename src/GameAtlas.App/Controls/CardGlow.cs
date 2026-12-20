using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using GameAtlas.App.Services;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// The tile shadow from <see cref="GameTile"/> (#72, #93) for cards that aren't game tiles (Apps, #96): resting, a black
/// shadow (offset 8, blur 24, 50 %); focused, a soft glow all round in a colour (blur 28, 2 px spread, 85 %). It's drawn
/// on an empty host element that sits behind the card at the same size, and follows the card's rounded corners.
/// </summary>
public sealed class CardGlow
{
    /// <summary>How far the shadow reaches past the card: the largest offset plus blur, rounded up.</summary>
    private const float Reach = 40;

    private readonly FrameworkElement _host;
    private readonly float _radius;
    private DropShadow? _shadow;
    private CompositionRoundedRectangleGeometry? _shape;
    private ShapeVisual? _visual;
    private LayerVisual? _layer;
    private bool _lifted;
    private Color _color = Services.Accent.Fill; // #232

    public CardGlow(FrameworkElement host, float radius)
    {
        _host = host;
        _radius = radius;
        host.Loaded += (_, _) => Setup();
        host.SizeChanged += (_, e) => Size(e.NewSize);
    }

    /// <summary>The glow's colour while focused (the art's or icon's accent).</summary>
    public Color Color
    {
        get => _color;
        set { _color = value; if (_lifted && _shadow is not null) _shadow.Color = value; }
    }

    private void Setup()
    {
        if (_shadow is not null) return;
        try
        {
            var c = ElementCompositionPreview.GetElementVisual(_host).Compositor;
            _shape = c.CreateRoundedRectangleGeometry();
            _shape.CornerRadius = new Vector2(_radius);
            var fill = c.CreateSpriteShape(_shape);
            fill.FillBrush = c.CreateColorBrush(Colors.Black);
            _visual = c.CreateShapeVisual();
            _visual.Shapes.Add(fill);
            _layer = c.CreateLayerVisual();
            _layer.Children.InsertAtTop(_visual);
            _shadow = c.CreateDropShadow();
            _shadow.Color = Colors.Black;
            _shadow.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
            _layer.Shadow = _shadow;
            // The layer is bigger than the card, and the card's shape sits inside it; the visual itself is hidden
            // behind the card, which is opaque, so only the shadow shows.
            ElementCompositionPreview.SetElementChildVisual(_host, _layer);
            Size(new Windows.Foundation.Size(_host.ActualWidth, _host.ActualHeight));
            Lift(_lifted, animate: false);
        }
        catch (Exception ex) { _shadow = null; CrashLog.Write("Card glow", ex); } // cosmetic only
    }

    private void Size(Windows.Foundation.Size size)
    {
        if (_shape is null || _visual is null || _layer is null) return;
        var v = new Vector2((float)size.Width, (float)size.Height);
        var spread = _lifted ? TileGrid.GlowSpread : 0f;
        _visual.Size = v;
        _shape.Offset = new Vector2(-spread);
        _shape.Size = v + new Vector2(2 * spread);
        _visual.Offset = new Vector3(Reach, Reach, 0);
        _layer.Size = v + new Vector2(2 * Reach);
        _layer.Offset = new Vector3(-Reach, -Reach, 0);
    }

    public void Lift(bool lifted, bool animate = true)
    {
        _lifted = lifted;
        if (_shadow is null) return;
        Size(new Windows.Foundation.Size(_host.ActualWidth, _host.ActualHeight));
        var shrink = TileGrid.GlowFactor; // #350: shrinks with Tile spacing
        var offset = new Vector3(0, lifted ? 0 : 8 * shrink, 0);
        var blur = (lifted ? (float)TileGrid.Glow : 24f) * shrink;
        var opacity = lifted ? 0.85f : 0.5f;
        var color = lifted ? _color : Colors.Black;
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
}
