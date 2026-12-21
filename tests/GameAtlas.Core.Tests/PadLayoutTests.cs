using GameAtlas.Core.Input;

namespace GameAtlas.Core.Tests;

public class PadLayoutTests
{
    private static bool[] Buttons(params int[] down)
    {
        var b = new bool[14];
        foreach (var i in down) b[i] = true;
        return b;
    }

    private static readonly double[] Rest = [0.5, 0.5, 0.5, 0, 0, 0.5];

    [Theory]
    [InlineData(0x0CE6)] // DualSense
    [InlineData(0x0DF2)] // DualSense Edge
    [InlineData(0x09CC)] // DualShock 4
    [InlineData(0x05C4)]
    [InlineData(0x0BA0)]
    public void SonyPadsUseThePlayStationLayout(int product)
    {
        Assert.Same(PadLayouts.PlayStation, PadLayouts.For(PadLayouts.Sony, (ushort)product));
    }

    [Fact]
    public void UnknownPadsHaveNoLayoutAndXboxGlyphs()
    {
        Assert.Null(PadLayouts.For(0x2DC8, 0x6001)); // 8BitDo
        Assert.Null(PadLayouts.For(PadLayouts.Sony, 0x1234));
        Assert.Equal(PadFamily.Xbox, PadLayouts.FamilyOf(0x2DC8));
        Assert.Equal(PadFamily.PlayStation, PadLayouts.FamilyOf(PadLayouts.Sony));
        Assert.Equal(PadFamily.Switch, PadLayouts.FamilyOf(PadLayouts.Nintendo));
        Assert.Same(PadLayouts.SwitchPro, PadLayouts.For(PadLayouts.Nintendo, PadLayouts.SwitchProProduct));
    }

    [Fact]
    public void PlayStationButtonsMapByPosition()
    {
        var l = PadLayouts.PlayStation;
        Assert.Equal([PadControl.A], l.Read(Buttons(1), [0], Rest).Pressed); // Cross confirms
        Assert.Equal([PadControl.B], l.Read(Buttons(2), [0], Rest).Pressed); // Circle goes back
        Assert.Equal([PadControl.X], l.Read(Buttons(0), [0], Rest).Pressed); // Square
        Assert.Equal([PadControl.Y], l.Read(Buttons(3), [0], Rest).Pressed); // Triangle
        Assert.Equal(new HashSet<PadControl> { PadControl.LB, PadControl.RB, PadControl.LT, PadControl.RT },
            l.Read(Buttons(4, 5, 6, 7), [0], Rest).Pressed);
        Assert.Equal(new HashSet<PadControl> { PadControl.View, PadControl.Menu }, l.Read(Buttons(8, 9), [0], Rest).Pressed);
        Assert.False(l.Read(Buttons(10, 11, 12, 13), [0], Rest).AnyButton); // L3, R3, PS, touchpad do nothing
    }

    [Fact]
    public void TheDPadIsTheHatSwitch()
    {
        var l = PadLayouts.PlayStation;
        Assert.Equal([PadControl.Up], l.Read(Buttons(), [1], Rest).Pressed);
        Assert.Equal(new HashSet<PadControl> { PadControl.Down, PadControl.Right }, l.Read(Buttons(), [4], Rest).Pressed);
        Assert.Equal([PadControl.Left], l.Read(Buttons(), [7], Rest).Pressed);
        Assert.Empty(l.Read(Buttons(), [0], Rest).Pressed);
        Assert.Empty(l.Read(Buttons(), [], Rest).Pressed); // no switch at all
    }

    [Fact]
    public void SticksReadUpAsPositive()
    {
        var r = PadLayouts.PlayStation.Read(Buttons(), [0], [0.5, 0.0, 1.0, 0, 0, 1.0]);
        Assert.Equal(0, r.LeftX);
        Assert.Equal(1, r.LeftY); // top
        Assert.Equal(1, r.RightX);
        Assert.Equal(-1, r.RightY); // bottom
        var rest = PadLayouts.PlayStation.Read(Buttons(), [0], Rest);
        Assert.Equal(0, rest.LeftX);
        Assert.Equal(0, rest.RightY);
    }

    [Fact]
    public void MissingAxesAndButtonsReadAsRest()
    {
        var r = PadLayouts.PlayStation.Read([false], [], [0.5]);
        Assert.Empty(r.Pressed);
        Assert.Equal(0, r.RightY);
    }

    [Fact]
    public void SwitchBottomButtonConfirms()
    {
        var r = PadLayouts.SwitchPro.Read(Buttons(0), [0], [0.5, 0.5, 0.5, 0.5]);
        Assert.Equal([PadControl.A], r.Pressed);
        Assert.Equal("B", PadGlyphs.Label(PadFamily.Switch, "A"));
        Assert.Equal("A", PadGlyphs.Label(PadFamily.Switch, "B"));
    }

    [Theory]
    [InlineData("A", "Cross")]
    [InlineData("B", "Circle")]
    [InlineData("X", "Square")]
    [InlineData("Y", "Triangle")]
    [InlineData("LB", "L1")]
    [InlineData("RB", "R1")]
    [InlineData("LT", "L2")]
    [InlineData("RT", "R2")]
    [InlineData("⧉", "Create")]
    [InlineData("☰", "Options")]
    public void PlayStationNames(string button, string name)
    {
        Assert.Equal(name, PadGlyphs.Label(PadFamily.PlayStation, button));
        Assert.Equal(name, PadGlyphs.Spoken(PadFamily.PlayStation, button));
    }

    [Fact]
    public void XboxKeepsItsNames()
    {
        foreach (var b in new[] { "A", "B", "X", "Y", "LB", "RB", "LT", "RT" })
            Assert.Equal(b, PadGlyphs.Label(PadFamily.Xbox, b));
        Assert.Equal("View", PadGlyphs.Spoken(PadFamily.Xbox, "⧉"));
        Assert.Equal("Minus", PadGlyphs.Spoken(PadFamily.Switch, "⧉"));
        Assert.Equal("ZL", PadGlyphs.Label(PadFamily.Switch, "LT"));
        Assert.Equal("Left or right", PadGlyphs.Spoken(PadFamily.PlayStation, "◀▶"));
    }

    [Fact]
    public void DescribeNamesTheControllerOrItsIds()
    {
        Assert.Equal("DualSense Wireless Controller (PlayStation)", PadLayouts.Describe("DualSense Wireless Controller", 0x054C, 0x0CE6, true));
        Assert.Equal("Controller (vendor 2DC8, product 6001): not supported yet", PadLayouts.Describe(null, 0x2DC8, 0x6001, false));
    }
}
