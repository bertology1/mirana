using System.Text.Json;
using GameAtlas.Core.Diagnostics;

namespace GameAtlas.Core.Tests;

public class CrashReportTests
{
    private const string Key = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 18, 0, 0, TimeSpan.Zero);

    private static readonly ReportContext Context = new("0.4.1.0", "test", "26100.2894", "ROG Ally RC71L", 1.5, 42, ["Steam", "GOG"]);

    private const string CrashText = """
        [2026-12-05 17:59:58Z] Library · Game Atlas 0.4.1.0
        System.InvalidOperationException: Could not load art for Portal 2 from C:\Users\robin\AppData\Local\Packages\x\LocalState\art\620.jpg (key=a1b2c3d4e5f60718293a4b5c6d7e8f90)
           at GameAtlas.App.Views.LibraryView.SizeTiles() in D:\a\mirana\src\GameAtlas.App\Views\LibraryView.xaml.cs:line 120
           at robin.player@example.com 76561198012345678 Bearer abc.def-123

        """;

    private static CrashReport Forced(IEnumerable<Breadcrumb>? crumbs = null) => CrashReportBuilder.Build(
        Now, true, Context, CrashLogReader.Parse(CrashText),
        new WindowsErrorEvent(Now, "0xc000027b", "Microsoft.UI.Xaml.dll", "0x00000000008a1b2c", @"Faulting path C:\Users\robin\x.exe"),
        crumbs ?? [new Breadcrumb(Now, "view", "Library"), new Breadcrumb(Now, "launch", "Portal 2 via Steam")],
        ["robin", "Player One", "Portal 2", "Half-Life 2", Key], eventId: "0123456789abcdef0123456789abcdef");

    [Fact]
    public void A_forced_report_carries_nothing_personal()
    {
        var report = Forced();
        var dsn = SentryDsn.Parse("https://0011223344556677@o1.ingest.sentry.io/4500000000000001")!;
        foreach (var text in new[] { report.ToText(), SentryEnvelope.Build(report, dsn) })
        {
            foreach (var bad in new[] { "robin", "Player One", "Portal 2", Key, "example.com", "76561198012345678", "abc.def-123", @"C:\Users", @"D:\a\mirana", "AppData" })
                Assert.DoesNotContain(bad, text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("InvalidOperationException", text);
            Assert.Contains("LibraryView.xaml.cs:line 120", text); // file names stay, folders go
            Assert.Contains("0xc000027b", text);
            Assert.Contains("Microsoft.UI.Xaml.dll", text);
            Assert.Contains("ROG Ally", text);
        }
    }

    [Fact]
    public void Scrubber_keeps_file_names_and_drops_folders()
    {
        var s = Scrubber.Scrub(@"at X in C:\src\app\Views\Home.cs:line 3 and \\server\share\dir\f.txt and /home/bob/x/y.cs", []);
        Assert.Equal(@"at X in <path>\Home.cs:line 3 and <path>\f.txt and <path>/y.cs", s);
    }

    [Theory]
    [InlineData(CrashReportMode.Never, true, true, CrashReportAction.Nothing)]
    [InlineData(CrashReportMode.Ask, false, true, CrashReportAction.Nothing)]
    [InlineData(CrashReportMode.Ask, true, false, CrashReportAction.Nothing)]
    [InlineData(CrashReportMode.Ask, true, true, CrashReportAction.Ask)]
    [InlineData(CrashReportMode.Always, true, true, CrashReportAction.SendQuietly)]
    [InlineData(CrashReportMode.Always, false, true, CrashReportAction.Nothing)]
    public void Policy_sends_only_with_consent_and_evidence(CrashReportMode mode, bool evidence, bool canSend, CrashReportAction expected) =>
        Assert.Equal(expected, CrashReportPolicy.Decide(mode, evidence, canSend));

    [Fact]
    public void Settings_default_to_ask()
    {
        var settings = new GameAtlas.Core.Models.GameAtlasSettings();
        Assert.Equal(CrashReportMode.Ask, settings.CrashReports);
        var json = JsonSerializer.Serialize(settings);
        Assert.Equal(CrashReportMode.Ask, JsonSerializer.Deserialize<GameAtlas.Core.Models.GameAtlasSettings>(json)!.CrashReports);
    }

    [Theory]
    [InlineData("https://abc@o1.ingest.sentry.io/123", "https://o1.ingest.sentry.io/api/123/envelope/", "abc", "123")]
    [InlineData("https://abc:old@sentry.example.org/sub/77", "https://sentry.example.org/sub/api/77/envelope/", "abc", "77")]
    public void Parses_a_dsn(string dsn, string endpoint, string key, string project)
    {
        var d = SentryDsn.Parse(dsn)!;
        Assert.Equal(endpoint, d.Endpoint.ToString());
        Assert.Equal(key, d.PublicKey);
        Assert.Equal(project, d.ProjectId);
        Assert.Equal($"Sentry sentry_version=7, sentry_client=game-atlas/1, sentry_key={key}", d.AuthHeader("game-atlas/1"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a dsn")]
    [InlineData("http://abc@o1.ingest.sentry.io/123")]
    [InlineData("https://o1.ingest.sentry.io/123")]
    [InlineData("https://abc@o1.ingest.sentry.io/")]
    public void Rejects_a_bad_dsn(string? dsn) => Assert.Null(SentryDsn.Parse(dsn));

    [Fact]
    public void Envelope_has_header_item_and_event()
    {
        var report = Forced();
        var envelope = SentryEnvelope.Build(report, SentryDsn.Parse("https://abc@o1.ingest.sentry.io/123")!);
        var lines = envelope.TrimEnd('\n').Split('\n');
        Assert.Equal(3, lines.Length);
        using var header = JsonDocument.Parse(lines[0]);
        Assert.Equal(report.EventId, header.RootElement.GetProperty("event_id").GetString());
        using var item = JsonDocument.Parse(lines[1]);
        Assert.Equal("event", item.RootElement.GetProperty("type").GetString());
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(lines[2]), item.RootElement.GetProperty("length").GetInt32());
        using var evt = JsonDocument.Parse(lines[2]);
        var root = evt.RootElement;
        Assert.Equal("fatal", root.GetProperty("level").GetString());
        Assert.Equal("game-atlas@0.4.1.0", root.GetProperty("release").GetString());
        Assert.Equal(2, root.GetProperty("exception").GetProperty("values").GetArrayLength());
        Assert.Equal("System.InvalidOperationException", root.GetProperty("exception").GetProperty("values")[1].GetProperty("type").GetString());
        Assert.Equal(2, root.GetProperty("breadcrumbs").GetProperty("values").GetArrayLength());
    }

    [Fact]
    public void Sends_nothing_when_the_server_refuses()
    {
        var handler = new StubHandler(System.Net.HttpStatusCode.Forbidden);
        var ok = SentryEnvelope.SendAsync(new HttpClient(handler), Forced(), SentryDsn.Parse("https://abc@o1.ingest.sentry.io/123")!, "game-atlas/1").Result;
        Assert.False(ok);
        Assert.Equal("https://o1.ingest.sentry.io/api/123/envelope/", handler.Request!.RequestUri!.ToString());
        Assert.Contains("sentry_key=abc", handler.Request.Headers.GetValues("X-Sentry-Auth").Single());
    }

    [Fact]
    public void Breadcrumbs_keep_the_last_fifty_and_survive_a_restart()
    {
        var crumbs = new Breadcrumbs();
        for (var i = 0; i < 60; i++) crumbs.Add("action", $"A\t{i}", Now.AddSeconds(i));
        var list = crumbs.Snapshot();
        Assert.Equal(50, list.Count);
        Assert.Equal("A 10", list[0].Message);

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            crumbs.Save(path);
            var loaded = Breadcrumbs.Load(path);
            Assert.Equal(50, loaded.Count);
            Assert.Equal("A 59", loaded[^1].Message);
            Assert.Equal(Now.AddSeconds(59), loaded[^1].Time);
        }
        finally { File.Delete(path); }
        Assert.Empty(Breadcrumbs.Load(path));
    }

    [Fact]
    public void Session_marker_spots_an_unclean_exit()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var first = new SessionMarker(folder);
            first.Start(Now);
            Assert.Null(first.PreviousUncleanStart);

            var second = new SessionMarker(folder); // the first never called MarkClean
            second.Start(Now.AddHours(1));
            Assert.Equal(Now, second.PreviousUncleanStart);
            second.MarkClean();

            var third = new SessionMarker(folder);
            third.Start(Now.AddHours(2));
            Assert.Null(third.PreviousUncleanStart);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Crash_log_entries_are_read_once()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(path, CrashText);
            var (entries, end) = CrashLogReader.ReadSince(path, 0);
            var entry = Assert.Single(entries);
            Assert.Equal("Library", entry.Where);
            Assert.Equal("System.InvalidOperationException", entry.ExceptionType);
            Assert.Equal(new DateTimeOffset(2026, 12, 5, 17, 59, 58, TimeSpan.Zero), entry.Time);

            Assert.Empty(CrashLogReader.ReadSince(path, end).Entries);
            File.AppendAllText(path, "[2026-12-05 18:01:00Z] Tile render · Game Atlas 0.4.1.0\nSystem.ArgumentException: x\n\n");
            Assert.Equal("Tile render", Assert.Single(CrashLogReader.ReadSince(path, end).Entries).Where);

            File.WriteAllText(path, ""); // cleared: start again
            Assert.Empty(CrashLogReader.ReadSince(path, end).Entries);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_test_report_is_marked_as_a_test_and_scrubbed_like_a_real_one()
    {
        var report = CrashReportBuilder.Test(DateTimeOffset.UtcNow, Context with { DeviceModel = "Robert's Ally" },
            [new Breadcrumb(DateTimeOffset.UtcNow, "view", "Settings")], ["Robert"]);
        Assert.True(report.IsTest);
        Assert.False(report.ClosedTheApp);
        Assert.StartsWith("Test report from Game Atlas Settings", report.Summary);
        Assert.DoesNotContain("Robert", report.ToText());
        using var evt = JsonDocument.Parse(SentryEnvelope.EventJson(report));
        Assert.Equal("info", evt.RootElement.GetProperty("level").GetString());
        Assert.Equal("yes", evt.RootElement.GetProperty("tags").GetProperty("test").GetString());
        Assert.Equal("GameAtlas.TestReportException", evt.RootElement.GetProperty("exception").GetProperty("values")[0].GetProperty("type").GetString());
        // A real report says test: no.
        using var real = JsonDocument.Parse(SentryEnvelope.EventJson(Forced()));
        Assert.Equal("no", real.RootElement.GetProperty("tags").GetProperty("test").GetString());
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.OK, true, "Sentry accepted the test report")]
    [InlineData(System.Net.HttpStatusCode.Unauthorized, false, "isn't accepted by project 123")]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests, false, "rate-limiting")]
    [InlineData(System.Net.HttpStatusCode.BadRequest, false, "HTTP 400")]
    public void The_test_says_what_sentry_did_without_showing_the_key(System.Net.HttpStatusCode status, bool accepted, string says)
    {
        var dsn = SentryDsn.Parse("https://abcsecret@o1.ingest.sentry.io/123")!;
        var report = CrashReportBuilder.Test(DateTimeOffset.UtcNow, Context, [], []);
        var result = SentryEnvelope.TrySendAsync(new HttpClient(new StubHandler(status)), report, dsn, "game-atlas/1").Result;
        Assert.Equal(accepted, result.Accepted);
        Assert.Equal((int)status, result.Status);
        var line = result.Describe(dsn, report.EventId);
        Assert.Contains(says, line);
        Assert.DoesNotContain("abcsecret", line);
    }

    [Fact]
    public void The_test_says_when_sentry_cant_be_reached()
    {
        var dsn = SentryDsn.Parse("https://abc@o1.ingest.sentry.io/123")!;
        var result = SentryEnvelope.TrySendAsync(new HttpClient(new FailingHandler()), CrashReportBuilder.Test(DateTimeOffset.UtcNow, Context, [], []), dsn, "game-atlas/1").Result;
        Assert.False(result.Accepted);
        Assert.Null(result.Status);
        Assert.Contains("Couldn't reach o1.ingest.sentry.io", result.Describe(dsn, "0123456789abcdef"));
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException(HttpRequestError.NameResolutionError, "no DNS");
    }

    private sealed class StubHandler(System.Net.HttpStatusCode status) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
