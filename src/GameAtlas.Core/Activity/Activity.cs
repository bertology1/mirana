using System.Globalization;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Activity;

/// <summary>What an activity is, in the order the bottom bar shows them (#237): problems first, then installs, updates,
/// uninstalls and cloud or library sync.</summary>
public enum ActivityKind { Problem, Install, Update, Uninstall, Sync }

/// <summary>
/// #237: one thing Game Atlas or a store is doing now, for the left of the bottom bar: "Installing Monster Hunter Wilds"
/// with "42% · 31.2 of 74 GB · 18 min left" and a bar. <see cref="Progress"/> is 0–1, or null when there's no figure
/// (a sync takes a few seconds). <see cref="GameId"/> ties it to a tile.
/// </summary>
/// <remarks><see cref="Glyph"/>: an icon of its own in place of the kind's (#287: ▣ while square art is fetched).</remarks>
public sealed record ActivityItem(string Key, ActivityKind Kind, string Title, string? Detail = null, double? Progress = null, string? GameId = null,
    string? Glyph = null);

public static class ActivityBoard
{
    /// <summary>The most important first (problems, installs, updates, uninstalls, sync); the same kind keeps its order.</summary>
    public static IReadOnlyList<ActivityItem> Order(IEnumerable<ActivityItem> items) =>
        items.Select((item, i) => (item, i)).OrderBy(x => x.item.Kind).ThenBy(x => x.i).Select(x => x.item).ToList();

    /// <summary>What the bar shows: the first activity, and "+N" for the rest (null when there's one or none).</summary>
    public static (ActivityItem? First, string? More) Summary(IEnumerable<ActivityItem> items)
    {
        var ordered = Order(items);
        return (ordered.FirstOrDefault(), ordered.Count > 1 ? $"+{ordered.Count - 1}" : null);
    }

    /// <summary>
    /// #276: the picture beside an activity: the game's square icon, else its square art, else its cover cropped square
    /// from the top centre (<c>Crop</c>). Null: the store's logo on a dark tile. Never an empty box.
    /// </summary>
    public static (string Source, bool Crop)? Picture(GameArt? art) =>
        art?.Icon is { Length: > 0 } icon ? (icon, false)
        : art?.Square is { Length: > 0 } square ? (square, false)
        : art?.Cover is { Length: > 0 } cover ? (cover, true)
        : null;

    /// <summary>#276: the two activities whose games are shown (the second peeks out behind the first), in order.</summary>
    public static (ActivityItem? First, ActivityItem? Second) Front(IEnumerable<ActivityItem> items)
    {
        var ordered = Order(items);
        return (ordered.ElementAtOrDefault(0), ordered.ElementAtOrDefault(1));
    }

    /// <summary>The bar's icon (Segoe Fluent Icons): ↓ install, ↻ update, the bin for uninstall, ☁ sync, ! problem.</summary>
    public static string Glyph(ActivityKind kind) => kind switch
    {
        ActivityKind.Install => "",
        ActivityKind.Update => "",
        ActivityKind.Uninstall => "",
        ActivityKind.Sync => "",
        _ => "",
    };

    /// <summary>"31.2 of 74 GB", in GB from 1 GB up, else MB.</summary>
    public static string Bytes(long done, long total)
    {
        var gb = total >= 1L << 30;
        string F(long b) => gb ? Round(b / (double)(1L << 30)) : Round(b / (double)(1L << 20));
        return $"{F(done)} of {F(total)} {(gb ? "GB" : "MB")}";
    }

    /// <summary>A size on its own: "38.4 GB" or "512 MB".</summary>
    public static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{Round(bytes / (double)(1L << 30))} GB" : $"{Round(bytes / (double)(1L << 20))} MB";

    private static string Round(double v) =>
        (v >= 100 ? Math.Round(v) : Math.Round(v, 1)).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"18 min left", "2 h 5 min left", "less than a minute left"; null without a rate yet.</summary>
    public static string? TimeLeft(TimeSpan? left) => left switch
    {
        null => null,
        { TotalMinutes: < 1 } => "less than a minute left",
        { TotalHours: < 1 } l => $"{(int)Math.Ceiling(l.TotalMinutes)} min left",
        { } l => $"{(int)l.TotalHours} h {l.Minutes} min left",
    };

    /// <summary>"42% · 31.2 of 74 GB · 18 min left", leaving out what isn't known.</summary>
    public static string DownloadDetail(long done, long total, TimeSpan? left)
    {
        var parts = new List<string>();
        if (total > 0) { parts.Add($"{Math.Floor(100.0 * done / total)}%"); parts.Add(Bytes(done, total)); }
        if (TimeLeft(left) is { } t) parts.Add(t);
        return string.Join(" · ", parts);
    }
}

/// <summary>
/// #237: a download's speed from successive byte counts, smoothed, and the time left. One per download; reset when the
/// count goes backwards (a new download).
/// </summary>
public sealed class DownloadRate
{
    private DateTimeOffset? _at;
    private long _bytes;
    private double? _perSecond;

    public void Add(DateTimeOffset at, long bytes)
    {
        if (_at is { } last && bytes >= _bytes && at > last)
        {
            var seconds = (at - last).TotalSeconds;
            if (seconds >= 0.5)
            {
                var rate = (bytes - _bytes) / seconds;
                _perSecond = _perSecond is { } r ? r * 0.7 + rate * 0.3 : rate;
                _at = at; _bytes = bytes;
            }
            return;
        }
        if (_at is not null && bytes < _bytes) _perSecond = null;
        _at = at; _bytes = bytes;
    }

    public double? PerSecond => _perSecond;

    /// <summary>Time to fetch the rest at the current speed; null until there's a speed (or it's stalled).</summary>
    public TimeSpan? Left(long total) =>
        _perSecond is > 1 and { } r && total > _bytes ? TimeSpan.FromSeconds((total - _bytes) / r) : null;
}
