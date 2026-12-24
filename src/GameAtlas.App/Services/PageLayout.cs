using GameAtlas.Core.Navigation;

namespace GameAtlas.App.Services;

/// <summary>
/// One page layout for the main pages (#152, #153, #384), at 1080p and scaled with the window:
/// <list type="bullet">
/// <item>the sidebar (#382) at 56 px, 128 px wide, and content from 224 px to 64 px from the right edge;</item>
/// <item>Wi-Fi, battery and clock 24 px from the top, in a 48 px band;</item>
/// <item>view pills (Library, For You) at 96 px from the top, 44 px tall;</item>
/// <item>content from 164 px, with or without a pill row, so pills and the first content line never move;</item>
/// <item>a 4-column grid: 384 px columns, 32 px gutters.</item>
/// </list>
/// Page-relative values (<see cref="PillsY"/>, <see cref="ContentY"/>) are measured from the top bar's bottom edge,
/// where the pages start.
/// </summary>
public static class PageLayout
{
    public static double Scale { get; private set; } = 1;

    /// <summary>#384: the sidebar's scale and everything beside it: never wider than the window allows (16:10).</summary>
    public static double SideScale { get; private set; } = 1;

    private static LibraryLayout _sides = LibraryLayout.Handheld;

    /// <summary>The sidebar's left edge: 56 px, 96 on a TV or monitor plugged into a handheld.</summary>
    public static double SidebarLeft => Math.Round(_sides.RailLeft * SideScale);

    /// <summary>#384: where every main page's content starts, beside the sidebar: 224 px, 264 docked.</summary>
    public static double Left => Math.Round(_sides.Left * SideScale);

    /// <summary>Raised when the window's size changes the scale, or docking the margins. UI thread.</summary>
    public static event Action? Changed;

    /// <summary>The page's right margin, and both margins of pages without the sidebar.</summary>
    public static double Margin => Math.Round(64 * Scale);
    public static double Gutter => Math.Round(32 * Scale);
    public static double TabsTop => Math.Round(24 * Scale);
    public const double BarHeight = 48;
    public const double PillHeight = 44;
    /// <summary>The space between the top bar, the pills and the content: 24 px at 1080p.</summary>
    public static double Gap => Math.Round(24 * Scale);

    /// <summary>The top bar's height: the pages start here (72 px at 1080p).</summary>
    public static double BarBottom => TabsTop + BarHeight;
    /// <summary>Where the view pills start, from the top of the page (96 px from the window's top at 1080p).</summary>
    public static double PillsY => Gap;
    /// <summary>Where content starts, from the top of the page (164 px from the window's top at 1080p).</summary>
    public static double ContentY => Gap + PillHeight + Gap;

    public static void Update(double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        var scale = Math.Clamp(height / 1080, 0.7, 1.4);
        var side = AppSidebar.Scale(width, scale);
        var sides = DockState.Docked ? LibraryLayout.Docked : LibraryLayout.Handheld;
        if (Math.Abs(scale - Scale) < 0.001 && Math.Abs(side - SideScale) < 0.001 && sides == _sides) return;
        (Scale, SideScale, _sides) = (scale, side, sides);
        Changed?.Invoke();
    }
}
