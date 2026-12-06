using System.Net;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#46: failed lookups mean "don't know", never "no art".</summary>
public class ArtworkRetryTests
{
    private static Game G(string id, string title, InstallState install = InstallState.Installed) => new()
    {
        Id = id, Store = StoreId.Epic, StoreGameId = id.Split(':')[1], Title = title, Launch = new UriLaunch("x:"), Install = install,
    };

    private static (ArtworkService Service, FakeSgdb Fake, ArtStore Store) Create(TempDir t)
    {
        var fake = new FakeSgdb();
        var http = new HttpClient(fake.Http);
        var store = new ArtStore(Path.Combine(t.Path, "art-overrides.json"), Path.Combine(t.Path, "art-auto.json"));
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")), store,
            () => new ArtworkSettings(), pace: TimeSpan.Zero);
        return (service, fake, store);
    }

    [Fact]
    public async Task A_rate_limit_stops_the_batch_saves_nothing_and_the_next_sync_retries()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        var normal = fake.Http.Respond;
        fake.Http.Respond = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        IReadOnlyList<Game> games = [G("epic:hk", "Hollow Knight"), G("epic:other", "Other Game")];

        Assert.Null(await service.FetchMissingAsync(games, default));
        Assert.True(service.LastRunInterrupted);
        Assert.Single(fake.Http.Requests); // stopped at the first refusal, didn't try the other game
        Assert.Empty(await store.AutoAsync());

        // Next sync (new client, so no back-off): the game is looked up and gets its art.
        var (again, fake2, _) = Create(t);
        var filled = await again.FetchMissingAsync(games, default);
        Assert.False(again.LastRunInterrupted);
        Assert.NotNull(filled!.Single(g => g.Id == "epic:hk").Art.Cover);
        Assert.NotEmpty(fake2.Http.Requests);
    }

    [Fact]
    public async Task A_failed_image_download_saves_nothing_for_that_game()
    {
        using var t = new TempDir();
        var (service, fake, store) = Create(t);
        var normal = fake.Http.Respond;
        fake.Http.Respond = r => r.RequestUri!.Host == "cdn2.steamgriddb.com" ? throw new HttpRequestException("offline") : normal(r);

        await service.FetchMissingAsync([G("epic:hk", "Hollow Knight")], default);

        Assert.True(service.LastRunInterrupted);
        Assert.Empty(await store.AutoAsync());
    }

    [Fact]
    public async Task Installed_games_are_looked_up_before_owned_ones()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);

        await service.FetchMissingAsync([G("epic:owned", "Owned Only", InstallState.NotInstalled), G("epic:hk", "Hollow Knight")], default);

        Assert.Contains("Hollow", Uri.UnescapeDataString(fake.Http.Requests[0].RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task Stuck_entries_from_older_versions_are_cleared_once()
    {
        using var t = new TempDir();
        var auto = Path.Combine(t.Path, "art-auto.json");
        var old = new ArtStore(Path.Combine(t.Path, "o.json"), auto);
        await old.SetAutoAsync(new Dictionary<string, AutoArt>
        {
            ["epic:stuck"] = new() { CheckedAt = DateTimeOffset.UtcNow },                       // failed lookup saved as "no art"
            ["epic:none"] = new() { CheckedAt = DateTimeOffset.UtcNow, SgdbGameId = 5 },        // SteamGridDB knows it, has nothing
            ["epic:art"] = new() { CheckedAt = DateTimeOffset.UtcNow, Art = new GameArt(Cover: "c.png") },
        });

        var store = new ArtStore(Path.Combine(t.Path, "o.json"), auto);
        await store.RepairAsync();
        Assert.Equal(["epic:art", "epic:none"], (await store.AutoAsync()).Keys.Order());

        // Later "no art" entries are real answers and stay.
        await store.SetAutoAsync(new Dictionary<string, AutoArt> { ["epic:later"] = new() { CheckedAt = DateTimeOffset.UtcNow } });
        await new ArtStore(Path.Combine(t.Path, "o.json"), auto).RepairAsync();
        Assert.Contains("epic:later", (await new ArtStore(Path.Combine(t.Path, "o.json"), auto).AutoAsync()).Keys);
    }
}
