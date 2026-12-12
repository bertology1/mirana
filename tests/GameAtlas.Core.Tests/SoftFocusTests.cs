using GameAtlas.Core.Art;

namespace GameAtlas.Core.Tests;

/// <summary>#225: the soft-focus blur baked into the backdrop.</summary>
public class SoftFocusTests
{
    private static byte[] Image(int w, int h, Func<int, int, byte> value)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = value(x, y);
                px[i + 3] = 255;
            }
        return px;
    }

    [Fact]
    public void A_flat_picture_stays_the_same()
    {
        var px = Image(40, 30, (_, _) => 120);
        SoftFocus.Blur(px, 40, 30, 3);
        Assert.All(px.Where((_, i) => i % 4 != 3), v => Assert.Equal(120, v));
        Assert.All(px.Where((_, i) => i % 4 == 3), v => Assert.Equal(255, v));
    }

    [Fact]
    public void A_hard_edge_softens_but_stays_where_it_was()
    {
        const int w = 40, h = 10;
        var px = Image(w, h, (x, _) => x < 20 ? (byte)0 : (byte)255);
        SoftFocus.Blur(px, w, h, 2);
        byte At(int x) => px[(5 * w + x) * 4];
        Assert.Equal(0, At(0));
        Assert.Equal(255, At(w - 1));
        Assert.InRange(At(19), 40, 127);   // dark side lifted a little
        Assert.InRange(At(20), 128, 215);  // light side lowered a little
        Assert.True(At(18) <= At(19) && At(19) <= At(20) && At(20) <= At(21)); // still in order
    }

    [Fact]
    public void Mean_brightness_is_kept()
    {
        const int w = 64, h = 48;
        var px = Image(w, h, (x, y) => (byte)((x * 7 + y * 13) % 256));
        double Mean() => px.Where((_, i) => i % 4 == 0).Average(v => (double)v);
        var before = Mean();
        SoftFocus.Blur(px, w, h, 3);
        Assert.InRange(Mean(), before - 3, before + 3);
    }

    [Theory]
    [InlineData(1080, 1.0, 3)]
    [InlineData(2160, 1.0, 6)]
    [InlineData(1080, 1.5, 2)]
    [InlineData(800, 4.0, 1)]   // never below one pixel
    public void Radius_is_about_3_screen_pixels_at_1080p(int screenHigh, double screenPerImage, int expected) =>
        Assert.Equal(expected, SoftFocus.RadiusForArt(screenHigh, screenPerImage));

    [Fact]
    public void Band_is_lighter_with_soft_focus()
    {
        Assert.Equal(1.0, SoftFocus.BandOpacity(false));
        Assert.Equal(0.6, 0.7 * SoftFocus.BandOpacity(true), 6);
    }
}
