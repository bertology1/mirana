using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

public enum LibrarySort { RecentlyPlayed, Title, PlayTime }

/// <summary>A Library filter: everything, installed games, or one store.</summary>
public sealed record LibraryFilter(string Key, string Label, StoreId? Store = null, bool InstalledOnly = false, bool UpdatesOnly = false)
{
    public static readonly LibraryFilter All = new("all", "All");
    public static readonly LibraryFilter Installed = new("installed", "Installed", InstalledOnly: true);
    /// <summary>#310: games with an update waiting or running. Its pill shows only when there's one.</summary>
    public static readonly LibraryFilter Updates = new("updates", "Updates", UpdatesOnly: true);

    /// <summary>#371/#372: only these games (Favourites, a collection); null for no such limit.</summary>
    public IReadOnlySet<string>? Ids { get; init; }

    public bool Matches(Game g) => (Ids is null || Ids.Contains(g.Id)) && (Store is null || g.Store == Store) && (!InstalledOnly || g.IsInstalled) && (!UpdatesOnly || g.HasUpdate);
}

/// <summary>
/// The Library's filters and sort (#26). Filters: All, Installed, then each store that has games, in a fixed order,
/// each with its count. Sorts: recently played (never-played games last, by title), A–Z, play time.
/// </summary>
public static class LibraryGrid
{
    private static readonly StoreId[] StoreOrder = [StoreId.Steam, StoreId.Xbox, StoreId.Epic, StoreId.Gog, StoreId.Other];

    public static IReadOnlyList<(LibraryFilter Filter, int Count)> Filters(IReadOnlyCollection<Game> games)
    {
        var list = new List<(LibraryFilter, int)>
        {
            (LibraryFilter.All, games.Count),
            (LibraryFilter.Installed, games.Count(g => g.IsInstalled)),
        };
        var updates = games.Count(g => g.HasUpdate);
        if (updates > 0) list.Add((LibraryFilter.Updates, updates)); // #310: only while there's one

        foreach (var store in StoreOrder)
        {
            var n = games.Count(g => g.Store == store);
            if (n > 0) list.Add((new LibraryFilter(store.ToString().ToLowerInvariant(), store.Display(), store), n));
        }
        return list;
    }

    /// <summary>#307: the Other platforms pill's key; its platform filter row narrows it further.</summary>
    public static readonly string OtherKey = StoreId.Other.ToString().ToLowerInvariant();

    /// <param name="platform">#307: only this platform's games (Other platforms' filter row); null for all.</param>
    public static IReadOnlyList<Game> Apply(IEnumerable<Game> games, LibraryFilter filter, LibrarySort sort, string? platform = null)
    {
        var shown = games.Where(filter.Matches)
            .Where(g => platform is null || string.Equals(g.Other?.Platform, platform, StringComparison.OrdinalIgnoreCase));
        var byTitle = StringComparer.CurrentCultureIgnoreCase;
        return (sort switch
        {
            LibrarySort.Title => shown.OrderBy(g => g.Title, byTitle),
            LibrarySort.PlayTime => shown.OrderByDescending(g => g.PlaytimeMinutes ?? 0).ThenBy(g => g.Title, byTitle),
            _ => shown.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ThenBy(g => g.Title, byTitle),
        }).ToList();
    }

    /// <summary>#310: the line under the Updates pill: "3 games · 4.8 GB to download" (the size only when every game's is known).</summary>
    public static string UpdatesLine(IReadOnlyCollection<Game> withUpdates)
    {
        var n = withUpdates.Count;
        var games = n == 1 ? "1 game" : $"{n} games";
        var waiting = withUpdates.Where(g => g.Install == InstallState.UpdateAvailable).ToList();
        if (waiting.Count == 0 || waiting.Any(g => g.UpdateBytes is not > 0)) return games;
        return $"{games} · {Activity.ActivityBoard.Size(waiting.Sum(g => g.UpdateBytes!.Value))} to download";
    }

    public static string Label(LibrarySort sort) => sort switch
    {
        LibrarySort.Title => "A–Z",
        LibrarySort.PlayTime => "Play time",
        _ => "Recently played",
    };
}
