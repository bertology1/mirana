namespace GameAtlas.Core.Ui;

/// <summary>The text roles of the type scale (#17).</summary>
public enum TextRole
{
    /// <summary>Outfit 80/800: the game title when there's no logo.</summary>
    Display,
    /// <summary>Outfit 36/700: panel and drawer titles.</summary>
    Title,
    /// <summary>Outfit 22/600: section tabs.</summary>
    Section,
    /// <summary>Inter 20: body text and settings rows.</summary>
    Body,
    /// <summary>Inter 18: values in settings rows, the second details line.</summary>
    Value,
    /// <summary>Inter 19/500: button hints.</summary>
    Hint,
    /// <summary>Inter 16/500: secondary text.</summary>
    Secondary,
    /// <summary>Inter 15/600, uppercase: section headers.</summary>
    Overline,
}

/// <summary>
/// The fixed type scale on a 1080p base, and the Text size setting (100 / 125 / 150 %) that multiplies it.
/// Nothing is ever smaller than <see cref="MinSize"/>.
/// </summary>
public static class TypeRamp
{
    /// <summary>The smallest text anywhere in the app, in px at 100 %.</summary>
    public const double MinSize = 15;

    /// <summary>The Text size choices, in percent.</summary>
    public static readonly int[] Scales = [100, 125, 150];

    public static double BaseSize(TextRole role) => role switch
    {
        TextRole.Display => 80,
        TextRole.Title => 36,
        TextRole.Section => 22,
        TextRole.Body => 20,
        TextRole.Value => 18,
        TextRole.Hint => 19,
        TextRole.Secondary => 16,
        // The spec's 14 px overline is below the 15 px minimum, so overlines use 15.
        TextRole.Overline => 15,
        _ => 20,
    };

    /// <summary>Line height multiplier for running text.</summary>
    public const double BodyLineHeight = 1.55;

    /// <summary>The size of a role at a Text size setting (in percent).</summary>
    public static double Size(TextRole role, int scalePercent) =>
        Math.Round(Math.Max(MinSize, BaseSize(role)) * Normalize(scalePercent) / 100.0);

    /// <summary>Snaps a stored setting to one of <see cref="Scales"/> (unknown values become 100 %).</summary>
    public static int Normalize(int scalePercent) => Scales.Contains(scalePercent) ? scalePercent : 100;

    /// <summary>The next choice up or down (D-pad), clamped at the ends.</summary>
    public static int Step(int scalePercent, int delta)
    {
        var i = Array.IndexOf(Scales, Normalize(scalePercent));
        return Scales[Math.Clamp(i + Math.Sign(delta), 0, Scales.Length - 1)];
    }
}
