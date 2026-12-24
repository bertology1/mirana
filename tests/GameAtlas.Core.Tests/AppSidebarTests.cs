using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#382: the app-wide sidebar. #384: the pages beside it.</summary>
public class AppSidebarTests
{
    [Fact]
    public void Pages_come_first_and_the_profile_is_last() =>
        Assert.Equal(["Home", "Library", "Apps", "For You", "Settings", "Profile"], AppSidebar.Items.Select(AppSidebar.Name));

    [Fact]
    public void Every_page_is_reachable_with_LB_and_RB()
    {
        var seen = new List<SidebarItem>();
        for (SidebarItem? at = SidebarItem.Home; at is { } page; at = AppSidebar.StepPage(page, +1)) seen.Add(page);
        Assert.Equal(AppSidebar.Items.Where(i => i != SidebarItem.Profile), seen);
        for (SidebarItem? at = SidebarItem.Settings; at is { } page; at = AppSidebar.StepPage(page, -1)) seen.Remove(page);
        Assert.Empty(seen);
    }

    [Fact]
    public void Moving_stops_at_both_ends()
    {
        Assert.Equal(0, AppSidebar.Move(0, -1));
        Assert.Equal(5, AppSidebar.Move(5, +1));
        Assert.Equal(3, AppSidebar.Move(4, -1));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1920, 1200)]
    [InlineData(1280, 800)]
    [InlineData(1280, 720)]
    [InlineData(2560, 1440)]
    public void Everything_fits_the_height_and_the_page_starts_beside_it(double width, double height)
    {
        var k = AppSidebar.Scale(width, Math.Clamp(height / 1080, 0.7, 1.4));
        var content = 2 * AppSidebar.Padding + 2 * AppSidebar.Glyph + 6 * AppSidebar.Item + 6 * AppSidebar.Gap;
        Assert.True(k * content <= height - k * (AppSidebar.Top + AppSidebar.Bottom));
        Assert.True(LibraryLayout.Handheld.RailLeft + AppSidebar.Width < LibraryLayout.Handheld.Left);
        Assert.True(LibraryLayout.Docked.RailLeft + AppSidebar.Width < LibraryLayout.Docked.Left);
    }
}
