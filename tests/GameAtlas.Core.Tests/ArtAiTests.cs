using GameAtlas.Core.Ai;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#336 and #337: the decisions behind the on-device artwork features and the Auto SR row.</summary>
public class ArtAiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ga-artai-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { }
    }

    [Fact]
    public void A_square_crop_centres_on_the_subject_and_stays_inside_the_image()
    {
        // A 600 × 900 poster, the subject in rows 50–70 % (of 10 rows): centred at 60 % = 540 px, crop 600 tall.
        double[] rows = [0, 0, 0, 0, 0, 1, 1, 0, 0, 0];
        Assert.Equal(240, ArtAi.CropTop(rows, 900, 600));
        // Subject at the very top: the crop stays at 0; at the bottom: it stops at the image's edge.
        Assert.Equal(0, ArtAi.CropTop([1, 0, 0, 0, 0, 0, 0, 0, 0, 0], 900, 600));
        Assert.Equal(300, ArtAi.CropTop([0, 0, 0, 0, 0, 0, 0, 0, 0, 1], 900, 600));
    }

    [Fact]
    public void No_clear_subject_keeps_the_top_crop()
    {
        Assert.Null(ArtAi.CropTop(new double[10], 900, 600));
        Assert.Null(ArtAi.CropTop([0.1, 0, 0, 0, 0, 0, 0, 0, 0, 0], 900, 600)); // 1 % of the image: noise
        Assert.Null(ArtAi.CropTop([1, 1], 600, 600)); // already square
        Assert.Null(ArtAi.CropTop([], 900, 600));
    }

    [Fact]
    public void Only_a_wide_lettered_cut_out_is_a_wordmark()
    {
        Assert.True(ArtAi.IsWordmark(900, 250, 1920, 1080, 0.4));
        Assert.False(ArtAi.IsWordmark(500, 700, 1920, 1080, 0.5)); // a character: taller than wide
        Assert.False(ArtAi.IsWordmark(300, 100, 1920, 1080, 0.4)); // too small
        Assert.False(ArtAi.IsWordmark(900, 250, 1920, 1080, 0.95)); // a solid block
        Assert.False(ArtAi.IsWordmark(900, 250, 1920, 1080, 0.05)); // specks
    }

    [Fact]
    public void Small_covers_are_upscaled_to_the_tile_never_beyond()
    {
        Assert.Equal((448, 672), ArtAi.UpscaleTarget(200, 300, 448));
        Assert.Equal((400, 600), ArtAi.UpscaleTarget(100, 150, 448)); // at most 4×
        Assert.Null(ArtAi.UpscaleTarget(600, 900, 448)); // already big enough
        Assert.Null(ArtAi.UpscaleTarget(420, 630, 448)); // within 10 %
    }

    [Fact]
    public void The_players_own_pick_is_never_altered()
    {
        var store = new GameArt(Cover: "store.jpg");
        var game = new Game { Id = "g", Store = StoreId.Steam, StoreGameId = "1", Title = "G", Launch = new UriLaunch("x:"), Art = store, DefaultArt = store };
        Assert.False(ArtAi.IsUserPick(game, ArtKind.Cover));
        Assert.True(ArtAi.IsUserPick(game with { Art = new GameArt(Cover: "mine.png") }, ArtKind.Cover));
    }

    [Fact]
    public void Results_are_kept_for_good_and_a_changed_file_is_a_new_key()
    {
        var file = Path.Combine(_dir, "ai.json");
        var at = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        var key = ArtAi.Key("crop", @"C:\Art\Cover.jpg", 1000, at);
        new ArtAiCache(file).Set(key, new ArtAiResult { CropTop = 120 });
        Assert.True(new ArtAiCache(file).TryGet(key, out var r));
        Assert.Equal(120, r.CropTop);
        Assert.NotEqual(key, ArtAi.Key("crop", @"C:\Art\Cover.jpg", 1001, at));
        Assert.Equal(key, ArtAi.Key("crop", @"c:\art\cover.jpg", 1000, at));
    }

    [Fact]
    public void Auto_SR_shows_only_on_the_ROG_Xbox_Ally_X()
    {
        Assert.True(AutoSr.Supported("ROG Xbox Ally X"));
        Assert.False(AutoSr.Supported("ROG Xbox Ally"));
        Assert.False(AutoSr.Supported("Legion Go"));
        Assert.False(AutoSr.Supported(null));
        Assert.StartsWith("ms-settings:", AutoSr.SettingsUri);
    }
}
