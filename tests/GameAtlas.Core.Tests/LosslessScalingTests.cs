using System.Xml.Linq;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

public class LsSettingsFileTests
{
    private static string Fixture => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "LosslessScaling-Settings.xml"));

    private static XElement Profile(LsSettingsFile f, string title) =>
        XDocument.Parse(f.ToString()).Descendants("Profile").Single(p => (string?)p.Element("Title") == title);

    [Fact]
    public void UpsertCopiesTheDefaultProfileAndOnlyChangesWhatGameAtlasExposes()
    {
        var file = LsSettingsFile.Parse(Fixture);
        var options = new LsOptions
        {
            Enabled = true, ScalingType = LsScalingType.LS1, Sharpness = 0, ScalingMode = LsScalingMode.Custom, Factor = 1.33,
            ResizeBeforeScaling = true, FrameGeneration = LsFrameGeneration.LSFG3, FrameGenMode = LsFrameGenMode.Adaptive,
            TargetFps = 144, FlowScale = 70, CaptureApi = LsCaptureApi.WGC, DrawFps = false,
        };

        Assert.True(file.Upsert("Hades", "Hades.exe", options, hdr: true, autoScaleDelay: 3, refreshRate: 120));

        var p = Profile(file, "GameAtlas: Hades");
        Assert.Equal("Hades.exe", (string?)p.Element("Filter"));
        Assert.Equal("LS1", (string?)p.Element("ScalingType"));
        Assert.Equal("0", (string?)p.Element("LS1Sharpness"));
        Assert.Equal("5", (string?)p.Element("Sharpness")); // the other scalers' sharpness is left alone
        Assert.Equal("Custom", (string?)p.Element("ScalingMode"));
        Assert.Equal("1.33", (string?)p.Element("ScaleFactor"));
        Assert.Equal("ADAPTIVE", (string?)p.Element("LSFG3Mode1"));
        Assert.Equal("144", (string?)p.Element("LSFG3Target"));
        Assert.Equal("70", (string?)p.Element("LSFGFlowScale"));
        Assert.Equal("WGC", (string?)p.Element("CaptureApi"));
        Assert.Equal("true", (string?)p.Element("HdrSupport"));
        Assert.Equal("false", (string?)p.Element("DrawFps"));
        Assert.Equal("true", (string?)p.Element("AutoScale"));
        Assert.Equal("3", (string?)p.Element("AutoScaleDelay"));
        // Settings GameAtlas doesn't expose come from the user's default profile.
        Assert.Equal("1", (string?)p.Element("QueueTarget"));
        Assert.Equal("true", (string?)p.Element("ClipCursor"));
        Assert.Equal("3", (string?)p.Element("MaxFrameLatency"));
    }

    [Fact]
    public void RoundTripsOptionsAndLeavesOtherProfilesAndRootSettingsAlone()
    {
        var original = LsSettingsFile.Parse(Fixture);
        var userProfile = Profile(original, "My own profile").ToString();
        var defaultProfile = Profile(original, "Default").ToString();
        var options = new LsOptions
        {
            Enabled = true, ScalingType = LsScalingType.FSR, FsrOptimized = true, Sharpness = 4, FitMode = LsFitMode.Fullscreen,
            FrameGeneration = LsFrameGeneration.LSFG3, Multiplier = 2.5, FlowScale = 85, FrameGenPerformance = true,
            SyncMode = LsSyncMode.Off, VariableRateShading = true,
        };

        original.Upsert("Celeste", "Celeste.exe", options, false, 3, 60);
        var reread = LsSettingsFile.Parse(original.ToString());

        Assert.Equal(options with { TargetFps = 60 }, reread.ReadProfile("Celeste"));
        Assert.Equal(userProfile, Profile(reread, "My own profile").ToString());
        Assert.Equal(defaultProfile, Profile(reread, "Default").ToString());
        Assert.Contains("<HotkeyModifierKeys>Alt Control</HotkeyModifierKeys>", reread.ToString());
        Assert.Equal(["Default", "My own profile", "GameAtlas: Celeste"], reread.ProfileTitles);
    }

    [Fact]
    public void UpsertReportsNoChangeWhenTheProfileIsAlreadyUpToDate()
    {
        var file = LsSettingsFile.Parse(Fixture);
        var options = new LsOptions { Enabled = true, ScalingType = LsScalingType.LS1 };
        Assert.True(file.Upsert("Hades", "Hades.exe", options, false, 3, 60));
        Assert.False(file.Upsert("Hades", "Hades.exe", options, false, 3, 60));
        Assert.True(file.Upsert("Hades", "Hades.exe", options with { Sharpness = 2 }, false, 3, 60));
    }

    [Fact]
    public void RemovesOnlyProfilesGameAtlasOwns()
    {
        var file = LsSettingsFile.Parse(Fixture);
        file.Upsert("Hades", "Hades.exe", new LsOptions { Enabled = true }, false, 3, 60);

        Assert.False(file.Remove("My own profile"));
        Assert.True(file.Remove("Hades"));
        Assert.Equal(["Default", "My own profile"], file.ProfileTitles);
    }

    [Fact]
    public void SaveBacksUpTheOriginalOnceAndWritesAtomically()
    {
        using var t = new TempDir();
        var path = t.Write("Lossless Scaling/Settings.xml", Fixture);

        var file = LsSettingsFile.Load(path);
        file.Upsert("Hades", "Hades.exe", new LsOptions { Enabled = true }, false, 3, 60);
        file.Save();
        var again = LsSettingsFile.Load(path);
        again.Remove("Hades");
        again.Save();

        Assert.Equal(Fixture, File.ReadAllText(path + LsSettingsFile.BackupSuffix));
        Assert.Equal(["Default", "My own profile"], LsSettingsFile.Load(path).ProfileTitles);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void CreatesTheFileWhenLsHasNeverSaved()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "Lossless Scaling", "Settings.xml");
        var file = LsSettingsFile.Load(path);
        file.Upsert("Hades", "Hades.exe", new LsOptions { Enabled = true }, false, 3, 60);
        file.Save();
        Assert.Equal(["GameAtlas: Hades"], LsSettingsFile.Load(path).ProfileTitles);
    }
}

public class LsFormTests
{
    private static readonly LsEnvironment Win11 = new(OsBuild: 26100, HdrOn: false, RefreshRate: 120, ScreenHeight: 1080);
    private static readonly LsEnvironment Win10 = Win11 with { OsBuild = 19045 };

    private static IReadOnlyList<string> Keys(LsOptions o, LsEnvironment? env = null) =>
        LsForm.Fields(o, env ?? Win11).Where(f => !f.IsHeader).Select(f => f.Key).ToList();

    [Fact]
    public void DependentFieldsFollowTheirParents()
    {
        var off = Keys(new LsOptions());
        Assert.DoesNotContain("sharpness", off);
        Assert.DoesNotContain("fgMode", off);

        var ls1 = Keys(new LsOptions { ScalingType = LsScalingType.LS1 });
        Assert.Contains("ls1Type", ls1);
        Assert.Contains("fitMode", ls1);
        Assert.DoesNotContain("factor", ls1);

        var custom = Keys(new LsOptions { ScalingType = LsScalingType.Integer, ScalingMode = LsScalingMode.Custom });
        Assert.DoesNotContain("sharpness", custom); // Integer has no sharpness
        Assert.Contains("factor", custom);
        Assert.Contains("resize", custom);
        Assert.DoesNotContain("fitMode", custom);

        var fixedFg = Keys(new LsOptions { FrameGeneration = LsFrameGeneration.LSFG3 });
        Assert.Contains("multiplier", fixedFg);
        Assert.DoesNotContain("targetFps", fixedFg);
        var adaptive = Keys(new LsOptions { FrameGeneration = LsFrameGeneration.LSFG3, FrameGenMode = LsFrameGenMode.Adaptive });
        Assert.Contains("targetFps", adaptive);
        Assert.DoesNotContain("multiplier", adaptive);
    }

    [Fact]
    public void WgcIsDisabledBefore24H2()
    {
        var capture = LsForm.Fields(new LsOptions { CaptureApi = LsCaptureApi.WGC }, Win10).Single(f => f.Key == "captureApi");
        Assert.False(capture.Enabled);
        Assert.Equal("DXGI", capture.Value);
        Assert.Null(capture.Adjust);
        Assert.True(LsForm.Fields(new LsOptions(), Win11).Single(f => f.Key == "captureApi").Enabled);
    }

    [Fact]
    public void SlidersStepAndClamp()
    {
        LsField F(LsOptions o, string key) => LsForm.Fields(o, Win11).Single(f => f.Key == key);
        var o = new LsOptions { ScalingType = LsScalingType.FSR, FrameGeneration = LsFrameGeneration.LSFG3 };

        Assert.Equal(2, F(o, "sharpness").Adjust!(o, 1).Sharpness);
        Assert.Equal(4, F(o, "sharpness").Adjust!(o, 10).Sharpness);
        Assert.Equal(0, F(o, "sharpness").Adjust!(o with { Sharpness = 0 }, -1).Sharpness is var s ? s : -1);
        Assert.Equal(20, F(o with { Multiplier = 19 }, "multiplier").Adjust!(o, 10).Multiplier);
        Assert.Equal(2.25, F(o, "multiplier").Activate!(o).Multiplier);
        Assert.Equal(90, F(o, "flowScale").Activate!(o).FlowScale); // recommended for 1080p
        Assert.Equal(1.33, F(o with { ScalingMode = LsScalingMode.Custom }, "factor").Activate!(o with { Factor = 1.2 }).Factor);
    }

    [Fact]
    public void ChoicesCycleAndShowTheGuidesHelp()
    {
        var o = new LsOptions();
        var type = LsForm.Fields(o, Win11).Single(f => f.Key == "scalingType");
        Assert.Equal(LsScalingType.LS1, type.Adjust!(o, 1).ScalingType);
        Assert.Equal(LsScalingType.Anime4K, type.Adjust!(o, -1).ScalingType);
        var ls1 = LsForm.Fields(o with { ScalingType = LsScalingType.LS1 }, Win11).Single(f => f.Key == "scalingType");
        Assert.Contains("ML upscaler", ls1.Help);
    }

    [Fact]
    public void TargetFpsDefaultsToTheDisplaysRefreshRate()
    {
        Assert.Equal(120, LsForm.TargetFps(new LsOptions(), Win11));
        Assert.Equal(90, LsForm.TargetFps(new LsOptions { TargetFps = 90 }, Win11));
    }
}

public class GameExecutablesTests
{
    private static Game G(string? dir, LaunchTarget? launch = null, string title = "Cool Game") => new()
    {
        Id = "steam:1", Store = StoreId.Steam, StoreGameId = "1", Title = title, InstallDir = dir,
        Launch = launch ?? new UriLaunch("steam://rungameid/1"),
    };

    [Fact]
    public void PrefersTheUnrealShippingBinary()
    {
        using var t = new TempDir();
        t.Write("Cool/CoolGame.exe", "small");
        t.Write("Cool/CoolGame/Binaries/Win64/CoolGame-Win64-Shipping.exe", "bigger file");
        Assert.Equal("CoolGame-Win64-Shipping.exe", GameExecutables.Guess(G(Path.Combine(t.Path, "Cool"))));
    }

    [Fact]
    public void SkipsInstallersAndHelpersAndPrefersTheTitle()
    {
        using var t = new TempDir();
        t.Write("G/unins000.exe", new string('x', 5000));
        t.Write("G/UnityCrashHandler64.exe", new string('x', 5000));
        t.Write("G/_CommonRedist/vc_redist.x64.exe", new string('x', 9000));
        t.Write("G/Tool.exe", new string('x', 3000));
        t.Write("G/Cool Game.exe", "x");
        Assert.Equal("Cool Game.exe", GameExecutables.Guess(G(Path.Combine(t.Path, "G"))));
    }

    [Fact]
    public void UsesTheLaunchExeForDirectLaunches()
    {
        Assert.Equal("game.exe", GameExecutables.Guess(G(null, new ExeLaunch(@"C:\GOG\game.exe", [], null))));
        Assert.Null(GameExecutables.Guess(G(null)));
    }
}

public class LosslessScalingServiceTests
{
    [Fact]
    public void FindsLsInASteamLibrary()
    {
        using var t = new TempDir();
        var lib2 = Path.Combine(t.Path, "Lib2").Replace("\\", "\\\\");
        t.Write("Steam/steamapps/libraryfolders.vdf", $"\"libraryfolders\" {{ \"1\" {{ \"path\" \"{lib2}\" }} }}");
        t.Write("Lib2/steamapps/appmanifest_993090.acf", "\"AppState\" { \"appid\" \"993090\" \"name\" \"Lossless Scaling\" \"StateFlags\" \"4\" \"installdir\" \"Lossless Scaling\" }");
        var exe = t.Write("Lib2/steamapps/common/Lossless Scaling/LosslessScaling.exe", "");

        var ls = new LosslessScalingService(new FakeRegistry(), Path.Combine(t.Path, "Settings.xml"), Path.Combine(t.Path, "Steam"));

        Assert.Equal(exe, ls.FindExe(null));
        var custom = t.Write("Elsewhere/LosslessScaling.exe", "");
        Assert.Equal(custom, ls.FindExe(custom));
    }

    [Fact]
    public void NotInstalledWithoutSteamOrOverride()
    {
        using var t = new TempDir();
        var ls = new LosslessScalingService(new FakeRegistry(), Path.Combine(t.Path, "Settings.xml"), Path.Combine(t.Path, "NoSteam"));
        Assert.Null(ls.FindExe(Path.Combine(t.Path, "missing.exe")));
    }

    [Fact]
    public void SettingsKeepPerGameProfiles()
    {
        var s = new LosslessSettings { Defaults = new LsOptions { Sharpness = 3 } };
        Assert.False(s.For("steam:1").Enabled);
        Assert.Equal(3, s.For("steam:1").Sharpness); // new games start from the defaults
        var next = s.WithGame("steam:1", new LsOptions { Enabled = true });
        Assert.True(next.For("steam:1").Enabled);
        Assert.Empty(s.Games);
    }
}
