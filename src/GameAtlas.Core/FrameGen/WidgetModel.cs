namespace GameAtlas.Core.FrameGen;

/// <summary>The profile chip under the widget's header (#168).</summary>
public enum WidgetChip
{
    /// <summary>Green: what's shown is this game's saved profile.</summary>
    Saved,
    /// <summary>Amber: changed since the last save (or since the defaults, for a game with no profile).</summary>
    Unsaved,
    /// <summary>Ultraviolet: no profile yet, default settings.</summary>
    NoProfile,
}

public enum WidgetRowKind { Toggle, Choice, Stepper, Save, Link }

/// <summary>One row of the widget's flat list, as the UI draws it.</summary>
/// <param name="Id">Stable id: framegen, mode, multiplier, target, flow, performance, save, tuning.</param>
/// <param name="Choices">For a Choice row, every option; <paramref name="Value"/> is the selected one.</param>
/// <param name="Dimmed">Shown dimmed (frame generation off) but still focusable.</param>
/// <param name="HoldToTurnOn">Frame generation on an anti-cheat game: A must be held for 1 s (#135).</param>
public sealed record WidgetRow(
    string Id,
    WidgetRowKind Kind,
    string Label,
    string Value,
    string Help,
    bool Dimmed = false,
    IReadOnlyList<string>? Choices = null,
    bool HoldToTurnOn = false,
    bool ReadOnly = false);

/// <summary>What A did on a row.</summary>
public enum WidgetPress { None, Changed, NeedsHold, Saved, OpenTuning }

/// <summary>
/// The Lossless Scaling widget for one running game (#168): the saved profile (null when the game has none), the
/// values being tried, and the rules the widget's list follows. No UI and no I/O: the widget draws <see cref="Rows"/>,
/// sends presses here, and the broker applies <see cref="Current"/> for the session and stores <see cref="Save"/>'s
/// result as the game's profile.
/// </summary>
public sealed class WidgetModel
{
    public const string FrameGenId = "framegen", ModeId = "mode", MultiplierId = "multiplier", TargetId = "target",
        FlowId = "flow", PerformanceId = "performance", SaveId = "save", TuningId = "tuning",
        // #258: LS's upscaling fields.
        ScalingId = "scaling", SharpnessId = "sharpness", ScalingPerformanceId = "scaleperf", ScalingModeId = "scalemode",
        ScalingFitId = "scalefit";

    public WidgetModel(string gameTitle, FrameGenSettings? saved, bool antiCheat, bool readOnly = false, int? refreshHz = null,
        LsScalingChoices? scaling = null, LsScalingValues? lsScaling = null)
    {
        Scaling = scaling ?? LsScalingChoices.Known;
        LsScalingNow = lsScaling;
        GameTitle = gameTitle;
        Saved = saved is null ? null : LsScaling.Fill(saved, lsScaling).Normalized();
        AntiCheat = antiCheat;
        ReadOnly = readOnly;
        RefreshHz = refreshHz;
        Current = Baseline;
    }

    public string GameTitle { get; }
    /// <summary>The game's saved profile; null until the first Save profile.</summary>
    public FrameGenSettings? Saved { get; private set; }
    public FrameGenSettings Current { get; private set; }
    public bool AntiCheat { get; }
    /// <summary>
    /// An untested Lossless Scaling version (#169): values shown, nothing that needs a write to LS's settings changes.
    /// Frame generation On/Off still works (#202): it's LS's Scale hotkey, which writes nothing.
    /// </summary>
    public bool ReadOnly { get; }
    /// <summary>#258: what each upscaling field offers (known spellings plus those already in the player's Settings.xml).</summary>
    public LsScalingChoices Scaling { get; }
    /// <summary>#258: the upscaling values LS has for this game now (its Atlas profile, else LS's default profile).</summary>
    public LsScalingValues? LsScalingNow { get; }
    /// <summary>The screen's refresh rate, for the Target fps help line.</summary>
    public int? RefreshHz { get; }

    /// <summary>What Undo returns to: the saved profile, else the defaults for this game.</summary>
    public FrameGenSettings Baseline => Saved ?? LsScaling.Fill(FrameGenSettings.DefaultFor(AntiCheat), LsScalingNow).Normalized();

    public bool HasChanges => !Same(Current, Baseline);

    public WidgetChip Chip => HasChanges ? WidgetChip.Unsaved : Saved is null ? WidgetChip.NoProfile : WidgetChip.Saved;

    public string ChipText => Chip switch
    {
        WidgetChip.Saved => "Profile saved",
        WidgetChip.Unsaved => "Unsaved changes",
        _ => "No profile yet · default settings",
    };

    /// <summary>The first-time note under the chip, or null.</summary>
    public string? FirstTimeNote => Saved is null && !HasChanges
        ? $"{GameTitle} has no Lossless Scaling profile yet. Save profile to keep these settings for this game."
        : null;

    /// <summary>The header's status line, e.g. "On · 2x · paused while Game Bar is open".</summary>
    public string Status(bool paused)
    {
        var fg = Current;
        var what = fg.State switch
        {
            FrameGenState.On when fg.Mode == FrameGenMode.Adaptive => $"Adaptive {fg.AdaptiveTargetFps}",
            FrameGenState.On => $"On · {fg.Multiplier}x",
            FrameGenState.NotRecommended => "Off · not recommended",
            _ => "Off",
        };
        return fg.IsOn && paused ? what + " · paused while Game Bar is open" : what;
    }

    public IReadOnlyList<WidgetRow> Rows
    {
        get
        {
            var fg = Current;
            var off = !fg.IsOn;
            var rows = new List<WidgetRow>
            {
                fg.State == FrameGenState.NotRecommended
                    ? new(FrameGenId, WidgetRowKind.Toggle, "Frame generation", "Hold A",
                        "Not recommended. Lossless Scaling may not work with this game’s anti-cheat, and its safety can’t be guaranteed.",
                        HoldToTurnOn: true)
                    : new(FrameGenId, WidgetRowKind.Toggle, "Frame generation", fg.IsOn ? "On" : "Off",
                        "Uses Lossless Scaling to add generated frames."),
                new(ModeId, WidgetRowKind.Choice, "Mode", fg.Mode.ToString(),
                    "Fixed multiplies every frame. Adaptive aims for a target frame rate.", off, ["Fixed", "Adaptive"], ReadOnly: ReadOnly),
                fg.Mode == FrameGenMode.Adaptive
                    ? new(TargetId, WidgetRowKind.Stepper, "Target fps", fg.AdaptiveTargetFps.ToString(), TargetHelp, off, ReadOnly: ReadOnly)
                    : new(MultiplierId, WidgetRowKind.Choice, "Multiplier", $"{fg.Multiplier}x",
                        "Higher feels smoother but adds input lag.", off,
                        FrameGenSettings.Multipliers.Select(m => $"{m}x").ToList(), ReadOnly: ReadOnly),
                new(FlowId, WidgetRowKind.Stepper, "Flow scale", fg.FlowScale.ToString(),
                    "Lower is lighter on the GPU at high resolutions; 100 is the most accurate.", off, ReadOnly: ReadOnly),
                new(PerformanceId, WidgetRowKind.Toggle, "Performance mode", fg.PerformanceMode ? "On" : "Off",
                    "A lighter frame generation model: faster, slightly softer.", off, ReadOnly: ReadOnly),
            };
            rows.AddRange(ScalingRows(fg, off));
            if (!ReadOnly)
                rows.Add(HasChanges
                    ? new(SaveId, WidgetRowKind.Save, "Save profile", "X", $"Keeps these settings for {GameTitle}.")
                    : new(SaveId, WidgetRowKind.Save, "Profile saved ✓", "", Saved is null
                        ? "Nothing to save yet: change a setting first."
                        : $"These are {GameTitle}’s saved settings."));
            rows.Add(new(TuningId, WidgetRowKind.Link, "Open full tuning in Game Atlas", "↗", "Leaves the game and opens Game Atlas."));
            return rows;
        }
    }

    /// <summary>#258: LS's Scaling panel: Type, then Sharpness and Performance where the type has them, Mode, Aspect ratio.</summary>
    private IEnumerable<WidgetRow> ScalingRows(FrameGenSettings fg, bool off)
    {
        var type = fg.ScalingType ?? LsScaling.Off;
        yield return new(ScalingId, WidgetRowKind.Choice, "Scaling type", LsScaling.Label(type),
            "Upscales the game while Lossless Scaling runs. LS1 is Lossless Scaling's own; Off keeps the game's resolution.",
            off, With(Scaling.Types, type).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly);
        if (LsScaling.HasSharpness(type))
            yield return new(SharpnessId, WidgetRowKind.Stepper, "Sharpness", (fg.Sharpness ?? DefaultSharpness(type)).ToString(),
                "Higher is crisper; too high can look grainy.", off, ReadOnly: ReadOnly);
        if (LsScaling.HasPerformance(type))
            yield return new(ScalingPerformanceId, WidgetRowKind.Toggle, "Scaling performance", fg.ScalingPerformance == true ? "On" : "Off",
                "A lighter LS1: faster, slightly softer.", off, ReadOnly: ReadOnly);
        if (type == LsScaling.Off) yield break;
        var mode = fg.ScalingMode ?? Scaling.Modes[0];
        yield return new(ScalingModeId, WidgetRowKind.Choice, "Scaling mode", LsScaling.Label(mode),
            "Auto picks the scale from the game's window and the screen.", off,
            With(Scaling.Modes, mode).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly || With(Scaling.Modes, mode).Count < 2);
        var fit = fg.ScalingFit ?? Scaling.Fits[0];
        yield return new(ScalingFitId, WidgetRowKind.Choice, "Aspect ratio", LsScaling.Label(fit),
            "How the picture fills the screen.", off,
            With(Scaling.Fits, fit).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly || With(Scaling.Fits, fit).Count < 2);
    }

    private static int DefaultSharpness(string type) => LsScaling.DefaultSharpness(type);

    private static IReadOnlyList<string> With(IReadOnlyList<string> choices, string value) => LsScaling.With(choices, value);

    private FrameGenSettings? ScalingChange(FrameGenSettings fg, string rowId, int direction, bool wrap) => rowId switch
    {
        ScalingId => LsScaling.Change(fg, LsScalingField.Type, direction, wrap, Scaling),
        SharpnessId => LsScaling.Change(fg, LsScalingField.Sharpness, direction, wrap, Scaling),
        ScalingPerformanceId => LsScaling.Change(fg, LsScalingField.Performance, direction, wrap, Scaling),
        ScalingModeId => LsScaling.Change(fg, LsScalingField.Mode, direction, wrap, Scaling),
        ScalingFitId => LsScaling.Change(fg, LsScalingField.Fit, direction, wrap, Scaling),
        _ => null,
    };

    private string TargetHelp => RefreshHz is { } hz && hz >= 100
        ? $"Pick a target that matches your screen: 60 or {Math.Min(120, hz)} on this device."
        : "Pick a target that matches your screen: 60 on this device.";

    /// <summary>◀ (-1) or ▶ (+1) on a row. True when a value changed.</summary>
    public bool Adjust(string rowId, int direction)
    {
        if (direction == 0 || ReadOnly && rowId != FrameGenId) return false;
        var fg = Current;
        FrameGenSettings? next = rowId switch
        {
            FrameGenId when fg.State == FrameGenState.NotRecommended => null, // only a held A turns it on
            FrameGenId => Toggled(fg, direction > 0),
            ModeId => fg with { Mode = direction > 0 ? FrameGenMode.Adaptive : FrameGenMode.Fixed },
            MultiplierId => fg with { Multiplier = Step(FrameGenSettings.Multipliers, fg.Multiplier, direction) },
            TargetId => fg with { AdaptiveTargetFps = Step(FrameGenSettings.TargetFpsChoices, fg.AdaptiveTargetFps, direction) },
            FlowId => fg with
            {
                FlowScale = Math.Clamp(fg.FlowScale + direction * FrameGenSettings.FlowScaleStep,
                    FrameGenSettings.FlowScaleMin, FrameGenSettings.FlowScaleMax),
            },
            PerformanceId => fg with { PerformanceMode = direction > 0 },
            _ => ScalingChange(fg, rowId, direction, wrap: false),
        };
        return Set(next);
    }

    /// <summary>A on a row.</summary>
    public WidgetPress Press(string rowId)
    {
        if (rowId == TuningId) return WidgetPress.OpenTuning;
        if (ReadOnly && rowId != FrameGenId) return WidgetPress.None;
        var fg = Current;
        switch (rowId)
        {
            case FrameGenId when fg.State == FrameGenState.NotRecommended:
                return WidgetPress.NeedsHold;
            case FrameGenId:
                return Set(Toggled(fg, !fg.IsOn)) ? WidgetPress.Changed : WidgetPress.None;
            case ModeId:
                return Set(fg with { Mode = fg.Mode == FrameGenMode.Fixed ? FrameGenMode.Adaptive : FrameGenMode.Fixed })
                    ? WidgetPress.Changed : WidgetPress.None;
            case MultiplierId:
                // A cycles 2x → 3x → 4x → 2x.
                var i = FrameGenSettings.Multipliers.ToList().IndexOf(fg.Multiplier);
                return Set(fg with { Multiplier = FrameGenSettings.Multipliers[(i + 1) % FrameGenSettings.Multipliers.Count] })
                    ? WidgetPress.Changed : WidgetPress.None;
            case PerformanceId:
                return Set(fg with { PerformanceMode = !fg.PerformanceMode }) ? WidgetPress.Changed : WidgetPress.None;
            case SaveId:
                return HasChanges ? WidgetPress.Saved : WidgetPress.None;
            case ScalingId or SharpnessId or ScalingPerformanceId or ScalingModeId or ScalingFitId:
                // A cycles a choice (and Sharpness steps up, back to 1 after 10), as the Multiplier row does.
                return Set(ScalingChange(fg, rowId, +1, wrap: true)) ? WidgetPress.Changed : WidgetPress.None;
            default:
                return WidgetPress.None;
        }
    }

    /// <summary>
    /// #202: true when <paramref name="current"/> differs from what LS's profile holds (<paramref name="lsHas"/>, null when
    /// unknown) only in On/Off, and LS's Scale hotkey can do it alone: always for Off, and for On only when LS's profile
    /// already has frame generation (otherwise LS would scale without it, so the profile is written first).
    /// </summary>
    public static bool OnlyOnOff(FrameGenSettings? lsHas, FrameGenSettings current)
    {
        if (lsHas is null) return false;
        var a = lsHas.Normalized();
        var b = current.Normalized();
        if (a with { State = b.State } != b) return false;
        return !b.IsOn || a.IsOn;
    }

    /// <summary>A held for 1 s on an anti-cheat game's Frame generation row: on, with the game's other values.</summary>
    public bool ConfirmHold()
    {
        if (Current.State != FrameGenState.NotRecommended) return false;
        return Set(Current with { State = FrameGenState.On });
    }

    /// <summary>
    /// X, or A on Save profile: the values become the game's profile. Returns what to store, or null when nothing changed.
    /// The caller stores it, then calls <see cref="MarkSaved"/> (or leaves it unsaved when the write fails, #169).
    /// </summary>
    public FrameGenSettings? Save() => ReadOnly || !HasChanges ? null : Current;

    public void MarkSaved(FrameGenSettings stored)
    {
        Saved = stored.Normalized();
        if (Same(Current, Saved)) Current = Saved;
    }

    /// <summary>Y: back to the saved profile, or to the defaults for a game without one. True when anything changed.</summary>
    public bool Undo()
    {
        if (!HasChanges) return false;
        Current = Baseline;
        return true;
    }

    private bool Set(FrameGenSettings? next)
    {
        if (next is null) return false;
        next = next.Normalized();
        if (Same(next, Current)) return false;
        Current = next;
        return true;
    }

    /// <summary>On/off. Turning an anti-cheat game off goes back to Not recommended, so the hold guards it again.</summary>
    private FrameGenSettings Toggled(FrameGenSettings fg, bool on) => fg with
    {
        State = on ? FrameGenState.On : AntiCheat ? FrameGenState.NotRecommended : FrameGenState.Off,
    };

    private static int Step(IReadOnlyList<int> choices, int value, int direction)
    {
        var i = choices.ToList().IndexOf(value);
        if (i < 0) i = 0;
        return choices[Math.Clamp(i + Math.Sign(direction), 0, choices.Count - 1)];
    }

    /// <summary>The values the widget shows (state and tuning); the anti-cheat choice and LS profile key aren't compared.</summary>
    private static bool Same(FrameGenSettings a, FrameGenSettings b) =>
        a.State == b.State && a.Mode == b.Mode && a.Multiplier == b.Multiplier && a.AdaptiveTargetFps == b.AdaptiveTargetFps
        && a.FlowScale == b.FlowScale && a.PerformanceMode == b.PerformanceMode
        && a.ScalingType == b.ScalingType && a.Sharpness == b.Sharpness && a.ScalingPerformance == b.ScalingPerformance
        && a.ScalingMode == b.ScalingMode && a.ScalingFit == b.ScalingFit;
}
