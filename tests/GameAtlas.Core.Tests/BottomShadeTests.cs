using GameAtlas.Core.Art;

namespace GameAtlas.Core.Tests;

/// <summary>#277: Home's bottom fade, baked into the backdrop under the grain.</summary>
public class BottomShadeTests
{
    [Fact]
    public void Eased_from_clear_to_80_percent_over_150_px()
    {
        Assert.Equal(0, BottomShade.AlphaAt(150));
        Assert.Equal(0, BottomShade.AlphaAt(400));
        Assert.Equal(0.8, BottomShade.AlphaAt(0), 6);
        Assert.Equal(0.4, BottomShade.AlphaAt(75), 6); // smootherstep is 0.5 half way
        Assert.True(BottomShade.AlphaAt(140) < 0.01); // eased: no visible top edge
    }

    [Fact]
    public void Baked_only_where_the_art_ends_at_the_screen_bottom()
    {
        Assert.True(BottomShade.CanBake(1920, 620, 1920, 620)); // fits exactly
        Assert.True(BottomShade.CanBake(4000, 800, 1920, 400)); // wide art: pans sideways, bottom stays
        Assert.False(BottomShade.CanBake(1000, 2000, 1920, 1080)); // tall art pans up and down
        var px = new byte[4 * 4 * 2];
        Assert.False(BottomShade.Bake(px, 2, 4, 1920, 1080)); // tall: left alone
        Assert.All(px, b => Assert.Equal(0, b));
    }

    [Fact]
    public void White_art_under_the_prompts_keeps_white_text_above_4_5_to_1()
    {
        // A 1920 x 1080 white image on a 1920 x 1080 view: the prompts' text sits about 36 px above the bottom.
        const int w = 1, h = 1080;
        var px = Enumerable.Repeat((byte)255, w * h * 4).ToArray();
        Assert.True(BottomShade.Bake(px, w, h, 1, 1080));
        var row = h - 36;
        static double Lin(byte c) { var v = c / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        var i = row * 4;
        var lum = 0.2126 * Lin(px[i + 2]) + 0.7152 * Lin(px[i + 1]) + 0.0722 * Lin(px[i]);
        Assert.True(1.05 / (lum + 0.05) >= 4.5, $"contrast {1.05 / (lum + 0.05):0.0}");
        Assert.Equal(255, px[(h - 200) * 4]); // above the fade: untouched
    }

    [Fact]
    public void Bottom_shadow_is_smoke_by_default_and_saved_by_name()
    {
        Assert.Equal(GameAtlas.Core.Models.BottomShadow.Smoke, new GameAtlas.Core.Models.GameAtlasSettings().BottomShadow);
        var json = System.Text.Json.JsonSerializer.Serialize(GameAtlas.Core.Models.BottomShadow.Smooth);
        Assert.Contains("\"Smooth\"", json);
    }
}
