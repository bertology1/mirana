using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#313/#314: everything saved in settings.json comes back after a restart.</summary>
public class SettingsRestartTests
{
    [Fact]
    public async Task AddedAppsAndLaunchersSurviveARestart()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            var s = AppsCatalog.Seed(new GameAtlasSettings());
            s = AppsCatalog.Add(s, new UserApp { Id = "user:C:\\Apps\\Discord.exe", Name = "Discord", Launch = new ExeLaunch("C:\\Apps\\Discord.exe", [], null) });
            s = AppsCatalog.Add(s, new UserApp { Id = "user:Spotify!App", Name = "Spotify", Launch = new AppxLaunch("SpotifyAB.Spotify_x!Spotify") });
            s = s with
            {
                Launchers = [new OtherPlatforms.Launcher { Id = "l1", ProgramPath = "D:\\Apps\\duckstation.exe", ProgramName = "DuckStation", Platform = "PS1", Folder = "D:\\Games\\PS1", FileTypes = [".cue"] }],
                LastDisc = new() { ["other:l1:xeno"] = 1 },
            };
            await new SettingsStore(file).SaveAsync(s);
            var back = await new SettingsStore(file).LoadAsync();
            Assert.Equal(s.UserApps.Select(a => a.Id), back.UserApps.Select(a => a.Id));
            Assert.IsType<ExeLaunch>(back.UserApps[1].Launch);
            Assert.IsType<AppxLaunch>(back.UserApps[2].Launch);
            Assert.Single(back.Launchers);
            Assert.Equal(1, back.LastDisc["other:l1:xeno"]);
        }
        finally { dir.Delete(true); }
    }
    private static GameAtlasSettings WithApps()
    {
        var s = AppsCatalog.Seed(new GameAtlasSettings());
        s = AppsCatalog.Add(s, new UserApp { Id = "user:C:\\Apps\\Discord.exe", Name = "Discord", Launch = new ExeLaunch("C:\\Apps\\Discord.exe", [], null) });
        return s with { Launchers = [new OtherPlatforms.Launcher { Id = "l1", ProgramPath = "D:\\Apps\\duckstation.exe", ProgramName = "DuckStation", Platform = "PS1", Folder = "D:\\Games\\PS1", FileTypes = [".cue"] }] };
    }

    [Fact]
    public async Task ASettingsFileThatLostTheAppsGetsThemBack()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            await new SettingsStore(file).SaveAsync(WithApps());
            // A start that couldn't read the file saved the defaults (plus Microsoft Store) over it.
            File.WriteAllText(file, "{\"appsSeeded\":false}");
            File.Delete(file + ".bak");
            var store = new SettingsStore(file);
            var back = await store.LoadAsync();
            Assert.Contains(back.UserApps, a => a.Name == "Discord");
            Assert.True(back.AppsSeeded);
            Assert.Single(back.Launchers);
            Assert.Equal("1 app and 1 launcher", store.Restored);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task RemovedAppsStayRemoved()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            var store = new SettingsStore(file);
            var s = WithApps();
            await store.SaveAsync(s);
            await store.SaveAsync(AppsCatalog.Remove(s, "user:C:\\Apps\\Discord.exe") with { Launchers = [] });
            var fresh = new SettingsStore(file);
            var back = await fresh.LoadAsync();
            Assert.DoesNotContain(back.UserApps, a => a.Name == "Discord");
            Assert.Empty(back.Launchers);
            Assert.Null(fresh.Restored);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task ABusyFileAtStartUsesTheLastGoodCopy()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            await new SettingsStore(file).SaveAsync(WithApps());
            GameAtlasSettings back;
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                back = await new SettingsStore(file).LoadAsync();
            Assert.Contains(back.UserApps, a => a.Name == "Discord");
        }
        finally { dir.Delete(true); }
    }
}
