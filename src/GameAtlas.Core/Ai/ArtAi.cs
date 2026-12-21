using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Ai;

/// <summary>
/// #336: the decisions the on-device artwork features make, kept apart from Windows' AI so they can be tested: where a
/// square crop of a poster goes, whether a cut-out is a wordmark, and how far a small cover is upscaled. Every feature
/// falls back to the normal behaviour (top-centre crop, the name in text, the original image).
/// </summary>
public static class ArtAi
{
    /// <summary>
    /// The top of a square crop of portrait art, from the foreground mask's weight per row (any scale): centred on the
    /// subject's centre of mass, kept inside the image. Null when there's no clear subject: crop from the top, as before.
    /// </summary>
    public static double? CropTop(IReadOnlyList<double> rowWeights, double imageHeight, double cropHeight)
    {
        if (rowWeights.Count == 0 || imageHeight <= cropHeight) return null;
        double total = 0, moment = 0;
        for (var i = 0; i < rowWeights.Count; i++)
        {
            total += rowWeights[i];
            moment += rowWeights[i] * (i + 0.5);
        }
        // Less than 3 % of the image in the foreground: not a subject, noise.
        if (total <= 0 || total / rowWeights.Count < 0.03) return null;
        var centre = moment / total / rowWeights.Count * imageHeight;
        return Math.Clamp(centre - cropHeight / 2, 0, imageHeight - cropHeight);
    }

    /// <summary>
    /// Whether a cut-out looks like a title wordmark rather than a character: clearly wide (at least 2.2 : 1), not tiny
    /// (at least a quarter of the image's width and 4 % of its height), and the mask fills enough of its box to be
    /// letters (between 15 % and 85 %: a solid block is a shape, a few specks are noise).
    /// </summary>
    public static bool IsWordmark(double boxWidth, double boxHeight, double imageWidth, double imageHeight, double fill)
    {
        if (boxWidth <= 0 || boxHeight <= 0 || imageWidth <= 0 || imageHeight <= 0) return false;
        return boxWidth / boxHeight >= 2.2 && boxWidth >= imageWidth * 0.25 && boxHeight >= imageHeight * 0.04
            && fill is >= 0.15 and <= 0.85;
    }

    /// <summary>
    /// The size to upscale a cover to: the size it's shown at (never beyond, never more than 4×), or null when it's
    /// already big enough (within 10 %).
    /// </summary>
    public static (int Width, int Height)? UpscaleTarget(int width, int height, int displayWidth)
    {
        if (width <= 0 || height <= 0 || displayWidth <= 0 || width >= displayWidth * 0.9) return null;
        var target = Math.Min(displayWidth, width * 4);
        return (target, (int)Math.Round(height * (double)target / width));
    }

    /// <summary>User-chosen art (Change artwork) is never altered: the slot differs from the store's and SteamGridDB's.</summary>
    public static bool IsUserPick(Game game, ArtKind kind) =>
        game.DefaultArt is { } d && game.Art.Get(kind) is { } shown && d.Get(kind) != shown;

    /// <summary>The cache key for one result of one image: the file, its size and time (a new file is a new key).</summary>
    public static string Key(string feature, string path, long length, DateTime written, int size = 0) =>
        $"{feature}|{path.ToLowerInvariant()}|{length}|{written.ToUniversalTime().Ticks}|{size}";
}

/// <summary>One cached result: a crop position, or a file made once (a cut-out or a sharper cover), or "nothing".</summary>
public sealed record ArtAiResult
{
    public double? CropTop { get; init; }
    public string? File { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>#336: results kept for good, so every image is processed once; "nothing" is remembered too.</summary>
public sealed class ArtAiCache(string file)
{
    private readonly object _gate = new();
    private Dictionary<string, ArtAiResult>? _items;

    public bool TryGet(string key, out ArtAiResult result)
    {
        lock (_gate) return (_items ??= Load()).TryGetValue(key, out result!);
    }

    public void Set(string key, ArtAiResult result)
    {
        lock (_gate)
        {
            (_items ??= Load())[key] = result;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, JsonSerializer.Serialize(_items, ArtAiJson.Default.DictionaryStringArtAiResult));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private Dictionary<string, ArtAiResult> Load()
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllText(file), ArtAiJson.Default.DictionaryStringArtAiResult) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }
}

[JsonSerializable(typeof(Dictionary<string, ArtAiResult>))]
internal sealed partial class ArtAiJson : JsonSerializerContext;
