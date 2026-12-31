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
    /// <summary>The covers' rows on the screen at each tile size. They fill the height, so the columns follow from what's left beside the details.</summary>
    public static int Rows(GameAtlas.Core.Navigation.TileSize size) => size switch { Navigation.TileSize.Medium => 3, Navigation.TileSize.Small => 4, _ => 2 };

    /// <summary>
    /// #469: the rows of the size fill the height from <paramref name="top"/> to <paramref name="bottom"/>, from under the clock to the sidebar's end, exactly: the cover is whole
    /// screen px, and what that leaves goes between the rows. As many columns as leave the details <paramref name="least"/> of <paramref name="width"/> go at the right, and the
    /// details get the rest, <paramref name="space"/> from them. Fewer rows keep the same top and size.
    /// </summary>
    public static StagePlan Plan(Navigation.TileSize size, double width, double top, double bottom, double gap, double space, double least, double raster = 1)
    {
        var rows = Rows(size);
        double Whole(double v) => Math.Max(1, Math.Floor(v * raster + 0.001) / raster);
        var height = Whole((bottom - top - (rows - 1) * gap) / rows);
        var tile = Whole(height / 1.5);
        var columns = Math.Max(1, (int)Math.Floor((width - space - least + gap) / (tile + gap)));
        return new(rows, columns, tile, height, (bottom - top - rows * height) / (rows - 1), width - space - columns * tile - (columns - 1) * gap);
    }
}

/// <summary>Stage Left's covers: the rows on the screen, the columns, a cover's size, the space between rows, and the width left for the details.</summary>
public readonly record struct StagePlan(int Rows, int Columns, double Tile, double Height, double RowGap, double Info);
