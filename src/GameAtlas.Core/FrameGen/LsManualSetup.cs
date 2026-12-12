namespace GameAtlas.Core.FrameGen;

/// <summary>Where a game's hand-made LS profile stands (#253).</summary>
public enum LsManualState
{
    /// <summary>The game's exe isn't known yet: play it once, or choose it in Game exe.</summary>
    ExeUnknown,
    /// <summary>Settings.xml couldn't be read.</summary>
    Unreadable,
    /// <summary>No profile filters this game yet.</summary>
    NotSetUp,
    /// <summary>A profile filters the game but its Auto scale is off.</summary>
    AutoOff,
    /// <summary>A profile filters the game with Auto scale on.</summary>
    Done,
}

/// <summary>
/// #253: on a Lossless Scaling version Game Atlas hasn't tested, the player sets auto scale up in LS by hand; Game Atlas
/// gives the steps and only reads the result. Nothing here writes Settings.xml.
/// </summary>
public static class LsManualSetup
{
    /// <summary>The profile LS would use for the game: the first (not the default) whose filter covers it.</summary>
    public static LsProfile? ProfileFor(LsSettingsSnapshot settings, string filter) =>
        settings.Profiles.FirstOrDefault(p => !p.IsDefault && p.FilterParts.Any(f => LsFilter.Covers(f, filter)));

    public static (LsManualState State, LsProfile? Profile) Check(LsSettingsSnapshot? settings, string? filter)
    {
        if (filter is null) return (LsManualState.ExeUnknown, null);
        if (settings is null) return (LsManualState.Unreadable, null);
        var p = ProfileFor(settings, filter);
        return p is null ? (LsManualState.NotSetUp, null) : (p.AutoScale ? LsManualState.Done : LsManualState.AutoOff, p);
    }

    /// <summary>The row's value: "Auto ✓" once it's done.</summary>
    public static string Value(LsManualState state) => state switch
    {
        LsManualState.Done => "Auto ✓",
        LsManualState.AutoOff => "Auto scale off",
        LsManualState.ExeUnknown => "Play it once first",
        LsManualState.Unreadable => "Can't read LS settings",
        _ => "Not set up yet",
    };

    /// <summary>What the game page says (#253 acceptance: "Lossless Scaling: Auto ✓").</summary>
    public static string Summary(LsManualState state, LsProfile? profile) => state switch
    {
        LsManualState.Done => $"Lossless Scaling: Auto ✓ (profile '{profile?.Title}')",
        LsManualState.AutoOff => $"Profile '{profile?.Title}' found, but its Auto scale is off",
        LsManualState.ExeUnknown => "Start the game once from Game Atlas so it knows the game's exe, then come back here",
        LsManualState.Unreadable => "Lossless Scaling's settings couldn't be read",
        _ => "Make a profile for this game in Lossless Scaling: A for the steps",
    };

    /// <summary>The steps, in order, for a game whose LS filter is <paramref name="filter"/> (#252's rule decides name or path).</summary>
    public static IReadOnlyList<string> Steps(string filter, FrameGenSettings fg)
    {
        var values = fg.Mode == FrameGenMode.Adaptive
            ? $"Frame generation LSFG 3, Mode Adaptive, Target {fg.AdaptiveTargetFps} fps"
            : $"Frame generation LSFG 3, Mode Fixed, Multiplier {Math.Max(2, fg.Multiplier)}x";
        var what = LsFilter.IsPath(filter) ? "this full path (another game uses the same exe name)" : "this exe name";
        return
        [
            "Open Lossless Scaling (A on the row below, or from the system tray)",
            "Add a new profile and name it after the game",
            $"In Application filter, type {what}: {filter}",
            "Turn on Auto scale; set Start delay to 1 second",
            values,
            "Close Lossless Scaling and come back here: Game Atlas checks the profile and shows Auto ✓",
        ];
    }
}
