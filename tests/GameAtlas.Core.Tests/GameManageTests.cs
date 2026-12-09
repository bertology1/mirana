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
        Assert.Equal("steam://uninstall/570", GameManage.Uninstall(G(StoreId.Steam, "570")).Uri);
        Assert.Equal("ms-settings:appsfeatures-app?Microsoft.Halo_8wekyb3d8bbwe", GameManage.Uninstall(G(StoreId.Xbox, "Microsoft.Halo_8wekyb3d8bbwe")).Uri);
        Assert.Equal("com.epicgames.launcher://library", GameManage.Uninstall(G(StoreId.Epic, "Fortnite")).Uri);
        Assert.Equal("goggalaxy://openGameView/1207658924", GameManage.Uninstall(G(StoreId.Gog, "1207658924")).Uri);
        Assert.Equal("steam://nav/downloads", GameManage.Updates(G(StoreId.Steam, "570")).Uri);
        Assert.StartsWith("Finish in Steam", GameManage.Uninstall(G(StoreId.Steam, "570")).Toast);
    }

    [Fact]
    public void The_texts_read_like_the_mockup()
    {
        var steam = G(StoreId.Steam, "570");
        Assert.Equal("Steam removes the game and frees 38.4 GB. Saves in Steam Cloud stay. The game stays in your Library as not installed.",
            GameManage.ConfirmText(steam, 41_231_686_042L));
        Assert.Equal("Frees 38.4 GB · handled by Steam", GameManage.RowDetail(steam, 41_231_686_042L));
        Assert.Equal("handled by GOG", GameManage.RowDetail(G(StoreId.Gog, "1"), null));
        Assert.StartsWith("Windows removes the game.", GameManage.ConfirmText(G(StoreId.Xbox, "p"), null));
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
