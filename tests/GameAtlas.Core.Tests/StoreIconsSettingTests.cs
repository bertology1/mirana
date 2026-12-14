using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#309: Settings › Appearance › Store icons on tiles.</summary>
public class StoreIconsSettingTests
{
    [Fact]
    public void OnByDefault() => Assert.True(new GameAtlasSettings().StoreIconsOnHome);

    [Fact]
    public async Task OffSurvivesARestartAndOldFilesGetOn()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            await new SettingsStore(file).SaveAsync(new GameAtlasSettings { StoreIconsOnHome = false });
            Assert.False((await new SettingsStore(file).LoadAsync()).StoreIconsOnHome);

            // A file from before #309 has no key: the icons stay on (today's look).
            var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), "(?i)\"storeIconsOnHome\":\\s*false,?", "");
            File.WriteAllText(file, json);
            Assert.True((await new SettingsStore(file).LoadAsync()).StoreIconsOnHome);
        }
        finally { dir.Delete(true); }
    }
}
