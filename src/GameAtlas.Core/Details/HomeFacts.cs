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

    /// <summary>#349: the play-time chip on the facts line: "14 h played", "45 min played"; null when never played.</summary>
    public static string? Played(int? minutes) => Playtime(minutes) is { } p ? p + " played" : null;

    /// <summary>
    /// #331/#349: the Wall of Fame strip after the game's name, the same facts as Home's facts line: "Action · 14 h played"
    /// (the store's logo follows it), with a missing part left out; Other platforms add the platform as text.
    /// "Not played yet" when there's no genre and no play time.
    /// </summary>
    public static string WallLine(string? genre, int? minutes, string? platform = null)
    {
        var parts = new List<string>();
        if (genre is { Length: > 0 } g) parts.Add(g);
        parts.Add(Played(minutes) ?? (parts.Count == 0 ? "Not played yet" : ""));
        if (platform is { Length: > 0 } pl) parts.Add(pl);
        return string.Join(" · ", parts.Where(x => x.Length > 0));
    }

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
