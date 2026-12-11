using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #290: the one look for every dialog over a page (the install dialog, the uninstall confirmation). Behind it the page
/// colour #0B0F14 at 50 % dims everything, Home and the bottom bar included; it fades in over 180 ms (ease-out) when
/// the dialog opens and out when it closes, at once with Reduce motion. Under the card a Composition shadow (offset
/// 0 24, blur 64, black at 60 %), deeper than a tile's, so the dialog reads one level higher. Nothing behind is blurred
/// live. Tapping the dim layer does what B does. The view keeps its own card and input; focus stays inside.
/// </summary>
public sealed class DialogChrome
{
    public static readonly Color DimColor = Color.FromArgb(0x80, 0x0B, 0x0F, 0x14);
    public static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(180);
    public const float ShadowOffset = 24, ShadowBlur = 64, ShadowOpacity = 0.6f;

    private readonly UserControl _view;
    private readonly Border _dim = new() { Background = new SolidColorBrush(DimColor) };
    private readonly Grid _holder = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _shadowHost = new();
    private int _generation;

    /// <param name="view">The dialog: its content becomes the dim layer and the card.</param>
    /// <param name="dimTapped">What a tap on the dim layer does: the same as B.</param>
    public DialogChrome(UserControl view, float cornerRadius, Action dimTapped)
    {
        _view = view;
        var root = new Grid();
        root.Children.Add(_dim);
        root.Children.Add(_holder);
        _holder.Children.Add(_shadowHost);
        _ = new DialogShadow(_shadowHost, cornerRadius);
        _dim.Tapped += (_, e) => { e.Handled = true; if (IsOpen) dimTapped(); };
        view.Content = root;
        view.Visibility = Visibility.Collapsed;
    }

    /// <summary>Open (it takes input); false while it fades out.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Puts the dialog's card on the dim layer, over its shadow (null: no card).</summary>
    public void SetCard(FrameworkElement? card)
    {
        while (_holder.Children.Count > 1) _holder.Children.RemoveAt(1);
        _shadowHost.Visibility = card is null ? Visibility.Collapsed : Visibility.Visible;
        if (card is not null) _holder.Children.Add(card);
    }

    public void Show()
    {
        _generation++;
        var wasOpen = _view.Visibility == Visibility.Visible;
        IsOpen = true;
        _view.Visibility = Visibility.Visible;
        if (!wasOpen) FadeDim(0, 1);
        else FadeDim(null, 1);
    }

    /// <summary>The card goes at once; the dim layer fades out, then the dialog collapses (unless it opened again).</summary>
    public void Hide()
    {
        if (!IsOpen && _view.Visibility != Visibility.Visible) return;
        IsOpen = false;
        SetCard(null);
        var generation = ++_generation;
        if (!Motion.Allowed) { _view.Visibility = Visibility.Collapsed; return; }
        FadeDim(null, 0);
        _ = CollapseLaterAsync(generation);
    }

    private async Task CollapseLaterAsync(int generation)
    {
        await Task.Delay(Fade);
        if (generation == _generation && !IsOpen) _view.Visibility = Visibility.Collapsed;
    }

    private void FadeDim(float? from, float to)
    {
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(_dim);
            visual.StopAnimation("Opacity");
            if (!Motion.Allowed) { visual.Opacity = to; return; }
            var c = visual.Compositor;
            var fade = c.CreateScalarKeyFrameAnimation();
            if (from is { } f) fade.InsertKeyFrame(0f, f);
            fade.InsertKeyFrame(1f, to, Motion.Ease(c));
            fade.Duration = Fade;
            visual.StartAnimation("Opacity", fade);
        }
        catch (Exception ex) { CrashLog.Write("Dialog dim", ex); } // cosmetic only
    }

    /// <summary>The card's shadow, drawn on an empty element behind the card at its size, with its rounded corners.</summary>
    private sealed class DialogShadow
    {
        private const float Reach = ShadowOffset + ShadowBlur;
        private readonly FrameworkElement _host;
        private readonly float _radius;
        private CompositionRoundedRectangleGeometry? _shape;
        private ShapeVisual? _visual;
        private LayerVisual? _layer;

        public DialogShadow(FrameworkElement host, float radius)
        {
            _host = host;
            _radius = radius;
            host.Loaded += (_, _) => Setup();
            host.SizeChanged += (_, e) => Size(e.NewSize);
        }

        private void Setup()
        {
            if (_layer is not null) return;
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
                var shadow = c.CreateDropShadow();
                shadow.Color = Colors.Black;
                shadow.Offset = new Vector3(0, ShadowOffset, 0);
                shadow.BlurRadius = ShadowBlur;
                shadow.Opacity = ShadowOpacity;
                shadow.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
                _layer.Shadow = shadow;
                ElementCompositionPreview.SetElementChildVisual(_host, _layer);
                Size(new Windows.Foundation.Size(_host.ActualWidth, _host.ActualHeight));
            }
            catch (Exception ex) { _layer = null; CrashLog.Write("Dialog shadow", ex); } // cosmetic only
        }

        private void Size(Windows.Foundation.Size size)
        {
            if (_shape is null || _visual is null || _layer is null) return;
            var v = new Vector2((float)size.Width, (float)size.Height);
            _visual.Size = v;
            _shape.Size = v;
            _visual.Offset = new Vector3(Reach, Reach, 0);
            _layer.Size = v + new Vector2(2 * Reach);
            _layer.Offset = new Vector3(-Reach, -Reach, 0);
        }
    }
}
