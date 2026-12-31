using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.ForYou;

/// <summary>
/// #460: games the player owns and hasn't installed, for the free spots in Stage Left: the best matches with what they
/// played first, then other unplayed games A–Z. Matching goes by the stores' genre tags, on this device.
/// </summary>
public static class InstallPicks
{
    /// <param name="statuses">Where each game stands, by game id.</param>
    /// <param name="genres">A game's genres as Steam's tag numbers.</param>
    /// <param name="notForMe">Titles the player said "Not for me" to.</param>
    public static IReadOnlyList<Game> For(IReadOnlyList<Game> games, IReadOnlyDictionary<string, PlayStatus> statuses, Func<Game, IReadOnlyList<int>> genres,
        IReadOnlyCollection<string> favourites, IReadOnlyCollection<string> hidden, IEnumerable<string> notForMe, int count, DateTimeOffset now)
    {
        if (count <= 0) return [];
        var no = notForMe.Select(Key).ToHashSet();
        return ByTaste([.. games.Where(g => g.Install == InstallState.NotInstalled && g.Other is null && Unplayed(g, statuses) && statuses.GetValueOrDefault(g.Id, PlayStatus.NotStarted) == PlayStatus.NotStarted && !hidden.Contains(g.Id) && !no.Contains(Key(g.Title)))],
            games, statuses, genres, favourites, now).Take(count).ToList();
    }

    /// <summary>
    /// #453: "Owned, not played yet" in For You: installed or not. The stores' files on the device have no purchase date, so instead of the newest
    /// first it's the best matches with what the player played, then the others A–Z.
    /// </summary>
    public static IReadOnlyList<Game> NotPlayed(IReadOnlyList<Game> games, IReadOnlyDictionary<string, PlayStatus> statuses, Func<Game, IReadOnlyList<int>> genres,
        IReadOnlyCollection<string> favourites, IEnumerable<string> notForMe, int count, DateTimeOffset now)
    {
        var no = notForMe.Select(Key).ToHashSet();
        return ByTaste([.. games.Where(g => Unplayed(g, statuses) && !no.Contains(Key(g.Title)))], games, statuses, genres, favourites, now).Take(count).ToList();
    }

    /// <summary>One that's multiplayer only isn't tracked, and can still be new to the player.</summary>
    private static bool Unplayed(Game g, IReadOnlyDictionary<string, PlayStatus> statuses) =>
        !(g.PlaytimeMinutes > 0) && g.LastPlayed is null && statuses.GetValueOrDefault(g.Id, PlayStatus.NotStarted) is PlayStatus.NotStarted or PlayStatus.NotTracked;

    private static IEnumerable<Game> ByTaste(IReadOnlyList<Game> free, IReadOnlyList<Game> games, IReadOnlyDictionary<string, PlayStatus> statuses, Func<Game, IReadOnlyList<int>> genres,
        IReadOnlyCollection<string> favourites, DateTimeOffset now)
    {
        if (free.Count == 0) return [];
        PlayStatus Status(Game g) => statuses.GetValueOrDefault(g.Id, PlayStatus.NotStarted);

        var likes = new Dictionary<int, double>();
        var basis = 0;
        foreach (var g in games)
        {
            var seen = new OwnedGame(g.Title, [], [], [], g.PlaytimeMinutes ?? 0, g.LastPlayed, Status(g), favourites.Contains(g.Id));
            var against = seen.Status == PlayStatus.Abandoned;
            if (!against && !Recommender.Qualifies(seen)) continue;
            if (!against) basis++;
            var weight = against ? -0.6 * (1 + Math.Log(1 + seen.Minutes / 60.0)) : Recommender.Weight(seen, now);
            foreach (var t in genres(g).Distinct()) likes[t] = likes.GetValueOrDefault(t) + weight;
        }
        var most = Math.Max(1, likes.Values.DefaultIfEmpty(0).Max());
        // With too few games to go by, all are "other unplayed games".
        double Score(Game g) => basis < Recommender.MinQualifying ? 0 : Math.Max(0, genres(g).Distinct().Sum(t => likes.GetValueOrDefault(t)) / most);
        return free.Select(g => (Game: g, Score: Score(g))).OrderByDescending(x => x.Score > 0.5 ? x.Score : 0)
            .ThenBy(x => x.Game.Title, StringComparer.CurrentCultureIgnoreCase).Select(x => x.Game);
    }

    /// <summary>How a "Not for me" is recognised: the title's letters and digits.</summary>
    public static string Key(string title) => new(title.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}

/// <summary>#460, #469: how Stage Left's tiles and details sit in the space they have.</summary>
public static class StageFit
{
    /// <summary>The whole rows that fit, at least one.</summary>
    public static int Rows(double room, double tile, double gap) => Math.Max(1, (int)Math.Floor((room + gap) / (tile + gap) + 0.001));

    private static double Span(int rows, double tile, double gap) => rows * tile + Math.Max(0, rows - 1) * gap;

    /// <summary>
    /// #469: everything on the sidebar's middle line. <paramref name="middle"/> is that line and <paramref name="least"/> the
    /// highest a row may start (under the clock): the whole rows that fit between it and the same distance below the line are
    /// centred on it, and the details reach from the first one's top to the last one's bottom. Fewer rows stay on the line.
    /// </summary>
    public static StagePlace Place(int tiles, int columns, double middle, double least, double tile, double gap)
    {
        var fit = Rows(2 * (middle - least), tile, gap);
        var used = (tiles + columns - 1) / columns;
        var all = Span(fit, tile, gap);
        return new(middle - all / 2, middle + all / 2, middle - Span(Math.Clamp(used, 1, fit), tile, gap) / 2, fit, used <= fit);
    }

    /// <summary>How far a single row moves right, so it sits in the middle.</summary>
    public static double Across(int tiles, int columns, double width, double tileWidth, double gap) =>
        tiles == 0 || tiles > columns ? 0 : Math.Max(0, Math.Round((width - tiles * tileWidth - (tiles - 1) * gap) / 2));
}

/// <summary>#469: Stage Left from top to bottom: the details' ends, where the first row of tiles starts, the whole rows that fit, and whether there are no more.</summary>
public readonly record struct StagePlace(double Top, double Bottom, double Tiles, int Rows, bool Fits);
