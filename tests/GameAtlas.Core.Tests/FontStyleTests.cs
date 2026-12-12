using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

public class FontStyleTests
{
    [Fact]
    public void BitcountIsTheDefaultAndFirst_then_Atlas_and_Famicom()
    {
        Assert.Equal(FontStyleId.Bitcount, new GameAtlasSettings().FontStyle);
        Assert.False(new GameAtlasSettings().EasyReadText);
        Assert.Equal([FontStyleId.Bitcount, FontStyleId.Atlas, FontStyleId.Famicom], FontStyles.All.Select(s => s.Id));
        Assert.Equal("Bitcount (default)", FontStyles.Label(FontStyleId.Bitcount));
        Assert.Equal("Atlas", FontStyles.Label(FontStyleId.Atlas));
        Assert.Equal(16, FontStyles.Get(FontStyleId.Famicom).PixelGrid);
        Assert.Equal(20, FontStyles.Get(FontStyleId.Bitcount).PixelGrid);
    }

    [Theory]
    [InlineData(36, 16, 1.0, 32)]     // Famicom title at 100 %: 2 × 16
    [InlineData(20, 16, 1.5, 21.333333333333332)] // 150 %: 32 physical px = 2 × 16
    [InlineData(20, 20, 1.0, 20)]     // Bitcount body: one dot per pixel
    [InlineData(16, 20, 1.25, 16)]    // 125 %: 20 physical px
    [InlineData(3, 16, 1.0, 16)]      // never below one screen pixel per font pixel
    [InlineData(36, 0, 1.5, 36)]      // not a pixel font
    public void PixelFontsSnapToWholeMultiplesOfTheirGrid(double size, double grid, double scale, double expected)
    {
        var snapped = FontStyles.SnapSize(size, grid, scale);
        Assert.Equal(expected, snapped, 6);
        if (grid > 0) Assert.Equal(0, snapped * scale % grid, 6);
    }

    [Fact]
    public void UnknownStyleFallsBackToAtlas() => Assert.Equal(FontStyleId.Atlas, FontStyles.Get((FontStyleId)99).Id);

    [Fact]
    public void EasyReadOverridesAnyStyle()
    {
        foreach (var style in FontStyles.All)
        {
            var shown = FontStyles.Effective(style.Id, easyRead: true);
            Assert.Equal("Atkinson Hyperlegible Next", shown.UiFamily);
            Assert.Equal("Atkinson Hyperlegible Next", shown.DisplayFamily);
            Assert.False(shown.IsPixel);
            Assert.Equal(style, FontStyles.Effective(style.Id, easyRead: false));
        }
    }

    [Theory]
    [InlineData(4, FontStyleId.Atlas, true)]    // Clear → Easy-read text
    [InlineData(1, FontStyleId.Atlas, false)]   // Pixel Modern
    [InlineData(2, FontStyleId.Atlas, false)]   // Arcade
    [InlineData(3, FontStyleId.Atlas, false)]   // CRT Terminal
    [InlineData(5, FontStyleId.Famicom, false)]
    [InlineData(6, FontStyleId.Bitcount, false)]
    public void StylesRemovedIn221AreMigrated(int stored, FontStyleId expected, bool easyRead)
    {
        var migrated = FontStyles.Migrate(new GameAtlasSettings { FontStyle = (FontStyleId)stored });
        Assert.Equal(expected, migrated.FontStyle);
        Assert.Equal(easyRead, migrated.EasyReadText);
    }

    [Fact]
    public async Task EasyReadTextSurvivesARestart()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            await new SettingsStore(file).SaveAsync(new GameAtlasSettings { EasyReadText = true, FontStyle = FontStyleId.Bitcount });
            var back = await new SettingsStore(file).LoadAsync();
            Assert.True(back.EasyReadText);
            Assert.Equal(FontStyleId.Bitcount, back.FontStyle);

            // A file from before #221, with "Clear" (4) chosen.
            var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), "(?i)\"fontStyle\":\\s*6", "\"fontStyle\": 4");
            json = System.Text.RegularExpressions.Regex.Replace(json, "(?i)\"easyReadText\":\\s*true", "\"easyReadText\": false");
            File.WriteAllText(file, json);
            var old = await new SettingsStore(file).LoadAsync();
            Assert.Equal(FontStyleId.Atlas, old.FontStyle);
            Assert.True(old.EasyReadText);
        }
        finally { dir.Delete(true); }
    }

    /// <summary>#233, #234: a file without the key gets the new default; a saved choice (Atlas, soft focus Off) is kept.</summary>
    [Fact]
    public async Task NewDefaultsOnlyWhereNothingWasSaved()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            await File.WriteAllTextAsync(file, "{ \"textScale\": 1.25 }");
            var fresh = await new SettingsStore(file).LoadAsync();
            Assert.Equal(FontStyleId.Bitcount, fresh.FontStyle);
            Assert.True(fresh.BackdropSoftFocus);
            Assert.Equal(1.25, fresh.TextScale);

            await File.WriteAllTextAsync(file, "{ \"fontStyle\": 0, \"backdropSoftFocus\": false }");
            var chosen = await new SettingsStore(file).LoadAsync();
            Assert.Equal(FontStyleId.Atlas, chosen.FontStyle);
            Assert.False(chosen.BackdropSoftFocus);

            // Every save writes both keys, so the choice is still there after the next restart.
            await new SettingsStore(file).SaveAsync(chosen);
            var text = await File.ReadAllTextAsync(file);
            Assert.Matches("\"fontStyle\":\\s*0", text);
            Assert.Matches("\"backdropSoftFocus\":\\s*false", text);
        }
        finally { dir.Delete(true); }
    }

    /// <summary>#235: a style chosen in Game Atlas survives the broker's own saves and a fresh start.</summary>
    [Theory]
    [InlineData(FontStyleId.Famicom, false)]
    [InlineData(FontStyleId.Atlas, false)]
    [InlineData(FontStyleId.Bitcount, true)]
    public async Task ChosenStyleSurvivesTheBrokerAndARestart(FontStyleId id, bool easyRead)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            var app = new SettingsStore(file);
            var s = await app.LoadAsync();
            await app.SaveAsync(s with { FontStyle = id, EasyReadText = easyRead });
            await new SettingsStore(file).UpdateAsync(latest => latest with { WidgetTipShown = true }); // the broker
            var back = await new SettingsStore(file).LoadAsync();
            Assert.Equal(id, back.FontStyle);
            Assert.Equal(easyRead, back.EasyReadText);
            Assert.True(back.WidgetTipShown);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void EveryShippedFontHasItsLicence()
    {
        var fonts = FindFonts();
        foreach (var (_, licence) in FontStyles.Licensed) Assert.True(File.Exists(Path.Combine(fonts, licence)), licence);
        foreach (var style in FontStyles.All.Append(FontStyles.EasyRead))
        {
            Assert.True(File.Exists(Path.Combine(fonts, style.DisplayFile)), style.DisplayFile);
            Assert.True(File.Exists(Path.Combine(fonts, style.UiFile)), style.UiFile);
        }
        Assert.Equal(5, FontStyles.Licensed.Count);
    }

    private static string FindFonts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "GameAtlas.App", "Assets", "Fonts"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "GameAtlas.App", "Assets", "Fonts");
    }
}
