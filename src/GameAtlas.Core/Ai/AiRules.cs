namespace GameAtlas.Core.Ai;

/// <summary>#335: where an AI feature runs on this device.</summary>
public enum AiLevel
{
    /// <summary>The AI chip (NPU), when the device has one Windows lets apps use: fast; may run whenever Game Atlas is idle.</summary>
    Npu,
    /// <summary>The graphics chip or CPU (e.g. ONNX through Windows ML): slower; only while charging.</summary>
    GpuCpu,
    /// <summary>The normal behaviour without AI (top-centre crop, the name in text, the original art).</summary>
    Off,
}

/// <summary>What the rules look at, read fresh each time a job wants to start or carry on.</summary>
/// <param name="GameRunning">A game started from Game Atlas (or any full-screen game) is running.</param>
/// <param name="Charging">On mains power.</param>
/// <param name="Idle">Game Atlas is in front and nothing is being scrolled or animated.</param>
public readonly record struct AiMoment(bool GameRunning, bool Charging, bool Idle);

/// <summary>
/// #335: the rules every AI feature follows, on every device: the level it uses (AI chip, graphics chip or CPU, or
/// off), when it may run (never during a game; the graphics-chip/CPU level only while charging), and the words Settings
/// shows for it. No feature needs AI for anything to work: Off is always the normal behaviour, and results are cached
/// the same way at every level.
/// </summary>
public static class AiRules
{
    /// <summary>The level a feature uses: off when the player turned it off, else the AI chip when supported.</summary>
    public static AiLevel Level(bool featureOn, bool npuSupported, bool gpuCpuSupported = true) =>
        !featureOn ? AiLevel.Off : npuSupported ? AiLevel.Npu : gpuCpuSupported ? AiLevel.GpuCpu : AiLevel.Off;

    /// <summary>Whether a job may start (or carry on) now. A running job checks between images and pauses when false.</summary>
    public static bool MayRun(AiLevel level, AiMoment now) => level switch
    {
        AiLevel.Off => false,
        _ when now.GameRunning => false,
        AiLevel.Npu => now.Idle,
        AiLevel.GpuCpu => now.Idle && now.Charging,
        _ => false,
    };

    /// <summary>The line Settings shows under each AI feature's switch.</summary>
    public static string Describe(AiLevel level) => level switch
    {
        AiLevel.Npu => "Uses the AI chip",
        AiLevel.GpuCpu => "Runs while charging (slower on this device)",
        _ => "Off",
    };

    /// <summary>Why a job is waiting, for the bottom bar's activity area; null when it may run.</summary>
    public static string? Waiting(AiLevel level, AiMoment now) =>
        MayRun(level, now) ? null
        : level == AiLevel.Off ? null
        : now.GameRunning ? "Paused while you play"
        : level == AiLevel.GpuCpu && !now.Charging ? "Waits until the handheld is charging"
        : "Waits until Game Atlas is idle";
}
