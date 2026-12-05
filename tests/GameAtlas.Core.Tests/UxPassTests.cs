using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Stores;
using GameAtlas.Core.Ui;

namespace GameAtlas.Core.Tests;

public class TypeRampTests
{
    [Fact]
    public void NothingIsSmallerThanTheMinimumAtAnyTextSize()
    {
        foreach (var scale in TypeRamp.Scales)
        foreach (var role in Enum.GetValues<TextRole>())
            Assert.True(TypeRamp.Size(role, scale) >= TypeRamp.MinSize, $"{role} at {scale} %");
    }

    [Fact]
    public void TextSizeScalesTheWholeTable()
    {
        Assert.Equal(20, TypeRamp.Size(TextRole.Body, 100));
        Assert.Equal(25, TypeRamp.Size(TextRole.Body, 125));
        Assert.Equal(30, TypeRamp.Size(TextRole.Body, 150));
        Assert.Equal(120, TypeRamp.Size(TextRole.Display, 150));
        Assert.Equal(20, TypeRamp.Size(TextRole.Body, 117)); // unknown stored value: 100 %
    }

    [Fact]
    public void TextSizeStepsAndStopsAtTheEnds()
    {
        Assert.Equal(125, TypeRamp.Step(100, 1));
        Assert.Equal(150, TypeRamp.Step(150, 1));
        Assert.Equal(100, TypeRamp.Step(100, -1));
    }
}

public class MotionTests
{
    [Fact]
    public void ReduceMotionRemovesMovementButKeepsAShortFade()
    {
        Assert.Equal(0, Motion.Move(Motion.Drawer, reduce: true));
        Assert.Equal(Motion.Drawer, Motion.Move(Motion.Drawer, reduce: false));
        Assert.Equal(100, Motion.Fade(Motion.HeroCrossfade, reduce: true));
        Assert.Equal(Motion.HeroCrossfade, Motion.Fade(Motion.HeroCrossfade, reduce: false));
    }
}

public class SectionTests
{
    [Fact]
    public void BumpersStepBetweenSectionsWithoutWrapping()
    {
        Assert.Equal(Section.Library, Sections.Step(Section.Home, 1));
        Assert.Equal(Section.Home, Sections.Step(Section.Library, -1));
        Assert.Null(Sections.Step(Section.Home, -1));
        Assert.Null(Sections.Step(Section.Library, 1));
    }
}

public class DetailsTextTests
{
    private static Game Game(int? minutes = 64 * 60, DateTimeOffset? last = null) => new()
    {
        Id = "steam:1", Store = StoreId.Steam, StoreGameId = "1", Title = "Hades",
        Launch = new UriLaunch("steam://rungameid/1"), PlaytimeMinutes = minutes, LastPlayed = last,
    };

    [Fact]
    public void StatsLineHasPlayTimeLastPlayedStoreAndALabelledScore()
    {
        var today = new DateTime(2026, 12, 5, 12, 0, 0);
        var line = DetailsText.Stats(Game(last: new DateTimeOffset(today)), new GameDetails { Metacritic = 93 }, today);
        Assert.Equal(["64 h played", "Played today", "Steam"], line.Parts);
        Assert.Equal(93, line.CriticScore);
        Assert.Equal("93 Critic score", DetailsText.ScoreLabel(93));
    }

    [Fact]
    public void FactsLineHasGenresAndYear()
    {
        var details = new GameDetails { Genres = ["Action", "Roguelike", "Indie", "RPG"], Released = "2020-09-17" };
        Assert.Equal("Action · Roguelike · Indie · 2020", DetailsText.Facts(details));
        Assert.Null(DetailsText.Facts(new GameDetails()));
        Assert.Null(DetailsText.Facts(null));
    }
}

public class BatteryTextTests
{
    [Fact]
    public void TimeLeftIsRoundedAndHiddenWhileCharging()
    {
        Assert.Equal("About 2 h 10 min left", BatteryText.TimeLeft(TimeSpan.FromMinutes(131), charging: false));
        Assert.Equal("About 45 min left", BatteryText.TimeLeft(TimeSpan.FromMinutes(44), charging: false));
        Assert.Equal("About 3 h left", BatteryText.TimeLeft(TimeSpan.FromMinutes(181), charging: false));
        Assert.Null(BatteryText.TimeLeft(TimeSpan.FromMinutes(90), charging: true));
        Assert.Null(BatteryText.TimeLeft(null, charging: false));
    }

    [Fact]
    public void EstimateUsesTheDischargeRate()
    {
        Assert.Equal(TimeSpan.FromHours(2), BatteryText.Estimate(30000, -15000));
        Assert.Null(BatteryText.Estimate(30000, 5000)); // charging
        Assert.True(BatteryText.IsLow(20, charging: false));
        Assert.False(BatteryText.IsLow(20, charging: true));
        Assert.False(BatteryText.IsLow(21, charging: false));
    }
}

public class InstallStateTests
{
    [Fact]
    public void SteamFlagsBecomeTileBadges()
    {
        Assert.Null(SteamScanner.StateFrom(4, 0, 0, 0, 0));
        Assert.Equal("Update available", SteamScanner.StateFrom(4 | 2, 0, 0, 0, 0)!.Badge);
        var updating = SteamScanner.StateFrom(4 | 1024 | 1048576, 1000, 620, 0, 0)!;
        Assert.Equal("Updating 62%", updating.Badge);
        Assert.True(updating.ShowsProgress);
        Assert.Equal("Update paused", SteamScanner.StateFrom(4 | 512, 100, 50, 0, 0)!.Badge);
    }

    [Fact]
    public void ManifestCarriesTheState()
    {
        var m = SteamScanner.ParseAppManifest("""
            "AppState" { "appid" "620" "name" "Portal 2" "installdir" "Portal 2" "StateFlags" "1030"
              "BytesToDownload" "200" "BytesDownloaded" "50" }
            """)!;
        Assert.True(m.FullyInstalled);
        Assert.Equal(InstallStatus.Updating, m.State!.Status);
        Assert.Equal(0.25, m.State.Progress);
    }
}

public class LsModifiedTests
{
    private static readonly LsEnvironment Env = new(26100, false, 60, 1080);

    [Fact]
    public void OnlyChangedFieldsAreModified()
    {
        var defaults = new LsOptions();
        Assert.Empty(LsForm.Modified(defaults, defaults, Env));
        var changed = LsForm.Modified(defaults with { SyncMode = LsSyncMode.Off, Enabled = true }, defaults, Env);
        Assert.Single(changed);
        Assert.Contains("syncMode", changed);
    }

    [Fact]
    public void ResetPutsOneFieldBack()
    {
        var defaults = new LsOptions();
        var o = defaults with { SyncMode = LsSyncMode.Off, DrawFps = false };
        var reset = LsForm.Reset(o, defaults, "syncMode");
        Assert.Equal(LsSyncMode.Default, reset.SyncMode);
        Assert.False(reset.DrawFps);
        Assert.Equal(["drawFps"], LsForm.Modified(reset, defaults, Env));
    }
}

public class GlowColorTests
{
    [Fact]
    public void PicksTheSaturatedColourOverGrey()
    {
        // 3 grey pixels and 1 orange one (BGRA).
        byte[] px = [128, 128, 128, 255, 128, 128, 128, 255, 128, 128, 128, 255, 0x20, 0x60, 0xF0, 255];
        var (r, g, b) = Readability.GlowColor(px, 4, 1);
        Assert.True(r > g && g > b, $"{r},{g},{b}");
    }

    [Fact]
    public void FlatGreyArtFallsBackToTheAccent()
    {
        byte[] px = [90, 90, 90, 255, 90, 90, 90, 255];
        Assert.Equal(((byte)0x5E, (byte)0xE6, (byte)0xD0), Readability.GlowColor(px, 2, 1));
    }
}

public class DisabledReasonTests
{
    [Theory]
    [InlineData(true, "Turned on automatically because your display has HDR on")]
    [InlineData(false, "Your display has HDR off, so this stays off")]
    public void Hdr_says_why_it_cannot_change(bool hdr, string reason)
    {
        var field = LsForm.Fields(new LsOptions(), new LsEnvironment(26100, hdr, 60, 1080)).Single(f => f.Key == "hdr");
        Assert.False(field.Enabled);
        Assert.Equal(reason, field.Reason);
    }

    [Fact]
    public void Every_disabled_field_has_a_reason()
    {
        var fields = LsForm.Fields(new LsOptions(), new LsEnvironment(19045, false, 60, 1080));
        Assert.All(fields.Where(f => !f.IsHeader && !f.Enabled), f => Assert.False(string.IsNullOrEmpty(f.Reason)));
    }
}
