namespace GameAtlas.Core.Ui;

/// <summary>
/// Animation timings (#25), in milliseconds. Only scale, offset and opacity are animated, on the compositor,
/// with time-based easing (never frame counts). With Reduce motion on, nothing slides or scales: focus is a
/// ring only and swaps are instant; fades shorten to a quick cross-fade.
/// </summary>
public static class Motion
{
    public const int FocusMove = 150;
    public const int Press = 80;
    public const int HeroCrossfade = 320;
    /// <summary>The hero waits this long after focus settles, so holding the D-pad doesn't thrash it.</summary>
    public const int HeroDwell = 120;
    public const int DetailsStagger = 220;
    /// <summary>Delay between the details' parts: title, stats, description, buttons.</summary>
    public const int DetailsStaggerStep = 40;
    /// <summary>How far the details rise as they fade in, in px.</summary>
    public const float DetailsRise = 12;
    public const int Drawer = 200;
    /// <summary>How far a drawer slides in from its edge, in px.</summary>
    public const float DrawerSlide = 32;
    /// <summary>How dark the screen behind an open drawer gets (0–1).</summary>
    public const double DrawerDim = 0.72;
    public const int SectionSwitch = 220;
    /// <summary>How far content slides toward the pressed bumper on a section switch, in px.</summary>
    public const float SectionSlide = 40;
    public const int ShelfScroll = 200;
    public const int Launch = 500;

    /// <summary>Focused tile scale; buttons and rows use <see cref="FocusScaleSmall"/>.</summary>
    public const float FocusScale = 1.1f;
    public const float FocusScaleSmall = 1.04f;
    public const float PressScale = 0.97f;

    /// <summary>A movement (slide or scale): none with Reduce motion on.</summary>
    public static int Move(int ms, bool reduce) => reduce ? 0 : ms;

    /// <summary>A fade: kept with Reduce motion on, but short (≤ 100 ms) so it reads as a swap.</summary>
    public static int Fade(int ms, bool reduce) => reduce ? Math.Min(ms, 100) : ms;

    /// <summary>The ease-out curve from the spec, as cubic-bezier control points.</summary>
    public static readonly (float X1, float Y1, float X2, float Y2) EaseOut = (0.2f, 0.8f, 0.2f, 1f);
}
