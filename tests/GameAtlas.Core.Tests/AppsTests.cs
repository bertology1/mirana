using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

public class AppsTests
{
    private static Game G(string id, GameKind kind = GameKind.Game, InstallState install = InstallState.Installed) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("steam://" + id), Kind = kind, Install = install,
    };

    [Fact]
    public async Task SteamApplicationsAreAppsAndToolsAreHidden()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "Steam");
        t.Write("Steam/steamapps/appmanifest_620.acf", "\"AppState\" { \"appid\" \"620\" \"name\" \"Portal 2\" \"StateFlags\" \"4\" }");
        t.Write("Steam/steamapps/appmanifest_431960.acf", "\"AppState\" { \"appid\" \"431960\" \"name\" \"Wallpaper Engine\" \"StateFlags\" \"4\" }");
        t.Write("Steam/steamapps/appmanifest_993090.acf", "\"AppState\" { \"appid\" \"993090\" \"name\" \"Lossless Scaling\" \"StateFlags\" \"4\" }");
        t.Write("Steam/steamapps/appmanifest_1007.acf", "\"AppState\" { \"appid\" \"1007\" \"name\" \"Some SDK\" \"StateFlags\" \"4\" }");
        Directory.CreateDirectory(Path.Combine(root, "appcache"));
        File.WriteAllBytes(Path.Combine(root, "appcache", "appinfo.vdf"), OwnedGamesTests.AppInfo(true,
            (620, "Portal 2", "Game"), (431960, "Wallpaper Engine", "Application"), (993090, "Lossless Scaling", "Application"), (1007, "Some SDK", "Tool")));

        var games = await new SteamScanner(new FakeRegistry(), root).ScanAsync();

        Assert.Equal(GameKind.Game, games.Single(g => g.Title == "Portal 2").Kind);
        Assert.Equal(GameKind.App, games.Single(g => g.Title == "Wallpaper Engine").Kind);
        Assert.Equal(GameKind.App, games.Single(g => g.Title == "Lossless Scaling").Kind);
        Assert.DoesNotContain(games, g => g.Title == "Some SDK");
    }

    [Fact]
    public async Task WithoutAppInfoEverythingInstalledIsAGame()
    {
        using var t = new TempDir();
        t.Write("Steam/steamapps/appmanifest_431960.acf", "\"AppState\" { \"appid\" \"431960\" \"name\" \"Wallpaper Engine\" \"StateFlags\" \"4\" }");
        var games = await new SteamScanner(new FakeRegistry(), Path.Combine(t.Path, "Steam")).ScanAsync();
        Assert.Equal(GameKind.Game, games.Single().Kind);
    }

    [Fact]
    public void EpicApplicationsAreApps()
    {
        var app = EpicScanner.ToGame(new EpicScanner.EpicManifest { AppName = "a", DisplayName = "Unreal Editor", AppCategories = ["applications"] });
        var game = EpicScanner.ToGame(new EpicScanner.EpicManifest { AppName = "b", DisplayName = "Fortnite", AppCategories = ["games", "applications"] });
        Assert.Equal(GameKind.App, app!.Kind);
        Assert.Equal(GameKind.Game, game!.Kind);
        Assert.Null(EpicScanner.ToGame(new EpicScanner.EpicManifest { AppName = "c", DisplayName = "Plugin", AppCategories = ["plugins"] }));
    }

    [Fact]
    public void AppsLeaveTheLibraryAndOverridesWin()
    {
        var all = new[] { G("game"), G("app", GameKind.App), G("moved", GameKind.App), G("notinstalled", GameKind.App, InstallState.NotInstalled) };
        var overrides = new Dictionary<string, GameKind> { ["moved"] = GameKind.Game, ["game"] = GameKind.Game };

        Assert.Equal(["game", "moved"], AppsCatalog.Games(all, overrides).Select(g => g.Id));
        Assert.Equal(["app"], AppsCatalog.Apps(all, overrides, []).Select(a => a.Id));
    }

    [Fact]
    public void MicrosoftStoreIsAddedOnceAndRemovingItSticks()
    {
        var s = AppsCatalog.Seed(new GameAtlasSettings());
        Assert.Equal(AppsCatalog.MicrosoftStore.Id, s.UserApps.Single().Id);
        Assert.True(s.UserApps.Single().AddedForYou);

        var removed = AppsCatalog.Remove(s, AppsCatalog.MicrosoftStore.Id);
        Assert.Empty(AppsCatalog.Seed(removed).UserApps);
    }

    [Fact]
    public void UserAppsComeFirstThenStoreAppsAToZ()
    {
        var s = AppsCatalog.Add(AppsCatalog.Seed(new GameAtlasSettings()),
            new UserApp { Id = AppsCatalog.IdFor(new AppxLaunch("Spotify!App")), Name = "Spotify", Launch = new AppxLaunch("Spotify!App") });
        s = AppsCatalog.Add(s, s.UserApps[1]); // added twice: kept once
        var apps = AppsCatalog.Apps([G("Wallpaper Engine", GameKind.App), G("Lossless Scaling", GameKind.App)], s.KindOverrides, s.UserApps);

        Assert.Equal(["Microsoft Store", "Spotify", "Lossless Scaling", "Wallpaper Engine"], apps.Select(a => a.Name));
        Assert.Equal("user:Spotify!App", apps[1].Id);
    }

    [Fact]
    public void RemovingAStoreAppMovesItBackToGames()
    {
        var s = AppsCatalog.Remove(new GameAtlasSettings(), "steam:431960");
        Assert.Equal(GameKind.Game, s.KindOverrides["steam:431960"]);
    }
}
