using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#92: square art saved in the Cover slot hid the store's poster in the Library.</summary>
public class PosterCoverTests
{
    private static byte[] Png(int w, int h)
    {
        var b = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), h);
        return b;
    }

    [Theory]
    [InlineData(600, 900, true)]
    [InlineData(342, 482, true)]
    [InlineData(660, 930, true)]
    [InlineData(1024, 1024, false)]
    [InlineData(920, 430, false)]
    public void PosterShape(int w, int h, bool poster) => Assert.Equal(poster, ImageSize.IsPoster((double)w / h));

    [Fact]
    public async Task SquareCoverMovesToSquareSlotAndPosterStays()
    {
        using var t = new TempDir();
        var square = Path.Combine(t.Path, "sq.png"); File.WriteAllBytes(square, Png(1024, 1024));
        var poster = Path.Combine(t.Path, "p.png"); File.WriteAllBytes(poster, Png(600, 900));
        var wide = Path.Combine(t.Path, "w.png"); File.WriteAllBytes(wide, Png(920, 430));
        var autoFile = Path.Combine(t.Path, "art-auto.json");
        var store = new ArtStore(Path.Combine(t.Path, "art-overrides.json"), autoFile);
        await store.SetAutoAsync(new Dictionary<string, AutoArt>
        {
            ["steam:1"] = new() { Art = new GameArt(Cover: square, Hero: "h.png"), CoverAspect = 1, SquareChecked = true },
            ["steam:2"] = new() { Art = new GameArt(Cover: poster), CoverAspect = 600.0 / 900, SquareChecked = true },
            ["steam:3"] = new() { Art = new GameArt(Cover: wide, Square: square), SquareChecked = true },
        });
        await store.SetOverrideAsync("steam:4", ArtKind.Cover, square); // the user's own choice is left alone

        await store.FixNonPosterCoversAsync(p => File.Exists(p) ? ImageSize.Aspect(p) : null);

        var fresh = await new ArtStore(Path.Combine(t.Path, "art-overrides.json"), autoFile).AutoAsync();
        Assert.Null(fresh["steam:1"].Art.Cover);
        Assert.Equal(square, fresh["steam:1"].Art.Square);
        Assert.Equal("h.png", fresh["steam:1"].Art.Hero);
        Assert.False(fresh["steam:1"].SquareChecked);
        Assert.Equal(poster, fresh["steam:2"].Art.Cover);
        Assert.Null(fresh["steam:3"].Art.Cover);
        Assert.Equal(square, fresh["steam:3"].Art.Square);
        Assert.Equal(square, (await store.OverridesAsync())["steam:4"].Cover);
    }
}
