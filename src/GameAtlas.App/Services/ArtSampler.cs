using GameAtlas.Core.Art;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>
/// Decodes artwork at a tiny size to read its pixels: the backdrop's brightness (readability scrim) and a tile's
/// accent colour (focus glow, #18). Results are cached; failures give null and callers use their defaults.
/// </summary>
public static class ArtSampler
{
    private static readonly Dictionary<string, Color?> Accents = [];

    /// <summary>BGRA pixels of the image scaled to <paramref name="width"/> wide, or null if it can't be read.</summary>
    public static async Task<(byte[] Pixels, int Width, int Height)?> SampleAsync(string? source, uint width = 48, bool alpha = false)
    {
        if (string.IsNullOrEmpty(source)) return null;
        try
        {
            source = await ArtFiles.LocalAsync(source);
            IRandomAccessStream stream = ArtFiles.IsWeb(source)
                ? await RandomAccessStreamReference.CreateFromUri(new Uri(source)).OpenReadAsync()
                : File.OpenRead(source).AsRandomAccessStream();
            using (stream)
            {
                var decoder = await BitmapDecoder.CreateAsync(stream);
                var h = Math.Max(1u, (uint)Math.Round(width * (double)decoder.PixelHeight / Math.Max(1, decoder.PixelWidth)));
                var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, alpha ? BitmapAlphaMode.Straight : BitmapAlphaMode.Ignore,
                    new BitmapTransform { ScaledWidth = width, ScaledHeight = h, InterpolationMode = BitmapInterpolationMode.Linear },
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                return (data.DetachPixelData(), (int)width, (int)h);
            }
        }
        catch (Exception) { return null; }
    }

    private static readonly Dictionary<string, (double, double, double, double)?> Bounds = [];

    /// <summary>The visible part of a logo (fractions of the image), or null when there's nothing to trim.</summary>
    public static async Task<(double X0, double Y0, double X1, double Y1)?> VisibleBoundsAsync(string? source)
    {
        if (string.IsNullOrEmpty(source)) return null;
        if (Bounds.TryGetValue(source, out var known)) return known;
        (double, double, double, double)? bounds = null;
        if (await SampleAsync(source, 160, alpha: true) is { } s) bounds = Readability.AlphaBounds(s.Pixels, s.Width, s.Height);
        Bounds[source] = bounds;
        return bounds;
    }

    /// <summary>The art's accent colour, or null for grey art or art that can't be read.</summary>
    public static async Task<Color?> AccentAsync(string? source)
    {
        if (string.IsNullOrEmpty(source)) return null;
        if (Accents.TryGetValue(source, out var known)) return known;
        Color? accent = null;
        if (await SampleAsync(source, 32) is { } s && Readability.AccentColor(s.Pixels, s.Width, s.Height) is { } c)
            accent = Color.FromArgb(255, c.R, c.G, c.B);
        Accents[source] = accent;
        return accent;
    }
}
