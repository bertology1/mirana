namespace GameAtlas.Core.Navigation;

/// <summary>#382: what the sidebar holds, top to bottom. The first five are pages; the profile picture is an action.</summary>
public enum SidebarItem { Home, Library, Apps, ForYou, Settings, Profile }

/// <summary>
/// #382: the sidebar on every main page: its order and its sizes at 1080p. The first four sit at the top, Settings and
/// the profile picture at the bottom. Sizes scale with the window (<see cref="Scale"/>); on a TV or monitor plugged
/// into a handheld it moves in with the page's margin (<see cref="LibraryLayout.Docked"/>).
/// </summary>
public static class AppSidebar
{
    public const double Width = 128, OpenWidth = 360, OpenWidthLarge = 440, Item = 96, Icon = 40, Gap = 12, Padding = 18, Glyph = 30;
    /// <summary>From the window's top, and from its bottom (the room the prompts take).</summary>
    public const double Top = 32, Bottom = 72;

    public static readonly IReadOnlyList<SidebarItem> Items =
        [SidebarItem.Home, SidebarItem.Library, SidebarItem.Apps, SidebarItem.ForYou, SidebarItem.Settings, SidebarItem.Profile];

    /// <summary>How many of <see cref="Items"/> are at the top.</summary>
    public const int TopItems = 4;

    public static string Name(SidebarItem item) => item == SidebarItem.ForYou ? "For You" : item.ToString();

    /// <summary>LB/RB: the page before or after, Settings last; null at either end. The profile isn't a page.</summary>
    public static SidebarItem? StepPage(SidebarItem page, int by)
    {
        var next = (int)page + by;
        return next < 0 || next > (int)SidebarItem.Settings ? null : (SidebarItem)next;
    }

    /// <summary>▲▼ in the open sidebar: stops at either end.</summary>
    public static int Move(int index, int by) => Math.Clamp(index + by, 0, Items.Count - 1);

    /// <summary>A 16:10 screen is taller, not wider: it keeps the sizes of a 16:9 one.</summary>
    public static double Scale(double width, double heightScale) => Math.Min(heightScale, width / 1920);

    public static double OpenWidthFor(double textScale) => textScale >= LibraryLayout.LargeText ? OpenWidthLarge : OpenWidth;
}
