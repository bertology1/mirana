using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#214: the widget's helper changes only its own fields, on the file as it is when it saves.</summary>
public class SettingsUpdateTests
{
    [Fact]
    public async Task Broker_save_keeps_in_game_controls_that_the_app_turned_on_after_the_broker_read()
    {
        using var dir = new TempDir();
        var file = System.IO.Path.Combine(dir.Path, "settings.json");
        var app = new SettingsStore(file);
        var broker = new SettingsStore(file);
        await app.SaveAsync(new GameAtlasSettings());
        _ = await broker.LoadAsync(); // the widget opened: the broker holds the old copy
        await app.SaveAsync(await app.LoadAsync() with { InGameControlsEnabled = true, InGameControlsAsked = true });

        await broker.UpdateAsync(s => s with
        {
            FrameGenByGame = new Dictionary<string, FrameGenSettings>(s.FrameGenByGame) { ["g1"] = FrameGenSettings.Defaults },
        });

        var after = await new SettingsStore(file).LoadAsync();
        Assert.True(after.InGameControlsEnabled);
        Assert.True(after.InGameControlsAsked);
        Assert.True(after.FrameGenByGame.ContainsKey("g1"));
    }

    [Fact]
    public async Task Unreadable_file_is_not_saved_over()
    {
        using var dir = new TempDir();
        var file = dir.Write("settings.json", "{ \"inGameControlsEnabled\": tr");
        var notes = new List<string>();
        var store = new SettingsStore(file) { Log = notes.Add };
        await Assert.ThrowsAsync<InvalidDataException>(() => store.UpdateAsync(s => s with { WidgetTipShown = true }));
        Assert.Equal("{ \"inGameControlsEnabled\": tr", File.ReadAllText(file));
        Assert.Single(notes);
    }

    [Fact]
    public void The_choice_is_kept_beside_the_marker()
    {
        using var dir = new TempDir();
        Assert.Null(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
        OnceMarker.SetChoice(dir.Path, OnceMarker.InGameControls, true);
        Assert.True(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
        OnceMarker.SetChoice(dir.Path, OnceMarker.InGameControls, false);
        Assert.False(OnceMarker.Choice(dir.Path, OnceMarker.InGameControls));
    }
}
