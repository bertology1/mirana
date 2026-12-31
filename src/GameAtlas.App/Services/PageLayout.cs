using GameAtlas.Core.Navigation;

namespace GameAtlas.App.Services;

/// <summary>
/// One page layout for the main pages (#152, #153, #384), in design px, on the one board the whole app is drawn on (#463, <see cref="DesignBoard"/>):
/// <list type="bullet">
/// <item>the sidebar (#382) at 56 px, 128 px wide, and content from 240 px to 66 px from the right edge (<see cref="PageSides"/>);</item>
/// <item>Wi-Fi, battery and clock 36 px from the top, in a 44 px band;</item>
/// <item>view pills (Library, For You) at 96 px from the top, 44 px tall;</item>
/// <item>content from 164 px, with or without a pill row, so pills and the first content line never move;</item>
/// <item>a 4-column grid: 384 px columns, 32 px gutters.</item>
/// </list>
/// Page-relative values (<see cref="PillsY"/>, <see cref="ContentY"/>) are measured from the top bar's bottom edge,
/// where the pages start.
/// </summary>
public static class PageLayout
{
    /// <summary>#463: design px to the board's units, always 2 ÷ 3. The window scales the finished board (MainWindow's Viewbox).</summary>
    public const double Scale = DesignBoard.Unit;

    /// <summary>The board the pages are laid out on: use its size, never the window's.</summary>
    public static DesignBoard Board { get; private set; } = DesignBoard.Default;

    /// <summary>Screen px in one unit of the board: decode pictures at this times their size.</summary>
    public static double Raster { get; private set; } = 1;

    /// <summary>The sidebar's left edge.</summary>
    public static double SidebarLeft => Math.Round(PageSides.Space * Scale);

    /// <summary>#384: where every main page's content starts, beside the sidebar.</summary>
    public static double Left => Math.Round(PageSides.Left * Scale);

    /// <summary>Stage Left: its covers fill the height from under the clock to the sidebar's bottom (#469), and the details get the width that's left.</summary>
    public static GameAtlas.Core.ForYou.StagePlan Stage => GameAtlas.Core.ForYou.StageFit.Plan(Controls.TileGrid.Size, Board.Width - Left - Margin, Highest, SidebarBottom,
        Controls.TileGrid.Gap, Math.Round(PageSides.Space * Scale), PageSides.StageInfo * Scale, Raster);
    public static double StageInfo => Math.Floor(Stage.Info);

    /// <summary>Raised when the window's size changes the board. UI thread.</summary>
    public static event Action? Changed;

    /// <summary>The page's right margin, and both margins of pages without the sidebar.</summary>
    public static double Margin => Math.Round(PageSides.Right * Scale);
    public static double Gutter => Math.Round(32 * Scale);
    public static double TabsTop => Math.Round(36 * Scale);
    /// <summary>#469: the band the clock is in; taller with bigger text.</summary>
    public static double BarHeight => Math.Round(44 * Scale * Math.Max(1, TypeScale.Factor));
    public static double PillHeight => Math.Round(44 * Scale * Math.Max(1, TypeScale.Factor));

    /// <summary>The space between the top bar, the pills and the content.</summary>
    public static double Gap => Math.Round(24 * Scale);

    /// <summary>The top bar's height: the pages start here (80 on the board).</summary>
    public static double BarBottom => TabsTop + BarHeight;
    /// <summary>Where the view pills start, from the top of the page (96 px from the window's top).</summary>
    public static double PillsY => Math.Round(16 * Scale);
    /// <summary>Where content starts, from the top of the page (164 px from the window's top).</summary>
    public static double ContentY => PillsY + PillHeight + Gap;

    /// <summary>The sidebar's ends (#469), from the top of the page.</summary>
    public static double SidebarTop => AppSidebar.Top * Scale - BarBottom;
    /// <summary>The highest a row of tiles may start: 16 px under the clock's band.</summary>
    public static double Highest => Math.Round(16 * Scale);
    /// <summary>The first thing seen in the sidebar: the Home button's top. Its panel is too faint to line anything up with.</summary>
    public static double SidebarFirst => SidebarTop + AppSidebar.Padding * Scale + AppSidebar.Ring;
    public static double SidebarBottom => Board.Height - AppSidebar.Bottom * Scale - BarBottom;

    /// <summary>The window's size in Windows' logical px, and Windows' display scaling.</summary>
    public static void Update(double width, double height, double display)
    {
        if (width <= 0 || height <= 0) return;
        var board = DesignBoard.For(width, height);
        var raster = board.Zoom * (display > 0 ? display : 1);
        if (board == Board && Math.Abs(raster - Raster) < 0.001) return;
        (Board, Raster) = (board, raster);
        Changed?.Invoke();
    }
}
