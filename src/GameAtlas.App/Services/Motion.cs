using Microsoft.UI.Composition;
using Windows.System.Power;
using Windows.UI.ViewManagement;

namespace GameAtlas.App.Services;

/// <summary>
/// Motion timings (#25) in one place, and whether motion is allowed: off with the Reduce motion setting, with Windows'
/// "Animation effects" off, or in Energy saver. When it's off, changes happen at once (no fades, slides or Ken Burns).
/// </summary>
public static class Motion
{
    public static readonly TimeSpan Focus = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan Press = TimeSpan.FromMilliseconds(80);
    public static readonly TimeSpan HeroDwell = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan HeroFade = TimeSpan.FromMilliseconds(320);
    public static readonly TimeSpan Details = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan DetailsStagger = TimeSpan.FromMilliseconds(40);
    public static readonly TimeSpan Drawer = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan Section = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan Launch = TimeSpan.FromMilliseconds(500);

    /// <summary>Scale of a pressed button or tile.</summary>
    public const float PressScale = 0.97f;

    private static readonly UISettings? Ui = Create();

    /// <summary>The Reduce motion setting.</summary>
    public static bool Reduced { get; set; }

    public static bool Allowed => !Reduced && SystemAllows;

    public static bool SystemAllows
    {
        get
        {
            try { if (Ui is not null && !Ui.AnimationsEnabled) return false; }
            catch (Exception) { }
            try { if (PowerManager.EnergySaverStatus == EnergySaverStatus.On) return false; }
            catch (Exception) { }
            return true;
        }
    }

    /// <summary>A duration, or zero when motion is off.</summary>
    public static TimeSpan Or0(TimeSpan t) => Allowed ? t : TimeSpan.Zero;

    /// <summary>The standard ease-out curve, cubic-bezier(0.2, 0.8, 0.2, 1).</summary>
    public static CubicBezierEasingFunction Ease(Compositor c) =>
        c.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(0.2f, 0.8f), new System.Numerics.Vector2(0.2f, 1f));

    private static UISettings? Create()
    {
        try { return new UISettings(); }
        catch (Exception) { return null; }
    }
}
