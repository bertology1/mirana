using System.Xml.Linq;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#251 faster scaling, #252 full-path filters for generic exe names, #253 manual setup on an untested LS.</summary>
public class LsQuickStartTests
{
    private static XDocument Doc() => XDocument.Parse(LsSettingsReaderTests.FixtureText(), LoadOptions.PreserveWhitespace);
    private static FrameGenSettings On => new() { State = FrameGenState.On };
    private static ResolvedExe Exe(string name, string? path) => new(name, path, null, DateTimeOffset.UnixEpoch, ExeSource.Launched);

    // ---- #251 ----

    [Fact]
    public void New_profiles_start_scaling_after_one_second()
    {
        Assert.Equal(1, FrameGenSettings.Defaults.AutoScaleDelay);
        var doc = Doc();
        LsProfileSync.Sync(doc, new FrameGenTarget("steam:570", "Dota 2", "dota2.exe", On), out _);
        Assert.Equal(1, LsSettingsReader.Snapshot(doc).Profiles[2].AutoScaleDelay);
    }

    [Fact]
    public void Games_on_the_old_five_second_default_move_once_and_are_queued_for_LS()
    {
        var s = new GameAtlasSettings
        {
            FrameGenByGame = new()
            {
                ["a"] = On with { AutoScaleDelay = 5 },
                ["b"] = On with { AutoScaleDelay = 8 },
            },
            LsPendingGames = ["b"],
        };
        var m = FrameGenSettings.LowerOldDelays(s);
        Assert.Equal(1, m.FrameGenByGame["a"].AutoScaleDelay);
        Assert.Equal(8, m.FrameGenByGame["b"].AutoScaleDelay);
        Assert.Equal(["b", "a"], m.LsPendingGames);
        Assert.True(m.LsDelayLowered);

        // Once only: a game the player then sets to 5 keeps it.
        var later = m with { FrameGenByGame = new() { ["a"] = On with { AutoScaleDelay = 5 } } };
        Assert.Equal(5, FrameGenSettings.LowerOldDelays(later).FrameGenByGame["a"].AutoScaleDelay);
    }

    [Fact]
    public async Task An_older_settings_file_is_moved_and_a_new_install_is_not()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        Assert.True((await new SettingsStore(file).LoadAsync()).LsDelayLowered);

        await File.WriteAllTextAsync(file, """{"frameGenByGame":{"steam:1":{"state":"On","autoScaleDelay":5}}}""");
        var loaded = await new SettingsStore(file).LoadAsync();
        Assert.Equal(1, loaded.FrameGenByGame["steam:1"].AutoScaleDelay);
        Assert.Contains("steam:1", loaded.LsPendingGames);
        Assert.True(loaded.LsDelayLowered);
    }

    [Fact]
    public void The_hotkey_fallback_waits_only_a_short_grace_after_LS_own_delay()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), LsHotkey.FallbackWait(1));
        Assert.Equal(TimeSpan.FromSeconds(1), LsHotkey.FallbackWait(0));
        Assert.Equal(TimeSpan.FromSeconds(4), LsHotkey.FallbackWait(1, lsRestarted: true));
    }

    [Fact]
    public void The_notice_is_never_longer_than_the_wait()
    {
        Assert.Equal("Frame generation starts in 2 seconds", LsHotkey.NoticeFor(TimeSpan.FromSeconds(2)));
        Assert.Equal("Frame generation starts in 1 second", LsHotkey.NoticeFor(TimeSpan.FromSeconds(1)));
        Assert.Equal(LsHotkey.NoticeText, LsHotkey.NoticeFor(TimeSpan.FromSeconds(12)));
        Assert.Equal(TimeSpan.FromSeconds(2), LsHotkey.LeadFor(TimeSpan.FromSeconds(2)));
        Assert.Equal(LsHotkey.NoticeLead, LsHotkey.LeadFor(TimeSpan.FromSeconds(9)));
    }

    // ---- #252 ----

    [Fact]
    public void A_unique_exe_name_is_the_filter_and_a_generic_or_shared_one_uses_the_full_path()
    {
        var exes = new Dictionary<string, ResolvedExe>
        {
            ["dota"] = Exe("dota2.exe", @"D:\Steam\dota 2 beta\game\bin\win64\dota2.exe"),
            ["indie"] = Exe("Game.exe", @"D:\Games\Indie\Game.exe"),
            ["a"] = Exe("Runner.exe", @"D:\Games\A\Runner.exe"),
            ["b"] = Exe("runner.exe", @"E:\Other\B\runner.exe"),
            ["nopath"] = Exe("launcher.exe", null),
        };
        Assert.Equal("dota2.exe", LsFilter.For("dota", exes));
        Assert.Equal(@"D:\Games\Indie\Game.exe", LsFilter.For("indie", exes));
        Assert.Equal(@"D:\Games\A\Runner.exe", LsFilter.For("a", exes));
        Assert.Equal(@"E:\Other\B\runner.exe", LsFilter.For("b", exes));
        Assert.Equal("launcher.exe", LsFilter.For("nopath", exes));
        Assert.Null(LsFilter.For("unknown", exes));
        Assert.True(LsFilter.IsGeneric("Hades-Win64-Shipping.exe"));
        Assert.False(LsFilter.IsGeneric("Hades.exe"));
    }

    [Fact]
    public void Two_games_running_game_exe_each_get_their_own_profile_keyed_by_path()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, new FrameGenTarget("gog:1", "First", @"D:\Games\First\game.exe", On with { Multiplier = 2 }), out _);
        LsProfileSync.Sync(doc, new FrameGenTarget("gog:2", "Second", @"D:\Games\Second\game.exe", On with { Multiplier = 3 }), out _);
        var profiles = LsSettingsReader.Snapshot(doc).Profiles;
        Assert.Equal(@"D:\Games\First\game.exe", profiles[2].Filter);
        Assert.Equal(@"D:\Games\Second\game.exe", profiles[3].Filter);
        Assert.Equal(3, profiles[3].Multiplier);

        // A moved game gets its new path at the next sync.
        LsProfileSync.Sync(doc, new FrameGenTarget("gog:1", "First", @"E:\Moved\First\game.exe", On with { Multiplier = 2 }), out var changed);
        Assert.True(changed);
        Assert.Equal(@"E:\Moved\First\game.exe", LsSettingsReader.Snapshot(doc).Profiles[2].Filter);
    }

    [Fact]
    public void A_path_entry_covers_only_its_own_game_and_a_bare_name_covers_every_path()
    {
        Assert.True(LsFilter.Covers(@"D:\Games\A\game.exe", @"d:\games\a\GAME.exe"));
        Assert.False(LsFilter.Covers(@"D:\Games\A\game.exe", @"D:\Games\B\game.exe"));
        Assert.True(LsFilter.Covers("game.exe", @"D:\Games\B\game.exe"));
        Assert.True(LsFilter.Covers(@"D:\Games\A\dota2.exe", "dota2.exe"));
        Assert.False(LsFilter.Covers("other.exe", @"D:\Games\B\game.exe"));
    }

    [Fact]
    public void A_players_bare_name_profile_still_wins_over_a_path_filter()
    {
        var doc = Doc();
        var r = LsProfileSync.Sync(doc, new FrameGenTarget("x:1", "Mine", @"C:\Games\Mine\MyGame.exe", On), out var changed);
        Assert.False(changed);
        Assert.Equal(FrameGenSyncOutcome.Conflict, r.Outcome);
    }

    // ---- #253 ----

    [Fact]
    public void The_manual_check_reads_the_players_profile_and_never_writes()
    {
        var doc = Doc();
        var before = doc.ToString();
        var snapshot = LsSettingsReader.Snapshot(doc);
        Assert.Equal(LsManualState.AutoOff, LsManualSetup.Check(snapshot, "mygame.exe").State);
        Assert.Equal(LsManualState.NotSetUp, LsManualSetup.Check(snapshot, "other.exe").State);
        Assert.Equal(LsManualState.ExeUnknown, LsManualSetup.Check(snapshot, null).State);
        Assert.Equal(LsManualState.Unreadable, LsManualSetup.Check(null, "mygame.exe").State);
        Assert.Equal(before, doc.ToString());

        var mine = doc.Root!.Element("GameProfiles")!.Elements("Profile").Single(p => (string?)p.Element("Title") == "My own profile");
        mine.Element("AutoScale")!.Value = "true";
        var (state, profile) = LsManualSetup.Check(LsSettingsReader.Snapshot(doc), @"C:\Games\Mine\MyGame.exe");
        Assert.Equal(LsManualState.Done, state);
        Assert.Equal("Lossless Scaling: Auto ✓ (profile 'My own profile')", LsManualSetup.Summary(state, profile));
        Assert.Equal("Auto ✓", LsManualSetup.Value(state));
    }

    [Fact]
    public void The_steps_name_the_exact_filter_and_the_values()
    {
        var steps = LsManualSetup.Steps(@"D:\Games\Indie\Game.exe", On with { Multiplier = 3 });
        Assert.Contains(steps, s => s.Contains(@"D:\Games\Indie\Game.exe") && s.Contains("full path"));
        Assert.Contains(steps, s => s.Contains("Auto scale"));
        Assert.Contains(steps, s => s.Contains("3x"));
        Assert.Contains(LsManualSetup.Steps("hades.exe", On), s => s.Contains("exe name: hades.exe"));
    }

    [Fact]
    public void The_widget_card_on_an_untested_version_points_to_the_steps_or_shows_auto()
    {
        var facts = new WidgetFacts(false, true, true, LsAvailability.UnsupportedVersion, false, "3.3.0.0", null, true,
            Manual: LsManualState.NotSetUp, Filter: "hades.exe");
        var m = WidgetStates.Resolve(facts);
        Assert.Equal(WidgetState.UnsupportedVersion, m.State);
        Assert.Contains("hades.exe", m.Text);
        Assert.Equal(WidgetAction.OpenGameAtlas, m.Action);
        Assert.True(m.ShowsControls);

        var done = WidgetStates.Resolve(facts with { Manual = LsManualState.Done, ManualProfile = "Hades" });
        Assert.Equal("Lossless Scaling: Auto ✓", done.Title);
        Assert.Equal(WidgetAction.None, done.Action);
    }
}
