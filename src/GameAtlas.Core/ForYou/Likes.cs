using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.ForYou;

/// <summary>One of Steam's popular games, to choose suggestions from. <paramref name="Good"/>: how many in a hundred reviews are good.</summary>
public sealed record PopularGame(int AppId, string Name, string Art, List<int> Tags, int Good);

/// <summary>A suggestion, and the player's own game it's most like.</summary>
public sealed record Like(PopularGame Game, Game Of);

/// <summary>
/// #453: "You might like": well reviewed games like the one played most lately and the one played most of all, by Steam's tags. The rules are the
/// SteamOS version's. Worked out on the device; what the player plays or likes is never sent.
/// </summary>
public static class Likes
{
    public const int Most = 12;
    private const int MinShared = 3;

    /// <summary>Tags that say nothing about taste: Singleplayer, Multiplayer, Great Soundtrack, Atmospheric, 2D, 3D, Controller, Early Access, Free to Play.</summary>
    private static readonly HashSet<int> Generic = [4182, 3859, 1756, 4166, 3871, 4191, 7481, 493, 113];
    private static IEnumerable<int> Useful(IEnumerable<int> tags) => tags.Distinct().Where(t => !Generic.Contains(t));

    private static OwnedGame Seen(Game g, IReadOnlyDictionary<string, GameProgress> progress, IReadOnlyCollection<string> favourites)
    {
        var p = progress.GetValueOrDefault(g.Id);
        return new OwnedGame(g.Title, [], [], [], Math.Max(p?.Minutes ?? 0, g.PlaytimeMinutes ?? 0), g.LastPlayed, p?.Status ?? PlayStatus.NotStarted, favourites.Contains(g.Id));
    }

    /// <summary>The games to go by: played for 2 hours or more, beaten, or a favourite; not one the player gave up on.</summary>
    public static IReadOnlyList<(Game Game, OwnedGame Seen)> Basis(AnalyticsInput input, IReadOnlyDictionary<string, GameProgress> progress, IReadOnlyCollection<string> favourites) =>
        [.. input.Games.DistinctBy(g => g.Id).Select(g => (Game: g, Seen: Seen(g, progress, favourites))).Where(x => x.Seen.Status != PlayStatus.Abandoned && Recommender.Qualifies(x.Seen))];

    /// <param name="tags">All of a game's tags as Steam's numbers, from this device.</param>
    public static IReadOnlyList<Like> For(AnalyticsInput input, IReadOnlyDictionary<string, GameProgress> progress, IReadOnlyCollection<string> favourites, IReadOnlyList<NotForMe> notForMe,
        IReadOnlyList<PopularGame> popular, Func<Game, IReadOnlyList<int>> tags, int most = Most)
    {
        var basis = Basis(input, progress, favourites);
        if (popular.Count == 0 || basis.Count < Recommender.MinQualifying) return [];

        var recent = YouTab.RecentHours(input);
        var last = YouTab.LastPlayed(input);
        var known = basis.Select(b => (b.Game, b.Seen, Tags: Useful(tags(b.Game)).ToHashSet())).Where(b => b.Tags.Count > 0).ToList();
        if (known.Count == 0) return [];
        var lately = known.OrderByDescending(b => recent.GetValueOrDefault(b.Game.Id)).ThenByDescending(b => last.GetValueOrDefault(b.Game.Id) ?? DateTimeOffset.MinValue).First();
        var because = known.Where(b => b.Game.Id != lately.Game.Id).OrderByDescending(b => b.Seen.Minutes).Take(1).Prepend(lately).ToList();

        var taste = new Dictionary<int, double>();
        void Add(IEnumerable<int> of, double weight) { foreach (var t in of) taste[t] = taste.GetValueOrDefault(t) + weight; }
        foreach (var b in because) Add(b.Tags, Recommender.Weight(b.Seen, input.Now));
        foreach (var n in notForMe) Add(Useful(n.Tags.Select(t => int.TryParse(t, out var id) ? id : 0).Where(t => t > 0)), -1.2);
        foreach (var g in input.Games) if (progress.GetValueOrDefault(g.Id)?.Status == PlayStatus.Abandoned) Add(Useful(tags(g)), -0.6 * (1 + Math.Log(1 + (g.PlaytimeMinutes ?? 0) / 60.0)));
        var total = Math.Max(1, taste.Values.Max());

        var owned = input.Owned ?? new HashSet<string>();
        var ids = input.Games.Select(g => g.Id).Concat(owned).Concat(notForMe.Where(n => n.Id > 0).Select(n => $"steam:{n.Id}")).ToHashSet();
        var titles = input.Games.Select(g => InstallPicks.Key(g.Title)).Concat(owned).Concat(notForMe.Select(n => InstallPicks.Key(n.Title))).ToHashSet();
        return [.. popular.Where(p => !ids.Contains($"steam:{p.AppId}") && !titles.Contains(InstallPicks.Key(p.Name)))
            .Select(p => (Game: p, Tags: Useful(p.Tags).ToList()))
            .Where(p => p.Tags.Count(t => because.Any(b => b.Tags.Contains(t))) >= MinShared)
            .Select(p => (p.Game, p.Tags, Score: p.Tags.Sum(t => taste.GetValueOrDefault(t)) / total + (p.Game.Good - 80) / 50.0))
            .Where(p => p.Score > 1).OrderByDescending(p => p.Score).Take(most)
            .Select(p => new Like(p.Game, because.MaxBy(b => p.Tags.Count(b.Tags.Contains)).Game))];
    }

    /// <summary>While the page is in use the others keep their places when one goes, and the next best comes at the end.</summary>
    public static IReadOnlyList<Like> Keep(IReadOnlyList<Like> shown, IReadOnlyList<Like> now, Func<PopularGame, bool> stays)
    {
        if (shown.Count == 0) return now;
        var left = shown.Where(l => stays(l.Game)).ToList();
        return [.. left, .. now.Where(n => left.All(l => l.Game.AppId != n.Game.AppId)).Take(shown.Count - left.Count)];
    }
}
