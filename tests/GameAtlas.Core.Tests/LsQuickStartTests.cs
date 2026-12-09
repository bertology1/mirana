using System.Xml.Linq;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#251: frame generation starts sooner after the game is in front.</summary>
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
}
