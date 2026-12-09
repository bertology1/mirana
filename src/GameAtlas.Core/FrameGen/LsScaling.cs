namespace GameAtlas.Core.FrameGen;

/// <summary>A profile's upscaling keys as read from Settings.xml (#258); null where the profile doesn't have the key.</summary>
public sealed record LsScalingValues(
    string? ScalingType, string? Ls1Type, int? Ls1Sharpness, int? Sharpness, string? ScalingMode, string? ScalingFitMode);

/// <summary>One of the upscaling fields (#258).</summary>
public enum LsScalingField { Type, Sharpness, Performance, Mode, Fit }

/// <summary>The choices each upscaling field offers (#258).</summary>
public sealed record LsScalingChoices(IReadOnlyList<string> Types, IReadOnlyList<string> Modes, IReadOnlyList<string> Fits)
{
    public static LsScalingChoices Known { get; } = new(LsScaling.KnownTypes, LsScaling.KnownModes, LsScaling.KnownFits);
}

/// <summary>
/// #258: Lossless Scaling's upscaling fields (its Scaling panel: Type, Sharpness, Performance, Mode, Aspect ratio), kept
/// per game with frame generation. LS reads its enums strictly, and a value it can't read makes it reset every setting,
/// so Game Atlas only ever writes a spelling it has seen: the ones in a real LS 3.2 file (docs/ls-schema-3.2.2.0.md),
/// plus any value already in the player's own Settings.xml (LS wrote it, so LS reads it).
/// </summary>
public static class LsScaling
{
    public const string Off = "Off", Ls1 = "LS1", Fsr = "FSR";
    public const int SharpnessMin = 1, SharpnessMax = 10;

    /// <summary>Types seen in a real file: Off and FSR (ScalingType), LS1 (it has its own LS1Type and LS1Sharpness keys).</summary>
    public static readonly IReadOnlyList<string> KnownTypes = [Off, Ls1, Fsr];
    public static readonly IReadOnlyList<string> KnownModes = ["Auto"];
    public static readonly IReadOnlyList<string> KnownFits = ["AspectRatio"];

    /// <summary>The known choices plus every value the player's Settings.xml already holds, in a stable order.</summary>
    public static LsScalingChoices ChoicesFrom(LsSettingsSnapshot? settings)
    {
        var values = settings?.Profiles.Select(p => p.Scaling).OfType<LsScalingValues>().ToList() ?? [];
        static IReadOnlyList<string> Merge(IReadOnlyList<string> known, IEnumerable<string?> seen) =>
            [.. known, .. seen.OfType<string>().Where(v => v.Length > 0 && !known.Contains(v, StringComparer.Ordinal)).Distinct().Order(StringComparer.Ordinal)];
        return new(
            Merge(KnownTypes, values.Select(v => v.ScalingType)),
            Merge(KnownModes, values.Select(v => v.ScalingMode)),
            Merge(KnownFits, values.Select(v => v.ScalingFitMode)));
    }

    /// <summary>LS's own default sharpness for a type: 1 for LS1, 5 for the others (as in a fresh Settings.xml).</summary>
    public static int DefaultSharpness(string? type) => type == Ls1 ? 1 : 5;

    /// <summary>The choices, with <paramref name="value"/> added at the end if it isn't one of them.</summary>
    public static IReadOnlyList<string> With(IReadOnlyList<string> choices, string value) =>
        choices.Contains(value, StringComparer.Ordinal) ? choices : [.. choices, value];

    /// <summary>
    /// One step of a field: ◀/▶ (<paramref name="wrap"/> false) stops at the ends; A (true) cycles. Sharpness on A goes
    /// back to 1 after 10.
    /// </summary>
    public static FrameGenSettings Change(FrameGenSettings fg, LsScalingField field, int direction, bool wrap, LsScalingChoices choices)
    {
        var type = fg.ScalingType ?? Off;
        switch (field)
        {
            case LsScalingField.Type:
                return fg with { ScalingType = Cycle(With(choices.Types, type), type, direction, wrap) };
            case LsScalingField.Sharpness:
                var sharp = fg.Sharpness ?? DefaultSharpness(type);
                return fg with
                {
                    Sharpness = wrap && direction > 0 && sharp >= SharpnessMax ? SharpnessMin : Math.Clamp(sharp + Math.Sign(direction), SharpnessMin, SharpnessMax),
                };
            case LsScalingField.Performance:
                return fg with { ScalingPerformance = wrap ? fg.ScalingPerformance != true : direction > 0 };
            case LsScalingField.Mode:
                var mode = fg.ScalingMode ?? choices.Modes[0];
                return fg with { ScalingMode = Cycle(With(choices.Modes, mode), mode, direction, wrap) };
            default:
                var fit = fg.ScalingFit ?? choices.Fits[0];
                return fg with { ScalingFit = Cycle(With(choices.Fits, fit), fit, direction, wrap) };
        }
    }

    private static string Cycle(IReadOnlyList<string> choices, string value, int direction, bool wrap)
    {
        var i = choices.ToList().IndexOf(value);
        if (i < 0) return choices[0];
        var next = i + Math.Sign(direction);
        return wrap ? choices[(next % choices.Count + choices.Count) % choices.Count] : choices[Math.Clamp(next, 0, choices.Count - 1)];
    }

    /// <summary>What LS has for a game now: its Atlas profile, else LS's default profile.</summary>
    public static LsScalingValues? ForGame(LsSettingsSnapshot? settings, string gameId) =>
        (settings?.Profiles.FirstOrDefault(p => p.AtlasId == gameId) ?? settings?.Profiles.FirstOrDefault())?.Scaling;

    /// <summary>Whether a type has a sharpness slider (LS1's own, or the shared one for FSR).</summary>
    public static bool HasSharpness(string? type) => type is Ls1 or Fsr;

    /// <summary>Whether a type has LS's Performance switch (LS1: LS1Type PERFORMANCE / BALANCED).</summary>
    public static bool HasPerformance(string? type) => type == Ls1;

    /// <summary>How a value reads in Game Atlas: LS's own names, with its run-together words split ("AspectRatio" → "Aspect ratio").</summary>
    public static string Label(string value) => value switch
    {
        "AspectRatio" => "Aspect ratio",
        "FullScreen" or "Fullscreen" => "Full screen",
        "IntegerScale" => "Integer scale",
        _ => value,
    };

    /// <summary>
    /// A game's settings with the upscaling fields it hasn't set taken from LS: its Atlas profile if it has one, else LS's
    /// default profile (which a new Atlas profile copies). So the widget shows what LS will really use.
    /// </summary>
    public static FrameGenSettings Fill(FrameGenSettings fg, LsScalingValues? fromLs)
    {
        if (fromLs is null) return fg;
        var type = fg.ScalingType ?? fromLs.ScalingType;
        return fg with
        {
            ScalingType = type,
            Sharpness = fg.Sharpness ?? (type == Ls1 ? fromLs.Ls1Sharpness : fromLs.Sharpness),
            ScalingPerformance = fg.ScalingPerformance ?? (fromLs.Ls1Type is { } t ? t.Equals("PERFORMANCE", StringComparison.OrdinalIgnoreCase) : null),
            ScalingMode = fg.ScalingMode ?? fromLs.ScalingMode,
            ScalingFit = fg.ScalingFit ?? fromLs.ScalingFitMode,
        };
    }
}
