using System.Text;
using System.Xml.Linq;
using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#126: one Atlas LS profile per game, kept in step with its frame generation settings.</summary>
public class LsProfileSyncTests
{
    private static XDocument Doc() => XDocument.Parse(LsSettingsReaderTests.FixtureText(), LoadOptions.PreserveWhitespace);
    private static FrameGenSettings On => new() { State = FrameGenState.On };
    private static FrameGenTarget Dota(FrameGenSettings fg, string? exe = "dota2.exe") => new("steam:570", "Dota 2", exe, fg);
    private static LsProfile Profile(XDocument doc, int index) => LsSettingsReader.Snapshot(doc).Profiles[index];

    [Fact]
    public void On_creates_one_profile_copied_from_the_default_with_the_atlas_values()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, Dota(On with { Multiplier = 3, FlowScale = 80, AutoScaleDelay = 7 }), out var changed);
        Assert.True(changed);
        Assert.Equal(FrameGenSyncOutcome.Written, r.Outcome);
        Assert.Equal("GameAtlas · Dota 2", r.ProfileTitle);
        var p = Profile(doc, 2);
        Assert.Equal("dota2.exe", p.Filter);
        Assert.True(p.AutoScale);
        Assert.Equal(7, p.AutoScaleDelay);
        Assert.Equal("LSFG3", p.FrameGeneration);
        Assert.Equal("FIXED", p.Mode);
        Assert.Equal(3, p.Multiplier);
        Assert.Equal(80, p.FlowScale);
        Assert.Equal("PERFORMANCE", p.Size);
        Assert.Equal("steam:570", p.AtlasId);
        // Every other key comes from the default profile, in the same order.
        var defaults = doc.Root!.Element("GameProfiles")!.Elements("Profile").First().Elements().Select(e => e.Name.LocalName).ToList();
        var mine = doc.Root!.Element("GameProfiles")!.Elements("Profile").Last().Elements().Select(e => e.Name.LocalName).Where(n => n != "Filter").ToList();
        Assert.Equal(defaults, mine);
        Assert.Equal("Auto", (string?)doc.Root.Element("GameProfiles")!.Elements("Profile").Last().Element("ScalingMode"));
        // The result is still a valid, writable file.
        Assert.Equal(LsWriteGate.Writable, LsSettingsReader.Parse(doc.ToString(), LsSettingsReaderTests.Tested).Gate);
    }

    [Fact]
    public void Syncing_the_same_settings_again_changes_nothing()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On), out _);
        var before = doc.ToString(SaveOptions.DisableFormatting);
        var r = LsProfileSync.Sync(doc, Dota(On), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.Unchanged, r.Outcome);
        Assert.Equal(before, doc.ToString(SaveOptions.DisableFormatting));
        Assert.Equal(3, LsSettingsReader.Snapshot(doc).Profiles.Count);
    }

    [Fact]
    public void Adaptive_writes_the_target_and_balanced_when_performance_mode_is_off()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { Mode = FrameGenMode.Adaptive, AdaptiveTargetFps = 90, PerformanceMode = false }), out _);
        var p = Profile(doc, 2);
        Assert.Equal("ADAPTIVE", p.Mode);
        Assert.Equal(90, p.TargetFps);
        Assert.Equal("BALANCED", p.Size);
    }

    [Fact]
    public void Off_keeps_the_profile_and_its_tuning_but_turns_it_off()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { Multiplier = 4 }), out _);
        LsProfileSync.Sync(doc, Dota(On with { Multiplier = 4, State = FrameGenState.Off }), out var changed);
        Assert.True(changed);
        var p = Profile(doc, 2);
        Assert.False(p.AutoScale);
        Assert.Equal("Off", p.FrameGeneration);
        Assert.Equal(4, p.Multiplier);
    }

    [Fact]
    public void Off_without_a_profile_writes_nothing()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, Dota(FrameGenSettings.Defaults), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.Unchanged, r.Outcome);
        Assert.Equal(2, LsSettingsReader.Snapshot(doc).Profiles.Count);
    }

    [Fact]
    public void Follow_writes_nothing_and_names_the_players_profile()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, Dota(new FrameGenSettings { State = FrameGenState.FollowLsProfile, LsProfileKey = "My own profile" }), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.FollowingLsProfile, r.Outcome);
        Assert.Equal("My own profile", r.ProfileTitle);
    }

    [Fact]
    public void A_players_profile_for_the_same_exe_is_a_conflict_and_nothing_is_written()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, new FrameGenTarget("steam:1", "My Game", "MyGame.EXE", On), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.Conflict, r.Outcome);
        Assert.Equal("My own profile", r.ProfileTitle);
    }

    [Fact]
    public void On_with_an_unknown_exe_applies_from_the_next_launch()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, Dota(On, exe: null), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.ExeUnknown, r.Outcome);
    }

    [Fact]
    public void A_new_exe_or_a_renamed_game_updates_the_same_profile()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On), out _);
        LsProfileSync.Sync(doc, new FrameGenTarget("steam:570", "Dota 2 Reborn", "dota2_vk.exe", On), out var changed);
        Assert.True(changed);
        var all = LsSettingsReader.Snapshot(doc).Profiles;
        Assert.Equal(3, all.Count);
        Assert.Equal("GameAtlas · Dota 2 Reborn", all[2].Title);
        Assert.Equal("dota2_vk.exe", all[2].Filter);
    }

    [Fact]
    public void Without_the_marker_the_profile_is_found_by_the_title_game_atlas_gave_it()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On), out _);
        // LS dropped the unknown attribute on its own save (#130 checks whether it does).
        doc.Root!.Element("GameProfiles")!.Elements("Profile").Last().Attribute(LsSettingsReader.AtlasIdAttribute)!.Remove();
        LsProfileSync.Sync(doc, new FrameGenTarget("steam:570", "Dota 2 (renamed)", "dota2.exe", On with { Multiplier = 3 }, KnownTitle: "GameAtlas · Dota 2"), out _);
        var all = LsSettingsReader.Snapshot(doc).Profiles;
        Assert.Equal(3, all.Count);
        Assert.Equal(3, all[2].Multiplier);
    }

    [Fact]
    public void Removed_games_lose_their_profile_and_the_players_profiles_stay()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On), out _);
        LsProfileSync.Sync(doc, new FrameGenTarget("steam:730", "Counter-Strike 2", "cs2.exe", On), out _);
        var removed = LsProfileSync.RemoveGames(doc, new HashSet<string> { "steam:730" }, new Dictionary<string, string>());
        Assert.Equal(1, removed);
        var titles = LsSettingsReader.Snapshot(doc).Profiles.Select(p => p.Title).ToList();
        Assert.Equal(["Default", "My own profile", "GameAtlas · Counter-Strike 2"], titles);
    }

    [Fact]
    public void Legacy_profiles_are_removed_once()
    {
        var doc = Doc();
        var list = doc.Root!.Element("GameProfiles")!;
        var old = new XElement(list.Elements("Profile").Last());
        old.Element("Title")!.Value = "GameAtlas: Hades";
        list.Add(old);
        Assert.Equal(1, LsProfileSync.RemoveLegacy(doc));
        Assert.Equal(0, LsProfileSync.RemoveLegacy(doc));
        Assert.Equal(2, LsSettingsReader.Snapshot(doc).Profiles.Count);
    }

    [Fact]
    public void Out_of_range_values_are_brought_back_in_range()
    {
        var n = new FrameGenSettings { Multiplier = 7, AdaptiveTargetFps = 61, FlowScale = 12, AutoScaleDelay = 99 }.Normalized();
        Assert.Equal(2, n.Multiplier);
        Assert.Equal(60, n.AdaptiveTargetFps);
        Assert.Equal(25, n.FlowScale);
        Assert.Equal(15, n.AutoScaleDelay);
    }

    [Theory]
    [InlineData(FrameGenState.Off, FrameGenMode.Fixed, "Off")]
    [InlineData(FrameGenState.On, FrameGenMode.Fixed, "On · 2x")]
    [InlineData(FrameGenState.On, FrameGenMode.Adaptive, "On · Adaptive 60")]
    [InlineData(FrameGenState.FollowLsProfile, FrameGenMode.Fixed, "Your LS profile")]
    [InlineData(FrameGenState.NotRecommended, FrameGenMode.Fixed, "Not recommended")]
    public void Row_value(FrameGenState state, FrameGenMode mode, string expected) =>
        Assert.Equal(expected, new FrameGenSettings { State = state, Mode = mode }.Summary);

    [Fact]
    public void Reset_keeps_the_state_and_the_anti_cheat_choice()
    {
        var fg = new FrameGenSettings { State = FrameGenState.On, Multiplier = 4, FlowScale = 50, AntiCheat = AntiCheatSetting.No }.ResetTuning();
        Assert.Equal(FrameGenState.On, fg.State);
        Assert.Equal(2, fg.Multiplier);
        Assert.Equal(100, fg.FlowScale);
        Assert.Equal(AntiCheatSetting.No, fg.AntiCheat);
    }

    [Fact]
    public async Task The_writer_writes_a_sync_and_keeps_everything_else_byte_for_byte()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "Settings.xml");
        File.WriteAllText(path, LsSettingsReaderTests.FixtureText());
        var writer = new LsSettingsWriter(path, Path.Combine(dir.Path, "backups"), () => LsSettingsReaderTests.Tested, new FakeLs());
        var result = await writer.ApplyAsync(doc => { LsProfileSync.Sync(doc, Dota(On), out var c); return c; });
        Assert.Equal(LsWriteResult.Applied, result);
        var text = File.ReadAllText(path);
        var original = LsSettingsReaderTests.FixtureText();
        var end = original.IndexOf("  </GameProfiles>", StringComparison.Ordinal);
        Assert.StartsWith(original[..original.IndexOf("<Settings", StringComparison.Ordinal)], text);
        Assert.Contains("<Title>GameAtlas · Dota 2</Title>", text);
        Assert.EndsWith(original[end..], text);
    }
}

/// <summary>#135: anti-cheat in the game's folder.</summary>
public class AntiCheatTests
{
    [Theory]
    [InlineData("EasyAntiCheat", true, "Easy Anti-Cheat")]
    [InlineData("BattlEye", true, "BattlEye")]
    [InlineData("BEService_x64.exe", false, "BattlEye")]
    [InlineData("mhyprot3.sys", false, "mhyprot")]
    public void Finds_known_anti_cheat(string name, bool folder, string expected)
    {
        using var dir = new TempDir();
        var bin = Directory.CreateDirectory(Path.Combine(dir.Path, "Game", "Binaries")).FullName;
        if (folder) Directory.CreateDirectory(Path.Combine(bin, name));
        else File.WriteAllText(Path.Combine(bin, name), "");
        Assert.Equal(expected, AntiCheat.Detect(dir.Path));
    }

    [Fact]
    public void Nothing_found_in_a_plain_game_or_a_missing_folder()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "game.exe"), "");
        Assert.Null(AntiCheat.Detect(dir.Path));
        Assert.Null(AntiCheat.Detect(Path.Combine(dir.Path, "nope")));
    }

    [Theory]
    [InlineData(AntiCheatSetting.Auto, "BattlEye", true)]
    [InlineData(AntiCheatSetting.Auto, null, false)]
    [InlineData(AntiCheatSetting.No, "BattlEye", false)]
    [InlineData(AntiCheatSetting.Yes, null, true)]
    public void The_players_choice_wins(AntiCheatSetting setting, string? detected, bool expected) =>
        Assert.Equal(expected, AntiCheat.Uses(setting, detected));

    [Fact]
    public void A_game_with_anti_cheat_starts_as_not_recommended() =>
        Assert.Equal(FrameGenState.NotRecommended, FrameGenSettings.DefaultFor(antiCheat: true).State);
}

/// <summary>#123: the scheduled task and the availability states.</summary>
public class LsTaskTests
{
    private const string Exe = @"C:\Steam\steamapps\common\Lossless Scaling\LosslessScaling.exe";

    [Fact]
    public void Task_runs_the_hidden_start_script_elevated_on_demand_only()
    {
        var xml = LsTask.Xml(Exe, "S-1-5-21-1");
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Null(doc.Root!.Element(ns + "Triggers"));
        Assert.Equal("HighestAvailable", (string?)doc.Descendants(ns + "RunLevel").Single());
        Assert.Equal("IgnoreNew", (string?)doc.Descendants(ns + "MultipleInstancesPolicy").Single());
        Assert.Equal("PT0S", (string?)doc.Descendants(ns + "ExecutionTimeLimit").Single());
        Assert.Equal("conhost.exe", (string?)doc.Descendants(ns + "Command").Single());
        var args = (string)doc.Descendants(ns + "Arguments").Single();
        Assert.StartsWith("--headless powershell.exe ", args);
        var script = Encoding.Unicode.GetString(Convert.FromBase64String(args[(args.LastIndexOf(' ') + 1)..]));
        Assert.Equal(LsTask.Script(Exe), script);
        Assert.Contains($"$ls = '{Exe}'", script);
        Assert.Contains("Stop-Process -Force", script);
        Assert.Contains("ShowWindowAsync($h, 6)", script);
        Assert.Contains("SetForegroundWindow($last)", script);
        Assert.DoesNotContain("$before", script);
        Assert.Equal(Exe, LsTask.ExeOf(xml));
        Assert.True(LsTask.IsCurrent(xml));
        Assert.Equal(@"\GameAtlas\LosslessScaling", (string?)doc.Descendants(ns + "URI").Single());
    }

    [Fact]
    public void The_script_quotes_a_path_with_an_apostrophe()
    {
        Assert.Contains("$ls = 'D:\\Games''s\\LosslessScaling.exe'", LsTask.Script(@"D:\Games's\LosslessScaling.exe"));
    }

    /// <summary>#241: the script knows the focus file (quoted), reads only a number from it, and waits for Game Bar.</summary>
    [Fact]
    public void The_script_hands_the_front_to_the_game_named_in_the_focus_file()
    {
        var script = LsTask.Script(Exe, @"C:\Users\O'Neil\LocalState\ls-focus.txt");
        Assert.Contains("$focusFile = 'C:\\Users\\O''Neil\\LocalState\\ls-focus.txt'", script);
        Assert.Contains("[long]::TryParse(", script);
        Assert.Contains("-notlike 'GameBar*'", script);
        Assert.DoesNotContain("Invoke-Expression", script);
        Assert.Contains("$focusFile = ''", LsTask.Script(Exe)); // no file: the setup-3 behaviour
        Assert.Equal(4, LsTask.SetupVersion);
        Assert.Equal("ls-focus.txt", LsTask.FocusFileName);
    }

    [Fact]
    public void A_missing_task_one_for_an_old_path_or_a_setup_1_task_needs_repair()
    {
        Assert.True(LsTask.NeedsRepair(null, Exe));
        Assert.True(LsTask.NeedsRepair("not xml", Exe));
        Assert.True(LsTask.NeedsRepair(LsTask.Xml(@"D:\Old\LosslessScaling.exe", null), Exe));
        Assert.False(LsTask.NeedsRepair(LsTask.Xml(Exe, null), Exe));
        // Setup 1 ran LS itself: Windows wouldn't let Game Atlas hide its window, so it's set up again (once).
        var setup1 = $"<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions><Exec><Command>\"{Exe}\"</Command></Exec></Actions></Task>";
        Assert.Equal(Exe, LsTask.ExeOf(setup1));
        Assert.True(LsTask.NeedsRepair(setup1, Exe));
        // Setup 2 handed the front back to the window in front at Play (Game Atlas): no version, set up again (once).
        var setup2 = LsTask.Xml(Exe, null).Replace($"<Version>{LsTask.SetupVersion}.0</Version>", "");
        Assert.True(LsTask.NeedsRepair(setup2, Exe));
    }

    private static LsInstall Install(string version) => new(Exe, Version.Parse(version), "1", @"C:\x\Settings.xml", true);

    [Fact]
    public void Availability_follows_install_setup_and_version()
    {
        const int V = LsTask.SetupVersion;
        // Setup 1 (LS run directly) is set up again once.
        Assert.Equal(LsAvailability.SetupNeeded, LsStatus.Compute(Install("3.2.2.0"), null, 1, true).Availability);
        Assert.Equal(LsAvailability.NotInstalled, LsStatus.Compute(null, null, V, true).Availability);
        Assert.Equal(LsAvailability.SetupNeeded, LsStatus.Compute(Install("3.2.2.0"), null, 0, true).Availability);
        Assert.Equal(LsAvailability.SetupNeeded, LsStatus.Compute(Install("3.2.2.0"), null, V, taskOk: false).Availability);
        Assert.Equal(LsAvailability.UnsupportedVersion, LsStatus.Compute(Install("3.3.0.0"), null, V, true).Availability);
        Assert.Equal(LsAvailability.Ready, LsStatus.Compute(Install("3.3.0.0"), null, V, true, allowUntested: true).Availability);
        var ready = LsStatus.Compute(Install("3.2.2.0"), LsSettingsReader.Parse(LsSettingsReaderTests.FixtureText(), LsSettingsReaderTests.Tested), V, true);
        Assert.Equal(LsAvailability.Ready, ready.Availability);
        Assert.True(ready.ShowsRow);
        Assert.True(ready.CanWrite);
        var corrupt = LsStatus.Compute(Install("3.2.2.0"), LsSettingsReader.Parse("<Sett", LsSettingsReaderTests.Tested), V, true);
        Assert.True(corrupt.Corrupt);
        Assert.False(corrupt.ShowsRow);
    }
}
