using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#196: the background helper leaves a note for Game Atlas to show over the game; stale notes are never shown.</summary>
public class OverlayNoticeTests
{
    [Fact]
    public void A_fresh_note_is_read_back_and_a_stale_or_missing_one_is_not()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, OverlayNotice.FileName);
        var now = new DateTimeOffset(2026, 12, 8, 20, 0, 0, TimeSpan.Zero);
        Assert.Null(OverlayNotice.ReadFresh(path, now));

        OverlayNotice.Write(dir.Path, LsHotkey.NoticeText, now);
        Assert.Equal("Frame generation starts in 5 seconds", OverlayNotice.ReadFresh(path, now.AddSeconds(1))?.Message);
        Assert.Null(OverlayNotice.ReadFresh(path, now + OverlayNotice.MaxAge + TimeSpan.FromSeconds(1)));
        Assert.False(File.Exists(path + ".tmp"));

        // A newer note replaces the old one.
        OverlayNotice.Write(dir.Path, "Second", now.AddSeconds(30));
        Assert.Equal("Second", OverlayNotice.ReadFresh(path, now.AddSeconds(31))?.Message);
    }

    [Fact]
    public void The_notice_comes_at_most_five_seconds_before_the_press()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), LsHotkey.NoticeLead);
        Assert.Contains("5 seconds", LsHotkey.NoticeText);
    }

    [Fact]
    public void A_damaged_note_is_ignored()
    {
        using var dir = new TempDir();
        var path = dir.Write(OverlayNotice.FileName, "{ not json");
        Assert.Null(OverlayNotice.ReadFresh(path, DateTimeOffset.Now));
    }
}
