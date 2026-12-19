using GameAtlas.Core.Amdnr;
using GameAtlas.Core.Display;

namespace GameAtlas.Core.Tests;

public class AmdnrTabTests
{
    private static AmdnrDevice Device(string cpu, string gpu, string? driver = "26.9.1", bool hip = true) => new(cpu, gpu, driver, hip);

    [Theory]
    [InlineData("AMD Ryzen Z1 Extreme", "AMD Radeon Graphics", true)]
    [InlineData("AMD Ryzen Z2 Extreme", "AMD Radeon(TM) 890M Graphics", true)]
    [InlineData("AMD Ryzen 7 8840U", "AMD Radeon 780M Graphics", true)]
    [InlineData("AMD Ryzen AI 9 HX 370", "AMD Radeon 890M", true)]
    [InlineData("AMD Ryzen AI 7 350", "AMD Radeon 860M", false)]
    [InlineData("AMD Ryzen Z1", "AMD Radeon Graphics", false)]
    [InlineData("AMD Ryzen 5 8640U", "AMD Radeon 760M Graphics", false)]
    [InlineData("Intel(R) Core(TM) Ultra 7 155H", "Intel(R) Arc(TM) Graphics", false)]
    [InlineData("AMD Ryzen Z2 Go", "AMD Radeon Graphics", false)]
    public void Only_chips_with_twelve_or_more_compute_units(string cpu, string gpu, bool supported)
    {
        Assert.Equal(supported, AmdnrTab.ChipSupported(Device(cpu, gpu)));
        Assert.Equal(supported ? AmdnrGate.Ready : AmdnrGate.Hidden, AmdnrTab.Gate(Device(cpu, gpu)));
    }

    [Fact]
    public void Old_driver_or_missing_HIP_runtime_needs_a_driver_update()
    {
        var old = Device("AMD Ryzen Z1 Extreme", "AMD Radeon Graphics", "25.8.1");
        Assert.Equal(AmdnrGate.NeedsDriver, AmdnrTab.Gate(old));
        Assert.Equal("Needs Adrenalin 26.9.1 or newer (this device has 25.8.1)", AmdnrTab.DriverProblem(old));
        Assert.Equal(AmdnrGate.Ready, AmdnrTab.Gate(old with { AdrenalinVersion = "26.10.1" }));
        Assert.Equal(AmdnrGate.NeedsDriver, AmdnrTab.Gate(old with { AdrenalinVersion = null }));
        var noHip = Device("AMD Ryzen Z1 Extreme", "AMD Radeon Graphics", hip: false);
        Assert.Contains("amdhip64_7.dll", AmdnrTab.DriverProblem(noHip));
        // No launcher or game rows while the driver is too old: nothing to do there yet.
        var rows = AmdnrTab.Rows(new AmdnrFacts(old, null, null, "Ashen Meridian", null, false));
        Assert.Equal([AmdnrTab.DeviceId], rows.Select(r => r.Id));
    }

    [Fact]
    public void The_tab_is_third_and_only_where_supported()
    {
        Assert.Equal([WidgetTabs.LosslessScaling, WidgetTabs.Image, WidgetTabs.Amdnr], WidgetTabs.Available(true, true));
        Assert.Equal([WidgetTabs.LosslessScaling, WidgetTabs.Amdnr], WidgetTabs.Available(false, true));
        Assert.Equal("AMDNR", WidgetTabs.Label(WidgetTabs.Amdnr));
        Assert.Equal(WidgetTabs.LosslessScaling, WidgetTabs.Open(WidgetTabs.Available(true), WidgetTabs.Amdnr));
    }

    [Fact]
    public void No_launcher_links_to_the_release_page_and_never_downloads()
    {
        var rows = AmdnrTab.Rows(new AmdnrFacts(Device("AMD Ryzen Z1 Extreme", "AMD Radeon Graphics"), null, null, null, null, false));
        Assert.Equal([AmdnrTab.DeviceId, AmdnrTab.LauncherId, AmdnrTab.GetId], rows.Select(r => r.Id));
        Assert.Equal("Not on this device", rows[1].Value);
        Assert.True(rows[0].ReadOnly && rows[1].ReadOnly);
        Assert.False(rows[2].ReadOnly);
        Assert.Contains("never downloads", rows[2].Help);
        Assert.Equal("https://github.com/3zwr1/AMD-NR---OptiScaler/releases/latest", AmdnrTab.ReleasesUrl);
    }

    [Fact]
    public void With_AMDNR_in_the_game_the_keys_are_offered()
    {
        var facts = new AmdnrFacts(Device("AMD Ryzen Z2 Extreme", "AMD Radeon 890M"), @"C:\Users\p\Downloads\AMDNR-Launcher.exe", "1.4.0",
            "Ashen Meridian", new AmdnrInGame(true, "0.9.2"), true);
        var rows = AmdnrTab.Rows(facts);
        Assert.Equal([AmdnrTab.DeviceId, AmdnrTab.LauncherId, AmdnrTab.GameId, AmdnrTab.OpenId, AmdnrTab.ToggleId, AmdnrTab.MenuId], rows.Select(r => r.Id));
        Assert.Equal("1.4.0", rows[1].Value);
        Assert.Equal("In Ashen Meridian", rows[2].Label);
        Assert.Equal("0.9.2", rows[2].Value);
        Assert.Equal(AmdnrTab.WhilePlaying, rows[4].Group);
        Assert.Equal(AmdnrTab.OpenHelp, rows[3].Help);

        var without = AmdnrTab.Rows(facts with { InGame = new AmdnrInGame(false, null) });
        Assert.DoesNotContain(without, r => r.Id is AmdnrTab.ToggleId or AmdnrTab.MenuId);
        Assert.Equal("Not installed", without.Single(r => r.Id == AmdnrTab.GameId).Value);
    }

    [Fact]
    public void Finds_the_launcher_the_player_saved()
    {
        var files = new Dictionary<string, string[]>
        {
            [@"D\ThirdParty\AMDNR"] = [],
            [@"U\Downloads"] = [@"U\Downloads\setup.exe", @"U\Downloads\AMDNR-Launcher (1).exe"],
        };
        IEnumerable<string> List(string f) => files.TryGetValue(f, out var v) ? v : throw new DirectoryNotFoundException();
        var folders = new[] { @"D\ThirdParty\AMDNR", @"U\Downloads", @"U\Desktop" };
        Assert.Equal(@"U\Downloads\AMDNR-Launcher (1).exe", AmdnrTab.FindLauncher(folders, List));
        files[@"U\Downloads"] = [.. files[@"U\Downloads"], @"U\Downloads\AMDNR-Launcher.exe"];
        Assert.Equal(@"U\Downloads\AMDNR-Launcher.exe", AmdnrTab.FindLauncher(folders, List));
        files[@"D\ThirdParty\AMDNR"] = [@"D\ThirdParty\AMDNR\amdnr-launcher.EXE"];
        Assert.Equal(@"D\ThirdParty\AMDNR\amdnr-launcher.EXE", AmdnrTab.FindLauncher(folders, List));
        Assert.Null(AmdnrTab.FindLauncher([@"U\Desktop"], List));
    }

    [Fact]
    public void Game_status_comes_from_the_game_folder_only()
    {
        var files = new Dictionary<string, string[]>
        {
            ["G\\bin"] = ["G\\bin\\game.exe", "G\\bin\\dxgi.dll", "G\\bin\\OptiScaler.ini"],
            ["G"] = ["G\\readme.txt"],
        };
        var texts = new Dictionary<string, string> { ["G\\bin\\OptiScaler.ini"] = "[Upscalers]\r\nDx12=fsr31\r\n[DlssNr]\r\nEnabled=true\r\n" };
        AmdnrInGame Read() => AmdnrTab.InGame(["G\\bin", "G"], f => files[f], f => texts.GetValueOrDefault(f), f => f.EndsWith("dxgi.dll") ? "0.9.2" : null);
        Assert.Equal(new AmdnrInGame(true, "0.9.2"), Read());

        texts["G\\bin\\OptiScaler.ini"] = "[Upscalers]\nDx12=fsr31\n"; // plain OptiScaler isn't AMDNR
        Assert.Equal(new AmdnrInGame(false, null), Read());

        files["G"] = ["G\\LmxxfNrRuntime.dll"];
        Assert.Equal(new AmdnrInGame(true, null), Read());
    }

    [Theory]
    [InlineData("26.10.1", "26.9.1", 1)]
    [InlineData("26.9.1", "26.9.1", 0)]
    [InlineData("26.9", "26.9.1", -1)]
    [InlineData("v27.1.0", "26.9.1", 1)]
    [InlineData(null, "26.9.1", -1)]
    public void Versions_compare_part_by_part(string? a, string b, int expected) => Assert.Equal(expected, Math.Sign(AmdnrTab.Compare(a, b)));
}
