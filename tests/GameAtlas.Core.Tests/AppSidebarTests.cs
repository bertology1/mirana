using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#382: the app-wide sidebar. #384: the pages beside it.</summary>
public class AppSidebarTests
{
    private static readonly IReadOnlyList<SidebarItem> Usual = AppSidebar.Items([], []);

    [Fact]
    public void Pages_come_first_and_the_profile_is_last() =>
        Assert.Equal(["Home", "Library", "Apps", "For You", "Settings", "Profile"], Usual.Select(AppSidebar.Name));

    [Fact]
    public void The_top_pages_are_reachable_with_LB_and_RB()
    {
        var seen = new List<SidebarItem>();
        for (SidebarItem? at = SidebarItem.Home; at is { } page; at = AppSidebar.StepPage(Usual, page, +1)) seen.Add(page);
        Assert.Equal(Usual.Take(4), seen);
        for (SidebarItem? at = SidebarItem.ForYou; at is { } page; at = AppSidebar.StepPage(Usual, page, -1)) seen.Remove(page);
        Assert.Empty(seen);
        Assert.Null(AppSidebar.StepPage(Usual, SidebarItem.Settings, -1)); // Settings is opened from the sidebar only
    }

    [Fact]
    public void Moving_stops_at_both_ends()
    {
        Assert.Equal(SidebarItem.Home, AppSidebar.Move(Usual, SidebarItem.Home, -1));
        Assert.Equal(SidebarItem.Profile, AppSidebar.Move(Usual, SidebarItem.Profile, +1));
        Assert.Equal(SidebarItem.ForYou, AppSidebar.Move(Usual, SidebarItem.Settings, -1));
    }

    [Fact]
    public void The_players_order_and_hidden_pages_count_for_the_sidebar_and_LB_RB()
    {
        var items = AppSidebar.Items(["ForYou", "Apps", "Library"], ["Apps"]);
        Assert.Equal([SidebarItem.Home, SidebarItem.ForYou, SidebarItem.Library, SidebarItem.Settings, SidebarItem.Profile], items);
        Assert.Equal(SidebarItem.ForYou, AppSidebar.StepPage(items, SidebarItem.Home, +1));
        Assert.Null(AppSidebar.StepPage(items, SidebarItem.Library, +1));
        Assert.Equal(SidebarItem.Home, AppSidebar.StepPage(items, SidebarItem.Apps, +1)); // open though hidden
    }

    [Fact]
    public void A_page_that_isnt_in_the_saved_order_comes_last_and_unknown_names_are_ignored() =>
        Assert.Equal([SidebarItem.Apps, SidebarItem.Library, SidebarItem.ForYou], AppSidebar.Order(["Apps", "Radio", "Home", "Apps"]));

    [Fact]
    public void Hiding_every_page_leaves_Home_Settings_and_the_profile() =>
        Assert.Equal([SidebarItem.Home, SidebarItem.Settings, SidebarItem.Profile], AppSidebar.Items([], ["Library", "Apps", "ForYou"]));

    [Fact]
    public void A_page_is_picked_up_moved_and_dropped_or_put_back()
    {
        var editor = new SidebarEditor([], ["Radio"]);
        editor.PickUp(SidebarItem.ForYou);
        Assert.True(editor.Move(-1));
        Assert.True(editor.Move(-1));
        Assert.False(editor.Move(-1));
        editor.Cancel();
        Assert.Equal(AppSidebar.Movable, editor.Order);
        editor.PickUp(SidebarItem.Library);
        editor.MoveTo(2);
        editor.Drop();
        Assert.False(editor.Move(-1)); // nothing is held any more
        Assert.Equal(["Apps", "ForYou", "Library"], editor.SavedOrder);
        editor.Toggle(SidebarItem.Apps);
        Assert.Equal(["Radio", "Apps"], editor.SavedHidden);
        editor.Toggle(SidebarItem.Apps);
        Assert.False(editor.IsHidden(SidebarItem.Apps));
    }

    [Fact]
    public void Everything_fits_the_boards_height()
    {
        var content = 2 * AppSidebar.Padding + 6 * AppSidebar.Item + 6 * AppSidebar.Gap;
        Assert.True(content <= DesignBoard.DesignHeight - AppSidebar.Top - AppSidebar.Bottom);
    }
}
