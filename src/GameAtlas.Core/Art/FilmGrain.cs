namespace GameAtlas.Core.Art;

/// <summary>
/// Film grain over the duotone backdrop (#205): black-and-white (luminance-only) specks, still and fixed to the
/// screen, so Home reads like a printed poster and duotone gradients stop banding. One 256 × 256 noise tile is made
/// once and repeated; each noise sample covers about 2 px at 1080p (scaled with the screen). The layer is shown at
/// <see cref="LayerOpacity"/>: specks lighten or darken the art by up to 16 %, about 8 % on average ("Medium").
/// </summary>
public static class FilmGrain
{
    public const int TileSize = 256;

    /// <summary>The grain layer's opacity: two-sided specks (white or black, alpha = distance from mid-grey).</summary>
    public const double LayerOpacity = 0.16;

    /// <summary>Whether grain shows: on with every duotone style when the setting is on; "Duotone + grain" (older
    /// settings) always has it; never over the original art.</summary>
    public static bool ShowsOn(BackdropStyle style, bool grainSetting) =>
        style == BackdropStyle.DuotoneGrain || grainSetting && style != BackdropStyle.Original;

    /// <summary>Screen pixels per noise sample: about 2 at 1080p, scaled with the screen's height, at least 1.</summary>
    public static int TexelPixels(int screenPixelsHigh) => Math.Max(1, (int)Math.Round(2.0 * screenPixelsHigh / 1080));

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
    /// Fills a premultiplied BGRA buffer of <paramref name="width"/> × <paramref name="height"/> screen pixels with the
    /// tile repeated, each sample <paramref name="texel"/> pixels square: above mid-grey a white speck, below it a black
    /// one, alpha twice the distance from mid-grey.
    /// </summary>
    public static void Fill(byte[] bgra, int width, int height, int texel)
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
                var i = (y * width + x) * 4;
                var alpha = (byte)Math.Min(255, Math.Abs(n - 128) * 2);
                var value = n >= 128 ? alpha : (byte)0; // premultiplied: white = alpha, black = 0
                bgra[i] = bgra[i + 1] = bgra[i + 2] = value;
                bgra[i + 3] = alpha;
            }
        }
    }
}
