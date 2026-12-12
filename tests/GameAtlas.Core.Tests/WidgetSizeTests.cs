using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#257: the widget is as wide as Game Bar's own widgets.</summary>
public class WidgetSizeTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(400, true)]
    [InlineData(463.5, false)]
    [InlineData(464, false)]
    [InlineData(900, false)]
    public void The_widget_asks_for_more_width_only_when_narrower_than_home(double width, bool tooNarrow) =>
        Assert.Equal(tooNarrow, WidgetSizes.TooNarrow(width));
}
