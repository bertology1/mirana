using GameAtlas.Core.Tuning;
using Xunit;

namespace GameAtlas.Core.Tests;

public class TuningTests
{
    [Fact]
    public void FrameStatsAverageAndOnePercentLow()
    {
        // 99 frames at 20 ms (50 fps) and one 100 ms hitch.
        var times = Enumerable.Repeat(20.0, 99).Append(100.0).ToList();
        var s = FrameStats.From(times);
        Assert.Equal(100 * 1000.0 / (99 * 20 + 100), s.AverageFps, 3);
        Assert.Equal(10, s.OnePercentLow, 3);
    }

    private static FrameLog Log(int w, double avg, double low, double minutes = 60, bool battery = true) =>
        new("g", DateTimeOffset.Now, battery, w, null, avg, low, minutes * 60);

    private static readonly FrameLog[] Logs =
    [
        Log(8, 31, 27), Log(10, 38, 33), Log(12, 44, 38), Log(15, 48, 42), Log(18, 49, 43), Log(22, 50, 44), Log(25, 50, 44),
        Log(12, 60, 55, battery: false),
    ];

    [Fact]
    public void BatteryAndPluggedInAreKeptApart()
    {
        var points = TuningAdvisor.Points(Logs, "g", onBattery: true);
        Assert.Equal(7, points.Count);
        Assert.Equal(44, points.Single(p => p.Watts == 12).AverageFps, 3);
    }

    [Fact]
    public void BalancedIsTheLowestLimitWithinTenPercentOfPeak()
    {
        var points = TuningAdvisor.Points(Logs, "g", onBattery: true);
        var r = TuningAdvisor.Recommend(points, TuningGoal.Balanced, 120, (5, 30));
        Assert.Equal(12, r.Recommended!.Watts); // 44 fps is within 12 % of the 50 fps peak, and its lows hold 30
        Assert.Equal(45, r.FrameCap);
        Assert.Equal(Confidence.High, r.Confidence);
        Assert.Equal(18, TuningAdvisor.Recommend(points, TuningGoal.BestPerformance, 120, (5, 30)).Recommended!.Watts);
        Assert.Equal(10, TuningAdvisor.Recommend(points, TuningGoal.LongestBattery, 120, (5, 30)).Recommended!.Watts); // 8 W dips under 30
    }

    [Fact]
    public void LimitsOutsideTheDeviceRangeAreNeverRecommended()
    {
        var points = TuningAdvisor.Points(Logs, "g", onBattery: true);
        Assert.Equal(12, TuningAdvisor.Recommend(points, TuningGoal.LongestBattery, 120, (11, 30)).Recommended!.Watts);
    }

    [Theory]
    [InlineData(44, 120, 45)]
    [InlineData(38, 120, 40)]
    [InlineData(62, 120, 60)]
    [InlineData(58, 60, 60)]
    [InlineData(31, 60, 30)]
    public void CapsMatchTheRefreshRate(double low, int hz, int expected) => Assert.Equal(expected, TuningAdvisor.Cap(low, hz));

    [Fact]
    public void LittlePlayIsLowConfidence()
    {
        var r = TuningAdvisor.Recommend(TuningAdvisor.Points([Log(12, 44, 38, 20)], "g", true), TuningGoal.Balanced, 120, (5, 30));
        Assert.Equal(Confidence.Low, r.Confidence);
    }

    [Fact]
    public void DemoMatchesTheMockup()
    {
        var r = TuningAdvisor.Recommend(TuningAdvisor.Points(DemoTuning.Logs("g"), "g", true), TuningGoal.Balanced, 120, TuningDevice.Range("ROG Ally X"));
        Assert.Equal(12, r.Recommended!.Watts);
        Assert.Equal(45, r.FrameCap);
        Assert.Equal(Confidence.High, r.Confidence);
        Assert.Equal(6.2, r.Hours, 1);
    }

    [Fact]
    public void RangeClampsTheRecommendation()
    {
        var r = TuningAdvisor.Recommend(TuningAdvisor.Points(DemoTuning.Logs("g"), "g", true), TuningGoal.LongestBattery, 120, TuningDevice.Range("MSI Claw"));
        Assert.True(r.Recommended!.Watts >= 8);
    }
}
