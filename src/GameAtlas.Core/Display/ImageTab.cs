using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Display;

/// <summary>A driver setting's range, as AMD's driver reports it.</summary>
public sealed record ImageRange(int Min, int Max, int Step)
{
    public int Clamp(int value) => Math.Clamp(value, Min, Max);
}

/// <summary>
/// #305: the AMD driver's global picture settings, as read from the driver (never from a copy of our own, so changes
/// made in AMD Software show up). A setting the driver doesn't report as supported is left out.
/// </summary>
public sealed record ImageState
{
    public bool SaturationSupported { get; init; }
    public int Saturation { get; init; } = ImageTab.DefaultSaturation;
    public ImageRange SaturationRange { get; init; } = new(0, 200, 1);

    public bool SharpeningSupported { get; init; }
    public bool SharpeningOn { get; init; }
    public int Sharpness { get; init; } = ImageTab.DefaultSharpness;
    public ImageRange SharpnessRange { get; init; } = new(0, 100, 1);

    /// <summary>Radeon sharpening outside fullscreen-exclusive games (borderless games and the desktop).</summary>
    public bool SharpenDesktopSupported { get; init; }
    public bool SharpenDesktopOn { get; init; }

    /// <summary>No Image tab when nothing is supported (Intel, an unsupported driver or display).</summary>
    public bool AnySupported => SaturationSupported || SharpeningSupported;
}

/// <summary>#305: the driver behind the Image tab (ADLX on AMD). Each call reports whether the driver took it.</summary>
public interface IImageDriver
{
    ImageState? Read();
    bool SetSaturation(int value);
    bool SetSharpening(bool on);
    bool SetSharpness(int value);
    bool SetSharpenDesktop(bool on);
}

/// <summary>One change to make in the driver.</summary>
public sealed record ImageChange(int? Saturation = null, bool? Sharpening = null, int? Sharpness = null, bool? SharpenDesktop = null);

/// <summary>
/// #304/#305: the widget's Image tab: Saturation (Colour), Image sharpening and its strength (Sharpening), and Reset to
/// driver defaults. Global settings for every game and the desktop: they apply at once, aren't part of a game's
/// profile, and there is no Save or undo.
/// </summary>
public static class ImageTab
{
    public const string SaturationId = "img:saturation", SharpeningId = "img:sharpening", StrengthId = "img:strength", ResetId = "img:reset";
    public const string Colour = "Colour", Sharpening = "Sharpening";
    public const string TopLine = "Every game and the desktop · changes apply straight away";

    /// <summary>AMD's default saturation (100 on the driver's 0–200 scale): shown as 100%.</summary>
    public const int DefaultSaturation = 100;
    /// <summary>AMD Software's default Radeon Image Sharpening strength, with sharpening itself off.</summary>
    public const int DefaultSharpness = 80;
    /// <summary>A press of ◀/▶ moves 5% (or the driver's own step, if that's bigger).</summary>
    public const int StepPercent = 5;

    public static bool IsImageRow(string? id) => id is not null && id.StartsWith("img:", StringComparison.Ordinal);

    /// <summary>Saturation as a percentage of the driver's default (100% is the default).</summary>
    public static int SaturationPercent(int value) => (int)Math.Round(value * 100.0 / DefaultSaturation);

    /// <summary>Sharpness as a percentage of its range.</summary>
    public static int SharpnessPercent(ImageState s) =>
        s.SharpnessRange.Max <= s.SharpnessRange.Min ? 0
            : (int)Math.Round((s.Sharpness - s.SharpnessRange.Min) * 100.0 / (s.SharpnessRange.Max - s.SharpnessRange.Min));

    public static IReadOnlyList<WidgetRowView> Rows(ImageState s)
    {
        var rows = new List<WidgetRowView>();
        if (s.SaturationSupported)
            rows.Add(new WidgetRowView(SaturationId, "Stepper", "Saturation", $"{SaturationPercent(s.Saturation)}%",
                "100% is the driver's default", false, null, false, false, Colour));
        if (s.SharpeningSupported)
        {
            rows.Add(new WidgetRowView(SharpeningId, "Toggle", "Image sharpening", s.SharpeningOn ? "On" : "Off",
                "Radeon Image Sharpening, in borderless games and on the desktop too", false, null, false, false, Sharpening));
            rows.Add(new WidgetRowView(StrengthId, "Stepper", "Sharpening strength", $"{SharpnessPercent(s)}%",
                s.SharpeningOn ? "How strongly edges are sharpened" : "Turn on Image sharpening to use it",
                !s.SharpeningOn, null, false, false, Sharpening));
        }
        if (rows.Count > 0)
            rows.Add(new WidgetRowView(ResetId, "Button", "Reset to driver defaults", "", "", false, null, false, false));
        return rows;
    }

    /// <summary>◀/▶ on a row: the change to make, or null if nothing changes.</summary>
    public static ImageChange? Adjust(ImageState s, string rowId, int direction)
    {
        if (direction == 0) return null;
        switch (rowId)
        {
            case SaturationId when s.SaturationSupported:
            {
                var step = Math.Max(s.SaturationRange.Step, StepPercent * DefaultSaturation / 100);
                var next = s.SaturationRange.Clamp(NextOnGrid(s.Saturation, step, direction));
                return next == s.Saturation ? null : new ImageChange(Saturation: next);
            }
            case SharpeningId when s.SharpeningSupported:
                return Toggle(s, direction > 0);
            case StrengthId when s.SharpeningSupported:
            {
                var r = s.SharpnessRange;
                var step = Math.Max(r.Step, Math.Max(1, (r.Max - r.Min) * StepPercent / 100));
                var next = r.Clamp(NextOnGrid(s.Sharpness - r.Min, step, direction) + r.Min);
                return next == s.Sharpness ? null : new ImageChange(Sharpness: next);
            }
        }
        return null;
    }

    /// <summary>A on a row: Image sharpening flips; Reset puts the driver's defaults back.</summary>
    public static ImageChange? Press(ImageState s, string rowId) => rowId switch
    {
        SharpeningId when s.SharpeningSupported => Toggle(s, !s.SharpeningOn),
        ResetId => Defaults(s),
        _ => null,
    };

    /// <summary>
    /// Turning Image sharpening on also turns on Sharpen Desktop: without it Radeon sharpening only reaches
    /// fullscreen-exclusive games, and most handheld games run borderless. Turning it off leaves Sharpen Desktop as it was.
    /// </summary>
    private static ImageChange? Toggle(ImageState s, bool on)
    {
        if (on == s.SharpeningOn && (!on || !s.SharpenDesktopSupported || s.SharpenDesktopOn)) return null;
        return new ImageChange(Sharpening: on, SharpenDesktop: on && s.SharpenDesktopSupported && !s.SharpenDesktopOn ? true : null);
    }

    /// <summary>Reset to driver defaults: saturation 100%, sharpening off at its default strength.</summary>
    public static ImageChange Defaults(ImageState s) => new(
        Saturation: s.SaturationSupported ? s.SaturationRange.Clamp(DefaultSaturation) : null,
        Sharpening: s.SharpeningSupported ? false : null,
        Sharpness: s.SharpeningSupported ? s.SharpnessRange.Clamp(DefaultSharpness) : null);

    /// <summary>The state after a change the driver took.</summary>
    public static ImageState Apply(ImageState s, ImageChange c) => s with
    {
        Saturation = c.Saturation ?? s.Saturation,
        SharpeningOn = c.Sharpening ?? s.SharpeningOn,
        Sharpness = c.Sharpness ?? s.Sharpness,
        SharpenDesktopOn = c.SharpenDesktop ?? s.SharpenDesktopOn,
    };

    /// <summary>Sends a change to the driver; true when every part was taken.</summary>
    public static bool Write(IImageDriver driver, ImageChange c)
    {
        var ok = true;
        if (c.Saturation is { } sat) ok &= driver.SetSaturation(sat);
        if (c.Sharpness is { } sharp) ok &= driver.SetSharpness(sharp);
        if (c.Sharpening is { } on) ok &= driver.SetSharpening(on);
        if (c.SharpenDesktop is { } desktop) ok &= driver.SetSharpenDesktop(desktop);
        return ok;
    }

    /// <summary>
    /// The amber note under Image sharpening: the running game's Lossless Scaling type also sharpens (LS1 or FSR).
    /// A warning, not a lock: both stay editable, and it goes away when either is off.
    /// </summary>
    public static string? DoubleSharpening(ImageState s, string? gameTitle, string? lsScalingType)
    {
        if (!s.SharpeningSupported || !s.SharpeningOn || gameTitle is null) return null;
        if (lsScalingType is not (LsScaling.Ls1 or LsScaling.Fsr)) return null;
        return $"Lossless Scaling is also sharpening {gameTitle} ({lsScalingType}). Turn one of them off so the picture isn't sharpened twice.";
    }

    /// <summary>The next multiple of <paramref name="step"/> in the pressed direction (103 → 105 or 100).</summary>
    private static int NextOnGrid(int value, int step, int direction) => direction > 0
        ? (int)Math.Floor(value / (double)step) * step + step
        : (int)Math.Ceiling(value / (double)step) * step - step;
}

/// <summary>#304: the widget's tabs. Lossless Scaling is per game; Image is the driver's global settings (#305).</summary>
public static class WidgetTabs
{
    public const string LosslessScaling = "ls", Image = "image";

    /// <summary>The tabs to show: Lossless Scaling always, Image only where the driver supports something.</summary>
    public static IReadOnlyList<string> Available(bool imageSupported) => imageSupported ? [LosslessScaling, Image] : [LosslessScaling];

    public static string Label(string tab) => tab == Image ? "Image" : "Lossless Scaling";

    /// <summary>LT/RT (or Left/Right on the tab row): the next tab that way, stopping at the ends.</summary>
    public static string Move(IReadOnlyList<string> tabs, string current, int direction)
    {
        var i = Math.Max(0, IndexOf(tabs, current));
        return tabs[Math.Clamp(i + Math.Sign(direction), 0, tabs.Count - 1)];
    }

    /// <summary>The tab to open on: the one used last, if it's still there.</summary>
    public static string Open(IReadOnlyList<string> tabs, string? last) => last is not null && IndexOf(tabs, last) >= 0 ? last : tabs[0];

    private static int IndexOf(IReadOnlyList<string> tabs, string tab)
    {
        for (var i = 0; i < tabs.Count; i++) if (tabs[i] == tab) return i;
        return -1;
    }
}
