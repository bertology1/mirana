using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#205, #210: luminance-only film grain baked into the duotone backdrop (about 4 %), on by default.</summary>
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
    public void Specks_stay_about_two_screen_pixels_on_art_shown_larger()
    {
        // 1280-wide art filling a 1080p screen shown 1.5x: a speck of 2 screen pixels is about 1 image pixel.
        Assert.Equal(1, FilmGrain.TexelForArt(1080, 1.5));
        Assert.Equal(2, FilmGrain.TexelForArt(1080, 1.0));
        Assert.Equal(2, FilmGrain.TexelForArt(2160, 2.0));
        Assert.Equal(1, FilmGrain.TexelForArt(800, 3.0)); // never below one pixel
    }

    [Fact]
    public void Baked_grain_is_black_and_white_about_four_percent_and_repeats_with_the_tile()
    {
        Assert.Same(FilmGrain.Tile(), FilmGrain.Tile());
        const int w = 600, h = 8, texel = 2;
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = 60; px[i + 1] = 90; px[i + 2] = 140; px[i + 3] = 255; } // a duotone mid-tone
        FilmGrain.Bake(px, w, h, texel);

        double total = 0; var lighter = 0; var darker = 0;
        for (var i = 0; i < px.Length; i += 4)
        {
            Assert.Equal(255, px[i + 3]); // alpha untouched
            // Luminance-only: every channel moves the same way, toward white or toward black.
            var up = px[i] > 60; var down = px[i] < 60;
            Assert.False(up && px[i + 2] < 140); // never opposite ways (rounding can leave one channel unmoved)
            Assert.False(down && px[i + 2] > 140);
            if (up) lighter++; else if (down) darker++;
            // How far toward white or black, as a share of the way there (red channel, 140).
            var r = px[i + 2];
            var share = r >= 140 ? (r - 140) / (255.0 - 140) : (140 - r) / 140.0;
            Assert.True(share <= FilmGrain.Strength + 0.01);
            total += share;
        }
        var mean = total / (w * h);
        Assert.InRange(mean, 0.03, 0.05); // about 4 %
        Assert.True(lighter > 100 && darker > 100); // a texture, not a tint

        // Each sample covers texel × texel pixels, and the tile repeats every 256 samples.
        int At(int x, int y) => px[(y * w + x) * 4 + 2];
        Assert.Equal(At(0, 0), At(1, 1));
        Assert.Equal(At(10, 2), At(10 + FilmGrain.TileSize * texel, 2));
    }
}
