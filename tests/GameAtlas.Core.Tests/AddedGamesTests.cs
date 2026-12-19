using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

public class AddedGamesTests
{
    private static AddedGame A(string path = @"D:\Ports\sm64\sm64.exe", string options = "--fullscreen --skip-intro") =>
        new() { Id = "a1234567", Name = "Super Port 64", ProgramPath = path, LaunchOptions = options };

    [Fact]
    public void Becomes_a_game_that_starts_its_program_with_its_options()
    {
        var game = AddedGames.ToGame(A(), programMissing: false);
        Assert.Equal("other:added:a1234567", game.Id);
        Assert.Equal("a1234567", AddedGames.AddedIdOf(game.Id));
        Assert.True(game.Other!.IsAdded);
        Assert.True(game.Other.CanStart);
        var launch = Assert.IsType<ExeLaunch>(game.Launch);
        Assert.Equal(@"D:\Ports\sm64\sm64.exe", launch.Path);
        Assert.Equal(["--fullscreen", "--skip-intro"], launch.Arguments);
        Assert.Equal(@"D:\Ports\sm64", launch.WorkingDirectory);
    }

    [Fact]
    public void Start_in_and_disc_choice_keep_its_own_launch()
    {
        var game = AddedGames.ToGame(A() with { StartIn = @"D:\Saves" }, false);
        Assert.Equal(@"D:\Saves", ((ExeLaunch)game.Launch).WorkingDirectory);
        Assert.Same(game, OtherPlatformsLibrary.WithDisc(game, 0));
    }

    [Fact]
    public void Missing_program_dims_it()
    {
        var game = Assert.Single(AddedGames.ToGames([A()], _ => false));
        Assert.False(game.Other!.CanStart);
        Assert.StartsWith("Program not found", OtherPlatformsLibrary.MissingMessage(game));
    }

    [Fact]
    public void Launcher_rebuild_leaves_added_games_out()
    {
        var added = AddedGames.ToGame(A(), false);
        Assert.Empty(OtherPlatformsLibrary.Build([], [added], _ => new GameFileScan([], 0, 0, 0), _ => true));
    }

    [Theory]
    [InlineData(@"C:\G\sm64_port-win64.exe", null, "Sm64 Port")]
    [InlineData(@"C:\G\HollowKnightRemix.exe", null, "Hollow Knight Remix")]
    [InlineData(@"C:\G\x.exe", "Ship of Harkinian", "Ship of Harkinian")]
    [InlineData(@"C:\G\Game-Win64-Shipping.exe", "Unreal Engine", "Game")]
    public void Suggests_a_tidy_name(string path, string? product, string expected) =>
        Assert.Equal(expected, AddedGames.SuggestName(path, product));

    [Fact]
    public void Knows_a_program_already_in_the_library()
    {
        var steam = new Game { Id = "steam:1", Store = StoreId.Steam, StoreGameId = "1", Title = "Hades", InstallDir = @"C:\Steam\steamapps\common\Hades", Launch = new UriLaunch("steam://rungameid/1") };
        var added = AddedGames.ToGame(A(), false);
        Assert.Same(steam, AddedGames.Existing([steam, added], @"C:\Steam\steamapps\common\Hades\x64\Hades.exe"));
        Assert.Same(added, AddedGames.Existing([steam, added], @"d:\ports\SM64\sm64.exe"));
        Assert.Null(AddedGames.Existing([steam, added], @"D:\Ports\sm64\sm64.exe", exceptId: added.Id));
        Assert.Null(AddedGames.Existing([steam, added], @"D:\Other\game.exe"));
    }

    [Fact]
    public void Save_edit_and_remove()
    {
        var list = AddedGames.Save([], A());
        list = AddedGames.Save(list, A() with { Name = "Renamed" });
        Assert.Equal("Renamed", Assert.Single(list).Name);
        Assert.Empty(AddedGames.Remove(list, "a1234567"));
        Assert.Equal([@"D:\B", @"D:\A"], AddedGames.RememberFolder([@"D:\A", @"d:\b"], @"D:\B"));
    }

    [Fact]
    public async Task Kept_after_a_restart_and_restored_if_lost()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var store = new SettingsStore(Path.Combine(dir, "settings.json"));
        await store.SaveAsync((await store.LoadAsync()) with { AddedGames = [A()] });
        Assert.Equal("Super Port 64", Assert.Single((await new SettingsStore(Path.Combine(dir, "settings.json")).LoadAsync()).AddedGames).Name);
        var (restored, what) = KeptLists.Restore(new GameAtlasSettings(), new KeptLists { AddedGames = [A()] });
        Assert.Single(restored.AddedGames);
        Assert.Equal("1 added game", what);
    }
}

public class AddedGamesWordingTests
{
    [Fact]
    public void Added_games_use_their_own_words()
    {
        var game = AddedGames.ToGame(new AddedGame { Id = "a1", Name = "Port", ProgramPath = @"D:\P\p.exe" }, false);
        Assert.Equal("Added by you", OtherPlatformsLibrary.OpensWith(game.Other!));
        Assert.Contains("Edit details", OtherPlatformsLibrary.ClosedStraightAway(game, true, 1));
        Assert.Equal([(null, "All", 0)], OtherPlatformsLibrary.PlatformFilters([game]).Select(p => (p.Platform, p.Label, p.Count)));
    }
}
