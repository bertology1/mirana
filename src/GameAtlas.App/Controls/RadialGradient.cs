using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// A static elliptical gradient filling the element, drawn by the compositor (a CompositionRadialGradientBrush on a
/// SpriteVisual). Used for the backdrop vignette and the details scrim. Sized on SizeChanged only; no per-frame work.
/// </summary>
public sealed partial class RadialGradient : Grid
{
    private SpriteVisual? _sprite;
    private CompositionRadialGradientBrush? _brush;
    private Vector2 _center = new(0.5f, 0.5f);
    private Vector2 _radius = new(0.5f, 0.5f);
    private (float Offset, Color Color)[] _stops = [];

    public RadialGradient()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => Build();
        SizeChanged += (_, e) => { if (_sprite is not null) _sprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height); };
    }

    /// <summary>Centre and radii as fractions of the element's size; stops from the centre (0) to the edge (1).</summary>
    public void SetGradient(Vector2 center, Vector2 radius, params (float Offset, Color Color)[] stops)
    {
        _center = center;
        _radius = radius;
        _stops = stops;
        if (_brush is not null) Apply();
    }

    private void Build()
    {
        if (_sprite is not null) return;
        try
        {
            var c = Microsoft.UI.Xaml.Media.CompositionTarget.GetCompositorForCurrentThread(); // not this element's visual: it may have an OpacityTransition
            _brush = c.CreateRadialGradientBrush();
            _brush.MappingMode = CompositionMappingMode.Relative;
            _sprite = c.CreateSpriteVisual();
            _sprite.Brush = _brush;
            _sprite.Size = new Vector2((float)ActualWidth, (float)ActualHeight);
            ElementCompositionPreview.SetElementChildVisual(this, _sprite);
            Apply();
        }
        catch (Exception ex) { GameAtlas.App.Services.CrashLog.Write("Radial gradient", ex); }
    }

    private void Apply()
    {
        var c = _brush!.Compositor;
        _brush.EllipseCenter = _center;
        _brush.EllipseRadius = _radius;
        _brush.ColorStops.Clear();
        foreach (var (offset, color) in _stops) _brush.ColorStops.Add(c.CreateColorGradientStop(offset, color));
    }
}
