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
    public void Xbox_without_a_real_family_name_opens_the_installed_apps(string? pfn)
    {
        Assert.Null(XboxUninstall.SettingsLink(pfn, Own));
        var plan = GameManage.Uninstall(G(StoreId.Xbox, pfn ?? ""), Own);
        Assert.Equal("ms-settings:appsfeatures", plan.Uri);
        Assert.Contains("Dota 2", plan.Toast);
    }

    [Fact]
    public void Xbox_says_before_that_windows_settings_finishes_it()
    {
        var m = UninstallConfirmModel.For(G(StoreId.Xbox, "Microsoft.Halo_8wekyb3d8bbwe"), null, inApp: false);
        Assert.Contains("Windows Settings opens", m.Body);
        Assert.Contains("touch", m.Body);
        Assert.Equal(UninstallChoice.Cancel, m.PressA());
        Assert.True(m.Move(1));
        Assert.Equal(UninstallChoice.Uninstall, m.PressA()); // no hold: nothing is removed here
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
