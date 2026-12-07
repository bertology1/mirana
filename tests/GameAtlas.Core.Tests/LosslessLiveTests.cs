using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#111 Lossless Scaling runs silently in the background; #112 its shortcut, toggled while a game runs.</summary>
public class LosslessLiveTests
{
    [Fact]
    public void TrayOptionsAreTurnedOnOnce()
    {
        var file = LsSettingsFile.Parse("<Settings><MinimizeToTray>false</MinimizeToTray><GameProfiles /></Settings>");
        Assert.True(file.EnsureRunsInBackground());
        Assert.Contains("<MinimizeToTray>true</MinimizeToTray>", file.ToString());
        Assert.Contains("<CloseToTray>true</CloseToTray>", file.ToString());
        Assert.False(file.EnsureRunsInBackground()); // already set: nothing to write
    }

    [Fact]
    public void HotkeyDefaultsToCtrlAltS()
    {
        var file = LsSettingsFile.Parse("<Settings><GameProfiles /></Settings>");
        Assert.Equal(LsHotkey.Default, file.Hotkey);
        Assert.Equal("Ctrl+Alt+S", file.Hotkey.Display);
        Assert.Equal((ushort)0x53, file.Hotkey.Key);
    }

    [Theory]
    [InlineData("S", "Control, Alt", 0x53, "Ctrl+Alt+S")]
    [InlineData("F10", "Shift", 0x79, "Shift+F10")]
    [InlineData("D5", "Control", 0x35, "Ctrl+5")]
    [InlineData("Home", "", 0x24, "Home")]
    [InlineData("NumPad3", "Alt", 0x63, "Alt+NumPad3")]
    public void ReadsTheShortcutLsUses(string key, string mods, int vk, string display)
    {
        var file = LsSettingsFile.Parse($"<Settings><Hotkey>{key}</Hotkey><HotkeyModifierKeys>{mods}</HotkeyModifierKeys></Settings>");
        Assert.Equal((ushort)vk, file.Hotkey.Key);
        Assert.Equal(display, file.Hotkey.Display);
    }

    [Fact]
    public void UnknownKeyFallsBackToTheDefault() => Assert.Equal(LsHotkey.Default, LsHotkey.Parse("Bogus", "Control"));

    [Fact]
    public void ModifiersMapToVirtualKeys() =>
        Assert.Equal(new ushort[] { LsHotkey.VkControl, LsHotkey.VkAlt }, LsHotkey.Parse("S", "Control, Alt").Modifiers);

    [Fact]
    public void ChangesMadeMidGameWaitUntilYoureBack()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "Settings.xml");
        File.WriteAllText(path, "<Settings><GameProfiles /></Settings>");
        var ls = new LosslessScalingService(new FakeRegistry(), path, Path.Combine(t.Path, "NoSteam"));
        var game = new Game { Id = "steam:1", Store = StoreId.Steam, StoreGameId = "1", Title = "Test", InstallDir = t.Path, Launch = new UriLaunch("x:") };
        var settings = new LosslessSettings().WithGame(game.Id, new LsOptions { Enabled = true });
        var env = new LsEnvironment(26100, false, 120, 1080);

        Assert.True(ls.ApplyProfile(game, settings, env, gameRunning: true)); // "applies next time you play"
        Assert.Equal("<Settings><GameProfiles /></Settings>", File.ReadAllText(path)); // untouched mid-game
    }

    [Fact]
    public void ToggleButtonsDefaultToViewAndRb()
    {
        var s = new LosslessSettings();
        Assert.Equal("View+RB", s.ToggleButtons);
        Assert.Contains("", LosslessSettings.ToggleChoices); // off is a choice
        Assert.False(s.AnyGameUses);
        Assert.True(s.WithGame("steam:1", new LsOptions { Enabled = true }).AnyGameUses);
    }
}
