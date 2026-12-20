using GameAtlas.Core.Notifications;

namespace GameAtlas.Core.Tests;

/// <summary>#355: the unread count on the avatar.</summary>
public class NoticeBadgeTests
{
    [Fact]
    public void Counts_until_opened_and_comes_back_when_more_arrive()
    {
        var b = new NoticeBadge();
        Assert.Equal(0, b.Unread);
        b.SetWaiting(2);
        Assert.Equal(2, b.Unread);
        b.MarkSeen();
        Assert.Equal(0, b.Unread);
        b.SetWaiting(3);
        Assert.Equal(3, b.Unread);
        b.SetWaiting(1); // one handled
        b.MarkSeen();
        b.SetWaiting(0);
        b.SetWaiting(1);
        Assert.Equal(1, b.Unread);
    }

    [Fact]
    public void Text_and_spoken()
    {
        Assert.Equal("", NoticeBadge.Text(0));
        Assert.Equal("2", NoticeBadge.Text(2));
        Assert.Equal("9+", NoticeBadge.Text(12));
        Assert.Equal("2 unread notifications", NoticeBadge.Spoken(2));
        Assert.Equal("1 unread notification", NoticeBadge.Spoken(1));
    }
}
