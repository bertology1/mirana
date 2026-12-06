using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#64: the sync saves art on this PC and asks SteamGridDB for installed games only, one at a time.</summary>
public class LibrarySyncTests
{
    private static Game G(string id, string title, InstallState install = InstallState.Installed, int? daysAgo = null,
        GameArt? art = null) => new()
    {
        Id = id, Store = StoreId.Epic, StoreGameId = id.Split(':')[1], Title = title, Launch = new UriLaunch("x:"), Install = install,
        LastPlayed = daysAgo is { } d ? DateTimeOffset.UtcNow.AddDays(-d) : null, Art = art ?? new GameArt(), DefaultArt = art,
    };

    private static (ArtworkService Service, FakeSgdb Fake, ArtStore Store, ArtCache Cache) Create(TempDir t, TimeSpan? pace = null)
    {
        var fake = new FakeSgdb();
        var http = new HttpClient(fake.Http);
        var store = new ArtStore(Path.Combine(t.Path, "art-overrides.json"), Path.Combine(t.Path, "art-auto.json"));
        var cache = new ArtCache(http, Path.Combine(t.Path, "art"));
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), cache, store, () => new ArtworkSettings(),
            pace: pace ?? TimeSpan.Zero);
        return (service, fake, store, cache);
    }

    [Fact]
    public async Task Only_installed_games_are_looked_up_with_progress_for_each()
    {
        using var t = new TempDir();
        var (service, fake, _, _) = Create(t);
        var progress = new List<ArtSyncProgress>();
        service.Progress += progress.Add;

        await service.FetchMissingAsync([G("epic:owned", "Owned Only", InstallState.NotInstalled), G("epic:hk", "Hollow Knight")], default);

        Assert.DoesNotContain(fake.Http.Requests, r => Uri.UnescapeDataString(r.RequestUri!.AbsoluteUri).Contains("Owned Only"));
        Assert.Equal(("Hollow Knight", 1, 1), (progress[0].Game, progress[0].Done, progress[0].Total));
        Assert.True(progress[^1].Finished);
        Assert.True(progress[^1].NewArtworks > 0);
        Assert.Equal(progress[^1].NewArtworks, service.LastNewArtworks);
    }

    [Fact]
    public async Task The_most_recently_played_game_goes_first()
    {
        using var t = new TempDir();
        var (service, _, _, _) = Create(t);
        var order = new List<string?>();
        service.Progress += p => { if (!p.Finished) order.Add(p.Game); };

        await service.FetchMissingAsync([G("epic:old", "Old Game", daysAgo: 30), G("epic:hk", "Hollow Knight", daysAgo: 1)], default);

        Assert.Equal(["Hollow Knight", "Old Game"], order);
    }

    [Fact]
    public async Task Requests_are_paced_and_wait_while_a_game_runs()
    {
        using var t = new TempDir();
        var (service, fake, _, _) = Create(t, pace: TimeSpan.FromMilliseconds(150));
        var running = true;
        service.Paused = () => running;
        var run = service.FetchMissingAsync([G("epic:hk", "Hollow Knight")], default);
        await Task.Delay(300);
        Assert.Empty(fake.Http.Requests); // paused while the game runs
        running = false;
        await run;

        var times = fake.Http.Times;
        Assert.True(times.Count >= 3);
        for (var i = 1; i < times.Count; i++)
            Assert.True(times[i] - times[i - 1] >= TimeSpan.FromMilliseconds(120), $"request {i} came too soon");
    }

    [Fact]
    public async Task Each_finished_game_is_kept_when_a_later_one_fails()
    {
        using var t = new TempDir();
        var (service, fake, store, _) = Create(t);
        var normal = fake.Http.Respond;
        var searches = 0;
        fake.Http.Respond = r => r.RequestUri!.AbsolutePath.Contains("autocomplete") && ++searches == 2
            ? new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests) : normal(r);

        await service.FetchMissingAsync([G("epic:hk", "Hollow Knight", daysAgo: 1), G("epic:hk2", "Hollow Knight", daysAgo: 2)], default);

        Assert.True(service.LastRunInterrupted);
        Assert.Equal(["epic:hk"], (await store.AutoAsync()).Keys); // the next sync carries on with epic:hk2
    }

    [Fact]
    public async Task Store_art_is_saved_on_this_pc_without_asking_SteamGridDB()
    {
        using var t = new TempDir();
        var (service, fake, _, cache) = Create(t);
        fake.Http.Respond = _ => FakeHttp.Bytes("jpg");
        var art = new GameArt(Cover: "https://cdn.example/poster.jpg", Hero: "https://cdn.example/hero.jpg");

        var saved = await service.SaveStoreArtAsync([G("epic:a", "A", art: art), G("epic:b", "B", InstallState.NotInstalled,
            art: new GameArt(Cover: "https://cdn.example/b.jpg", Hero: "https://cdn.example/b-hero.jpg"))], default);

        Assert.Equal(3, saved); // both posters, and the installed game's background only
        Assert.True(File.Exists(cache.PathFor("https://cdn.example/poster.jpg")));
        Assert.DoesNotContain(fake.Http.Requests, r => r.RequestUri!.Host.Contains("steamgriddb"));
        Assert.Equal(0, await service.SaveStoreArtAsync([G("epic:a", "A", art: art)], default)); // already saved
    }

    [Fact]
    public async Task Clearing_saved_artwork_keeps_the_users_own_picks()
    {
        using var t = new TempDir();
        var (service, _, store, cache) = Create(t);
        await service.FetchMissingAsync([G("epic:hk", "Hollow Knight")], default);
        Directory.CreateDirectory(cache.Folder);
        var mine = Path.Combine(cache.Folder, "mine.png");
        await File.WriteAllTextAsync(mine, "png");
        await store.SetOverrideAsync("epic:hk", ArtKind.Cover, mine);

        var deleted = await service.ClearSavedAsync();

        Assert.True(deleted > 0);
        Assert.Empty(await store.AutoAsync());
        Assert.Equal([mine], Directory.GetFiles(cache.Folder));
    }
}
