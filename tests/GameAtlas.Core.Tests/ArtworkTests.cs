using System.ComponentModel;
using System.Net;
using System.Text;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

/// <summary>Answers requests from a table and records them.</summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];
    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(Respond(request));
    }

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Bytes(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
}

/// <summary>A small fake of the SteamGridDB API.</summary>
internal sealed class FakeSgdb
{
    public FakeHttp Http { get; } = new();
    public int ImageDownloads;

    public FakeSgdb()
    {
        Http.Respond = r =>
        {
            var url = r.RequestUri!.AbsoluteUri;
            if (url.StartsWith("https://cdn2.steamgriddb.com/")) { ImageDownloads++; return FakeHttp.Bytes("png:" + url); }
            var path = r.RequestUri.AbsolutePath;
            return path switch
            {
                "/api/v2/games/steam/620" => FakeHttp.Json("""{"success":true,"data":{"id":11,"name":"Portal 2"}}"""),
                "/api/v2/search/autocomplete/Hollow%20Knight" or "/api/v2/search/autocomplete/Hollow Knight" =>
                    FakeHttp.Json("""{"success":true,"data":[{"id":98,"name":"Hollow Knight: Silksong"},{"id":99,"name":"Hollow Knight"}]}"""),
                "/api/v2/grids/game/99" => FakeHttp.Json("""
                    {"success":true,"data":[
                      {"id":1,"score":5,"style":"alternate","url":"https://cdn2.steamgriddb.com/grid/nsfw.png","thumb":"t","width":512,"height":512,"nsfw":true,"humor":false,"epilepsy":false},
                      {"id":2,"score":3,"style":"alternate","url":"https://cdn2.steamgriddb.com/grid/a.png","thumb":"https://cdn2.steamgriddb.com/thumb/a.png","width":512,"height":512,"nsfw":false,"humor":false,"epilepsy":false}
                    ]}
                    """),
                "/api/v2/heroes/game/99" => FakeHttp.Json("""{"success":true,"data":[{"id":3,"url":"https://cdn2.steamgriddb.com/hero/h.jpg","thumb":"t","width":1920,"height":620}]}"""),
                "/api/v2/logos/game/99" => FakeHttp.Json("""{"success":true,"data":[]}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        };
    }
}

public class SteamGridDbClientTests
{
    [Fact]
    public async Task SendsTheKeyAsBearerAndFiltersFlaggedImages()
    {
        var fake = new FakeSgdb();
        var client = new SteamGridDbClient(new HttpClient(fake.Http), () => "secret-key");

        var images = await client.ImagesAsync(99, SgdbCategory.SquareGrid, "alternate");

        Assert.Equal([2], images.Select(i => i.Id));
        var request = fake.Http.Requests.Single();
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal("secret-key", request.Headers.Authorization?.Parameter);
        Assert.Contains("dimensions=512x512,1024x1024", request.RequestUri!.Query);
        Assert.Contains("styles=alternate", request.RequestUri.Query);
        Assert.Contains("nsfw=false", request.RequestUri.Query);
    }

    [Fact]
    public async Task DoesNothingWithoutAKeyUnlessAProxyIsUsed()
    {
        var fake = new FakeSgdb();
        var noKey = new SteamGridDbClient(new HttpClient(fake.Http), () => null);
        Assert.False(noKey.IsAvailable);
        Assert.Null(await noKey.GameBySteamAppIdAsync("620"));
        Assert.Empty(fake.Http.Requests);

        fake.Http.Respond = _ => FakeHttp.Json("""{"success":true,"data":{"id":11,"name":"Portal 2"}}""");
        var proxy = new SteamGridDbClient(new HttpClient(fake.Http), () => null, new Uri("https://sgdb-proxy.example/api/v2"));
        Assert.True(proxy.IsAvailable);
        Assert.Equal(11, (await proxy.GameBySteamAppIdAsync("620"))?.Id);
        Assert.Equal("https://sgdb-proxy.example/api/v2/games/steam/620", fake.Http.Requests.Single().RequestUri!.AbsoluteUri);
        Assert.Null(fake.Http.Requests.Single().Headers.Authorization);
    }

    [Fact]
    public async Task BacksOffWhenRateLimitedOrOffline()
    {
        var http = new FakeHttp();
        var time = new ManualTime();
        var client = new SteamGridDbClient(new HttpClient(http), () => "k", time: time);

        http.Respond = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(30)) } };
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Single(http.Requests); // second call didn't hit the network

        time.Now += TimeSpan.FromSeconds(31);
        http.Respond = _ => throw new HttpRequestException("offline");
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Equal(2, http.Requests.Count);
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task NetworkRestoredClearsOnlyAnOfflineBackoff()
    {
        var http = new FakeHttp();
        var client = new SteamGridDbClient(new HttpClient(http), () => "k", time: new ManualTime());

        http.Respond = _ => throw new HttpRequestException("offline");
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Equal(SgdbStatus.Offline, client.LastStatus);
        client.NetworkRestored();
        http.Respond = _ => FakeHttp.Json("""{"success":true,"data":[]}""");
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Equal(2, http.Requests.Count); // not held back by the offline back-off
        Assert.Equal(SgdbStatus.Ok, client.LastStatus);

        http.Respond = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        await client.SearchAsync("x");
        client.NetworkRestored();
        await client.SearchAsync("x");
        Assert.Equal(3, http.Requests.Count); // a rate limit is still respected
        Assert.Equal(SgdbStatus.RateLimited, client.LastStatus);
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

public class ArtworkServiceTests
{
    private static Game G(string id, string title, StoreId store, GameArt? art = null) => new()
    {
        Id = id, Store = store, StoreGameId = id.Split(':')[1], Title = title, Launch = new UriLaunch("x:"), Art = art ?? new(),
    };

    private static (ArtworkService Service, FakeSgdb Fake, ArtStore Store) Create(TempDir t, ArtworkSettings? settings = null,
        Func<bool>? isOnline = null)
    {
        var fake = new FakeSgdb();
        var http = new HttpClient(fake.Http);
        var store = new ArtStore(Path.Combine(t.Path, "art-overrides.json"), Path.Combine(t.Path, "art-auto.json"));
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")), store,
            () => settings ?? new ArtworkSettings(), isOnline, pace: TimeSpan.Zero);
        return (service, fake, store);
    }

    private static Game Installed(Game g) => g with { InstallDir = @"C:\Games\" + g.Title };

    [Fact]
    public async Task AFailedLookupLeavesNoSavedEntry()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        fake.Http.Respond = _ => throw new HttpRequestException("offline");

        Assert.Null(await service.FetchMissingAsync([G("epic:hk", "Hollow Knight", StoreId.Epic)], default));
        Assert.Empty(await store.AutoAsync());
        var autoFile = Path.Combine(t.Path, "art-auto.json");
        Assert.False(File.Exists(autoFile) && File.ReadAllText(autoFile).Contains("epic:hk"));

        // After a restart with the network back, the game is looked up straight away, not in 14 days.
        var (restarted, fake2, _) = Create(t);
        var filled = await restarted.FetchMissingAsync([G("epic:hk", "Hollow Knight", StoreId.Epic)], default);
        Assert.NotNull(filled!.Single().Art.Cover);
        Assert.NotEmpty(fake2.Http.Requests);
    }

    [Fact]
    public async Task ARateLimitStopsTheBatchAndTheSameGamesAreRetriedNextSync()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        IReadOnlyList<Game> games = [G("epic:hk", "Hollow Knight", StoreId.Epic), G("epic:a", "Alpha", StoreId.Epic), G("epic:b", "Beta", StoreId.Epic)];
        var respond = fake.Http.Respond;
        fake.Http.Respond = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.Zero) } };

        Assert.Null(await service.FetchMissingAsync(games, default));
        Assert.Single(fake.Http.Requests); // stopped at the first 429, didn't try the other games
        Assert.Empty(await store.AutoAsync());

        fake.Http.Respond = respond; // the limit has passed
        var filled = await service.FetchMissingAsync(games, default);
        Assert.NotNull(filled!.Single(g => g.Id == "epic:hk").Art.Cover);
        Assert.Equal(["epic:a", "epic:b", "epic:hk"], (await store.AutoAsync()).Keys.Order());
    }

    [Fact]
    public async Task ARateLimitMidBatchKeepsTheGamesFinishedBeforeIt()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        var respond = fake.Http.Respond;
        fake.Http.Respond = r => r.RequestUri!.AbsolutePath.Contains("Beta")
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            : respond(r);

        await service.FetchMissingAsync([Installed(G("epic:hk", "Hollow Knight", StoreId.Epic)), G("epic:b", "Beta", StoreId.Epic)], default);
        var auto = await store.AutoAsync();
        Assert.True(auto.ContainsKey("epic:hk"));
        Assert.False(auto.ContainsKey("epic:b"));
    }

    [Fact]
    public async Task InstalledGamesAreLookedUpFirst()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);
        await service.FetchMissingAsync([G("epic:owned", "Owned Only", StoreId.Epic), Installed(G("epic:hk", "Hollow Knight", StoreId.Epic))], default);
        Assert.Contains("Hollow", fake.Http.Requests[0].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task WaitsForTheNetworkThenFetches()
    {
        using var t = new TempDir();
        var online = false;
        var (service, fake, store) = Create(t, isOnline: () => online);
        IReadOnlyList<Game> games = [G("epic:hk", "Hollow Knight", StoreId.Epic)];

        Assert.Null(await service.FetchMissingAsync(games, default));
        Assert.Empty(fake.Http.Requests);
        Assert.Empty(await store.AutoAsync());

        online = true;
        Assert.NotNull((await service.FetchMissingAsync(games, default))!.Single().Art.Cover);
    }

    [Fact]
    public async Task AFailedImageDownloadIsNotSavedAsChecked()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        var respond = fake.Http.Respond;
        fake.Http.Respond = r => r.RequestUri!.Host == "cdn2.steamgriddb.com"
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
            : respond(r);

        Assert.Null(await service.FetchMissingAsync([G("epic:hk", "Hollow Knight", StoreId.Epic)], default));
        Assert.Empty(await store.AutoAsync());
    }

    [Fact]
    public async Task StuckEntriesFromOlderVersionsAreClearedOnce()
    {
        using var t = new TempDir();
        var overrides = Path.Combine(t.Path, "art-overrides.json");
        var autoFile = Path.Combine(t.Path, "art-auto.json");
        var marker = Path.Combine(t.Path, "art-auto.repaired");
        var stuck = new Dictionary<string, AutoArt>
        {
            ["epic:stuck"] = new() { CheckedAt = DateTimeOffset.UtcNow },
            ["epic:none"] = new() { SgdbGameId = 5, CheckedAt = DateTimeOffset.UtcNow }, // SteamGridDB really has nothing
            ["epic:art"] = new() { Art = new GameArt("c"), CheckedAt = DateTimeOffset.UtcNow },
        };
        await new ArtStore(overrides, autoFile).SetAutoAsync(stuck);
        File.Delete(marker); // as if written by a version without the repair

        Assert.Equal(["epic:art", "epic:none"], (await new ArtStore(overrides, autoFile).AutoAsync()).Keys.Order());
        Assert.True(File.Exists(marker));

        // Only once: an entry saved after the repair stays.
        await new ArtStore(overrides, autoFile).SetAutoAsync(stuck);
        Assert.Equal(3, (await new ArtStore(overrides, autoFile).AutoAsync()).Count);
    }

    [Fact]
    public async Task FillsInMissingArtOnceAndRemembersIt()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);
        IReadOnlyList<Game> games = [G("epic:hk", "Hollow Knight", StoreId.Epic), G("steam:620", "Portal 2", StoreId.Steam, new GameArt("c", "h", "l"))];

        var filled = await service.FetchMissingAsync(await service.ApplyKnownAsync(games, default), default);

        var hk = filled!.Single(g => g.Id == "epic:hk");
        Assert.StartsWith(Path.Combine(t.Path, "art"), hk.Art.Cover);
        Assert.Equal("png:https://cdn2.steamgriddb.com/grid/a.png", File.ReadAllText(hk.Art.Cover!)); // exact title match, not Silksong
        Assert.NotNull(hk.Art.Hero);
        Assert.Null(hk.Art.Logo); // none on SteamGridDB
        Assert.Equal(hk.Art, hk.DefaultArt);
        Assert.DoesNotContain(fake.Http.Requests, r => r.RequestUri!.AbsolutePath.Contains("/620")); // Portal 2 has art

        // A fresh service (app restart) applies it without asking SteamGridDB again.
        var requests = fake.Http.Requests.Count;
        var (again, fake2, _) = Create(t);
        var known = await again.ApplyKnownAsync(games, default);
        Assert.Equal(hk.Art, known.Single(g => g.Id == "epic:hk").Art);
        Assert.Null(await again.FetchMissingAsync(known, default)); // logo was checked recently
        Assert.Empty(fake2.Http.Requests);
    }

    [Fact]
    public async Task AutoFillCanBeTurnedOff()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t, new ArtworkSettings { AutoFill = false });
        Assert.Null(await service.FetchMissingAsync([G("epic:hk", "Hollow Knight", StoreId.Epic)], default));
        Assert.Empty(fake.Http.Requests);
    }

    [Fact]
    public async Task OverridesSurviveResyncAndRestartAndCanBeReset()
    {
        using var t = new TempDir();
        var (service, _, _) = Create(t);
        var steam = G("steam:620", "Portal 2", StoreId.Steam, new GameArt("store-cover", "store-hero", "store-logo"));
        var composed = (await service.ApplyKnownAsync([steam], default))[0];

        var choices = await service.ChoicesAsync(composed, SgdbCategory.Hero, null);
        Assert.Empty(choices); // Steam id 620 → SteamGridDB 11, which has no heroes in the fake
        choices = await service.ChoicesAsync(G("epic:hk", "Hollow Knight", StoreId.Epic), SgdbCategory.Hero, null);
        var updated = await service.ApplyAsync(composed, SgdbCategory.Hero, choices[0]);
        Assert.EndsWith(".jpg", updated!.Art.Hero);
        Assert.Equal("store-hero", updated.DefaultArt!.Hero);

        // Re-sync after restart: the scanner's art comes back, the override still wins.
        var (restarted, _, _) = Create(t);
        var resynced = (await restarted.ApplyKnownAsync([steam], default))[0];
        Assert.Equal(updated.Art.Hero, resynced.Art.Hero);
        Assert.Equal("store-cover", resynced.Art.Cover);
        Assert.True(await restarted.HasOverrideAsync("steam:620"));

        var reset = await restarted.ResetAsync(resynced);
        Assert.Equal("store-hero", reset.Art.Hero);
        Assert.False(await restarted.HasOverrideAsync("steam:620"));
    }

    [Fact]
    public async Task LibrarySyncAppliesArtAndKeepsItAcrossResyncs()
    {
        using var t = new TempDir();
        var (service, _, _) = Create(t);
        var scanner = new StaticScanner(StoreId.Epic, [G("epic:hk", "Hollow Knight", StoreId.Epic)]);
        var library = new LibraryService(Path.Combine(t.Path, "library.json"), [scanner], service);

        var lib = await library.SyncAsync(new GameAtlasSettings());
        Assert.NotNull(lib.Games[0].Art.Cover);

        await library.MarkPlayedAsync("epic:hk");
        lib = await library.SyncAsync(new GameAtlasSettings());
        Assert.NotNull(lib.Games[0].Art.Cover);
        Assert.NotNull(lib.Games[0].LastPlayed);
    }

    private sealed class StaticScanner(StoreId store, IReadOnlyList<Game> games) : IStoreScanner
    {
        public StoreId Store => store;
        public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.FromResult(games);
    }
}

public class LaunchErrorsTests
{
    private static Game G(LaunchTarget launch, StoreId store = StoreId.Gog) => new()
    {
        Id = "x:1", Store = store, StoreGameId = "1", Title = "Hades", Launch = launch,
    };

    [Fact]
    public void ExplainsMissingExesAndUnregisteredLinks()
    {
        Assert.Contains("Couldn't find Hades's program (Hades.exe)",
            LaunchErrors.Describe(G(new ExeLaunch(@"C:\Games\Hades\Hades.exe", [], null)), new Win32Exception(2)));
        Assert.Contains("Epic Games doesn't seem to be installed",
            LaunchErrors.Describe(G(new UriLaunch("com.epicgames.launcher://x"), StoreId.Epic), new Win32Exception(1155)));
        Assert.Equal("Couldn't start Hades: boom", LaunchErrors.Describe(G(new UriLaunch("x:")), new InvalidOperationException("boom")));
    }

    [Fact]
    public void StatusNamesTheLauncher()
    {
        Assert.Equal("Launching via Steam…", LaunchErrors.Status(G(new UriLaunch("steam://"), StoreId.Steam)));
        Assert.Equal("Launching via GOG Galaxy…", LaunchErrors.Status(G(new ExeLaunch(@"C:\GOG Galaxy\GalaxyClient.exe", [], null))));
    }
}

public class SettingsTests
{
    [Fact]
    public async Task NewSettingsRoundTripAndOldFilesGetDefaults()
    {
        using var t = new TempDir();
        var path = Path.Combine(t.Path, "settings.json");
        var settings = new GameAtlasSettings
        {
            Backdrop = BackdropMode.Dimmed,
            LaunchSplash = false,
            Sounds = new SoundSettings { Enabled = false, Volume = 0.3 },
            Lossless = new LosslessScaling.LosslessSettings().WithGame("steam:1", new LosslessScaling.LsOptions { Enabled = true, Sharpness = 7 }),
        };
        await new SettingsStore(path).SaveAsync(settings);
        var loaded = await new SettingsStore(path).LoadAsync();
        Assert.Equal(BackdropMode.Dimmed, loaded.Backdrop);
        Assert.False(loaded.LaunchSplash);
        Assert.Equal(0.3, loaded.Sounds.Volume);
        Assert.Equal(7, loaded.Lossless.For("steam:1").Sharpness);

        File.WriteAllText(path, """{ "enabledStores": { "Steam": false } }""");
        var old = await new SettingsStore(path).LoadAsync();
        Assert.False(old.IsEnabled(StoreId.Steam));
        Assert.True(old.IsEnabled(StoreId.Gog));
        Assert.True(old.Sounds.Enabled);
        Assert.True(old.LaunchSplash);
        Assert.Equal(BackdropMode.On, old.Backdrop);
    }
}
