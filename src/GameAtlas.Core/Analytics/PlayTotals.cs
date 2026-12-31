using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Analytics;

/// <summary>A total Steam showed for a game, and the first and last day it did.</summary>
public sealed record PlayTotal(DateOnly From, DateOnly To, int Minutes);

/// <summary>
/// #453: the play time of the last two weeks, for games that weren't started from Game Atlas too. Steam's file has each game's total, and on some
/// versions its own two-week figure. So the totals are kept on the device, once a day, and the higher of Steam's figure and the difference counts.
/// </summary>
public sealed class PlayTotals(string folder)
{
    public const int Days = 14;

    /// <summary>Minutes in the last two weeks by game id ("steam:620"); only games with any. Each account has its own totals.</summary>
    public IReadOnlyDictionary<string, int> Take(string account, IReadOnlyList<LocalPlay> apps, DateTimeOffset now)
    {
        var path = Path.Combine(folder, $"play-totals-{account}.json");
        var kept = Read(path);
        var today = DateOnly.FromDateTime(now.Date);
        var changed = false;
        var recent = new Dictionary<string, int>();
        foreach (var app in apps)
        {
            var before = kept.GetValueOrDefault(app.AppId) ?? [];
            var points = Add(before, app.Minutes, today);
            if (!points.SequenceEqual(before)) (kept[app.AppId], changed) = (points, true);
            var minutes = Math.Max(app.Minutes - points[0].Minutes, app.LastPlayed > now.AddDays(-Days) ? app.TwoWeeks : 0);
            if (minutes > 0) recent[$"steam:{app.AppId}"] = minutes;
        }
        if (changed) Write(path, kept);
        return recent;
    }

    /// <summary>
    /// With today's total. The first of them is what the difference is counted from: the total two weeks ago, or the earliest known since. One that was
    /// last seen before that isn't used, as nobody knows when in between it was played.
    /// </summary>
    public static List<PlayTotal> Add(IReadOnlyList<PlayTotal> points, int minutes, DateOnly today)
    {
        var from = today.AddDays(-Days - 1);
        var list = points.Where(p => p.To >= from && p.To <= today).ToList();
        if (list.Count > 0 && list[^1].Minutes > minutes) list.Clear(); // a total never goes down: it's another count
        if (list.Count > 0 && list[^1].Minutes == minutes) list[^1] = list[^1] with { To = today };
        else list.Add(new PlayTotal(today, today, minutes));
        return list;
    }

    private static Dictionary<string, List<PlayTotal>> Read(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllText(path), PlayTotalsJson.Default.DictionaryStringListPlayTotal) is { } kept && kept.Values.All(l => l?.All(p => p is not null) == true)) return kept;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return [];
    }

    private static void Write(string path, Dictionary<string, List<PlayTotal>> kept)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".part", JsonSerializer.Serialize(kept, PlayTotalsJson.Default.DictionaryStringListPlayTotal));
            File.Move(path + ".part", path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

[JsonSerializable(typeof(Dictionary<string, List<PlayTotal>>))]
internal sealed partial class PlayTotalsJson : JsonSerializerContext;
