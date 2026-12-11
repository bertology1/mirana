using GameAtlas.Core.Diagnostics;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#297: restarting the device with Game Atlas open isn't a crash.</summary>
public class ShutdownCheckTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Booted_after_the_session_started_means_windows_ended_it()
    {
        Assert.Equal(Start.AddHours(2), ShutdownCheck.EndedBy(Start, Start.AddHours(2), null));
        Assert.Null(ShutdownCheck.EndedBy(Start, Start.AddHours(-1), null)); // booted before: the app itself went
        Assert.Equal(Start.AddHours(1), ShutdownCheck.EndedBy(Start, Start.AddHours(-1), Start.AddHours(1))); // fast startup
        Assert.Null(ShutdownCheck.EndedBy(Start, Start.AddHours(-1), Start.AddHours(-2))); // an older shutdown
    }

    [Fact]
    public void Restart_with_the_app_open_is_clean()
    {
        var ended = Start.AddHours(1);
        var atShutdown = new WindowsErrorEvent(ended.AddSeconds(-20), "0xc000027b", "x.dll", "0x1");
        var (unclean, error) = ShutdownCheck.Adjust(Start, atShutdown, ended);
        Assert.Null(unclean);
        Assert.Null(error);
        Assert.Equal((null, null), ShutdownCheck.Adjust(Start, null, ended));
    }

    [Fact]
    public void A_crash_before_the_restart_is_still_reported()
    {
        var ended = Start.AddHours(1);
        var crash = new WindowsErrorEvent(Start.AddMinutes(10), "0xc0000005", "x.dll", "0x1");
        var (unclean, error) = ShutdownCheck.Adjust(Start, crash, ended);
        Assert.Equal(Start, unclean);
        Assert.Same(crash, error);
    }

    [Fact]
    public void No_shutdown_changes_nothing()
    {
        var crash = new WindowsErrorEvent(Start.AddMinutes(10), "0xc0000005", "x.dll", "0x1");
        Assert.Equal(((DateTimeOffset?)Start, crash), ShutdownCheck.Adjust(Start, crash, null));
    }
}
