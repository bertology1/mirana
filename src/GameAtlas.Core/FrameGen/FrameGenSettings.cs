using System.Text.Json.Serialization;

namespace GameAtlas.Core.FrameGen;

/// <summary>A game's frame generation state (#126).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FrameGenState>))]
public enum FrameGenState
{
    Off,
    On,
    /// <summary>The player's own Lossless Scaling profile applies: Game Atlas writes nothing and shows it read-only.</summary>
    FollowLsProfile,
    /// <summary>Off, and turning it on needs a 1 s hold of A (anti-cheat, #135).</summary>
    NotRecommended,
}

[JsonConverter(typeof(JsonStringEnumConverter<FrameGenMode>))]
public enum FrameGenMode { Fixed, Adaptive }

/// <summary>"This game uses anti-cheat" (#135): Auto follows the detection, Yes/No override it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AntiCheatSetting>))]
public enum AntiCheatSetting { Auto, Yes, No }

/// <summary>Frame generation for one game (#126), stored in Game Atlas's settings and synced to an LS profile.</summary>
public sealed record FrameGenSettings
{
    public static readonly IReadOnlyList<int> Multipliers = [2, 3, 4];
    public static readonly IReadOnlyList<int> TargetFpsChoices = [40, 45, 48, 60, 72, 90, 120];
    public const int FlowScaleMin = 25, FlowScaleMax = 100, FlowScaleStep = 5;
    public const int DelayMin = 0, DelayMax = 15;
    /// <summary>
    /// #251: LS's auto-scale delay for a new Atlas profile, in seconds (#130 Q2). 1 s, down from 5: the lowest that
    /// is expected to work on the Ally X; confirm on the device with docs/ls-test-matrix.md. A game that needs longer
    /// (slow window restore, a launcher splash) can be raised in Game options › Frame generation › Start delay.
    /// </summary>
    public const int DefaultDelay = 1;
    /// <summary>The default before #251, rewritten once to <see cref="DefaultDelay"/> (<see cref="LowerOldDelays"/>).</summary>
    public const int OldDefaultDelay = 5;

    public FrameGenState State { get; init; } = FrameGenState.Off;
    public FrameGenMode Mode { get; init; } = FrameGenMode.Fixed;
    public int Multiplier { get; init; } = 2;
    public int AdaptiveTargetFps { get; init; } = 60;
    public int FlowScale { get; init; } = 100;
    public bool PerformanceMode { get; init; } = true;
    /// <summary>Seconds LS waits after the game comes to the front before it starts (LS's AutoScaleDelay).</summary>
    public int AutoScaleDelay { get; init; } = DefaultDelay;
    /// <summary>With <see cref="FrameGenState.FollowLsProfile"/>: the title of the player's LS profile.</summary>
    public string? LsProfileKey { get; init; }
    public AntiCheatSetting AntiCheat { get; init; } = AntiCheatSetting.Auto;

    // #258: LS's upscaling fields (its Scaling panel). Null: whatever the game's LS profile has (a new one copies LS's
    // default profile); Game Atlas writes a field only once the player sets it. They apply while LS scales the game.
    /// <summary>LS's ScalingType: Off, LS1, FSR, or another type LS already wrote (<see cref="LsScaling"/>).</summary>
    public string? ScalingType { get; init; }
    /// <summary>The type's sharpness, 1–10 (LS1Sharpness for LS1, Sharpness for FSR).</summary>
    public int? Sharpness { get; init; }
    /// <summary>LS1's Performance switch (LS1Type PERFORMANCE, else BALANCED).</summary>
    public bool? ScalingPerformance { get; init; }
    /// <summary>LS's ScalingMode (Auto…).</summary>
    public string? ScalingMode { get; init; }
    /// <summary>LS's ScalingFitMode (AspectRatio…).</summary>
    public string? ScalingFit { get; init; }

    public static FrameGenSettings Defaults { get; } = new();

    /// <summary>A game seen for the first time: Off, or Not recommended when it uses anti-cheat (#135).</summary>
    public static FrameGenSettings DefaultFor(bool antiCheat) =>
        antiCheat ? new FrameGenSettings { State = FrameGenState.NotRecommended } : Defaults;

    /// <summary>The tuning back to the defaults; the state, the followed profile and the anti-cheat choice stay.</summary>
    public FrameGenSettings ResetTuning() =>
        Defaults with { State = State, LsProfileKey = LsProfileKey, AntiCheat = AntiCheat };

    public bool IsOn => State == FrameGenState.On;

    /// <summary>
    /// #251, once per settings file: every game still on the old 5 s default moves to <see cref="DefaultDelay"/>, and
    /// its LS profile is queued for rewriting (<see cref="Models.GameAtlasSettings.LsPendingGames"/>). Games set to
    /// another value keep it.
    /// </summary>
    public static Models.GameAtlasSettings LowerOldDelays(Models.GameAtlasSettings s)
    {
        if (s.LsDelayLowered) return s;
        var all = new Dictionary<string, FrameGenSettings>(s.FrameGenByGame);
        var pending = s.LsPendingGames.ToList();
        foreach (var (id, fg) in s.FrameGenByGame)
        {
            if (fg.AutoScaleDelay != OldDefaultDelay) continue;
            all[id] = fg with { AutoScaleDelay = DefaultDelay };
            if (!pending.Contains(id)) pending.Add(id);
        }
        return s with { FrameGenByGame = all, LsPendingGames = pending, LsDelayLowered = true };
    }

    /// <summary>Every value inside what the sub-panel offers (a hand-edited settings.json can't push LS out of range).</summary>
    public FrameGenSettings Normalized() => this with
    {
        Multiplier = Multipliers.Contains(Multiplier) ? Multiplier : 2,
        AdaptiveTargetFps = TargetFpsChoices.Contains(AdaptiveTargetFps) ? AdaptiveTargetFps : 60,
        FlowScale = Math.Clamp((int)Math.Round(FlowScale / (double)FlowScaleStep) * FlowScaleStep, FlowScaleMin, FlowScaleMax),
        AutoScaleDelay = Math.Clamp(AutoScaleDelay, DelayMin, DelayMax),
        Sharpness = Sharpness is { } sh ? Math.Clamp(sh, LsScaling.SharpnessMin, LsScaling.SharpnessMax) : null,
    };

    /// <summary>The Scaling row's value: "LS1 · sharpness 3", "Off".</summary>
    public string ScalingSummary => (ScalingType ?? LsScaling.Off) is var t && t == LsScaling.Off
        ? "Off"
        : LsScaling.HasSharpness(t) && Sharpness is { } sh ? $"{LsScaling.Label(t)} · sharpness {sh}" : LsScaling.Label(t);

    /// <summary>The Game Detail row's value (#128).</summary>
    public string Summary => State switch
    {
        FrameGenState.On when Mode == FrameGenMode.Adaptive => $"On · Adaptive {AdaptiveTargetFps}",
        FrameGenState.On => $"On · {Multiplier}x",
        FrameGenState.FollowLsProfile => "Your LS profile",
        FrameGenState.NotRecommended => "Not recommended",
        _ => "Off",
    };
}
