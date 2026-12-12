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

public class ShutdownErrorsTests
{
    private static readonly DateTimeOffset Boot = DateTimeOffset.Parse("2026-12-11T09:05:00Z");

    private static CrashLogEntry E(DateTimeOffset at, string where = "UI") => new(at, where, "System.UnauthorizedAccessException: Access is denied.");

    [Fact]
    public void Errors_while_Windows_restarted_are_dropped_after_a_clean_exit()
    {
        // #300: the app closed cleanly at the restart, then its toast failed with Access is denied.
        var shutdown = Boot.AddMinutes(-1);
        var entries = new[] { E(shutdown.AddSeconds(5)), E(shutdown.AddSeconds(6), "Toast"), E(shutdown.AddSeconds(-30)) };
        Assert.Empty(ShutdownCheck.DropNearShutdown(entries, Boot, shutdown));
    }

    [Fact]
    public void Errors_long_before_the_restart_and_from_this_boot_are_kept()
    {
        var shutdown = Boot.AddMinutes(-1);
        var early = E(shutdown.AddHours(-2));
        var now = E(Boot.AddMinutes(3));
        Assert.Equal([early, now], ShutdownCheck.DropNearShutdown([early, E(shutdown.AddSeconds(2)), now], Boot, shutdown));
    }

    [Fact]
    public void Without_a_logged_shutdown_the_boot_marks_it()
    {
        var entries = new[] { E(Boot.AddSeconds(-40)), E(Boot.AddMinutes(-30)) };
        Assert.Equal([entries[1]], ShutdownCheck.DropNearShutdown(entries, Boot, null));
    }
}
