using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#202/#203: On/Off is LS's Scale hotkey (a toggle), so it works without a write and when the rest is read-only.</summary>
public class WidgetOnOffTests
{
    private static readonly FrameGenSettings On2 = FrameGenSettings.DefaultFor(false) with { State = FrameGenState.On, Multiplier = 2 };

    [Fact]
    public void Off_and_back_on_need_no_write_when_LS_already_has_the_profile()
    {
        Assert.True(WidgetModel.OnlyOnOff(On2, On2 with { State = FrameGenState.Off }));
        Assert.True(WidgetModel.OnlyOnOff(On2, On2));
    }

    [Fact]
    public void On_needs_a_write_when_LS_has_frame_generation_off_or_unknown()
    {
        var off = On2 with { State = FrameGenState.Off };
        Assert.False(WidgetModel.OnlyOnOff(off, On2));
        Assert.False(WidgetModel.OnlyOnOff(null, On2));
        Assert.False(WidgetModel.OnlyOnOff(null, off));
    }

    [Fact]
    public void Any_other_change_needs_a_write()
    {
        Assert.False(WidgetModel.OnlyOnOff(On2, On2 with { Multiplier = 3 }));
        Assert.False(WidgetModel.OnlyOnOff(On2, On2 with { State = FrameGenState.Off, PerformanceMode = !On2.PerformanceMode }));
    }

    [Fact]
    public void Read_only_widget_still_switches_frame_generation()
    {
        var m = new WidgetModel("Tidewright", On2, antiCheat: false, readOnly: true);
        Assert.False(m.Rows.First(r => r.Id == WidgetModel.FrameGenId).ReadOnly);
        Assert.True(m.Rows.Where(r => r.Id == WidgetModel.MultiplierId).All(r => r.ReadOnly));
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.FrameGenId));
        Assert.False(m.Current.IsOn);
        Assert.True(m.Adjust(WidgetModel.FrameGenId, +1));
        Assert.True(m.Current.IsOn);
        Assert.False(m.Adjust(WidgetModel.MultiplierId, +1));
        Assert.Equal(WidgetPress.None, m.Press(WidgetModel.PerformanceId));
    }

    [Fact]
    public void A_and_left_right_both_switch_frame_generation()
    {
        var m = new WidgetModel("Tidewright", On2, antiCheat: false);
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.FrameGenId));
        Assert.False(m.Current.IsOn);
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.FrameGenId));
        Assert.True(m.Current.IsOn);
        Assert.True(m.Adjust(WidgetModel.FrameGenId, -1));
        Assert.False(m.Current.IsOn);
    }
}
