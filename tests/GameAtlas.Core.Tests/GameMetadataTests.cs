using System.Net;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

/// <summary>#356: the Game Atlas metadata service (IGDB), Steam's own description, and the order the sources are tried in.</summary>
public class GameMetadataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ga-metadata-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { }
    }

    private const string Service = "https://meta.example.workers.dev";

    private static Game Steam(string appId, string title = "Hollow Deep") => new()
    {
        Id = "steam-" + appId, Store = StoreId.Steam, StoreGameId = appId, Title = title, Launch = new UriLaunch("x:"),
    };

    private static Game Shortcut(string title) => new()
    {
        Id = "sc-" + title, Store = StoreId.Steam, StoreGameId = "3123456789", Title = title, Launch = new UriLaunch("x:"),
        Shortcut = new SteamShortcut { AppId = 3123456789, Name = title, Program = "C:\\Games\\x.exe" },
    };

    private static Game Epic(string title) => new() { Id = "epic-" + title, Store = StoreId.Epic, StoreGameId = "abc", Title = title, Launch = new UriLaunch("x:") };

    private sealed class Fake(Func<string, (HttpStatusCode, string)?> answer) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Urls.Add(url);
            var a = answer(url);
            return Task.FromResult(a is { } r
                ? new HttpResponseMessage(r.Item1) { Content = new StringContent(r.Item2) }
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    [Fact]
    public void Only_a_game_Steam_sells_is_sent_by_its_app_id()
    {
        Assert.Equal("steamAppId=1145360", GameMetadataClient.Query(Steam("1145360")));
        // A non-Steam shortcut's id is Steam's shortcut number, not an app id: it goes by name.
        Assert.Null(GameMetadataClient.SteamAppId(Shortcut("My Mod")));
        Assert.Equal("name=My%20Mod&platform=pc", GameMetadataClient.Query(Shortcut("My Mod")));
        Assert.Equal("name=Spirit%20Tide&platform=pc", GameMetadataClient.Query(Epic("Spirit Tide™")));
        Assert.Null(GameMetadataClient.SteamAppId(Steam("not-a-number")));
    }

    [Fact]
    public void Other_platforms_are_not_asked_about()
    {
        var game = Epic("Xenogears") with
        {
            Store = StoreId.Other,
            Other = new GameAtlas.Core.OtherPlatforms.OtherGame { LauncherId = "l", Platform = "PS1", ProgramName = "P", ProgramPath = "p.exe" },
        };
        Assert.Null(GameMetadataClient.Query(game));
    }

    [Fact]
    public void The_service_address_must_be_https()
    {
        Assert.Equal(Service, GameMetadataClient.BaseUrl(Service + "/"));
        Assert.Null(GameMetadataClient.BaseUrl("http://meta.example.workers.dev"));
        Assert.Null(GameMetadataClient.BaseUrl(""));
        Assert.Null(GameMetadataClient.BaseUrl(null));
        Assert.False(new GameMetadataClient(new HttpClient(), "", "x").Enabled);
    }

    [Fact]
    public void The_service_answer_and_its_genres_are_read()
    {
        var g = GameMetadataClient.Parse("""{"igdbId":1,"title":"Hades","synopsis":"A god's son fights his way out of the underworld.","genres":["Role-playing (RPG)","Indie"],"released":"2020-09-17","developer":"Supergiant Games","source":"IGDB"}""")!;
        Assert.Equal("Hades", g.Title);
        Assert.Equal("Supergiant Games", g.Developer);
        Assert.Equal("Role-playing", GameMetadataClient.Genre(g.Genres));
        Assert.Null(GameMetadataClient.Genre([]));
    }

    [Fact]
    public void Steams_short_description_is_plain_text()
    {
        const string json = """{"1145360":{"success":true,"data":{"short_description":"Defy the god of the dead as you hack and slash out of the Underworld in this rogue-like dungeon crawler from the creators of Bastion &amp; Transistor.<br>"}}}""";
        Assert.Equal("Defy the god of the dead as you hack and slash out of the Underworld in this rogue-like dungeon crawler from the creators of Bastion & Transistor.",
            SteamDescription.Parse(json, "1145360"));
        Assert.Null(SteamDescription.Parse("""{"1":{"success":false}}""", "1"));
    }

    [Fact]
    public async Task Steam_comes_first_then_the_service_for_the_genre_and_Wikipedia_is_not_needed()
    {
        var fake = new Fake(url =>
            url.StartsWith("https://store.steampowered.com/") ? (HttpStatusCode.OK, """{"7":{"success":true,"data":{"short_description":"Dig deep. Find the light."}}}""")
            : url.StartsWith(Service) ? (HttpStatusCode.OK, """{"title":"Hollow Deep","synopsis":"IGDB words.","genres":["Platform"]}""")
            : null);
        var http = new HttpClient(fake);
        var service = new SynopsisService(http, Path.Combine(_dir, "a.json"), "x", new GameMetadataClient(http, Service, "x"));
        var game = Steam("7");

        Assert.True(await service.LookupAsync(game));
        Assert.Equal(new Synopsis("Dig deep. Find the light.", "From Steam"), service.For(game));
        Assert.Equal("Platform", service.Genre(game));
        Assert.Contains(fake.Urls, u => u == Service + "/v1/game?steamAppId=7");
        Assert.DoesNotContain(fake.Urls, u => u.Contains("wikipedia"));
    }

    [Fact]
    public async Task With_no_store_text_the_service_text_is_credited_to_IGDB()
    {
        var fake = new Fake(url => url.StartsWith(Service) ? (HttpStatusCode.OK, """{"title":"Spirit Tide","synopsis":"Sail the spirit sea. Free the drowned kings.","genres":["Adventure"]}""") : null);
        var http = new HttpClient(fake);
        var service = new SynopsisService(http, Path.Combine(_dir, "b.json"), "x", new GameMetadataClient(http, Service, "x"));
        var game = Epic("Spirit Tide");

        Assert.True(await service.LookupAsync(game));
        Assert.Equal(new Synopsis("Sail the spirit sea. Free the drowned kings.", "Data from IGDB"), service.For(game));
        Assert.Contains(fake.Urls, u => u == Service + "/v1/game?name=Spirit%20Tide&platform=pc");
        Assert.DoesNotContain(fake.Urls, u => u.Contains("igdb.com") || u.Contains("twitch.tv"));
    }

    [Fact]
    public async Task Not_found_anywhere_is_kept_and_unreachable_everywhere_is_tried_later()
    {
        var notFound = new Fake(url => url.StartsWith(Service) ? (HttpStatusCode.NotFound, """{"error":"not found"}""")
            : url.Contains("list=search") ? (HttpStatusCode.OK, """{"query":{"search":[]}}""")
            : url.Contains("prop=extracts") ? (HttpStatusCode.OK, """{"query":{"pages":[{"title":"x","missing":true}]}}""")
            : null);
        var http = new HttpClient(notFound);
        var kept = new SynopsisService(http, Path.Combine(_dir, "c.json"), "x", new GameMetadataClient(http, Service, "x"));
        var game = Epic("Nothing Known");
        await kept.LookupAsync(game);
        Assert.Null(kept.For(game));
        Assert.False(kept.Needs(game, DateTimeOffset.UtcNow));

        var offline = new HttpClient(new Fake(_ => null));
        var later = new SynopsisService(offline, Path.Combine(_dir, "d.json"), "x", new GameMetadataClient(offline, Service, "x"));
        Assert.False(await later.LookupAsync(game));
        Assert.True(later.Needs(game, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Older_answers_are_looked_up_again_once_and_keep_the_Wikipedia_credit()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "old.json");
        var game = Steam("7");
        File.WriteAllText(file, "{\"steam-7\":{\"Text\":\"Old words.\",\"Article\":\"Hollow Deep\",\"Rules\":3,\"CheckedAt\":\"" + DateTimeOffset.UtcNow.ToString("o") + "\",\"ForTitle\":\"Hollow Deep\"}}");
        var service = new SynopsisService(new HttpClient(new Fake(_ => null)), file, "x");
        Assert.Equal(new Synopsis("Old words.", "From Wikipedia"), service.For(game));
        Assert.True(service.Needs(game, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task The_details_sheet_gets_the_whole_text_year_and_developer()
    {
        const string long_ = "Sail the spirit sea. Free the drowned kings. Every voyage changes the map, and every king you free remembers you. The tide turns when the last bell rings.";
        var fake = new Fake(url => url.StartsWith(Service)
            ? (HttpStatusCode.OK, "{\"title\":\"Spirit Tide\",\"synopsis\":\"" + long_ + "\",\"genres\":[\"Adventure\"],\"released\":\"2021-05-04\",\"developer\":\"Tidewright\"}")
            : null);
        var http = new HttpClient(fake);
        var service = new SynopsisService(http, Path.Combine(_dir, "e.json"), "x", new GameMetadataClient(http, Service, "x"));
        var game = Epic("Spirit Tide");
        Assert.Equal(new GameDetails(null, null, null, null, null), service.Details(game));

        await service.LookupAsync(game);
        var d = service.Details(game);
        Assert.Equal(long_, d.Text);
        Assert.Equal("Data from IGDB", d.Credit);
        Assert.Equal("Adventure · 2021 · Tidewright", d.Facts);
        Assert.True(service.For(game)!.Text.Length <= SynopsisText.MaxLength); // Home keeps the short cut

        service.SetOwn(game, "Mine.");
        Assert.Equal("Mine.", service.Details(game).Text);
        Assert.Null(service.Details(game).Credit);
    }

    [Fact]
    public void Facts_leave_out_what_is_missing() =>
        Assert.Equal("Platform · Moonlit", new GameDetails("x", null, "Platform", null, "Moonlit").Facts);
}
