using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#238: Uninstall and Check for updates are handed to the game's store; nothing is deleted here.</summary>
public class GameManageTests
{
    private static Game G(StoreId store, string id, string? dir = null) =>
        new() { Id = $"{store}:{id}", Store = store, StoreGameId = id, Title = "Dota 2", InstallDir = dir, Launch = new UriLaunch("x://") };

    [Fact]
    public void Each_store_has_its_own_way()
    {
        Assert.Equal("steam://uninstall/570", GameManage.Uninstall(G(StoreId.Steam, "570"))!.Uri);
        Assert.Equal("ms-settings:appsfeatures-app?Microsoft.Halo_8wekyb3d8bbwe", GameManage.Uninstall(G(StoreId.Xbox, "Microsoft.Halo_8wekyb3d8bbwe"))!.Uri);
        Assert.Equal("com.epicgames.launcher://library", GameManage.Uninstall(G(StoreId.Epic, "Fortnite"))!.Uri);
        Assert.Equal("goggalaxy://openGameView/1207658924", GameManage.Uninstall(G(StoreId.Gog, "1207658924"))!.Uri);
        Assert.Equal("steam://nav/downloads", GameManage.Updates(G(StoreId.Steam, "570")).Uri);
        Assert.StartsWith("Finish in Steam", GameManage.Uninstall(G(StoreId.Steam, "570"))!.Toast);
    }

    [Fact]
    public void The_texts_never_name_the_store()
    {
        var steam = G(StoreId.Steam, "570");
        Assert.Equal("Frees 38.4 GB", GameManage.RowDetail(steam, 41_231_686_042L));
        Assert.Equal("Removes the game from this device", GameManage.RowDetail(G(StoreId.Gog, "1"), null));
        var model = UninstallConfirmModel.For(steam, 41_231_686_042L, inApp: true);
        Assert.Equal("Uninstall Dota 2?", model.Title);
        Assert.Equal("Frees 38.4 GB", model.FreesLine);
        Assert.Equal("Saves in the cloud stay. Saves stored only in the game's folder will be deleted.", model.Body);
        foreach (var store in new[] { "Steam", "Xbox", "GOG", "Epic", "Windows" })
        {
            Assert.DoesNotContain(store, model.Body);
            Assert.DoesNotContain(store, UninstallConfirmModel.For(steam, null, inApp: false, storeRunning: true).Body);
            Assert.All(UninstallConfirmModel.For(steam, null, inApp: true, storeRunning: true).Buttons, b => Assert.DoesNotContain(store, b.Label));
        }
    }

    // ---- #263: never Game Atlas's own page in Windows Settings ----

    private const string Own = "GameAtlas_abcdefghjkmnp";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Halo Infinite")]
    [InlineData("Microsoft.Halo")]
    [InlineData(Own)]
    public void Xbox_without_a_real_family_name_opens_nothing(string? pfn)
    {
        Assert.Null(XboxUninstall.SettingsLink(pfn, Own));
        Assert.Null(GameManage.Uninstall(G(StoreId.Xbox, pfn ?? ""), Own));
    }

    [Fact]
    public void Nothing_in_src_opens_the_apps_page_without_an_app()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var bare = Directory.EnumerateFiles(Path.Combine(dir!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("appsfeatures-app\""))
            .ToList();
        Assert.Empty(bare);
    }

    [Fact]
    public void The_xbox_package_is_the_games_never_game_atlas()
    {
        var game = G(StoreId.Xbox, "Microsoft.Halo_8wekyb3d8bbwe", @"C:\XboxGames\Halo\Content");
        var halo = new PackageInfo("Microsoft.Halo_8wekyb3d8bbwe", "Microsoft.Halo_1.0.0.0_x64__8wekyb3d8bbwe", @"C:\XboxGames\Halo\Content");
        var own = new PackageInfo(Own, "GameAtlas_0.20.0.0_x64__abcdefghjkmnp", @"C:\Program Files\WindowsApps\GameAtlas");
        var framework = new PackageInfo("Microsoft.VCLibs_8wekyb3d8bbwe", "Microsoft.VCLibs_14_x64__8wekyb3d8bbwe", @"C:\XboxGames\Halo\Content", IsFramework: true);
        Assert.Equal(halo, XboxUninstall.Pick([own, framework, halo], game, Own));
        Assert.Null(XboxUninstall.Pick([own, framework], game, Own));
        // The game's record names Game Atlas (a wrong computed name): still refused.
        Assert.Null(XboxUninstall.Pick([own], G(StoreId.Xbox, Own, @"C:\Program Files\WindowsApps\GameAtlas"), Own));
        // Found by its folder when the computed family name is wrong.
        Assert.Equal(halo, XboxUninstall.Pick([own, halo], G(StoreId.Xbox, "Microsoft.Halo_0000000000000", @"C:\XboxGames\Halo\Content"), Own));
        // Neither the family nor the folder: nothing.
        Assert.Null(XboxUninstall.Pick([new PackageInfo("Other.Game_8wekyb3d8bbwe", "x", @"D:\XboxGames\Other\Content")], game, Own));
    }

    [Fact]
    public void Folder_size_adds_up_the_files_and_a_missing_folder_is_gone()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(dir.FullName, "a.bin"), new byte[1000]);
            Directory.CreateDirectory(Path.Combine(dir.FullName, "sub"));
            File.WriteAllBytes(Path.Combine(dir.FullName, "sub", "b.bin"), new byte[24]);
            Assert.Equal(1024, GameManage.FolderSize(dir.FullName, CancellationToken.None));
            Assert.False(GameManage.IsGone(G(StoreId.Steam, "1", dir.FullName)));
        }
        finally { dir.Delete(true); }
        Assert.True(GameManage.IsGone(G(StoreId.Steam, "1", dir.FullName)));
        Assert.Null(GameManage.FolderSize(dir.FullName, CancellationToken.None));
    }
}
