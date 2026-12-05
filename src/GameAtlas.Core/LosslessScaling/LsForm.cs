using System.Globalization;

namespace GameAtlas.Core.LosslessScaling;

/// <summary>
/// One row of the Lossless Scaling form. <see cref="Adjust"/> takes ±1 for a small step (D-pad) or
/// ±10 for a big step (LB/RB). <see cref="Activate"/> is the A button.
/// </summary>
public sealed record LsField(string Key, string Label, string Help, string Value)
{
    public bool Enabled { get; init; } = true;
    public Func<LsOptions, int, LsOptions>? Adjust { get; init; }
    public Func<LsOptions, LsOptions>? Activate { get; init; }
    public bool IsHeader { get; init; }
    /// <summary>Why a disabled field can't be changed, shown under its label (#23).</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// The fields shown for a set of options. Dependent fields appear only when their parent needs them,
/// so the form is rebuilt after every change. Help text comes from the Lossless Scaling guide
/// (sageinfinity.github.io: "LS settings Info", "Scalers FAQ", "Best Settings &amp; Tips").
/// </summary>
public static class LsForm
{
    public static readonly double[] FactorPresets = [1.20, 1.33, 1.50];

    private static readonly (LsScalingType Value, string Label, string Help)[] ScalingTypes =
    [
        (LsScalingType.Off, "Off", "No scaling."),
        (LsScalingType.LS1, "LS1", "Lossless Scaling's own ML upscaler. Best overall. Sharpness 0–1 recommended."),
        (LsScalingType.SGSR, "SGSR", "Qualcomm spatial upscaler. Light, good quality, avoids ringing."),
        (LsScalingType.BCAS, "BCAS (Bicubic CAS)", "Bicubic + contrast adaptive sharpening. Very light, good for pixel art."),
        (LsScalingType.FSR, "FSR", "AMD FSR 1.1 (regular and optimised kernel). Sharpness 3–5 recommended."),
        (LsScalingType.NIS, "NIS", "Nvidia spatial upscaler. Very sharp, generally not preferred."),
        (LsScalingType.Integer, "Integer", "Pixel-perfect scaling by whole-number factors (2 or more). For pixel art and retro games."),
        (LsScalingType.XBR, "xBR", "Retro/pixel-art smoothing shader."),
        (LsScalingType.Anime4K, "Anime4K", "For upscaling 1080p video to 4K. Heavy on Very Large/Ultra Large models."),
    ];

    private static readonly (LsLs1Type, string, string)[] Ls1Types =
    [
        (LsLs1Type.Balanced, "Balanced", "Full-quality LS1."),
        (LsLs1Type.Performance, "Performance", "Greatly reduces LS1's GPU cost, with slightly lower quality."),
    ];

    private static readonly (LsAnime4KModel, string, string)[] Anime4KModels =
    [
        (LsAnime4KModel.Small, "Small", "Lightest model."),
        (LsAnime4KModel.Medium, "Medium", ""),
        (LsAnime4KModel.Large, "Large", ""),
        (LsAnime4KModel.VeryLarge, "Very Large", "Heavy on the GPU."),
        (LsAnime4KModel.UltraLarge, "Ultra Large", "Heaviest model. Heavy on the GPU."),
    ];

    private static readonly (LsScalingMode, string, string)[] ScalingModes =
    [
        (LsScalingMode.Auto, "Auto", "Stretches the window automatically. No ratio needed."),
        (LsScalingMode.Custom, "Custom", "Set the scale factor by hand."),
    ];

    private static readonly (LsFitMode, string, string)[] FitModes =
    [
        (LsFitMode.AspectRatio, "Aspect Ratio", "Keeps the original aspect ratio and adds black bars."),
        (LsFitMode.Fullscreen, "Fullscreen", "Stretches to the monitor size."),
    ];

    private static readonly (LsFrameGeneration, string, string)[] FrameGens =
    [
        (LsFrameGeneration.Off, "Off", "No frame generation."),
        (LsFrameGeneration.LSFG3, "LSFG 3.1", "The newest frame generation. Newer is better."),
        (LsFrameGeneration.LSFG2, "LSFG 2.3", "Older frame generation, 2x or 3x only."),
    ];

    private static readonly (LsFrameGenMode, string, string)[] FrameGenModes =
    [
        (LsFrameGenMode.Fixed, "Fixed", "Multiplies the base FPS. Whole numbers use less GPU, decimals use more."),
        (LsFrameGenMode.Adaptive, "Adaptive", "Reaches a target FPS. Most GPU usage, smoothest frame pacing."),
    ];

    private static readonly (LsCaptureApi, string, string)[] CaptureApis =
    [
        (LsCaptureApi.DXGI, "DXGI", "Older, slightly faster in some cases, lowest latency, better on low-end PCs."),
        (LsCaptureApi.WGC, "WGC", "Newer, better overlay and MPO handling. Windows 11 24H2 or later only."),
    ];

    private static readonly (LsSyncMode, string, string)[] SyncModes =
    [
        (LsSyncMode.Default, "Default", "Balanced: no tearing, slight latency. Not V-Sync."),
        (LsSyncMode.Off, "Off (Allow tearing)", "Lowest latency, can tear."),
        (LsSyncMode.VSyncFull, "V-Sync Full", "More latency. Caps FPS to the refresh rate."),
        (LsSyncMode.VSyncHalf, "V-Sync Half", "More latency. Caps FPS to half the refresh rate, which can break frame generation pacing."),
        (LsSyncMode.VSyncThird, "V-Sync 1/3", "More latency. Caps FPS to a third of the refresh rate, which can break frame generation pacing."),
    ];

    /// <summary>The guide's Flow Scale recommendation for the display's resolution.</summary>
    public static int RecommendedFlowScale(int screenHeight) => screenHeight switch
    {
        <= 1080 => 90,
        <= 1440 => 70,
        _ => 45,
    };

    public static int TargetFps(LsOptions o, LsEnvironment env) => o.TargetFps ?? Math.Max(30, env.RefreshRate);

    public static IReadOnlyList<LsField> Fields(LsOptions o, LsEnvironment env)
    {
        var f = new List<LsField>();
        f.Add(Header("scaling", "Scaling"));
        f.Add(Choice("scalingType", "Scaling Type", "How the game's image is upscaled.", ScalingTypes, o.ScalingType,
            (x, v) => x with { ScalingType = v }));
        if (o.ScalingType != LsScalingType.Off)
        {
            if (o.ScalingType == LsScalingType.LS1)
                f.Add(Choice("ls1Type", "LS1 Type", "LS1's performance toggle.", Ls1Types, o.Ls1Type, (x, v) => x with { Ls1Type = v }));
            if (o.ScalingType == LsScalingType.FSR)
                f.Add(Toggle("fsrOptimized", "Optimized", "Uses FSR's optimised kernel.", o.FsrOptimized, x => x with { FsrOptimized = !x.FsrOptimized }));
            if (o.ScalingType == LsScalingType.Anime4K)
                f.Add(Choice("anime4k", "Anime4K model", "Bigger models look better and cost more GPU.", Anime4KModels, o.Anime4KModel,
                    (x, v) => x with { Anime4KModel = v }));
            if (o.ScalingType != LsScalingType.Integer)
                f.Add(Slider("sharpness", "Sharpness", "0–10. The guide recommends 0–1 for LS1 and 3–5 for FSR.",
                    o.Sharpness, 0, 10, 1, 3, v => v.ToString(CultureInfo.InvariantCulture),
                    (x, v) => x with { Sharpness = (int)v }));
            f.Add(Choice("scalingMode", "Scaling Mode", "Borderless games need Custom mode with Resize Before Scaling on. Windowed games can use Auto.",
                ScalingModes, o.ScalingMode, (x, v) => x with { ScalingMode = v }));
            if (o.ScalingMode == LsScalingMode.Custom)
            {
                f.Add(Slider("factor", "Factor",
                    "Scale factor. The guide suggests ×1.20 at 1080p, ×1.33 at 1440p and ×1.20–1.50 at 2160p. Press A to cycle these presets.",
                    o.Factor, 1, 10, 0.01, 0.1, v => "×" + v.ToString("0.00", CultureInfo.InvariantCulture),
                    (x, v) => x with { Factor = v },
                    activate: x => x with { Factor = NextPreset(x.Factor) }));
                f.Add(Toggle("resize", "Resize Before Scaling", "Resizes the game window by the Factor before scaling.",
                    o.ResizeBeforeScaling, x => x with { ResizeBeforeScaling = !x.ResizeBeforeScaling }));
            }
            else
            {
                f.Add(Choice("fitMode", "Fit Mode", "How the scaled image fills the screen.", FitModes, o.FitMode, (x, v) => x with { FitMode = v }));
            }
        }

        f.Add(Header("framegen", "Frame Generation"));
        f.Add(Choice("frameGen", "Frame Generation", "Generates extra frames between the game's own. Newer is better.", FrameGens,
            o.FrameGeneration, (x, v) => x with { FrameGeneration = v }));
        if (o.FrameGeneration != LsFrameGeneration.Off)
        {
            f.Add(Choice("fgMode", "Mode", "How the number of generated frames is chosen.", FrameGenModes, o.FrameGenMode,
                (x, v) => x with { FrameGenMode = v }));
            if (o.FrameGenMode == LsFrameGenMode.Fixed)
                f.Add(Slider("multiplier", "Multiplier",
                    "1x–20x. Whole numbers use less GPU. Press A to add a quarter step for a decimal multiplier.",
                    o.Multiplier, 1, 20, 1, 5, v => v.ToString("0.##", CultureInfo.InvariantCulture) + "x",
                    (x, v) => x with { Multiplier = v },
                    activate: x => x with { Multiplier = x.Multiplier + 0.25 > Math.Floor(x.Multiplier) + 0.8 ? Math.Floor(x.Multiplier) : x.Multiplier + 0.25 }));
            else
                f.Add(Slider("targetFps", "Target FPS", "The frame rate Adaptive mode aims for, usually the display's refresh rate. Press A to reset to the display's rate.",
                    TargetFps(o, env), 30, 360, 1, 10, v => $"{v:0} FPS",
                    (x, v) => x with { TargetFps = (int)v },
                    activate: x => x with { TargetFps = null }));
            var recommended = RecommendedFlowScale(env.ScreenHeight);
            f.Add(Slider("flowScale", "Flow Scale",
                $"Higher = better generated frames but much more GPU usage. The guide recommends 80–100 at 1080p, 65–75 at 1440p and 40–50 at 2160p. Press A for the recommendation for this display ({recommended}%).",
                o.FlowScale, 0, 200, 5, 25, v => $"{v:0}%",
                (x, v) => x with { FlowScale = (int)v },
                activate: x => x with { FlowScale = recommended }));
            f.Add(Toggle("fgPerformance", "Performance Mode", "Lower GPU usage, slightly lower-quality generated frames.",
                o.FrameGenPerformance, x => x with { FrameGenPerformance = !x.FrameGenPerformance }));
        }

        f.Add(Header("capture", "Capture & Rendering"));
        var capture = Choice("captureApi", "Capture API", "How LS captures the game's frames.", CaptureApis,
            env.SupportsWgc ? o.CaptureApi : LsCaptureApi.DXGI, (x, v) => x with { CaptureApi = v });
        if (!env.SupportsWgc)
            capture = capture with
            {
                Help = "WGC needs Windows 11 version 24H2 or later, so DXGI is used on this PC.",
                Adjust = null,
                Activate = null,
                Enabled = false,
                Reason = "Needs Windows 11 24H2 or later, so DXGI is used",
            };
        f.Add(capture);
        f.Add(Choice("syncMode", "Sync Mode", "How frames are presented.", SyncModes, o.SyncMode, (x, v) => x with { SyncMode = v }));
        f.Add(Toggle("vrs", "Variable Rate Shading", "Uses variable rate shading where the GPU supports it.",
            o.VariableRateShading, x => x with { VariableRateShading = !x.VariableRateShading }));
        f.Add(new LsField("hdr", "HDR", "Game Atlas turns on LS's HDR Support when your display has HDR on. It uses more VRAM.",
            env.HdrOn ? "Automatic (on)" : "Automatic (off)")
        {
            Enabled = false,
            Reason = env.HdrOn ? "Turned on automatically because your display has HDR on" : "Your display has HDR off, so this stays off",
        });
        f.Add(Toggle("drawFps", "Show FPS Overlay", "LS's built-in FPS counter, top left.", o.DrawFps, x => x with { DrawFps = !x.DrawFps }));
        return f;
    }

    /// <summary>
    /// The keys of the fields whose value differs from <paramref name="defaults"/> (shown as "Modified", #23).
    /// A field only shown because of another choice (e.g. Sharpness once a scaler is on) counts when its parent
    /// differs, so it's compared with the defaults' value where the defaults also show it.
    /// </summary>
    public static IReadOnlySet<string> Modified(LsOptions options, LsOptions defaults, LsEnvironment env)
    {
        var baseline = Fields(defaults, env).Where(f => !f.IsHeader).ToDictionary(f => f.Key, f => f.Value);
        return Fields(options, env)
            .Where(f => !f.IsHeader && f.Enabled && baseline.TryGetValue(f.Key, out var v) && v != f.Value)
            .Select(f => f.Key)
            .ToHashSet();
    }

    /// <summary>Puts one field back to its value in <paramref name="defaults"/> (Y on a modified row, #23).</summary>
    public static LsOptions Reset(LsOptions o, LsOptions d, string key) => key switch
    {
        "scalingType" => o with { ScalingType = d.ScalingType },
        "ls1Type" => o with { Ls1Type = d.Ls1Type },
        "fsrOptimized" => o with { FsrOptimized = d.FsrOptimized },
        "anime4k" => o with { Anime4KModel = d.Anime4KModel },
        "sharpness" => o with { Sharpness = d.Sharpness },
        "scalingMode" => o with { ScalingMode = d.ScalingMode },
        "factor" => o with { Factor = d.Factor },
        "resize" => o with { ResizeBeforeScaling = d.ResizeBeforeScaling },
        "fitMode" => o with { FitMode = d.FitMode },
        "frameGen" => o with { FrameGeneration = d.FrameGeneration },
        "fgMode" => o with { FrameGenMode = d.FrameGenMode },
        "multiplier" => o with { Multiplier = d.Multiplier },
        "targetFps" => o with { TargetFps = d.TargetFps },
        "flowScale" => o with { FlowScale = d.FlowScale },
        "fgPerformance" => o with { FrameGenPerformance = d.FrameGenPerformance },
        "captureApi" => o with { CaptureApi = d.CaptureApi },
        "syncMode" => o with { SyncMode = d.SyncMode },
        "vrs" => o with { VariableRateShading = d.VariableRateShading },
        "drawFps" => o with { DrawFps = d.DrawFps },
        _ => o,
    };

    /// <summary>Puts values back in range, e.g. after reading a hand-edited file.</summary>
    public static LsOptions Normalize(LsOptions o) => o with
    {
        Sharpness = Math.Clamp(o.Sharpness, 0, 10),
        Factor = Math.Round(Math.Clamp(o.Factor, 1, 10), 2),
        Multiplier = Math.Clamp(o.Multiplier, 1, 20),
        FlowScale = Math.Clamp(o.FlowScale, 0, 200),
        TargetFps = o.TargetFps is { } t ? Math.Clamp(t, 30, 360) : null,
    };

    private static double NextPreset(double factor)
    {
        foreach (var p in FactorPresets)
            if (p > factor + 0.001) return p;
        return FactorPresets[0];
    }

    private static LsField Header(string key, string label) => new(key, label, "", "") { IsHeader = true, Enabled = false };

    private static LsField Toggle(string key, string label, string help, bool value, Func<LsOptions, LsOptions> flip) =>
        new(key, label, help, value ? "On" : "Off") { Activate = flip, Adjust = (x, _) => flip(x) };

    private static LsField Choice<T>(string key, string label, string help, (T Value, string Label, string Help)[] options,
        T current, Func<LsOptions, T, LsOptions> set) where T : struct, Enum
    {
        var index = Math.Max(0, Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, current)));
        var option = options[index];
        var fullHelp = string.IsNullOrEmpty(option.Help) ? help : $"{help} {option.Label}: {option.Help}";
        return new LsField(key, label, fullHelp, option.Label)
        {
            // Small steps move one option; big steps jump to the first/last option.
            Adjust = (x, delta) =>
            {
                var next = Math.Abs(delta) >= 10
                    ? (delta > 0 ? options.Length - 1 : 0)
                    : (index + Math.Sign(delta) + options.Length) % options.Length;
                return set(x, options[next].Value);
            },
            Activate = x => set(x, options[(index + 1) % options.Length].Value),
        };
    }

    private static LsField Slider(string key, string label, string help, double value, double min, double max,
        double small, double big, Func<double, string> format, Func<LsOptions, double, LsOptions> set,
        Func<LsOptions, LsOptions>? activate = null) =>
        new(key, label, help, format(value))
        {
            Adjust = (x, delta) =>
            {
                var step = Math.Abs(delta) >= 10 ? big : small;
                var next = Math.Round(Math.Clamp(value + Math.Sign(delta) * step, min, max), 2);
                return set(x, next);
            },
            Activate = activate,
        };
}
