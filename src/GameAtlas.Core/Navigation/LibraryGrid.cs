using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

public enum LibrarySort { RecentlyPlayed, Title, PlayTime }

/// <summary>A Library filter: everything, installed games, or one store.</summary>
public sealed record LibraryFilter(string Key, string Label, StoreId? Store = null, bool InstalledOnly = false)
{
    public static readonly LibraryFilter All = new("all", "All");
    public static readonly LibraryFilter Installed = new("installed", "Installed", InstalledOnly: true);

    public bool Matches(Game g) => (Store is null || g.Store == Store) && (!InstalledOnly || g.IsInstalled);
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

    public static string Label(LibrarySort sort) => sort switch
    {
        LibrarySort.Title => "A–Z",
        LibrarySort.PlayTime => "Play time",
        _ => "Recently played",
    };
}
