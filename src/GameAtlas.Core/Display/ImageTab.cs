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
    /// <summary>#312: black level (not the backlight). AMD's range is usually -100…100, 0 the default.</summary>
    public bool BrightnessSupported { get; init; }
    public int Brightness { get; init; } = ImageTab.DefaultBrightness;
    public ImageRange BrightnessRange { get; init; } = new(-100, 100, 1);

    /// <summary>#312: AMD's range is usually 0…200, 100 the default.</summary>
    public bool ContrastSupported { get; init; }
    public int Contrast { get; init; } = ImageTab.DefaultContrast;
    public ImageRange ContrastRange { get; init; } = new(0, 200, 1);

    /// <summary>#312: the display's re-gamma, in hundredths (100 = 1.00, the standard sRGB curve).</summary>
    public bool GammaSupported { get; init; }
    public int Gamma { get; init; } = ImageTab.DefaultGamma;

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
    public bool AnySupported => BrightnessSupported || ContrastSupported || GammaSupported || SaturationSupported || SharpeningSupported;
}

/// <summary>#305: the driver behind the Image tab (ADLX on AMD). Each call reports whether the driver took it.</summary>
public interface IImageDriver
{
    ImageState? Read();
    bool SetSaturation(int value);
    bool SetBrightness(int value);
    bool SetContrast(int value);
    /// <summary>#312: gamma in hundredths; 100 puts the display back on the standard sRGB curve.</summary>
    bool SetGamma(int hundredths);
    bool SetSharpening(bool on);
    bool SetSharpness(int value);
    bool SetSharpenDesktop(bool on);
}

/// <summary>One change to make in the driver.</summary>
public sealed record ImageChange(int? Saturation = null, bool? Sharpening = null, int? Sharpness = null, bool? SharpenDesktop = null,
    int? Brightness = null, int? Contrast = null, int? Gamma = null);

/// <summary>
/// #304/#305/#312: the widget's Image tab: Brightness, Contrast, Gamma and Saturation (Picture), Image sharpening and its strength (Sharpening), and Reset to
/// driver defaults. Global settings for every game and the desktop: they apply at once, aren't part of a game's
/// profile, and there is no Save or undo.
/// </summary>
public static class ImageTab
{
    public const string BrightnessId = "img:brightness", ContrastId = "img:contrast", GammaId = "img:gamma";
    public const string SaturationId = "img:saturation", SharpeningId = "img:sharpening", StrengthId = "img:strength", ResetId = "img:reset";
    /// <summary>#312: Brightness, Contrast, Gamma and Saturation (was "Colour", with Saturation alone).</summary>
    public const string Picture = "Picture", Sharpening = "Sharpening";
    public const string TopLine = "Every game and the desktop · changes apply straight away";

    /// <summary>AMD's default saturation (100 on the driver's 0–200 scale): shown as 100%.</summary>
    public const int DefaultSaturation = 100;
    /// <summary>AMD Software's default Radeon Image Sharpening strength, with sharpening itself off.</summary>
    public const int DefaultSharpness = 80;
    /// <summary>A press of ◀/▶ moves 5% (or the driver's own step, if that's bigger).</summary>
    public const int StepPercent = 5;
    /// <summary>#312: Brightness shows as an offset from -10 to +10; 0 is the driver's default.</summary>
    public const int DefaultBrightness = 0, BrightnessSteps = 10;
    /// <summary>#312: AMD's default contrast (100 on the driver's 0–200 scale): shown as 100%.</summary>
    public const int DefaultContrast = 100;
    /// <summary>#312: Gamma 1.00 (the standard curve), 0.70 to 1.50 in steps of 0.05, kept in hundredths.</summary>
    public const int DefaultGamma = 100, MinGamma = 70, MaxGamma = 150, GammaStep = 5;
    public const string BrightnessHelp = "Black level, not the screen backlight. 0 is the default.";
    public const string GammaHelp = "Higher lifts dark areas. 1.00 is the default.";

    public static bool IsImageRow(string? id) => id is not null && id.StartsWith("img:", StringComparison.Ordinal);

    /// <summary>Saturation as a percentage of the driver's default (100% is the default).</summary>
    public static int SaturationPercent(int value) => (int)Math.Round(value * 100.0 / DefaultSaturation);

    /// <summary>Sharpness as a percentage of its range.</summary>
    public static int SharpnessPercent(ImageState s) =>
        s.SharpnessRange.Max <= s.SharpnessRange.Min ? 0
            : (int)Math.Round((s.Sharpness - s.SharpnessRange.Min) * 100.0 / (s.SharpnessRange.Max - s.SharpnessRange.Min));

    /// <summary>#312: Brightness as shown: an offset from -10 to +10 across the driver's range, 0 the default.</summary>
    public static int BrightnessOffset(ImageState s)
    {
        var unit = BrightnessUnit(s.BrightnessRange);
        return (int)Math.Round((s.Brightness - DefaultBrightness) / unit);
    }

    /// <summary>How far one step of the -10…+10 Brightness scale moves on the driver's range (10 on -100…100).</summary>
    private static double BrightnessUnit(ImageRange r) =>
        Math.Max(Math.Max(1, r.Step), Math.Max(Math.Abs(r.Max - DefaultBrightness), Math.Abs(DefaultBrightness - r.Min)) / (double)BrightnessSteps);

    public static string Signed(int value) => value > 0 ? $"+{value}" : value < 0 ? $"−{-value}" : "0";

    public static string GammaText(int hundredths) => (hundredths / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    public static IReadOnlyList<WidgetRowView> Rows(ImageState s)
    {
        var rows = new List<WidgetRowView>();
        // #312: the Picture group, in this order; a row the driver doesn't support (often Gamma and Saturation in HDR)
        // isn't shown at all. The group's caption goes on whichever row comes first.
        string? group = Picture;
        void Add(string id, string label, string value, string help)
        {
            rows.Add(new WidgetRowView(id, "Stepper", label, value, help, false, null, false, false, group));
            group = null;
        }
        if (s.BrightnessSupported) Add(BrightnessId, "Brightness", Signed(BrightnessOffset(s)), BrightnessHelp);
        if (s.ContrastSupported) Add(ContrastId, "Contrast", $"{SaturationPercent(s.Contrast)}%", "100% is the driver's default");
        if (s.GammaSupported) Add(GammaId, "Gamma", GammaText(s.Gamma), GammaHelp);
        if (s.SaturationSupported) Add(SaturationId, "Saturation", $"{SaturationPercent(s.Saturation)}%", "100% is the driver's default");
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
            case BrightnessId when s.BrightnessSupported:
            {
                var unit = BrightnessUnit(s.BrightnessRange);
                var offset = Math.Clamp(BrightnessOffset(s) + Math.Sign(direction), -BrightnessSteps, BrightnessSteps);
                var next = s.BrightnessRange.Clamp(DefaultBrightness + (int)Math.Round(offset * unit));
                return next == s.Brightness ? null : new ImageChange(Brightness: next);
            }
            case ContrastId when s.ContrastSupported:
            {
                var step = Math.Max(s.ContrastRange.Step, StepPercent * DefaultContrast / 100);
                var next = s.ContrastRange.Clamp(NextOnGrid(s.Contrast, step, direction));
                return next == s.Contrast ? null : new ImageChange(Contrast: next);
            }
            case GammaId when s.GammaSupported:
            {
                var next = Math.Clamp(NextOnGrid(s.Gamma, GammaStep, direction), MinGamma, MaxGamma);
                return next == s.Gamma ? null : new ImageChange(Gamma: next);
            }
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

    /// <summary>
    /// Reset to driver defaults: brightness 0, contrast and saturation 100%, gamma back on the standard sRGB curve
    /// (#312), sharpening off at its default strength.
    /// </summary>
    public static ImageChange Defaults(ImageState s) => new(
        Saturation: s.SaturationSupported ? s.SaturationRange.Clamp(DefaultSaturation) : null,
        Sharpening: s.SharpeningSupported ? false : null,
        Sharpness: s.SharpeningSupported ? s.SharpnessRange.Clamp(DefaultSharpness) : null,
        Brightness: s.BrightnessSupported ? s.BrightnessRange.Clamp(DefaultBrightness) : null,
        Contrast: s.ContrastSupported ? s.ContrastRange.Clamp(DefaultContrast) : null,
        Gamma: s.GammaSupported ? DefaultGamma : null);

    /// <summary>The state after a change the driver took.</summary>
    public static ImageState Apply(ImageState s, ImageChange c) => s with
    {
        Saturation = c.Saturation ?? s.Saturation,
        Brightness = c.Brightness ?? s.Brightness,
        Contrast = c.Contrast ?? s.Contrast,
        Gamma = c.Gamma ?? s.Gamma,
        SharpeningOn = c.Sharpening ?? s.SharpeningOn,
        Sharpness = c.Sharpness ?? s.Sharpness,
        SharpenDesktopOn = c.SharpenDesktop ?? s.SharpenDesktopOn,
    };

    /// <summary>Sends a change to the driver; true when every part was taken.</summary>
    public static bool Write(IImageDriver driver, ImageChange c)
    {
        var ok = true;
        if (c.Brightness is { } brightness) ok &= driver.SetBrightness(brightness);
        if (c.Contrast is { } contrast) ok &= driver.SetContrast(contrast);
        if (c.Gamma is { } gamma) ok &= driver.SetGamma(gamma);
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
        return $"Lossless Scaling ({lsScalingType}) is also sharpening this game."; // #341: short enough for 464 epx
    }

    /// <summary>The next multiple of <paramref name="step"/> in the pressed direction (103 → 105 or 100).</summary>
    private static int NextOnGrid(int value, int step, int direction) => direction > 0
        ? (int)Math.Floor(value / (double)step) * step + step
        : (int)Math.Ceiling(value / (double)step) * step - step;
}

/// <summary>#304: the widget's tabs. Lossless Scaling is per game; Image is the driver's global settings (#305).</summary>
public static class WidgetTabs
{
    public const string LosslessScaling = "ls", Image = "image", Amdnr = Core.Amdnr.AmdnrTab.TabId;

    /// <summary>The tabs to show: Lossless Scaling always, Image only where the driver supports something, AMDNR (#340)
    /// only on a chip it supports.</summary>
    public static IReadOnlyList<string> Available(bool imageSupported, bool amdnr = false)
    {
        var tabs = new List<string> { LosslessScaling };
        if (imageSupported) tabs.Add(Image);
        if (amdnr) tabs.Add(Amdnr);
        return tabs;
    }

    public static string Label(string tab) => tab switch { Image => "Image", Amdnr => Core.Amdnr.AmdnrTab.Label, _ => "Lossless Scaling" };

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
