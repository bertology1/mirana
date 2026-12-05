using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.Core.Ui;
using Windows.UI.ViewManagement;

namespace GameAtlas.App.Services;

/// <summary>
/// The app's type and motion settings in one place (#17, #25): the two fonts, the current Text size, and whether
/// motion is reduced (the setting, or Windows' Animation effects turned off). Views read sizes from here when
/// they lay out, and re-lay out on <see cref="Changed"/>.
/// </summary>
public static class UiStyle
{
    private static UISettings? _ui;
    private static bool _reduceSetting;

    /// <summary>Raised on the UI thread when the Text size or Reduce motion changes.</summary>
    public static event Action? Changed;

    public static int TextScale { get; private set; } = 100;

    /// <summary>No slides or scaling; ring-only focus and instant swaps.</summary>
    public static bool ReduceMotion => _reduceSetting || !SystemAnimations;

    private static bool SystemAnimations
    {
        get
        {
            try { return (_ui ??= new UISettings()).AnimationsEnabled; }
            catch (Exception) { return true; }
        }
    }

    public static void Apply(int textScale, bool reduceMotion)
    {
        textScale = TypeRamp.Normalize(textScale);
        if (textScale == TextScale && reduceMotion == _reduceSetting) return;
        TextScale = textScale;
        _reduceSetting = reduceMotion;
        Changed?.Invoke();
    }

    /// <summary>Re-reads Windows' Animation effects (e.g. when the app is activated again).</summary>
    public static void Refresh() => Changed?.Invoke();

    public static double Size(TextRole role) => TypeRamp.Size(role, TextScale);

    /// <summary>A size from the type scale that also follows the window (1080p base), for the big home text.</summary>
    public static double Size(TextRole role, double windowHeight, double min, double max) =>
        Math.Round(Math.Clamp(TypeRamp.BaseSize(role) * windowHeight / 1080.0, min, max) * TextScale / 100.0);

    public static FontFamily DisplayFont => (FontFamily)Application.Current.Resources["DisplayFont"];
    public static FontFamily UiFont => (FontFamily)Application.Current.Resources["UiFont"];

    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    public static TextBlock Text(string text, TextRole role, string brush = "TextPrimaryBrush")
    {
        var t = new TextBlock { Text = text, FontSize = Size(role), Foreground = Brush(brush) };
        if (role is TextRole.Display or TextRole.Title or TextRole.Section) t.FontFamily = DisplayFont;
        if (role == TextRole.Overline)
        {
            t.Text = text.ToUpperInvariant();
            t.CharacterSpacing = 80; // +8 %
            t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        }
        return t;
    }

    /// <summary>Duration for a movement (slide/scale): zero with reduced motion.</summary>
    public static TimeSpan Move(int ms) => TimeSpan.FromMilliseconds(Motion.Move(ms, ReduceMotion));

    /// <summary>Duration for a fade: short with reduced motion.</summary>
    public static TimeSpan Fade(int ms) => TimeSpan.FromMilliseconds(Motion.Fade(ms, ReduceMotion));
}

/// <summary>Small compositor animations on XAML elements (opacity, translation, scale only; nothing loops).</summary>
public static class Anim
{
    /// <summary>Fade in and rise into place, after a delay (the details stagger).</summary>
    public static void FadeRise(UIElement element, int delayMs, float rise = Motion.DetailsRise, int durationMs = Motion.DetailsStagger)
    {
        try
        {
            var c = ElementCompositor(element);
            var reduce = UiStyle.ReduceMotion;
            var duration = UiStyle.Fade(durationMs);
            var ease = Ease(c);

            var fade = c.CreateScalarKeyFrameAnimation();
            fade.Target = "Opacity";
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, ease);
            fade.Duration = duration;
            fade.DelayTime = TimeSpan.FromMilliseconds(reduce ? 0 : delayMs);
            fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            element.StartAnimation(fade);

            if (reduce) { element.Translation = Vector3.Zero; return; }
            var move = c.CreateVector3KeyFrameAnimation();
            move.Target = "Translation";
            move.InsertKeyFrame(0f, new Vector3(0, rise, 0));
            move.InsertKeyFrame(1f, Vector3.Zero, ease);
            move.Duration = duration;
            move.DelayTime = TimeSpan.FromMilliseconds(delayMs);
            move.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            element.StartAnimation(move);
        }
        catch (Exception ex) { CrashLog.Write("Animation", ex); element.Opacity = 1; } // cosmetic only
    }

    /// <summary>Slide in from an offset while fading in (drawers, section switches).</summary>
    public static void SlideIn(UIElement element, Vector3 from, int durationMs)
    {
        try
        {
            var c = ElementCompositor(element);
            var ease = Ease(c);
            var fade = c.CreateScalarKeyFrameAnimation();
            fade.Target = "Opacity";
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, ease);
            fade.Duration = UiStyle.Fade(durationMs);
            element.StartAnimation(fade);
            if (UiStyle.ReduceMotion) { element.Translation = Vector3.Zero; return; }
            var move = c.CreateVector3KeyFrameAnimation();
            move.Target = "Translation";
            move.InsertKeyFrame(0f, from);
            move.InsertKeyFrame(1f, Vector3.Zero, ease);
            move.Duration = TimeSpan.FromMilliseconds(durationMs);
            element.StartAnimation(move);
        }
        catch (Exception ex) { CrashLog.Write("Animation", ex); element.Opacity = 1; element.Translation = Vector3.Zero; }
    }

    /// <summary>The reverse of <see cref="SlideIn"/>: fade out while moving to an offset.</summary>
    public static void SlideOut(UIElement element, Vector3 to, int durationMs)
    {
        try
        {
            var c = ElementCompositor(element);
            var ease = Ease(c);
            var fade = c.CreateScalarKeyFrameAnimation();
            fade.Target = "Opacity";
            fade.InsertKeyFrame(1f, 0f, ease);
            fade.Duration = UiStyle.Fade(durationMs);
            element.StartAnimation(fade);
            if (UiStyle.ReduceMotion) return;
            var move = c.CreateVector3KeyFrameAnimation();
            move.Target = "Translation";
            move.InsertKeyFrame(1f, to, ease);
            move.Duration = TimeSpan.FromMilliseconds(durationMs);
            element.StartAnimation(move);
        }
        catch (Exception ex) { CrashLog.Write("Animation", ex); element.Opacity = 0; }
    }

    /// <summary>A quick press: down to 0.97 and back (80 ms each way). Skipped with reduced motion.</summary>
    public static void Press(UIElement element, float restScale)
    {
        if (UiStyle.ReduceMotion) return;
        try
        {
            var c = ElementCompositor(element);
            var press = c.CreateVector3KeyFrameAnimation();
            press.Target = "Scale";
            press.InsertKeyFrame(0.5f, new Vector3(restScale * Motion.PressScale, restScale * Motion.PressScale, 1));
            press.InsertKeyFrame(1f, new Vector3(restScale, restScale, 1));
            press.Duration = TimeSpan.FromMilliseconds(Motion.Press * 2);
            element.StartAnimation(press);
        }
        catch (Exception ex) { CrashLog.Write("Animation", ex); }
    }

    private static Compositor ElementCompositor(UIElement element) =>
        Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(element).Compositor;

    private static CompositionEasingFunction Ease(Compositor c)
    {
        var (x1, y1, x2, y2) = Motion.EaseOut;
        return c.CreateCubicBezierEasingFunction(new Vector2(x1, y1), new Vector2(x2, y2));
    }
}
