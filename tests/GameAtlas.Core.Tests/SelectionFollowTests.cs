using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#119: the Game drawer opens for the focused tile after the list is filtered and re-sorted.</summary>
public class SelectionFollowTests
{
    private static Game G(string id, string title, StoreId store, int minutes, bool installed = true, int daysAgo = 0) =>
        new()
        {
            Id = id, Title = title, Store = store, StoreGameId = id, Launch = new UriLaunch("x:"),
            Install = installed ? InstallState.Installed : InstallState.NotInstalled, PlaytimeMinutes = minutes,
            LastPlayed = DateTimeOffset.Now.AddDays(-daysAgo),
        };

    private static readonly Game[] Games =
    [
        G("dota", "Dota 2", StoreId.Steam, 173_280, daysAgo: 1),
        G("ff3", "Final Fantasy III", StoreId.Steam, 600, daysAgo: 3),
        G("halo", "Halo Infinite", StoreId.Xbox, 1200, daysAgo: 2),
        G("witcher", "The Witcher 3", StoreId.Gog, 90, installed: false, daysAgo: 9),
    ];

    private static string[] Ids(IEnumerable<Game> games) => games.Select(g => g.Id).ToArray();

    [Fact]
    public void SelectedFollowsTheGameAfterFilteringAndResorting()
    {
        var shown = LibraryGrid.Apply(Games, LibraryFilter.All, LibrarySort.RecentlyPlayed);
        var index = Array.IndexOf(Ids(shown), "ff3");
        Assert.Equal("ff3", SelectionFollow.At(shown, index)!.Id);

        // Filter to Steam, then sort by play time: Dota moves to the front, FFIII must stay selected.
        var steam = LibraryGrid.Filters(Games).Single(f => f.Filter.Store == StoreId.Steam).Filter;
        var filtered = LibraryGrid.Apply(Games, steam, LibrarySort.RecentlyPlayed);
        index = SelectionFollow.IndexAfter(Ids(shown), index, Ids(filtered));
        shown = filtered;
        Assert.Equal("ff3", SelectionFollow.At(shown, index)!.Id);

        var resorted = LibraryGrid.Apply(Games, steam, LibrarySort.PlayTime);
        Assert.Equal("dota", resorted[0].Id); // the old index (1 → 0 after the filter) would now be Dota 2
        index = SelectionFollow.IndexAfter(Ids(shown), index, Ids(resorted));
        Assert.Equal("ff3", SelectionFollow.At(resorted, index)!.Id);

        var byTitle = LibraryGrid.Apply(Games, steam, LibrarySort.Title);
        index = SelectionFollow.IndexAfter(Ids(resorted), index, Ids(byTitle));
        Assert.Equal("ff3", SelectionFollow.At(byTitle, index)!.Id);
    }

    [Fact]
    public void AGameThatLeftTheListHandsOverToItsNeighbourNotTheOldPosition()
    {
        string[] before = ["a", "b", "c", "d"];
        Assert.Equal(1, SelectionFollow.IndexAfter(before, 1, ["d", "c", "a"])); // b gone: c, its next neighbour
        Assert.Equal(1, SelectionFollow.IndexAfter(before, 3, ["a", "b"]));       // d and c gone: b, the nearest before
        Assert.Equal(-1, SelectionFollow.IndexAfter(before, 0, []));
        Assert.Equal(0, SelectionFollow.IndexAfter([], -1, ["x"]));
    }
}
