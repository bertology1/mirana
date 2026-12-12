namespace GameAtlas.App.Services;

/// <summary>
/// One page layout for the four sections (#152, #153), at 1080p and scaled with the window's height:
/// <list type="bullet">
/// <item>section tabs in the top bar, 64 px from the left and 24 px from the top, in a 48 px band;</item>
/// <item>view pills (Library, For You) at 96 px from the top, 44 px tall;</item>
/// <item>content from 164 px, with or without a pill row, so tabs, pills and the first content line never move;</item>
/// <item>a 4-column grid: 424 px columns, 32 px gutters, 64 px margins.</item>
/// </list>
/// Page-relative values (<see cref="PillsY"/>, <see cref="ContentY"/>) are measured from the top bar's bottom edge,
/// where the pages start.
/// </summary>
public static class PageLayout
{
    public static double Scale { get; private set; } = 1;

    /// <summary>Raised when the window's size changes the scale. UI thread.</summary>
    public static event Action? Changed;

    public static double Margin => Math.Round(64 * Scale);
    public static double Gutter => Math.Round(32 * Scale);
    public static double TabsTop => Math.Round(24 * Scale);
    public const double BarHeight = 48;
    public const double PillHeight = 44;
    /// <summary>The space between the tabs, the pills and the content: 24 px at 1080p.</summary>
    public static double Gap => Math.Round(24 * Scale);

    /// <summary>The top bar's height: the pages start here (72 px at 1080p).</summary>
    public static double BarBottom => TabsTop + BarHeight;
    /// <summary>Where the view pills start, from the top of the page (96 px from the window's top at 1080p).</summary>
    public static double PillsY => Gap;
    /// <summary>Where content starts, from the top of the page (164 px from the window's top at 1080p).</summary>
    public static double ContentY => Gap + PillHeight + Gap;

    /// <summary>A column of the 4-column grid for a window <paramref name="width"/> wide (424 px at 1920).</summary>
    public static double Column(double width) => Math.Floor((width - 2 * Margin - 3 * Gutter) / 4);

    /// <summary>The width of <paramref name="span"/> columns and the gutters between them.</summary>
    public static double Span(double width, int span) => span * Column(width) + (span - 1) * Gutter;

    public static void Update(double height)
    {
        if (height <= 0) return;
        var scale = Math.Clamp(height / 1080, 0.7, 1.4);
        if (Math.Abs(scale - Scale) < 0.001) return;
        Scale = scale;
        Changed?.Invoke();
    }
}
