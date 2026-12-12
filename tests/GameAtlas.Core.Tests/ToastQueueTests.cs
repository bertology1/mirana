using GameAtlas.Core.Notifications;

namespace GameAtlas.Core.Tests;

public class ToastQueueTests
{
    [Fact]
    public void PlaysOneAtATimeInOrder()
    {
        var q = new ToastQueue();
        q.Add(new Toast("One"));
        q.Add(new Toast("Two"));
        q.Add(new Toast("Three"));
        Assert.Equal("One", q.Next(false)!.Text);
        Assert.Null(q.Next(false)); // still showing
        q.Finished();
        Assert.Equal("Two", q.Next(false)!.Text);
        q.Finished();
        Assert.Equal("Three", q.Next(false)!.Text);
    }

    [Fact]
    public void RepeatsMergeWhileWaiting()
    {
        var q = new ToastQueue();
        q.Add(new Toast("First"));
        for (var i = 0; i < 3; i++) q.Add(new Toast("Game installed", ToastKind.Done));
        q.Next(false);
        q.Finished();
        var merged = q.Next(false)!;
        Assert.Equal(3, merged.Count);
        Assert.Equal("Game installed (3)", merged.Line);
    }

    [Fact]
    public void WaitsWhileAGameRunsExceptInGameToasts()
    {
        var q = new ToastQueue();
        q.Add(new Toast("Library synced"));
        q.Add(new Toast("Game Atlas is updating", ShowDuringGame: true));
        Assert.Equal("Game Atlas is updating", q.Next(gameRunning: true)!.Text);
        q.Finished();
        Assert.Null(q.Next(gameRunning: true));
        Assert.Equal("Library synced", q.Next(gameRunning: false)!.Text);
    }

    [Fact]
    public void ActionsHoldLongerAndAreKept()
    {
        var q = new ToastQueue();
        var t = new Toast("Update ready", ToastKind.Attention, HasAction: true);
        q.Add(t);
        Assert.Equal(TimeSpan.FromSeconds(6), t.Hold);
        Assert.Equal("Hold View to open", t.SecondLine);
        Assert.Same(t, q.LatestAction);
        Assert.Equal(TimeSpan.FromSeconds(4), new Toast("x").Hold);
    }

    [Theory]
    [InlineData("Couldn't save the key.", ToastKind.Error)]
    [InlineData("Sync failed: offline", ToastKind.Error)]
    [InlineData("Wait for the sync to finish, then clear the artwork.", ToastKind.Attention)]
    [InlineData("Hades II is out now", ToastKind.Big)]
    [InlineData("Starting Hades…", ToastKind.Info)]
    [InlineData("Artwork reset for Hades", ToastKind.Done)]
    public void ClassifiesPlainMessages(string text, ToastKind kind) => Assert.Equal(kind, ToastQueue.Classify(text));
}
