using System.Runtime.InteropServices.WindowsRuntime;
using GameAtlas.Core.Ai;
using Microsoft.Windows.AI.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace GameAtlas.App.Services;

/// <summary>
/// #336: artwork with Windows' on-device AI, on the AI chip only (Windows' AI APIs; nothing is downloaded or sent):
/// square crops of posters centred on the subject, a title cut out of the key art when a game has no logo, and small
/// covers upscaled to their tile. Each image is processed once, one at a time, never while a game runs, and the result
/// is cached; anything that fails or isn't supported falls back to the normal behaviour. The player's own picks
/// (Change artwork) are never altered: callers check <see cref="ArtAi.IsUserPick"/> first.
/// </summary>
public static class AiArtwork
{
    private static ArtAiCache? _cache;
    private static string _dir = "";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool? _scalerSupported, _extractorSupported;

    /// <summary>The three switches (Settings › Appearance › Artwork), set from the current settings.</summary>
    public static bool SmartCrops { get; set; } = true;
    public static bool LogoCutouts { get; set; } = true;
    public static bool SharpenCovers { get; set; } = true;

    /// <summary>A game started from Game Atlas is running: nothing new starts until it ends.</summary>
    public static bool GameRunning { get; set; }

    public static Action<string>? Log { get; set; }

    public static void Init(string dataDir)
    {
        _dir = Path.Combine(dataDir, "ai-art");
        _cache = new ArtAiCache(Path.Combine(dataDir, "ai-art.json"));
    }

    /// <summary>Super resolution on this device (Windows' ImageScaler), as far as Windows says without loading it.</summary>
    public static bool ScalerSupported => _scalerSupported ??= Supported(() => ImageScaler.GetReadyState().ToString());

    /// <summary>Object extraction on this device (Windows' ImageObjectExtractor).</summary>
    public static bool ExtractorSupported => _extractorSupported ??= Supported(() => ImageObjectExtractor.GetReadyState().ToString());

    /// <summary>"Ready" or "NotReady" (the model can be fetched by Windows); anything else, or no API, is unsupported.</summary>
    private static bool Supported(Func<string> state)
    {
        try { return state() is "Ready" or "NotReady"; }
        catch (Exception) { return false; } // older Windows, no AI chip, or the API isn't there at all
    }

    /// <summary>The level a feature runs at here: the AI chip, or off (Windows' AI APIs don't run on the CPU).</summary>
    public static AiLevel Level(bool featureOn, bool supported) => AiRules.Level(featureOn, supported, gpuCpuSupported: false);

    /// <summary>The line Settings shows under a switch.</summary>
    public static string Describe(bool featureOn, bool supported) =>
        !supported ? "Not available on this device: uses the normal artwork" : AiRules.Describe(Level(featureOn, true));

    private static bool MayRun(bool featureOn, bool supported) =>
        _cache is not null && AiRules.MayRun(Level(featureOn, supported), new AiMoment(GameRunning, Charging: true, Idle: true));

    /// <summary>
    /// Where a square crop of this portrait image starts (pixels of the decoded image, top edge), or null for the top.
    /// Cached; the first time runs foreground extraction on the image.
    /// </summary>
    public static async Task<double?> CropTopAsync(string? source, int width, int height)
    {
        if (!SmartCrops || source is null || !File.Exists(source) || height <= width) return null;
        var key = Key("crop", source);
        if (key is null) return null;
        if (_cache!.TryGet(key, out var hit)) return hit.CropTop is { } t ? t / 10000 * height : null;
        if (!MayRun(SmartCrops, ExtractorSupported)) return null;
        double? fraction = null;
        await Gate.WaitAsync();
        try
        {
            if (GameRunning) return null;
            var (mask, w, h) = await MaskAsync(source);
            if (mask is not null)
            {
                var rows = new double[h];
                for (var y = 0; y < h; y++)
                {
                    var sum = 0;
                    for (var x = 0; x < w; x++) sum += mask[(y * w + x) * 4 + 1] > 127 ? 1 : 0; // green of a grey pixel
                    rows[y] = sum / (double)w;
                }
                if (ArtAi.CropTop(rows, h, w) is { } top) fraction = top / h;
            }
            // Kept as a fraction (×10000) so any decode size of the same file uses it.
            _cache.Set(key, new ArtAiResult { CropTop = fraction * 10000, At = DateTimeOffset.UtcNow });
            Log?.Invoke($"smart crop: {(fraction is null ? "no clear subject" : $"at {fraction:P0}")}");
        }
        catch (Exception ex) { Log?.Invoke($"smart crop failed ({ex.GetType().Name})"); }
        finally { Gate.Release(); }
        return fraction is { } f ? f * height : null;
    }

    /// <summary>A sharper copy of a small cover, made once, or null to use the original.</summary>
    public static async Task<string?> SharperAsync(string? source, int displayWidth)
    {
        if (!SharpenCovers || source is null || !File.Exists(source) || !ScalerSupported) return null;
        int width, height;
        try
        {
            // The file's own size (the tile's decode may already have stretched it).
            using var stream = File.OpenRead(source).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            (width, height) = ((int)decoder.PixelWidth, (int)decoder.PixelHeight);
        }
        catch (Exception) { return null; }
        if (ArtAi.UpscaleTarget(width, height, displayWidth) is not { } target) return null;
        var key = Key("sharp", source, target.Width);
        if (key is null) return null;
        if (_cache!.TryGet(key, out var hit)) return hit.File is { } f && File.Exists(f) ? f : null;
        if (!MayRun(SharpenCovers, ScalerSupported)) return null;
        await Gate.WaitAsync();
        try
        {
            if (GameRunning) return null;
            using var input = await DecodeAsync(source);
            if (ImageScaler.GetReadyState().ToString() == "NotReady") await ImageScaler.EnsureReadyAsync(); // Windows fetches its model once
            var scaler = await ImageScaler.CreateAsync();
            using var output = scaler.ScaleSoftwareBitmap(input, target.Width, target.Height);
            var file = Path.Combine(_dir, $"sharp-{Hash(key)}.png");
            await SaveAsync(output, file);
            _cache.Set(key, new ArtAiResult { File = file, At = DateTimeOffset.UtcNow });
            Log?.Invoke($"sharpened a {width}×{height} cover to {target.Width}×{target.Height}");
            return file;
        }
        catch (Exception ex)
        {
            Log?.Invoke($"sharpen failed ({ex.GetType().Name})");
            _cache.Set(key, new ArtAiResult { At = DateTimeOffset.UtcNow });
            return null;
        }
        finally { Gate.Release(); }
    }

    /// <summary>A title cut out of the key art, only when it's clearly a wordmark; null: show the name in text.</summary>
    public static async Task<string?> LogoCutoutAsync(string? keyArt)
    {
        if (!LogoCutouts || keyArt is null || !File.Exists(keyArt)) return null;
        var key = Key("logo", keyArt);
        if (key is null) return null;
        if (_cache!.TryGet(key, out var hit)) return hit.File is { } f && File.Exists(f) ? f : null;
        if (!MayRun(LogoCutouts, ExtractorSupported)) return null;
        await Gate.WaitAsync();
        string? result = null;
        try
        {
            if (GameRunning) return null;
            var (mask, w, h) = await MaskAsync(keyArt, maxWidth: 1600); // the logo is shown up to 640 px wide
            if (mask is not null && Bounds(mask, w, h) is { } b)
            {
                var bw = b.X1 - b.X0 + 1;
                var bh = b.Y1 - b.Y0 + 1;
                if (ArtAi.IsWordmark(bw, bh, w, h, b.Count / (double)(bw * bh)))
                {
                    using var art = await DecodeAsync(keyArt, (uint)w, (uint)h);
                    var pixels = new byte[w * h * 4];
                    art.CopyToBuffer(pixels.AsBuffer());
                    var cut = new byte[bw * bh * 4];
                    for (var y = 0; y < bh; y++)
                        for (var x = 0; x < bw; x++)
                        {
                            var from = ((b.Y0 + y) * w + b.X0 + x) * 4;
                            var a = mask[from + 1];
                            var to = (y * bw + x) * 4;
                            for (var c = 0; c < 3; c++) cut[to + c] = (byte)(pixels[from + c] * a / 255); // premultiplied
                            cut[to + 3] = a;
                        }
                    result = Path.Combine(_dir, $"logo-{Hash(key)}.png");
                    Directory.CreateDirectory(_dir);
                    using var stream = new InMemoryRandomAccessStream();
                    var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                    encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bw, (uint)bh, 96, 96, cut);
                    await encoder.FlushAsync();
                    await WriteAsync(stream, result);
                }
            }
            _cache.Set(key, new ArtAiResult { File = result, At = DateTimeOffset.UtcNow });
            Log?.Invoke(result is null ? "logo cut-out: not a wordmark, the name is shown" : "logo cut-out: wordmark found");
        }
        catch (Exception ex)
        {
            Log?.Invoke($"logo cut-out failed ({ex.GetType().Name})");
            result = null;
        }
        finally { Gate.Release(); }
        return result;
    }

    /// <summary>The foreground mask of an image (at most <paramref name="maxWidth"/> wide), as BGRA bytes (grey: B = G = R).</summary>
    private static async Task<(byte[]? Mask, int Width, int Height)> MaskAsync(string source, int maxWidth = 512)
    {
        using var probe = await DecodeAsync(source);
        var scale = Math.Min(1.0, (double)maxWidth / probe.PixelWidth);
        var w = Math.Max(1, (int)Math.Round(probe.PixelWidth * scale));
        var h = Math.Max(1, (int)Math.Round(probe.PixelHeight * scale));
        using var small = await DecodeAsync(source, (uint)w, (uint)h);
        if (ImageObjectExtractor.GetReadyState().ToString() == "NotReady") await ImageObjectExtractor.EnsureReadyAsync();
        var extractor = await ImageObjectExtractor.CreateWithSoftwareBitmapAsync(small);
        // The main object inside the picture, less a 4 % border (the edges are background, not the subject).
        var mx = w / 25; var my = h / 25;
        var hint = new ImageObjectExtractorHint(
            new List<Windows.Graphics.RectInt32> { new(mx, my, Math.Max(1, w - 2 * mx), Math.Max(1, h - 2 * my)) },
            new List<Windows.Graphics.PointInt32>(), new List<Windows.Graphics.PointInt32>());
        using var mask = extractor.GetSoftwareBitmapObjectMask(hint);
        using var bgra = SoftwareBitmap.Convert(mask, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var bytes = new byte[w * h * 4];
        bgra.CopyToBuffer(bytes.AsBuffer());
        return (bytes, w, h);
    }

    private static (int X0, int Y0, int X1, int Y1, int Count)? Bounds(byte[] mask, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1, count = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (mask[(y * w + x) * 4 + 1] > 127)
                {
                    count++;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
        return count == 0 ? null : (x0, y0, x1, y1, count);
    }

    private static async Task<SoftwareBitmap> DecodeAsync(string path, uint width = 0, uint height = 0)
    {
        using var stream = File.OpenRead(path).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var transform = new BitmapTransform();
        if (width > 0 && height > 0)
        {
            transform.ScaledWidth = width;
            transform.ScaledHeight = height;
            transform.InterpolationMode = BitmapInterpolationMode.Fant;
        }
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
    }

    private static async Task SaveAsync(SoftwareBitmap bitmap, string file)
    {
        Directory.CreateDirectory(_dir);
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetSoftwareBitmap(SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied));
        await encoder.FlushAsync();
        await WriteAsync(stream, file);
    }

    private static async Task WriteAsync(InMemoryRandomAccessStream stream, string file)
    {
        stream.Seek(0);
        var bytes = new byte[stream.Size];
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        await File.WriteAllBytesAsync(file, bytes);
    }

    private static string? Key(string feature, string path, int size = 0)
    {
        try
        {
            var info = new FileInfo(path);
            return ArtAi.Key(feature, path, info.Length, info.LastWriteTimeUtc, size);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string Hash(string key) =>
        Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
}
