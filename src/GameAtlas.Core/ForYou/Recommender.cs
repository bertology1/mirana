using System.Globalization;
using GameAtlas.Core.Analytics;

namespace GameAtlas.Core.ForYou;

/// <summary>A game from the game database that could be suggested (#76). Nothing here is about the player.</summary>
public sealed record Candidate(
    int Id,
    string Title,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Developers,
    string? Released,
    bool Tba,
    string? Image,
    string? Rating,
    int? Metacritic,
    string? Slug = null);

/// <summary>
/// One game the player owns, as the recommender sees it: what it is (genres, tags, studio) and how it went (minutes,
/// last played, status). Built on the device from the library and Game Atlas's own records.
/// </summary>
public sealed record OwnedGame(
    string Title,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Developers,
    int Minutes,
    DateTimeOffset? LastPlayed,
    PlayStatus Status,
    bool Favourite = false);

/// <summary>A suggestion with its one-line reason, and the games of yours it came from (Why this?).</summary>
public sealed record Suggestion(Candidate Game, double Score, string Reason, IReadOnlyList<string> Because, IReadOnlyList<string> Shared);

/// <summary>A game that isn't out yet, with when and why.</summary>
public sealed record Upcoming(Candidate Game, string When, string Reason, int Rank);

/// <summary>A game the player said "Not for me" to (X), kept with what it was so similar games count less.</summary>
public sealed record NotForMe(int Id, string Title, IReadOnlyList<string> Genres, IReadOnlyList<string> Tags);

/// <summary>The highest content rating to suggest (Settings), as the game database's ESRB rating.</summary>
public enum ContentRating { Everyone, Teen, Mature, Any }

/// <summary>
/// "You might like" and "Coming soon for you" (#76). Worked out on the device: play history never leaves it; only the
/// game database's catalogue (no personal data) is fetched. Rules:
/// <list type="bullet">
/// <item>Only games played for 2 hours or more (weighted by how recently) or Beaten/Completed shape the suggestions,
/// plus up to 3 favourites the player picked. Installed-but-unplayed games never count.</item>
/// <item>Abandoned games and "Not for me" games count against games like them.</item>
/// <item>Games the player owns are never suggested.</item>
/// <item>With fewer than 3 qualifying games there are no suggestions (ask for favourites instead).</item>
/// </list>
/// </summary>
public static class Recommender
{
    public const int MinQualifying = 3;
    public static readonly TimeSpan HalfLife = TimeSpan.FromDays(180);

    public static bool Qualifies(OwnedGame g) =>
        g.Favourite || g.Minutes >= 120 || g.Status is PlayStatus.Beaten or PlayStatus.Completed;

    public static IReadOnlyList<OwnedGame> Qualifying(IEnumerable<OwnedGame> owned) =>
        owned.Where(g => g.Status != PlayStatus.Abandoned && Qualifies(g)).ToList();

    /// <summary>How much a played game says about the player's taste: hours (capped), recency, beaten.</summary>
    public static double Weight(OwnedGame g, DateTimeOffset now)
    {
        var hours = Math.Min(g.Minutes / 60.0, 60);
        var w = 1 + Math.Log(1 + hours);
        if (g.Status is PlayStatus.Beaten or PlayStatus.Completed) w += 1.5;
        if (g.Favourite) w += 2;
        if (g.LastPlayed is { } last)
        {
            var age = Math.Max(0, (now - last).TotalDays);
            w *= 0.35 + 0.65 * Math.Pow(0.5, age / HalfLife.TotalDays);
        }
        else w *= 0.5;
        return w;
    }

    private sealed class Taste
    {
        public readonly Dictionary<string, double> Genres = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> Tags = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, double> Developers = new(StringComparer.OrdinalIgnoreCase);

        public void Add(IEnumerable<string> genres, IEnumerable<string> tags, IEnumerable<string> developers, double w)
        {
            foreach (var x in genres.Distinct(StringComparer.OrdinalIgnoreCase)) Genres[x] = Genres.GetValueOrDefault(x) + w;
            foreach (var x in tags.Distinct(StringComparer.OrdinalIgnoreCase)) Tags[x] = Tags.GetValueOrDefault(x) + w;
            foreach (var x in developers.Distinct(StringComparer.OrdinalIgnoreCase)) Developers[x] = Developers.GetValueOrDefault(x) + w;
        }
    }

    /// <summary>Tags too common to say anything about taste.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "Singleplayer", "Steam Achievements", "Full controller support", "Steam Cloud", "steam-trading-cards", "Steam Trading Cards",
        "Partial Controller Support", "Multiplayer", "Great Soundtrack", "Atmospheric", "2D", "3D", "Controller", "exclusive", "true exclusive",
    };

    private static IEnumerable<string> Useful(IEnumerable<string> tags) => tags.Where(t => !Generic.Contains(t));

    public static IReadOnlyList<Suggestion> Suggest(
        IReadOnlyList<OwnedGame> owned,
        IReadOnlyList<Candidate> candidates,
        IReadOnlyList<NotForMe> notForMe,
        ContentRating maxRating,
        DateTimeOffset now,
        int count = 5)
    {
        var qualifying = Qualifying(owned);
        if (qualifying.Count < MinQualifying) return [];
        var taste = new Taste();
        var against = new Taste();
        foreach (var g in qualifying) taste.Add(g.Genres, Useful(g.Tags), g.Developers, Weight(g, now));
        foreach (var g in owned.Where(g => g.Status == PlayStatus.Abandoned))
            against.Add(g.Genres, Useful(g.Tags), g.Developers, 0.6 * (1 + Math.Log(1 + g.Minutes / 60.0)));
        foreach (var n in notForMe) against.Add(n.Genres, Useful(n.Tags), [], 1.2);

        var ownedTitles = owned.Select(g => Key(g.Title)).ToHashSet();
        var dismissed = notForMe.Select(n => n.Id).ToHashSet();
        var results = new List<Suggestion>();
        foreach (var c in candidates)
        {
            if (dismissed.Contains(c.Id) || ownedTitles.Contains(Key(c.Title)) || !Allowed(c.Rating, maxRating)) continue;
            if (IsUpcoming(c, now)) continue;
            var score = Score(c, taste, against, out var shared);
            if (score <= 0.5) continue;
            var (reason, because) = Reason(c, qualifying, now);
            results.Add(new Suggestion(c, score, reason, because, shared));
        }
        // One per title, best first; spread the reasons so the shelf doesn't say the same thing five times.
        var picked = new List<Suggestion>();
        var reasonUse = new Dictionary<string, int>();
        foreach (var s in results.GroupBy(r => Key(r.Game.Title)).Select(g => g.First()).OrderByDescending(r => r.Score))
        {
            var used = reasonUse.GetValueOrDefault(s.Reason);
            if (used >= 2 && results.Count > count * 2) continue;
            reasonUse[s.Reason] = used + 1;
            picked.Add(s);
            if (picked.Count == count) break;
        }
        return picked;
    }

    private static double Score(Candidate c, Taste taste, Taste against, out IReadOnlyList<string> shared)
    {
        var total = Math.Max(1, taste.Genres.Values.DefaultIfEmpty(0).Max());
        double s = 0;
        var hits = new List<(string Name, double W)>();
        foreach (var g in c.Genres)
            if (taste.Genres.TryGetValue(g, out var w)) { s += w / total; hits.Add((g, w)); }
        foreach (var t in Useful(c.Tags))
            if (taste.Tags.TryGetValue(t, out var w)) { s += 0.5 * w / total; hits.Add((t, 0.5 * w)); }
        foreach (var d in c.Developers)
            if (taste.Developers.TryGetValue(d, out var w)) { s += 2 * w / total; hits.Add((d, 2 * w)); }
        foreach (var g in c.Genres) s -= against.Genres.GetValueOrDefault(g) / total;
        foreach (var t in Useful(c.Tags)) s -= 0.5 * against.Tags.GetValueOrDefault(t) / total;
        foreach (var d in c.Developers) s -= 2 * against.Developers.GetValueOrDefault(d) / total;
        if (c.Metacritic is { } m) s += (m - 70) / 100.0;
        shared = hits.OrderByDescending(h => h.W).Select(h => h.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        return s;
    }

    /// <summary>The one-line reason: the played game it's most like, and how it went.</summary>
    private static (string Reason, IReadOnlyList<string> Because) Reason(Candidate c, IReadOnlyList<OwnedGame> qualifying, DateTimeOffset now)
    {
        var ranked = qualifying
            .Select(g => (Game: g, Overlap: Overlap(c, g), Studio: g.Developers.Intersect(c.Developers, StringComparer.OrdinalIgnoreCase).Any()))
            .Where(x => x.Overlap > 0 || x.Studio)
            .OrderByDescending(x => (x.Studio ? 10 : 0) + x.Overlap * Weight(x.Game, now))
            .ToList();
        if (ranked.Count == 0) return ("Popular with players like you", []);
        var top = ranked[0];
        var because = ranked.Take(3).Select(x => x.Game.Title).ToList();
        if (top.Studio) return ($"From the studio behind {top.Game.Title}", because);
        if (top.Game.Status is PlayStatus.Beaten or PlayStatus.Completed) return ($"Because you beat {top.Game.Title}", because);
        if (top.Game.Favourite) return ($"Like {top.Game.Title}, one of your favourites", because);
        return ($"Like {top.Game.Title}, {Hours(top.Game.Minutes)} played", because);
    }

    private static double Overlap(Candidate c, OwnedGame g) =>
        c.Genres.Intersect(g.Genres, StringComparer.OrdinalIgnoreCase).Count()
        + 0.5 * Useful(c.Tags).Intersect(Useful(g.Tags), StringComparer.OrdinalIgnoreCase).Count();

    private static string Hours(int minutes) => minutes >= 600 ? $"{Math.Round(minutes / 60.0):0}h" : $"{minutes / 60.0:0.#}h";

    /// <summary>
    /// "Coming soon for you": sequels to games you've played and new games from studios you've played come first, then
    /// games in genres you play. Owned and "Not for me" games are left out.
    /// </summary>
    public static IReadOnlyList<Upcoming> ComingSoon(
        IReadOnlyList<OwnedGame> owned,
        IReadOnlyList<Candidate> candidates,
        IReadOnlyList<NotForMe> notForMe,
        ContentRating maxRating,
        DateTimeOffset now,
        int count = 3)
    {
        var played = owned.Where(g => g.Status != PlayStatus.Abandoned && (Qualifies(g) || g.Minutes >= 30)).ToList();
        if (played.Count == 0) return [];
        var taste = new Taste();
        foreach (var g in played) taste.Add(g.Genres, Useful(g.Tags), g.Developers, Weight(g, now));
        var ownedTitles = owned.Select(g => Key(g.Title)).ToHashSet();
        var dismissed = notForMe.Select(n => n.Id).ToHashSet();
        var mostPlayed = played.MaxBy(g => g.Minutes);
        var list = new List<(Upcoming U, double Score)>();
        foreach (var c in candidates)
        {
            if (!IsUpcoming(c, now) || dismissed.Contains(c.Id) || ownedTitles.Contains(Key(c.Title)) || !Allowed(c.Rating, maxRating)) continue;
            var when = When(c.Released, c.Tba);
            if (played.FirstOrDefault(g => IsSequel(c.Title, g.Title)) is { } prequel)
            {
                var why = prequel == mostPlayed ? "Sequel to your most-played game" : $"Sequel to {prequel.Title}";
                list.Add((new Upcoming(c, when, why, 0), 100 + Weight(prequel, now)));
                continue;
            }
            if (played.Where(g => g.Developers.Intersect(c.Developers, StringComparer.OrdinalIgnoreCase).Any()).MaxBy(g => Weight(g, now)) is { } studio)
            {
                list.Add((new Upcoming(c, when, $"From the studio behind {studio.Title}", 1), 50 + Weight(studio, now)));
                continue;
            }
            var score = Score(c, taste, new Taste(), out var shared);
            if (score <= 0.5 || shared.Count == 0) continue;
            var like = played.OrderByDescending(g => Overlap(c, g) * Weight(g, now)).First();
            var what = shared.Take(2).Select(s => s.ToLowerInvariant()).ToList();
            var text = what.Count == 2 ? $"{Cap(what[0])} and {what[1]}, like {like.Title}" : $"{Cap(what[0])}, like {like.Title}";
            list.Add((new Upcoming(c, when, text, 2), score));
        }
        return list.OrderByDescending(x => x.Score).Select(x => x.U).GroupBy(u => Key(u.Game.Title)).Select(g => g.First()).Take(count).ToList();
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public static bool IsUpcoming(Candidate c, DateTimeOffset now) =>
        c.Tba || (DateOnly.TryParseExact(c.Released, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                  && d > DateOnly.FromDateTime(now.Date));

    /// <summary>
    /// When it comes out: the exact date ("Mar 12, 2027") once it's set; until then the season ("Spring 2027"), or
    /// "Date to be announced" with nothing to go on.
    /// </summary>
    public static string When(string? released, bool tba)
    {
        if (!DateOnly.TryParseExact(released, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return released is { Length: 4 } y && int.TryParse(y, out _) ? y : "Date to be announced";
        if (!tba) return d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        return d.Month switch
        {
            12 or 1 or 2 => $"Winter {(d.Month == 12 ? d.Year + 1 : d.Year)}",
            3 or 4 or 5 => $"Spring {d.Year}",
            6 or 7 or 8 => $"Summer {d.Year}",
            _ => $"Autumn {d.Year}",
        };
    }

    /// <summary>"Ashen Meridian II" follows "Ashen Meridian"; "Paper Crowns: Encore" follows "Paper Crowns".</summary>
    public static bool IsSequel(string candidate, string played)
    {
        var a = Key(candidate);
        var b = Key(played);
        if (b.Length < 4 || a == b || !a.StartsWith(b, StringComparison.Ordinal)) return false;
        var rest = a[b.Length..].Trim();
        return rest.Length > 0 && (a[b.Length] == ' ');
    }

    /// <summary>A title for comparing: cleaned the same way game details are looked up, lower case.</summary>
    public static string Key(string title) => GameTitles.Clean(title).ToLowerInvariant().Replace(":", " ").Replace("  ", " ").Trim();

    public static bool Allowed(string? rating, ContentRating max)
    {
        if (max == ContentRating.Any) return true;
        var r = rating?.ToLowerInvariant() switch
        {
            "everyone" or "everyone-10-plus" => ContentRating.Everyone,
            "teen" => ContentRating.Teen,
            "mature" or "adults-only" => ContentRating.Mature,
            _ => (ContentRating?)null,
        };
        // Unrated games are only left out by the strictest setting.
        return r is null ? max != ContentRating.Everyone : r <= max;
    }
}

/// <summary>Game titles as stores write them, cleaned for matching.</summary>
public static class GameTitles
{
    /// <summary>Drops trademark signs and edition suffixes that stores add ("Definitive Edition", "(PC)").</summary>
    public static string Clean(string title)
    {
        var t = title.Replace("\u2122", "").Replace("\u00AE", "").Replace("\u00A9", "").Trim();
        foreach (var suffix in new[] { " - Game of the Year Edition", " Game of the Year Edition", " GOTY Edition", " Definitive Edition",
                     " - Definitive Edition", " Complete Edition", " Deluxe Edition", " (PC)", " for Windows", " Windows 10", " - PC" })
            if (t.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) t = t[..^suffix.Length].TrimEnd(' ', '-', ':');
        return t;
    }
}
