using GameAtlas.Core.Art;

namespace GameAtlas.Core.Tests;

/// <summary>#121: duotone backdrops.</summary>
public class DuotoneTests
{
    private static byte[] Fill(int count, byte r, byte g, byte b)
    {
        var px = new byte[count * 4];
        for (var i = 0; i < count; i++) { px[i * 4] = b; px[i * 4 + 1] = g; px[i * 4 + 2] = r; px[i * 4 + 3] = 255; }
        return px;
    }

    [Fact]
    public void TheAtlasMatrixIsTheMockups()
    {
        var m = Duotone.Matrix(Duotone.AtlasDark, Duotone.AtlasLight);
        double[] mockup = [0.0459, 0.1543, 0.0156, 0, 0.0235, 0.1676, 0.5637, 0.0569, 0, 0.0706, 0.1417, 0.4768, 0.0481, 0, 0.1020, 0, 0, 0, 1, 0];
        for (var i = 0; i < mockup.Length; i++) Assert.Equal(mockup[i], m[i], 3);
    }

    [Fact]
    public void TheExampleGamePairMatchesTheMockup()
    {
        var m = Duotone.Matrix(Rgb.FromBytes(18, 10, 30), Rgb.FromBytes(255, 138, 77));
        Assert.Equal(0.1976, m[0], 3);
        Assert.Equal(0.6647, m[1], 3);
        Assert.Equal(0.0706, m[4], 3);
        Assert.Equal(0.3590, m[6], 3);
        Assert.Equal(0.1176, m[14], 3);
    }

    [Fact]
    public void BlackGoesToTheDarkColourAndWhiteToTheLight()
    {
        var px = new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 };
        Duotone.Apply(px, Rgb.FromBytes(18, 10, 30), Rgb.FromBytes(255, 138, 77));
        Assert.Equal(new byte[] { 30, 10, 18, 255, 77, 138, 255, 255 }, px);
    }

    [Fact]
    public void NearlyBlackAndWhiteArtGetsTheAtlasPair()
    {
        var grey = Fill(64, 120, 120, 124);
        var (dark, light) = Duotone.PairFor(grey, 8, 8);
        Assert.Equal(Duotone.AtlasDark, dark);
        Assert.Equal(Duotone.CapForText(Duotone.AtlasLight), light);
    }

    [Fact]
    public void ColourfulArtGetsItsOwnHueForTheHighlightAndADarkShadow()
    {
        // Half bright orange, half deep purple.
        var px = Fill(64, 255, 120, 40).Concat(Fill(64, 40, 10, 70)).ToArray();
        var (dark, light) = Duotone.PairFor(px, 8, 16);
        Assert.True(light.R > light.G && light.G > light.B, $"light {light}"); // orange
        Assert.True(dark.B > dark.G && dark.R > dark.G, $"dark {dark}");       // purple
        Assert.True(Math.Max(dark.R, Math.Max(dark.G, dark.B)) <= 0.13);
    }

    [Fact]
    public void TheHighlightIsCappedSoWhiteTextKeepsFourPointFiveToOne()
    {
        var yellow = Duotone.CapForText(new Rgb(1, 1, 0.6));
        Assert.True(Duotone.TextContrast(yellow) >= Duotone.MinContrast);
        Assert.True(yellow.R < 1); // it had to be darkened
        var (_, light) = Duotone.PairFor(Fill(64, 255, 255, 0), 8, 8);
        Assert.True(Duotone.TextContrast(light) >= Duotone.MinContrast);
    }
}
