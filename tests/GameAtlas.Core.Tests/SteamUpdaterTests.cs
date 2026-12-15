using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

/// <summary>#310: update a game without starting it.</summary>
public class SteamUpdaterTests
{
    private static string Acf(int flags, long toDownload = 0, long downloaded = 0) => $$"""
        "AppState"
        {
        	"appid"		"570"
        	"Universe"		"1"
        	"name"		"Dota 2"
        	"StateFlags"		"{{flags}}"
        	"installdir"		"dota 2 beta"
        	"LastUpdated"		"1765000000"
        	"SizeOnDisk"		"40000000000"
        	"BytesToDownload"		"{{toDownload}}"
        	"BytesDownloaded"		"{{downloaded}}"
        	"UserConfig"
        	{
        		"language"		"english"
        	}
        }
        """;

    [Fact]
    public void MarksOnlyAWaitingUpdateAndChangesNothingElse()
    {
        var waiting = Acf(6);
        var marked = SteamUpdater.MarkStarted(waiting)!;
        Assert.Equal(1030, SteamUpdater.Flags(marked));
        Assert.Equal(waiting.Replace("\"6\"", "\"1030\""), marked);
        Assert.Null(SteamUpdater.MarkStarted(Acf(4)));       // up to date
        Assert.Null(SteamUpdater.MarkStarted(Acf(1030)));    // already started
        Assert.Null(SteamUpdater.MarkStarted(Acf(1542)));    // paused (512)
        Assert.Null(SteamUpdater.MarkStarted(Acf(1026)));    // never installed
        Assert.Null(SteamUpdater.MarkStarted("\"AppState\" { }"));
        Assert.True(SteamUpdater.IsUpdating(Acf(1030)));
        Assert.False(SteamUpdater.IsUpdating(Acf(6)));
    }

    [Fact]
    public void PickupTellsStartedRefusedAndWaiting()
    {
        var marked = SteamUpdater.MarkStarted(Acf(6))!;
        Assert.Equal(UpdatePickup.Waiting, SteamUpdater.Pickup(marked, marked, false, false));
        Assert.Equal(UpdatePickup.Waiting, SteamUpdater.Pickup(null, marked, false, false));
        Assert.Equal(UpdatePickup.Started, SteamUpdater.Pickup(marked, marked, false, true));
        Assert.Equal(UpdatePickup.Waiting, SteamUpdater.Pickup(marked, marked, true, true)); // an old download folder
        Assert.Equal(UpdatePickup.Started, SteamUpdater.Pickup(Acf(1030, 1_200_000_000), marked, false, false));
        Assert.Equal(UpdatePickup.Started, SteamUpdater.Pickup(Acf(4), marked, false, false)); // already done
        Assert.Equal(UpdatePickup.Refused, SteamUpdater.Pickup(Acf(6), marked, false, false));
    }

    [Fact]
    public void WritesOnlyOverWhatWasReadAndPutsBackOnlyItsOwn()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "appmanifest_570.acf");
            var original = Acf(6);
            File.WriteAllText(path, original);
            var marked = SteamUpdater.MarkStarted(original)!;
            Assert.False(SteamUpdater.Write(path, original.Replace("Dota", "Other"), marked)); // changed since read
            Assert.Equal(original, File.ReadAllText(path));
            Assert.True(SteamUpdater.Write(path, original, marked));
            Assert.Equal(marked, File.ReadAllText(path));
            Assert.True(SteamUpdater.RestoreIfUntouched(path, marked, original));
            Assert.Equal(original, File.ReadAllText(path));

            // Steam rewrote it: never put back.
            File.WriteAllText(path, Acf(1030, 5));
            Assert.True(SteamUpdater.RestoreIfUntouched(path, marked, original));
            Assert.Equal(Acf(1030, 5), File.ReadAllText(path));
            Assert.False(SteamUpdater.Write(Path.Combine(dir.FullName, "missing.acf"), original, marked));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void UpdateSizeAndStateFromTheManifest()
    {
        Assert.Equal(1_200_000_000, SteamUpdater.UpdateBytes(Acf(6, 1_200_000_000)));
        Assert.Equal(700_000_000, SteamUpdater.UpdateBytes(Acf(1030, 1_200_000_000, 500_000_000)));
        Assert.Null(SteamUpdater.UpdateBytes(Acf(6)));
        Assert.True(SteamUpdater.StillWaiting(Acf(6)));
        Assert.False(SteamUpdater.StillWaiting(Acf(4)));
        var m = SteamScanner.ParseAppManifest(Acf(6, 1_200_000_000))!;
        Assert.Equal(InstallState.UpdateAvailable, m.State);
        Assert.Equal(1_200_000_000, m.UpdateBytes);
        Assert.Null(SteamScanner.ParseAppManifest(Acf(4, 99))!.UpdateBytes);
    }

    private static Game G(string id, InstallState state, long? bytes = null, StoreId store = StoreId.Steam) => new()
    {
        Id = id, Store = store, StoreGameId = id, Title = id, Install = state, UpdateBytes = bytes,
        Launch = new UriLaunch("steam://run/" + id),
    };

    [Fact]
    public void LibraryUpdatesPillAndLine()
    {
        var games = new[] { G("a", InstallState.UpdateAvailable, 1L << 30), G("b", InstallState.Updating), G("c", InstallState.Installed) };
        var filters = LibraryGrid.Filters(games);
        Assert.Equal(["all", "installed", "updates", "steam"], filters.Select(f => f.Filter.Key));
        Assert.Equal(2, filters.Single(f => f.Filter.Key == "updates").Count);
        Assert.Equal(["a", "b"], LibraryGrid.Apply(games, LibraryFilter.Updates, LibrarySort.Title).Select(g => g.Id));
        Assert.DoesNotContain(LibraryGrid.Filters([games[2]]), f => f.Filter.Key == "updates"); // no pill when none
        Assert.Equal("2 games · 1 GB to download", LibraryGrid.UpdatesLine([games[0], games[1]]));
        Assert.Equal("1 game", LibraryGrid.UpdatesLine([G("d", InstallState.UpdateAvailable)]));
    }

    [Fact]
    public void GameOptionsLines()
    {
        Assert.Equal("Update available · 1.2 GB", GameManage.PlayUpdateLine(G("a", InstallState.UpdateAvailable, 1_288_490_189)));
        Assert.Equal("Update available", GameManage.PlayUpdateLine(G("a", InstallState.UpdateAvailable)));
        Assert.Equal("Updating · 42%", GameManage.PlayUpdateLine(G("a", InstallState.Updating) with { InstallProgress = 0.42 }));
        Assert.Null(GameManage.PlayUpdateLine(G("a", InstallState.Installed)));
        Assert.Equal("1.2 GB · Downloads in the background", GameManage.UpdateRowDetail(G("a", InstallState.UpdateAvailable, 1_288_490_189)));
        Assert.Equal("a is updating · 42%", GameManage.UpdatingToast(G("a", InstallState.Updating) with { InstallProgress = 0.42 }));
        Assert.True(GameManage.UpdatesInBackground(G("a", InstallState.UpdateAvailable)));
        Assert.False(GameManage.UpdatesInBackground(G("a", InstallState.UpdateAvailable, store: StoreId.Epic)));
    }
}
