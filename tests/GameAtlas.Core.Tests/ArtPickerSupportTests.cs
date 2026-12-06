using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#56: what the redesigned picker asks of the artwork service.</summary>
public class ArtPickerSupportTests
{
    private static (ArtworkService Service, FakeSgdb Fake) Create(TempDir t)
    {
        var fake = new FakeSgdb();
        var http = new HttpClient(fake.Http);
        var store = new ArtStore(Path.Combine(t.Path, "o.json"), Path.Combine(t.Path, "a.json"));
        return (new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")), store,
            () => new ArtworkSettings()), fake);
    }

    private static Game Hk(GameArt? art = null) => new()
    {
        Id = "epic:hk", Store = StoreId.Epic, StoreGameId = "hk", Title = "Hollow Knight", Launch = new UriLaunch("x:"), Art = art ?? new(),
    };

    [Fact]
    public async Task Wrong_game_switches_the_game_the_picker_shows()
    {
        using var t = new TempDir();
        var (service, fake) = Create(t);
        Assert.Equal(99, await service.SgdbGameIdAsync(Hk())); // exact title match

        await service.SetSgdbGameAsync(Hk(), 98);
        await service.ChoicesAsync(Hk(), SgdbCategory.SquareGrid, null);

        Assert.Equal(98, await service.SgdbGameIdAsync(Hk()));
        Assert.Contains(fake.Http.Requests, r => r.RequestUri!.AbsolutePath == "/api/v2/grids/game/98");
    }

    [Fact]
    public async Task The_animated_filter_asks_for_animated_images_only()
    {
        using var t = new TempDir();
        var (service, fake) = Create(t);

        await service.ChoicesAsync(Hk(), SgdbCategory.SquareGrid, null, animated: true);

        Assert.Contains(fake.Http.Requests, r => r.RequestUri!.Query.Contains("types=animated"));
        Assert.True(new SgdbImage { Mime = "image/webp" }.Animated);
        Assert.False(new SgdbImage { Mime = "image/png" }.Animated);
    }

    [Fact]
    public async Task Now_using_says_where_each_slot_comes_from()
    {
        using var t = new TempDir();
        var (service, _) = Create(t);
        var game = (await service.ApplyKnownAsync([Hk(new GameArt(Cover: "store.jpg"))], default))[0];

        Assert.Equal("Store artwork", await service.SourceAsync(game, ArtKind.Cover));
        Assert.Equal("Nothing yet", await service.SourceAsync(game, ArtKind.Logo));

        var image = (await service.ChoicesAsync(game, SgdbCategory.SquareGrid, null))[0];
        var picked = await service.ApplyAsync(game, SgdbCategory.SquareGrid, image);
        Assert.Equal("Your pick", await service.SourceAsync(picked!, ArtKind.Cover));
        Assert.Equal(service.LocalPathFor(image.Url), picked!.Art.Tile);
    }
}
