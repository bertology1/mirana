using GameAtlas.Core.Activity;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#237: the bottom bar's activity.</summary>
public class ActivityTests
{
    [Fact]
    public void Problems_come_first_then_installs_updates_and_sync_with_a_count_for_the_rest()
    {
        var items = new[]
        {
            new ActivityItem("sync", ActivityKind.Sync, "Syncing library…"),
            new ActivityItem("u", ActivityKind.Update, "Updating Dota 2"),
            new ActivityItem("i", ActivityKind.Install, "Installing Hades"),
            new ActivityItem("p", ActivityKind.Problem, "Download paused: Celeste"),
        };
        Assert.Equal(["p", "i", "u", "sync"], ActivityBoard.Order(items).Select(i => i.Key));
        var (first, more) = ActivityBoard.Summary(items);
        Assert.Equal("p", first!.Key);
        Assert.Equal("+3", more);
        Assert.Null(ActivityBoard.Summary(items.Take(1)).More);
        Assert.Null(ActivityBoard.Summary([]).First);
    }

    [Theory]
    [InlineData(33_500_000_000L, 79_456_894_976L, "31.2 of 74 GB")]
    [InlineData(200L << 20, 512L << 20, "200 of 512 MB")]
    public void Bytes_read_like_the_mockup(long done, long total, string expected) => Assert.Equal(expected, ActivityBoard.Bytes(done, total));

    [Fact]
    public void The_detail_line_has_percent_bytes_and_time_left()
    {
        Assert.Equal("42% · 31.2 of 74 GB · 18 min left",
            ActivityBoard.DownloadDetail(33_500_000_000L, 79_456_894_976L, TimeSpan.FromMinutes(17.2)));
        Assert.Equal("50% · 1 of 2 GB", ActivityBoard.DownloadDetail(1L << 30, 2L << 30, null));
        Assert.Equal("2 h 5 min left", ActivityBoard.TimeLeft(TimeSpan.FromMinutes(125)));
        Assert.Equal("38.4 GB", ActivityBoard.Size(41_231_686_042L));
    }

    [Fact]
    public void The_rate_gives_a_time_left_and_resets_on_a_new_download()
    {
        var rate = new DownloadRate();
        var t = DateTimeOffset.UnixEpoch;
        rate.Add(t, 0);
        Assert.Null(rate.Left(1000_000));
        rate.Add(t.AddSeconds(1), 10_000);
        Assert.Equal(TimeSpan.FromSeconds(99), rate.Left(1000_000));
        rate.Add(t.AddSeconds(2), 5_000); // a new download: no speed until the next reading
        Assert.Null(rate.Left(1000_000));
    }

    private static string Manifest(int flags, long downloaded, long toDownload, long lastUpdated = 0) => $$"""
        "AppState"
        {
            "appid"     "570"
            "name"      "Dota 2"
            "StateFlags"        "{{flags}}"
            "installdir"        "dota 2 beta"
            "LastUpdated"       "{{lastUpdated}}"
            "BytesToDownload"   "{{toDownload}}"
            "BytesDownloaded"   "{{downloaded}}"
        }
        """;

    [Fact]
    public void Steam_manifests_give_installs_updates_and_paused_downloads()
    {
        var install = SteamDownloads.Parse(Manifest(1026, 40, 100))!;
        Assert.Equal(InstallState.Installing, install.State);
        Assert.Equal(0.4, install.Progress);
        var item = SteamDownloads.Describe(install, TimeSpan.FromMinutes(3));
        Assert.Equal((ActivityKind.Install, "Installing Dota 2", "steam:570"), (item.Kind, item.Title, item.GameId));

        var update = SteamDownloads.Describe(SteamDownloads.Parse(Manifest(1030, 63, 100, lastUpdated: 1700000000))!, null);
        Assert.Equal(ActivityKind.Update, update.Kind);
        Assert.StartsWith("Patch download · 63%", update.Detail);

        var paused = SteamDownloads.Describe(SteamDownloads.Parse(Manifest(4 | 512, 10, 100, 1700000000))!, null);
        Assert.Equal(ActivityKind.Problem, paused.Kind);

        Assert.Null(SteamDownloads.Parse(Manifest(4, 0, 0, 1700000000))); // installed, nothing running
    }

    [Fact]
    public void Steam_progress_uses_staging_and_never_freezes_at_zero()
    {
        // Reported on 0.20: the bar sat at 0% for a whole install. No count yet: no percent, just "Downloading".
        var none = SteamDownloads.Parse(Manifest(1026, 0, 100))!;
        Assert.Null(none.Progress);
        Assert.Equal("Downloading", SteamDownloads.Describe(none, null).Detail);
        // Staging moving while the download count stays put still shows progress.
        var staged = new SteamDownload("570", "Dota 2", InstallState.Installing, false, 0, 100, Staged: 300, ToStage: 1000);
        Assert.Equal(0.3, staged.Progress);
        Assert.StartsWith("30%", SteamDownloads.Describe(staged, null).Detail);
    }

    [Fact]
    public void The_activity_picture_is_the_icon_then_square_art_then_the_cropped_cover()
    {
        Assert.Equal(("i.png", false), ActivityBoard.Picture(new GameArt(Cover: "c.jpg", Icon: "i.png", Square: "s.png")));
        Assert.Equal(("s.png", false), ActivityBoard.Picture(new GameArt(Cover: "c.jpg", Square: "s.png")));
        Assert.Equal(("c.jpg", true), ActivityBoard.Picture(new GameArt(Cover: "c.jpg")));
        Assert.Null(ActivityBoard.Picture(new GameArt())); // the store's logo on a dark tile
        var (first, second) = ActivityBoard.Front([
            new ActivityItem("s", ActivityKind.Sync, "Syncing"),
            new ActivityItem("b", ActivityKind.Install, "Installing B", GameId: "steam:2"),
            new ActivityItem("a", ActivityKind.Update, "Updating A", GameId: "steam:1")]);
        Assert.Equal(("b", "a"), (first!.Key, second!.Key));
    }

    [Fact]
    public void A_game_being_installed_is_on_Home()
    {
        Game G(string id, InstallState s) => new() { Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("steam://"), Install = s };
        var shown = HomeRow.Pick([G("a", InstallState.Installed), G("b", InstallState.Installing), G("c", InstallState.NotInstalled)], [], [], 10);
        Assert.Equal(["a", "b"], shown.Select(g => g.Id));
    }
}
