using System.Text.Json.Serialization;

namespace GameAtlas.Core.Navigation;

/// <summary>#350: Settings › Appearance › Tile spacing: the gap between tiles in every grid. Roomy (today's 40 px) by default.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TileSpacing>))]
public enum TileSpacing { Roomy, Cozy, Snug, Tight }

/// <summary>
/// #350: what each tile spacing means. The grids keep their column counts and give the space saved to bigger tiles
/// (the 224 : 40 rule becomes 224 : spacing); rows sit 1.2× the spacing apart. Focus growth is capped so the focused
/// tile never covers more than half the gap, and the glow and shadow shrink with the spacing.
/// </summary>
public static class TileSpacings
{
    public static readonly string[] Names = ["Roomy", "Cozy", "Snug", "Tight"];
    /// <summary>The tile width the spacings are measured against, at 1080p.</summary>
    public const double TileUnit = 224;
    /// <summary>Today's gap (Roomy): every other size scales from it.</summary>
    public const double RoomyGap = 40;
    /// <summary>Today's focus growth, the most any spacing gets.</summary>
    public const float MaxFocusScale = 1.04f;

    /// <summary>The gap between columns at 1080p: 40, 24, 16 or 8 px.</summary>
    public static double Gap(TileSpacing s) => s switch
    {
        TileSpacing.Cozy => 24,
        TileSpacing.Snug => 16,
        TileSpacing.Tight => 8,
        _ => RoomyGap,
    };

    /// <summary>Rows sit 1.2× the column gap apart (48 for 40), so rows still read as rows.</summary>
    public static double RowGap(double gap) => Math.Round(gap * 1.2);

    /// <summary>The focused tile grows by at most half the gap on each side: scale ≤ 1 + gap ÷ tile, never above today's.</summary>
    public static float FocusScale(double gap, double tile = TileUnit) =>
        tile <= 0 ? 1f : (float)Math.Min(MaxFocusScale, 1 + gap / tile);

    /// <summary>How much of the focus glow and the drop shadow is kept: all of it at Roomy, 60 % at Tight.</summary>
    public static double GlowFactor(double gap) => Math.Clamp(0.5 + 0.5 * gap / RoomyGap, 0.5, 1);

    /// <summary>The next or previous spacing, stopping at the ends.</summary>
    public static TileSpacing Step(TileSpacing s, int direction) =>
        (TileSpacing)Math.Clamp((int)s + Math.Sign(direction), 0, Names.Length - 1);

    /// <summary>The row's text for Settings: "Roomy · 40 px".</summary>
    public static string Label(TileSpacing s) => $"{Names[(int)s]} · {Gap(s):0} px";
}
