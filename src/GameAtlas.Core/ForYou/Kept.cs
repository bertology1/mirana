using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GameAtlas.Core.ForYou;

/// <summary>What's in a kept file: the answer, and when it was asked.</summary>
public sealed record KeptFile<T>(DateTimeOffset At, T Value);

/// <summary>#454: an answer kept on the device with when it was asked. A damaged file counts as empty.</summary>
public sealed class Kept<T>(string path, JsonTypeInfo<KeptFile<T>> type, Func<T, bool> fits) where T : class
{
    private readonly Lock _lock = new();
    private KeptFile<T>? _now;
    private bool _read;

    public KeptFile<T>? Get()
    {
        lock (_lock)
        {
            if (_read) return _now;
            _read = true;
            try
            {
                if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllText(path), type) is { Value: { } value } file && fits(value)) _now = file;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
            return _now;
        }
    }

    public void Set(T value, DateTimeOffset at)
    {
        lock (_lock)
        {
            (_now, _read) = (new KeptFile<T>(at, value), true);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".part", JsonSerializer.Serialize(_now, type));
                File.Move(path + ".part", path, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // right for this session
        }
    }

    /// <summary>Never asked, or this long ago. A clock that was set back counts as old.</summary>
    public bool IsOld(TimeSpan age, DateTimeOffset now) => Get() is not { } k || now - k.At >= age || k.At > now;
}

/// <summary>"3 h ago", "yesterday", "12 days ago", "in October".</summary>
public static class Ago
{
    private static int Days(DateTimeOffset at, DateTimeOffset now) => (now.Date - at.ToOffset(now.Offset).Date).Days;

    public static string Day(DateTimeOffset at, DateTimeOffset now)
    {
        var days = Days(at, now);
        return days <= 0 ? "today" : days == 1 ? "yesterday" : days < 30 ? $"{days} days ago"
            : "in " + at.ToOffset(now.Offset).ToString(days > 330 ? "MMMM yyyy" : "MMMM");
    }

    public static string Since(DateTimeOffset at, DateTimeOffset now)
    {
        var hours = (int)Math.Floor((now - at).TotalHours);
        return hours < 1 ? "just now" : hours < 24 ? $"{hours} h ago" : Day(at, now);
    }
}

[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(KeptFile<List<WishSale>>))]
[JsonSerializable(typeof(KeptFile<PlayedCharts>))]
[JsonSerializable(typeof(KeptFile<List<RankedGame>>))]
[JsonSerializable(typeof(KeptFile<SaleCalendar>))]
[JsonSerializable(typeof(KeptFile<Dictionary<string, SaleArt>>))]
[JsonSerializable(typeof(KeptFile<List<PopularGame>>))]
[JsonSerializable(typeof(KeptFile<Dictionary<int, StorePrice>>))]
[JsonSerializable(typeof(SaleCalendar))]
internal sealed partial class ShopJson : JsonSerializerContext;
