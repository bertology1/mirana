using GameAtlas.Core.Diagnostics;

namespace GameAtlas.Core.Tests;

/// <summary>#315: the measures Game Atlas takes of itself, and the report they make.</summary>
public class PerformanceTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cpu_is_a_share_of_every_core()
    {
        Assert.Equal(12.5, Performance.CpuPercent(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), 8));
        Assert.Equal(0, Performance.CpuPercent(TimeSpan.FromSeconds(1), TimeSpan.Zero, 8));
    }

    [Fact]
    public void A_start_is_cold_only_the_first_time_since_the_device_started()
    {
        Assert.True(Performance.IsColdStart(T, null));
        Assert.False(Performance.IsColdStart(T, T.AddSeconds(2))); // same boot, clock jitter
        Assert.True(Performance.IsColdStart(T, T.AddHours(-5)));
    }

    [Fact]
    public void Frames_count_those_over_the_60_Hz_budget()
    {
        var frames = Enumerable.Repeat(16.6, 95).Concat([20, 25, 40, 18, 17.0]).ToList();
        var (slow, worst, count) = Performance.Frames(frames)!.Value;
        Assert.Equal(100, count);
        Assert.Equal(4, slow); // 17.0 is within the half-millisecond of noise
        Assert.Equal(40, worst);
        Assert.Null(Performance.Frames([16, 16, 16]));
    }

    [Fact]
    public void Report_shows_both_power_sources_misses_and_whats_left()
    {
        var results = new List<PerfResult>
        {
            new(Performance.ColdStart, PowerSource.Battery, 4.2, T),
            new(Performance.ColdStart, PowerSource.Battery, 3.8, T.AddMinutes(5)), // the latest counts
            new(Performance.ColdStart, PowerSource.PluggedIn, 2.6, T),
            new(Performance.IdleCpu, PowerSource.Battery, 1.2, T, "smoke on"),
        };
        var report = Performance.Report(results, "0.27.740.0", "ROG Xbox Ally X");
        Assert.Contains("| Cold start (first start after a restart) to Home | ≤ 3.00 s | 3.80 s ✗ | 2.60 s ✓ |", report);
        Assert.Contains("1.2% ✓ (smoke on)", report);
        Assert.Contains("- Cold start (first start after a restart) to Home: 3.80 s (battery), target ≤ 3.00 s", report);
        Assert.Contains("21 of 24 numbers still to measure.", report);
        Assert.Equal(3, Performance.Measured(results));
    }

    [Fact]
    public void Store_keeps_results_across_reads()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var store = new PerfStore(Path.Combine(dir.FullName, "perf.jsonl"));
            store.Add(new(Performance.SyncTime, PowerSource.PluggedIn, 42.5, T, "212 games"));
            store.Add(new(Performance.SyncPeak, PowerSource.PluggedIn, 410, T));
            var all = new PerfStore(Path.Combine(dir.FullName, "perf.jsonl")).All();
            Assert.Equal(2, all.Count);
            Assert.Equal("212 games", all[0].Note);
            store.Clear();
            Assert.Empty(store.All());
        }
        finally { dir.Delete(true); }
    }
}
