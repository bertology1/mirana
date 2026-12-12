namespace GameAtlas.Core.Art;

/// <summary>
/// Film grain in the duotone backdrop (#205, #210): black-and-white (luminance-only) specks, baked into each game's
/// cached duotone image in the same pass as the duotone, so the grain pans and zooms with the art during Ken Burns.
/// There's no separate layer and no work per frame. One 256 × 256 noise tile is made once and repeated; each noise
/// sample covers about 2 screen pixels at 1080p. A speck moves a pixel toward white or black by up to
/// <see cref="Strength"/>, about 4 % on average.
/// </summary>
public static class FilmGrain
{
    public const int TileSize = 256;

    /// <summary>
    /// The most a speck lightens or darkens a pixel (11 %). Most specks are well short of it (the noise clusters around
    /// mid-grey), so the grain moves pixels by about 4 % on average (#210).
    /// </summary>
    public const double Strength = 0.11;

    /// <summary>Whether grain shows: on with every duotone style when the setting is on; "Duotone + grain" (older
    /// settings) always has it; never over the original art.</summary>
    public static bool ShowsOn(BackdropStyle style, bool grainSetting) =>
        style == BackdropStyle.DuotoneGrain || grainSetting && style != BackdropStyle.Original;

    /// <summary>Screen pixels per noise sample: about 2 at 1080p, scaled with the screen's height, at least 1.</summary>
    public static int TexelPixels(int screenPixelsHigh) => Math.Max(1, (int)Math.Round(2.0 * screenPixelsHigh / 1080));

    /// <summary>
    /// Image pixels per noise sample for art shown <paramref name="screenPixelsPerImagePixel"/> times its size, so a
    /// speck is about <see cref="TexelPixels"/> on the screen. At least 1: on art shown larger than that, the specks
    /// come out a little bigger, as the Ken Burns zoom also makes them.
    /// </summary>
    public static int TexelForArt(int screenPixelsHigh, double screenPixelsPerImagePixel) =>
        screenPixelsPerImagePixel <= 0 ? TexelPixels(screenPixelsHigh)
            : Math.Max(1, (int)Math.Round(TexelPixels(screenPixelsHigh) / screenPixelsPerImagePixel));

    private static byte[]? _tile;

    /// <summary>The 256 × 256 noise tile (one byte per sample, 128 = no change), made once.</summary>
    public static byte[] Tile()
    {
        if (_tile is { } tile) return tile;
        var random = new Random(3);
        var fine = new byte[TileSize * TileSize];
        random.NextBytes(fine);
        // A softer octave at half resolution, wrapped so the tile repeats without a seam.
        var half = TileSize / 2;
        var coarse = new byte[half * half];
        random.NextBytes(coarse);
        var result = new byte[TileSize * TileSize];
        for (var y = 0; y < TileSize; y++)
            for (var x = 0; x < TileSize; x++)
                result[y * TileSize + x] = (byte)((fine[y * TileSize + x] * 2 + coarse[(y / 2) * half + x / 2]) / 3);
        return _tile = result;
    }

    /// <summary>
    /// Bakes the grain into an opaque BGRA image of <paramref name="width"/> × <paramref name="height"/>: the tile
    /// repeated, each sample <paramref name="texel"/> pixels square. Above mid-grey a sample moves the pixel toward
    /// white, below it toward black, by up to <see cref="Strength"/>. Alpha is left alone.
    /// </summary>
    public static void Bake(byte[] bgra, int width, int height, int texel)
    {
        if (bgra.Length < width * height * 4) throw new ArgumentException("Buffer too small", nameof(bgra));
        var tile = Tile();
        texel = Math.Max(1, texel);
        for (var y = 0; y < height; y++)
        {
            var row = (y / texel % TileSize) * TileSize;
            for (var x = 0; x < width; x++)
            {
                var n = tile[row + x / texel % TileSize];
                var amount = (n - 128) / 128.0 * Strength; // -11 % … +11 %
                var i = (y * width + x) * 4;
                for (var c = 0; c < 3; c++)
                {
                    var v = bgra[i + c];
                    bgra[i + c] = (byte)Math.Round(amount >= 0 ? v + (255 - v) * amount : v + v * amount);
                }
            }
        }
    }
}
