using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#205: still, luminance-only film grain over the duotone backdrop, on by default.</summary>
public class FilmGrainTests
{
    [Fact]
    public void Grain_is_on_by_default_with_duotone_and_never_over_the_original_art()
    {
        Assert.True(new GameAtlasSettings().BackdropGrain);
        Assert.True(FilmGrain.ShowsOn(BackdropStyle.GameDuotone, grainSetting: true));
        Assert.True(FilmGrain.ShowsOn(BackdropStyle.AtlasDuotone, grainSetting: true));
        Assert.False(FilmGrain.ShowsOn(BackdropStyle.GameDuotone, grainSetting: false));
        Assert.False(FilmGrain.ShowsOn(BackdropStyle.Original, grainSetting: true));
        Assert.True(FilmGrain.ShowsOn(BackdropStyle.DuotoneGrain, grainSetting: false)); // older settings
    }

    [Fact]
    public void Specks_are_about_two_pixels_at_1080p_and_scale_with_the_screen()
    {
        Assert.Equal(2, FilmGrain.TexelPixels(1080));
        Assert.Equal(1, FilmGrain.TexelPixels(720));
        Assert.Equal(3, FilmGrain.TexelPixels(1600));
        Assert.Equal(4, FilmGrain.TexelPixels(2160));
    }

    [Fact]
    public void The_tile_repeats_and_specks_are_black_or_white_only()
    {
        Assert.Same(FilmGrain.Tile(), FilmGrain.Tile());
        const int w = 600, h = 8, texel = 2;
        var px = new byte[w * h * 4];
        FilmGrain.Fill(px, w, h, texel);
        // Grey only (B = G = R), premultiplied: white has value = alpha, black has value 0.
        for (var i = 0; i < px.Length; i += 4)
        {
            Assert.Equal(px[i], px[i + 1]);
            Assert.Equal(px[i], px[i + 2]);
            Assert.True(px[i] == 0 || px[i] == px[i + 3]);
        }
        // Each sample covers texel × texel pixels, and the tile repeats every 256 samples.
        int At(int x, int y) => px[(y * w + x) * 4 + 3];
        Assert.Equal(At(0, 0), At(1, 1));
        Assert.Equal(At(10, 2), At(10 + FilmGrain.TileSize * texel, 2));
        // Both lighter and darker specks: it's a texture, not a tint.
        var white = 0; var black = 0;
        for (var i = 0; i < px.Length; i += 4) { if (px[i + 3] == 0) continue; if (px[i] > 0) white++; else black++; }
        Assert.True(white > 100 && black > 100);
    }
}
