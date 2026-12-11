using GameAtlas.Core.Input;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#292/#293: keyboard and mouse names, and the glyph set following the input in use.</summary>
public class InputModeTests
{
    [Theory]
    [InlineData("A", "Enter")]
    [InlineData("B", "Esc")]
    [InlineData("X", "F")]
    [InlineData("Y", "Ctrl+F")]
    [InlineData("LB", "Q")]
    [InlineData("RB", "E")]
    [InlineData("LT", "Z")]
    [InlineData("RT", "C")]
    [InlineData("⧉", "`")]
    public void Keys(string button, string key) => Assert.Equal(key, KeyboardGlyphs.Key(button));

    [Fact]
    public void Mouse_buttons_only_for_play_and_game_options()
    {
        Assert.Equal(MouseButton.Left, KeyboardGlyphs.Mouse("A"));
        Assert.Equal(MouseButton.Right, KeyboardGlyphs.Mouse("X"));
        Assert.Equal(MouseButton.None, KeyboardGlyphs.Mouse("Y"));
        Assert.Equal("Enter or left click", KeyboardGlyphs.Spoken("A"));
        Assert.Equal("Control F", KeyboardGlyphs.Spoken("Y"));
    }

    [Fact]
    public void Starts_with_the_controller_only_when_one_is_connected()
    {
        Assert.Equal(InputMode.Controller, InputModeTracker.AtStart(true));
        Assert.Equal(InputMode.KeyboardMouse, InputModeTracker.AtStart(false));
    }

    [Fact]
    public void Key_and_button_switch()
    {
        var t = new InputModeTracker(InputMode.Controller);
        var changes = new List<InputMode>();
        t.Changed += changes.Add;
        t.Key();
        t.Click(); // keyboard to mouse: no change
        t.Wheel();
        t.Button();
        Assert.Equal([InputMode.KeyboardMouse, InputMode.Controller], changes);
    }

    [Fact]
    public void Stick_drift_and_mouse_jitter_never_switch()
    {
        var t = new InputModeTracker(InputMode.KeyboardMouse);
        t.Stick(0.3, -0.2, 0.55);
        Assert.Equal(InputMode.KeyboardMouse, t.Mode);
        t.Stick(0.8, 0, 0.55);
        Assert.Equal(InputMode.Controller, t.Mode);

        Assert.False(t.MouseAt(100, 100)); // the starting point
        Assert.False(t.MouseAt(104, 103)); // 5 px
        Assert.Equal(InputMode.Controller, t.Mode);
        Assert.True(t.MouseAt(107, 100)); // 7 px
        Assert.Equal(InputMode.KeyboardMouse, t.Mode);
    }

    [Fact]
    public void Pinned_tracker_keeps_its_set()
    {
        var t = new GameAtlas.Core.Input.InputModeTracker(GameAtlas.Core.Input.InputMode.Controller) { Pinned = true };
        t.Key();
        t.Click();
        Assert.Equal(GameAtlas.Core.Input.InputMode.Controller, t.Mode);
    }
}
