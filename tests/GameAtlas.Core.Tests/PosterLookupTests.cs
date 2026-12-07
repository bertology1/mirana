using GameAtlas.Core.Art;
using GameAtlas.Core.ForYou;

namespace GameAtlas.Core.Tests;

public class PosterLookupTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), $"posters-{Guid.NewGuid():N}.json");

    [Fact]
    public async Task FindsTheExactTitlesPortraitPosterAndRemembersIt()
    {
        var fake = new FakeSgdb();
        var file = TempFile();
        var lookup = new PosterLookup(new SteamGridDbClient(new HttpClient(fake.Http), () => "key"), file);

        Assert.Equal("https://cdn2.steamgriddb.com/thumb/a.png", await lookup.PosterAsync("Hollow Knight"));
        Assert.Contains(fake.Http.Requests, r => r.RequestUri!.AbsolutePath == "/api/v2/grids/game/99"
            && r.RequestUri.Query.Contains("dimensions=600x900"));

        var asked = fake.Http.Requests.Count;
        var again = new PosterLookup(new SteamGridDbClient(new HttpClient(fake.Http), () => "key"), file);
        Assert.Equal("https://cdn2.steamgriddb.com/thumb/a.png", await again.PosterAsync("hollow knight"));
        Assert.Equal(asked, fake.Http.Requests.Count); // from the file, no new requests
        File.Delete(file);
    }

    [Fact]
    public async Task NoKeyMeansNoPosterAndNoRequests()
    {
        var fake = new FakeSgdb();
        var lookup = new PosterLookup(new SteamGridDbClient(new HttpClient(fake.Http), () => null), TempFile());
        Assert.Null(await lookup.PosterAsync("Hollow Knight"));
        Assert.Empty(fake.Http.Requests);
    }
}
