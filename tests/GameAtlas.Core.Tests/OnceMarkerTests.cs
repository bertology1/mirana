using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#211: the in-game controls card and the LS setup offer show once per install, whatever happens to settings.json.</summary>
public class OnceMarkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fresh_install_shows_the_card()
    {
        using var dir = new TempDir();
        var (show, restore, why) = OnceMarker.Decide(false, OnceMarker.ShownAt(dir.Path, OnceMarker.InGameControls));
        Assert.True(show);
        Assert.False(restore);
        Assert.Equal("never shown on this install", why);
    }

    [Fact]
    public void Answered_card_stays_answered_after_a_restart()
    {
        using var dir = new TempDir();
        Assert.True(OnceMarker.Set(dir.Path, OnceMarker.InGameControls, Now));
        // A new run: the settings file says asked, and so does the marker.
        var (show, restore, _) = OnceMarker.Decide(true, OnceMarker.ShownAt(dir.Path, OnceMarker.InGameControls));
        Assert.False(show);
        Assert.False(restore);
    }

    [Fact]
    public void Settings_file_that_lost_the_answer_is_put_back_and_the_card_stays_hidden()
    {
        using var dir = new TempDir();
        OnceMarker.Set(dir.Path, OnceMarker.InGameControls, Now);
        var (show, restore, why) = OnceMarker.Decide(false, OnceMarker.ShownAt(dir.Path, OnceMarker.InGameControls));
        Assert.False(show);
        Assert.True(restore);
        Assert.Contains("2026-12-09", why);
    }

    [Fact]
    public void Answer_from_a_build_without_the_marker_still_counts()
    {
        var (show, restore, _) = OnceMarker.Decide(true, null);
        Assert.False(show);
        Assert.False(restore);
    }

    [Fact]
    public void Set_keeps_the_first_time()
    {
        using var dir = new TempDir();
        OnceMarker.Set(dir.Path, OnceMarker.LsSetup, Now);
        OnceMarker.Set(dir.Path, OnceMarker.LsSetup, Now.AddDays(3));
        Assert.Equal(Now, OnceMarker.ShownAt(dir.Path, OnceMarker.LsSetup));
        Assert.False(OnceMarker.Has(dir.Path, OnceMarker.InGameControls)); // markers are separate
    }

    [Fact]
    public async Task Marker_survives_an_older_settings_copy_saved_over_the_answer()
    {
        using var dir = new TempDir();
        var file = System.IO.Path.Combine(dir.Path, "settings.json");
        var app = new SettingsStore(file);
        var stale = await new SettingsStore(file).LoadAsync(); // another process read it before the answer
        await app.SaveAsync(await app.LoadAsync() with { InGameControlsAsked = true });
        OnceMarker.Set(dir.Path, OnceMarker.InGameControls, Now);
        await new SettingsStore(file).SaveAsync(stale with { WidgetTipShown = true }); // and saved its old copy back

        var next = await new SettingsStore(file).LoadAsync(); // the next start
        Assert.False(next.InGameControlsAsked);
        var (show, restore, _) = OnceMarker.Decide(next.InGameControlsAsked, OnceMarker.ShownAt(dir.Path, OnceMarker.InGameControls));
        Assert.False(show);
        Assert.True(restore);
    }

    [Fact]
    public async Task Unreadable_settings_are_kept_and_logged()
    {
        using var dir = new TempDir();
        var file = dir.Write("settings.json", "{ \"inGameControlsAsked\": tru");
        var notes = new List<string>();
        var loaded = await new SettingsStore(file) { Log = notes.Add }.LoadAsync();
        Assert.False(loaded.InGameControlsAsked);
        Assert.Single(notes);
        Assert.True(File.Exists(file + ".unreadable"));
    }
}

/// <summary>#302: Square artwork on Home survives a settings file that lost it.</summary>
public class SquareTilesRestoreTests
{
    [Theory]
    [InlineData(false, true, true, true)]   // the file lost "on": back to square
    [InlineData(true, false, false, true)]  // the file lost "off": back to posters
    [InlineData(true, true, true, false)]
    [InlineData(false, false, false, false)]
    public void The_marker_wins_when_the_settings_file_disagrees(bool inSettings, bool choice, bool square, bool restored)
    {
        Assert.Equal((square, restored), OnceMarker.SquareTilesAtStart(inSettings, choice));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void No_marker_keeps_the_settings_file(bool inSettings)
    {
        Assert.Equal((inSettings, false), OnceMarker.SquareTilesAtStart(inSettings, null));
    }

    [Fact]
    public async Task On_is_kept_through_a_save_and_a_fresh_load()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ga-302-" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = Path.Combine(dir, "settings.json");
            var s = new GameAtlasSettings();
            await new SettingsStore(file).SaveAsync(s with { Artwork = s.Artwork with { SquareTiles = true } });
            Assert.True((await new SettingsStore(file).LoadAsync()).Artwork.SquareTiles);
            Assert.True(OnceMarker.SetChoice(dir, OnceMarker.SquareTiles, true));
            Assert.True(OnceMarker.Choice(dir, OnceMarker.SquareTiles));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
