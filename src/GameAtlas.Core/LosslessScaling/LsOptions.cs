using System.Text.Json.Serialization;

namespace GameAtlas.Core.LosslessScaling;

[JsonConverter(typeof(JsonStringEnumConverter<LsScalingType>))]
public enum LsScalingType { Off, LS1, SGSR, BCAS, FSR, NIS, Integer, XBR, Anime4K }

[JsonConverter(typeof(JsonStringEnumConverter<LsLs1Type>))]
public enum LsLs1Type { Balanced, Performance }

[JsonConverter(typeof(JsonStringEnumConverter<LsAnime4KModel>))]
public enum LsAnime4KModel { Small, Medium, Large, VeryLarge, UltraLarge }

[JsonConverter(typeof(JsonStringEnumConverter<LsScalingMode>))]
public enum LsScalingMode { Auto, Custom }

[JsonConverter(typeof(JsonStringEnumConverter<LsFitMode>))]
public enum LsFitMode { AspectRatio, Fullscreen }

[JsonConverter(typeof(JsonStringEnumConverter<LsFrameGeneration>))]
public enum LsFrameGeneration { Off, LSFG3, LSFG2 }

[JsonConverter(typeof(JsonStringEnumConverter<LsFrameGenMode>))]
public enum LsFrameGenMode { Fixed, Adaptive }

[JsonConverter(typeof(JsonStringEnumConverter<LsCaptureApi>))]
public enum LsCaptureApi { DXGI, WGC }

[JsonConverter(typeof(JsonStringEnumConverter<LsSyncMode>))]
public enum LsSyncMode { Default, Off, VSyncFull, VSyncHalf, VSyncThird }

/// <summary>
/// The Lossless Scaling options GameAtlas exposes (the same set as Winhanced's panel). Defaults and
/// ranges follow the Lossless Scaling guide at sageinfinity.github.io. Anything not listed here keeps
/// the user's own value from LS's default profile.
/// </summary>
public sealed record LsOptions
{
    /// <summary>Per game: apply this profile when the game is launched from GameAtlas.</summary>
    public bool Enabled { get; set; }

    public LsScalingType ScalingType { get; set; } = LsScalingType.Off;
    public LsLs1Type Ls1Type { get; set; } = LsLs1Type.Balanced;
    public bool FsrOptimized { get; set; }
    public LsAnime4KModel Anime4KModel { get; set; } = LsAnime4KModel.Small;
    /// <summary>0 to 10.</summary>
    public int Sharpness { get; set; } = 1;
    public LsScalingMode ScalingMode { get; set; } = LsScalingMode.Auto;
    public double Factor { get; set; } = 1.20;
    public LsFitMode FitMode { get; set; } = LsFitMode.AspectRatio;
    public bool ResizeBeforeScaling { get; set; }

    public LsFrameGeneration FrameGeneration { get; set; } = LsFrameGeneration.Off;
    public LsFrameGenMode FrameGenMode { get; set; } = LsFrameGenMode.Fixed;
    /// <summary>1 to 20.</summary>
    public double Multiplier { get; set; } = 2;
    /// <summary>Adaptive mode target. Null means the display's refresh rate.</summary>
    public int? TargetFps { get; set; }
    /// <summary>0 to 200 (%).</summary>
    public int FlowScale { get; set; } = 100;
    public bool FrameGenPerformance { get; set; }

    public LsCaptureApi CaptureApi { get; set; } = LsCaptureApi.DXGI;
    public LsSyncMode SyncMode { get; set; } = LsSyncMode.Default;
    public bool VariableRateShading { get; set; }
    public bool DrawFps { get; set; } = true;
}

public sealed record LosslessSettings
{
    /// <summary>LosslessScaling.exe, when it isn't in a Steam library.</summary>
    public string? ExePathOverride { get; set; }
    /// <summary>Close Lossless Scaling when you come back to GameAtlas after playing.</summary>
    public bool CloseOnReturn { get; set; }
    /// <summary>Seconds LS waits after the game's window appears before scaling.</summary>
    public int AutoScaleDelay { get; set; } = 3;
    /// <summary>Hold these buttons in a game to turn Lossless Scaling on or off (#112). Empty turns it off.</summary>
    public string ToggleButtons { get; set; } = "View+RB";
    /// <summary>Starting point for a game that has no profile of its own yet.</summary>
    public LsOptions Defaults { get; set; } = new();
    /// <summary>Per game id.</summary>
    public Dictionary<string, LsOptions> Games { get; set; } = [];

    public LsOptions For(string gameId) =>
        Games.TryGetValue(gameId, out var o) ? o : Defaults with { Enabled = false };

    /// <summary>The button pairs Settings › Lossless Scaling offers for the in-game toggle, "" being off.</summary>
    public static readonly string[] ToggleChoices = ["View+RB", "View+LB", "View+Y", "LB+RB+Y", ""];

    /// <summary>True when any game uses LS: Game Atlas then starts it hidden at launch (#111).</summary>
    public bool AnyGameUses => Games.Values.Any(o => o.Enabled);

    public LosslessSettings WithGame(string gameId, LsOptions options) =>
        this with { Games = new(Games) { [gameId] = options } };
}

/// <summary>What the PC supports, used to pick defaults and disable options.</summary>
public sealed record LsEnvironment(int OsBuild, bool HdrOn, int RefreshRate, int ScreenHeight)
{
    /// <summary>Windows Graphics Capture in LS needs Windows 11 24H2.</summary>
    public bool SupportsWgc => OsBuild >= 26100;
}
