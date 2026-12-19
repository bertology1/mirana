namespace GameAtlas.Core.Details;

/// <summary>
/// The short words on Home's icon chips (#148) and the description under them, kept out of the view so they can be
/// tested: "64 h", "Today", "3 days ago", and the description without the store's tagline heading.
/// </summary>
public static class HomeFacts
{
    /// <summary>Time played for the chip: "45 min" under an hour, else whole hours ("64 h"). Null when never played.</summary>
    public static string? Playtime(int? minutes) => minutes switch
    {
        null or <= 0 => null,
        < 60 => $"{minutes} min",
        _ => $"{minutes / 60} h",
    };

    /// <summary>The Narrator name of the playtime chip: "64 hours played", "1 hour played", "45 minutes played".</summary>
    public static string? PlaytimeName(int? minutes) => minutes switch
    {
        null or <= 0 => null,
        1 => "1 minute played",
        < 60 => $"{minutes} minutes played",
        < 120 => "1 hour played",
        _ => $"{minutes / 60} hours played",
    };

    /// <summary>Last played, by calendar days: Today, Yesterday, 3 days ago, Last week, 3 weeks ago, Last month, 5 months ago, Last year, 2 years ago.</summary>
    public static string PlayedAgo(DateTimeOffset when, DateTime today)
    {
        var days = (today.Date - when.ToLocalTime().Date).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 7 => $"{days} days ago",
            < 14 => "Last week",
            < 30 => $"{days / 7} weeks ago",
            < 60 => "Last month",
            < 365 => $"{days / 30} months ago",
            < 730 => "Last year",
            _ => $"{days / 365} years ago",
        };
    }

    /// <summary>
    /// #331: the Wall of Fame strip under the game's name: "Last played yesterday · 64 h played", either half left out
    /// when unknown, "Not played yet" when both are.
    /// </summary>
    public static string WallLine(DateTimeOffset? last, int? minutes, DateTime today)
    {
        var parts = new List<string>();
        if (last is { } l) parts.Add("Last played " + LowerFirst(PlayedAgo(l, today)));
        if (Playtime(minutes) is { } p) parts.Add(p + " played");
        return parts.Count == 0 ? "Not played yet" : string.Join(" · ", parts);
    }

    private static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>
    /// The description without a store tagline heading in front of it (#148): a short first line or paragraph that
    /// isn't a sentence ("The Unknown Journey Continues…", "A NEW ADVENTURE AWAITS!") and has more text after it is
    /// dropped, as is a first line that repeats the tagline the store gives separately, or the game's title. The
    /// paragraphs are joined into one, so no blank line takes one of Home's three lines.
    /// </summary>
    public static string Description(string? text, string? tagline = null, string? title = null)
    {
        var d = (text ?? "").Replace("\r\n", "\n").Trim();
        if (d.Length == 0) return "";
        if (tagline is { Length: > 0 } t && d.StartsWith(t.Trim(), StringComparison.OrdinalIgnoreCase))
            d = d[t.Trim().Length..].TrimStart(' ', '\n', '-', '–', '—', ':', '.');
        var cut = d.IndexOf('\n');
        if (cut > 0)
        {
            var first = d[..cut].Trim();
            var rest = d[(cut + 1)..].Trim();
            if (rest.Length > 0 && (IsHeading(first) || Same(first, title))) d = rest;
        }
        // Home shows three lines at most: paragraphs run on as one text, so a blank line never takes one of them.
        return string.Join(' ', d.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static bool Same(string line, string? title) =>
        title is { Length: > 0 } && line.TrimEnd(':', '.', '!').Equals(title.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>A heading, not a sentence: short, and not ending like one ('.' after a word, '?', ':' are kept as prose).</summary>
    private static bool IsHeading(string line)
    {
        if (line.Length is 0 or > 80) return false;
        if (line.EndsWith('…') || line.EndsWith("...", StringComparison.Ordinal) || line.EndsWith('!')) return true;
        if (line.EndsWith('.') || line.EndsWith('?') || line.EndsWith(':') || line.EndsWith('"') || line.EndsWith(')')) return false;
        // No end punctuation at all: a title-like line of a few words.
        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 10;
    }
}
