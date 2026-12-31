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
        // Reported on 0.20: the bar sat at 0% for a whole install. No count yet: no percent, "Preparing…" (#282).
        var none = SteamDownloads.Parse(Manifest(1026, 0, 3L << 30))!;
        Assert.Null(none.Progress);
        Assert.Equal("Preparing… · 3 GB", SteamDownloads.Describe(none, null).Detail);
        Assert.Equal("Preparing…", SteamDownloads.Describe(none, null, 0, null).Detail);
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

    [Fact]
    public void Steam_content_log_gives_the_totals_when_the_manifest_has_none()
    {
        const string log = """
            [2026-12-10 10:00:00] AppID 570 update started : download 0/1000, store 0/2000, reuse 0/0, delta 0/1000, stage 0/0
            [2026-12-10 10:00:01] AppID 570 update changed : Running Update,Downloading,
            [2026-12-10 10:05:00] AppID 1145350 update started : download 0/7456785312, store 0/9612345678, reuse 0/0, delta 0/0, stage 0/0
            [2026-12-10 11:00:00] AppID 570 update started : download 0/4000, store 0/8000, reuse 0/0, delta 0/4000, stage 0/0
            """;
        var steam = new SteamContentLog();
        steam.Feed(log);
        var now = new DateTime(2026, 12, 10, 11, 0, 1);
        var start = steam.Get("570", now)!.Start;
        Assert.Equal(new SteamContentLog.Start(4000, 8000), start); // the latest start wins
        Assert.Equal(7456785312, steam.Get("1145350", now)!.Start!.DownloadTotal);

        // #282: the manifest says nothing; the log's total and the download folder give the bar.
        var d = new SteamDownload("570", "Dota 2", InstallState.Installing, false, 0, 0);
        var gauge = new FolderGauge();
        var ratio = gauge.Ratio(2000, SteamDownloads.DiskTotal(d, start));
        Assert.Equal(0.25, ratio);
        var (progress, total) = SteamDownloads.Measure(d, start, ratio);
        Assert.Equal((0.25, 4000L), (progress, total));
        Assert.StartsWith("25%", SteamDownloads.Describe(d, progress, total, null).Detail);
        Assert.Equal(0.99, gauge.Ratio(9000, 8000)); // never 100% before Steam says so
    }

    private static SteamDownload Dota => new("570", "Dota 2", InstallState.Installing, false, 0, 0);
    private static DateTime At(string time) => DateTime.Parse($"2026-10-27 {time}", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void A_big_game_says_what_steam_is_doing_and_then_counts()
    {
        // Reported on Dota 2: Steam reserves the whole size first, so "Preparing…" stayed for the whole install.
        var steam = new SteamContentLog();
        steam.Feed("[2026-10-27 00:20:00] AppID 570 App update changed : Running Update,Preallocating,\r\n");
        var log = steam.Get("570", At("00:25:00"))!;
        Assert.Equal(SteamPhase.Reserving, log.Phase);
        Assert.Null(log.Downloaded);
        Assert.Equal("Reserving space… · 60 GB", SteamDownloads.Describe(Dota, null, 60L << 30, null, new SteamStatus(log.Phase)).Detail);

        steam.Feed("""
            [2026-10-27 00:30:00] AppID 570 update started : download 0/60000000000, store 0/0, reuse 0/0, delta 0/0, stage 0/93104081798
            [2026-10-27 00:30:00] AppID 570 App update changed : Running Update,Downloading,Staging,

            """.Replace("            ", ""));
        log = steam.Get("570", At("00:30:20"))!;
        Assert.Equal(new SteamContentLog.Start(60_000_000_000, 0, 93_104_081_798), log.Start);
        Assert.Null(log.Downloaded); // no rate yet
        Assert.StartsWith("Downloading… · ", SteamDownloads.Describe(Dota, null, 60_000_000_000, null, new SteamStatus(log.Phase)).Detail);

        steam.Feed("[2026-10-27 00:31:00] Current download rate: 800.000 Mbps\n"); // 100 MB a second
        Assert.Equal(6_000_000_000, steam.Get("570", At("00:31:00"))!.Downloaded);
        log = steam.Get("570", At("00:31:30"))!;
        Assert.Equal((9_000_000_000L, 100_000_000d), (log.Downloaded!.Value, log.BytesPerSecond));
        var (progress, total) = SteamDownloads.Measure(Dota, log.Start, 0.15);
        Assert.StartsWith("15%", SteamDownloads.Describe(Dota, progress, total, null, new SteamStatus(log.Phase)).Detail);

        // Slower than thought: the number waits, it never goes back. A rate that stops coming doesn't run on for ever.
        steam.Feed("[2026-10-27 00:32:00] Current download rate: 8.000 Mbps\n");
        Assert.Equal(9_000_000_000, steam.Get("570", At("00:32:00"))!.Downloaded);
        Assert.Equal(steam.Get("570", At("00:40:00")), steam.Get("570", At("09:00:00")));
        Assert.Equal(0, steam.Get("570", At("00:40:00"))!.BytesPerSecond);

        steam.Feed("[2026-10-27 00:50:00] AppID 570 App update changed : Running Update,Committing,\n");
        Assert.Equal("Putting files in place…", SteamDownloads.Describe(Dota, 0.99, 60L << 30, null, new SteamStatus(steam.Get("570", At("00:51:00"))!.Phase)).Detail);
        steam.Feed("[2026-10-27 00:55:00] AppID 570 App update changed : None\n");
        Assert.Equal(SteamPhase.None, steam.Get("570", At("00:55:00"))!.Phase);
    }

    [Fact]
    public void A_resumed_download_counts_from_where_it_was()
    {
        var steam = new SteamContentLog();
        steam.Feed("[2026-10-27 00:30:00] AppID 570 update started : download 5000/10000, store 0/0, reuse 0/0, delta 0/0, stage 0/0\n");
        Assert.Equal(5000, steam.Get("570", At("00:30:00"))!.Downloaded);
        steam.Feed("[2026-10-27 00:30:00] AppID 570 App update changed : Running Update,Downloading,\n[2026-10-27 00:31:00] Current download rate: 900 Mbps\n");
        Assert.Equal(9900, steam.Get("570", At("00:31:00"))!.Downloaded); // never 100% before Steam says so
    }

    [Fact]
    public void A_stopped_queued_or_waiting_download_says_why()
    {
        var steam = new SteamContentLog();
        steam.Feed("""
            [2026-10-27 00:20:00] AppID 570 update changed : Running Update,Preallocating,
            [2026-10-27 00:20:01] AppID 570 update canceled : Failed to preallocate (Not enough disk space) "10.7 GB"
            [2026-10-27 00:20:01] AppID 570 update changed : Running Update,Preallocating,Stopping,
            [2026-10-27 00:20:01] AppID 570 update changed : None
            [2026-10-27 00:20:02] AppID 730 App update changed : Running Update,Downloading,

            """.Replace("            ", ""));
        var log = steam.Get("570", At("00:21:00"))!;
        var item = SteamDownloads.Describe(Dota, null, 0, null, new SteamStatus(log.Phase, log.Stopped));
        Assert.Equal((ActivityKind.Problem, "Not enough space on the drive"), (item.Kind, item.Detail));
        Assert.True(steam.BusyWithAnother("570"));
        Assert.False(steam.BusyWithAnother("730"));
        Assert.Equal("Next in Steam’s queue · 3 GB", SteamDownloads.Describe(Dota, null, 3L << 30, null, new SteamStatus(SteamPhase.None, Queued: true)).Detail);
        Assert.Equal("Waiting for Steam to open", SteamDownloads.Describe(Dota, null, 3L << 30, null, new SteamStatus(SteamPhase.None, SteamClosed: true)).Detail);

        steam.Forget("570"); // a new try
        Assert.Null(steam.Get("570", At("00:21:00")));
        steam.Feed("[2026-10-27 00:22:00] AppID 570 update canceled : Update paused (Suspended)\n"); // a pause isn't a fault
        Assert.Null(steam.Get("570", At("00:22:00"))!.Stopped);
        steam.Feed("[2026-10-27 00:23:00] Client version: 1788291500\n"); // Steam started again
        Assert.False(steam.BusyWithAnother("570"));
    }

    [Fact]
    public void The_steam_log_is_followed_as_it_grows()
    {
        using var dir = new TempDir();
        var steam = new SteamContentLog();
        steam.Read(dir.Path); // no log: nothing
        Directory.CreateDirectory(Path.Combine(dir.Path, "logs"));
        var file = Path.Combine(dir.Path, "logs", "content_log.txt");
        File.WriteAllText(file, "[2026-10-27 00:20:00] AppID 570 App update changed : Running Update,Preallocating,\n[2026-10-27 00:2");
        steam.Read(dir.Path);
        Assert.Equal(SteamPhase.Reserving, steam.Get("570", At("00:20:00"))!.Phase);
        File.AppendAllText(file, "1:00] AppID 570 App update changed : Running Update,Downloading,\n"); // the half line is read whole
        steam.Read(dir.Path);
        Assert.Equal(SteamPhase.Downloading, steam.Get("570", At("00:21:00"))!.Phase);
        File.WriteAllText(file, "[2026-10-27 00:22:00] AppID 570 App update changed : None\n"); // a new file
        steam.Read(dir.Path);
        Assert.Equal(SteamPhase.None, steam.Get("570", At("00:22:00"))!.Phase);
    }

    [Fact]
    public void A_download_folder_already_full_size_is_ignored()
    {
        var gauge = new FolderGauge();
        Assert.Null(gauge.Ratio(7900, 8000)); // preallocated: says nothing about progress
        Assert.Null(gauge.Ratio(100, 8000));  // and stays ignored for this download
        Assert.Null(new FolderGauge().Ratio(null, 8000));
        Assert.Null(new FolderGauge().Ratio(100, 0));
    }
}
