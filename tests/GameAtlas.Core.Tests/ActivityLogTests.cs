using GameAtlas.Core.Diagnostics;

namespace GameAtlas.Core.Tests;

public class ActivityLogTests
{
    [Fact]
    public void Newest_first_with_errors_after()
    {
        var text = ActivityLog.Compose("Game Atlas v1",
            "[2026-12-22 10:00:00Z] A · first\r\n[2026-12-22 10:00:05Z] B · second\r\n",
            "[2026-12-22 09:00:00Z] Library · Game Atlas 0.28\r\nSystem.Exception: old\r\n\r\n[2026-12-22 09:30:00Z] Home · Game Atlas 0.28\r\nSystem.Exception: new\r\n\r\n", []);
        Assert.StartsWith("Game Atlas v1\n\n[2026-12-22 10:00:05Z] B · second\n[2026-12-22 10:00:00Z] A · first\n\nErrors\n", text);
        Assert.True(text.IndexOf("Exception: new") < text.IndexOf("Exception: old"));
    }

    [Fact]
    public void Removes_accounts_folders_and_keys_but_keeps_the_game()
    {
        var text = ActivityLog.Compose("v1", @"Held over Tales of Graces f for PlayerOne; C:\Users\someone\Games\tales.exe token=abc123", null, ["PlayerOne", null]);
        Assert.Contains("Tales of Graces f", text);
        Assert.Contains("tales.exe", text);
        Assert.DoesNotContain("PlayerOne", text);
        Assert.DoesNotContain("someone", text);
        Assert.DoesNotContain("abc123", text);
    }

    [Fact]
    public void A_long_log_keeps_its_latest_lines()
    {
        var log = string.Join('\n', Enumerable.Range(1, 5000).Select(i => $"line {i} of the log"));
        var text = ActivityLog.Compose("v1", log, null, []);
        Assert.InRange(text.Length, 20_000, ActivityLog.MaxLog + 100);
        Assert.Contains("line 5000 ", text);
        Assert.DoesNotContain("line 1 ", text);

        var kept = ActivityLog.KeepNewest(log, 1000);
        Assert.StartsWith("line ", kept);
        Assert.EndsWith("line 5000 of the log", kept);
        Assert.True(kept.Length <= 1000);
        Assert.Equal("short", ActivityLog.KeepNewest("short", 1000));
    }

    [Fact]
    public void An_empty_log_says_so() => Assert.Equal("v1\n\nNothing noted yet.", ActivityLog.Compose("v1", null, null, []));
}
