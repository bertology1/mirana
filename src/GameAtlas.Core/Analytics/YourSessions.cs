using GameAtlas.Core.Details;

namespace GameAtlas.Core.Analytics;

/// <summary>
/// #284: a line whose numbers count up: text and whole numbers in turn ("Last session: ", 1, " h ", 12, " m,
/// yesterday evening"). <see cref="Render"/> shows it part way, every number at the same fraction, rounded.
/// </summary>
public sealed record CountLine(IReadOnlyList<object> Parts)
{
    public static CountLine Of(params object[] parts) => new(parts);

    /// <summary>The line with each number at <paramref name="progress"/> (0–1) of its value.</summary>
    public string Render(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        return string.Concat(Parts.Select(x => x is int n ? ((int)Math.Round(n * p, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture) : x.ToString()));
    }

    public string Final => Render(1);

    public override string ToString() => Final;

    public CountLine Then(params object[] more) => new([.. Parts, .. more]);
}

/// <summary>Where the panel's history comes from.</summary>
public enum SessionsKind
{
    /// <summary>Sessions Game Atlas recorded on this device.</summary>
    Played,
    /// <summary>Never played in Game Atlas, but the store has play time or a last-played date.</summary>
    StoreOnly,
    /// <summary>Never played anywhere; installed.</summary>
    NotPlayed,
}

/// <summary>
/// #284: Home's "Your sessions": a headline, a totals line, up to seven bars (0–1 of the longest, oldest first), the
/// dashed placeholders that fill the rest, and the caption. <see cref="StoreMark"/>: the headline and totals end with
/// "on" and the store's logo goes after them (stores are shown by logo, never by name).
/// </summary>
public sealed record SessionsSummary(SessionsKind Kind, CountLine Headline, CountLine? Totals, IReadOnlyList<double> Bars,
    int Placeholders, string Caption, bool StoreMark = false);

public static class YourSessions
{
    public const int Shown = 7;

    /// <summary>Shorter ones are launch-and-quit blips, not sessions.</summary>
    public static readonly TimeSpan Minimum = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The panel for one game, or null when there's nothing to show (not installed and never played: Home shows its
    /// size and store as before). <paramref name="installLine"/>: "Installed 3 days ago · 38.4 GB on Internal SSD".
    /// </summary>
    public static SessionsSummary? For(string gameId, IEnumerable<PlaySession> log, int? storeMinutes, DateTimeOffset? storeLastPlayed,
        bool installed, DateTime now, string? installLine = null)
    {
        var mine = log.Where(s => s.GameId == gameId && s.Length >= Minimum).OrderBy(s => s.End).ToList();
        if (mine.Count > 0)
        {
            var last = mine[^1];
            var headline = CountLine.Of("Last session: ").Then(Duration(last.Length)).Then(", " + When(last.End, now));
            var total = (int)Math.Round(mine.Sum(s => s.Length.TotalMinutes));
            var totals = (total < 60 ? CountLine.Of(total, " min total") : CountLine.Of(total / 60, " h total"))
                .Then(" · ", mine.Count, mine.Count == 1 ? " session" : " sessions");
            if (mine.Count >= 3) totals = totals.Then(" · usually about ").Then(Duration(Median(mine.Select(s => s.Length))));
            var recent = mine.TakeLast(Shown).ToList();
            var longest = recent.Max(s => s.Length.TotalSeconds);
            var bars = recent.Select(s => longest > 0 ? s.Length.TotalSeconds / longest : 0).ToList();
            var caption = bars.Count >= Shown ? $"last {Shown} sessions" : $"{bars.Count} of last {Shown}";
            return new SessionsSummary(SessionsKind.Played, headline, totals, bars, Shown - bars.Count, caption);
        }
        if (storeMinutes > 0 || storeLastPlayed is not null)
        {
            var headline = storeLastPlayed is { } lp
                ? CountLine.Of($"Last played {HomeFacts.PlayedAgo(lp, now).ToLowerInvariant()}, on")
                : CountLine.Of("Played before, on");
            CountLine? totals = storeMinutes is { } m and > 0
                ? m < 60 ? CountLine.Of(m, " min total on") : CountLine.Of(m / 60, " h total on")
                : null;
            return new SessionsSummary(SessionsKind.StoreOnly, headline, totals, [], Shown, "Your sessions show here after you play", StoreMark: true);
        }
        if (!installed) return null;
        return new SessionsSummary(SessionsKind.NotPlayed, CountLine.Of("Not played yet"),
            installLine is { Length: > 0 } line ? CountLine.Of(line) : null, [], Shown, "Play to start your history");
    }

    /// <summary>"45 min", or "1 h 12 m" from an hour, as parts whose numbers count up.</summary>
    public static object[] Duration(TimeSpan length)
    {
        var minutes = (int)Math.Round(length.TotalMinutes);
        return minutes < 60 ? [minutes, " min"] : [minutes / 60, " h ", minutes % 60, " m"];
    }

    /// <summary>The middle session length (the mean of the two middle ones for an even count).</summary>
    public static TimeSpan Median(IEnumerable<TimeSpan> lengths)
    {
        var sorted = lengths.OrderBy(x => x).ToList();
        if (sorted.Count == 0) return TimeSpan.Zero;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    /// <summary>
    /// When a session ended, by day and part of day: "this morning", "tonight", "yesterday evening", "last night",
    /// "Tuesday afternoon", "last week", then "3 weeks ago". Before 5 am counts as the night before.
    /// </summary>
    public static string When(DateTimeOffset end, DateTime now)
    {
        var local = end.ToLocalTime().DateTime;
        var night = local.Hour < 5 || local.Hour >= 22;
        var day = local.Hour < 5 ? local.Date.AddDays(-1) : local.Date;
        var today = now.Hour < 5 ? now.Date.AddDays(-1) : now.Date;
        var part = night ? "night" : local.Hour < 12 ? "morning" : local.Hour < 17 ? "afternoon" : "evening";
        var days = (today - day).Days;
        return days switch
        {
            <= 0 => night ? "tonight" : $"this {part}",
            1 => night ? "last night" : $"yesterday {part}",
            < 7 => $"{day.DayOfWeek} {part}",
            < 14 => "last week",
            _ => HomeFacts.PlayedAgo(end, now).ToLowerInvariant(),
        };
    }

    /// <summary>"Installed 3 days ago · 38.4 GB on Internal SSD", leaving out what isn't known; null when nothing is.</summary>
    public static string? InstallLine(DateTimeOffset? installed, long? bytes, string? drive, DateTime now)
    {
        var parts = new List<string>();
        if (installed is { } at) parts.Add($"Installed {HomeFacts.PlayedAgo(at, now).ToLowerInvariant()}");
        if (bytes is > 0 and { } b) parts.Add(drive is { Length: > 0 } d ? $"{Activity.ActivityBoard.Size(b)} on {d}" : Activity.ActivityBoard.Size(b));
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
