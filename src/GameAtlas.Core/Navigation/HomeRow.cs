using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

/// <summary>
/// Which games Home's row shows (#62): installed games (and ones being installed, #237), favourites pinned to the start (in the order they were
/// pinned), then the rest by recently played; games hidden from Home are left out (they stay in the Library).
/// </summary>
public static class HomeRow
{
    public static IReadOnlyList<Game> Pick(IEnumerable<Game> games, IReadOnlyCollection<string> favourites,
        IReadOnlyCollection<string> hidden, int count)
    {
        // #237: a game being installed is on Home right away, marked as installing.
        var shown = games.Where(g => (g.IsInstalled || g.Install == InstallState.Installing) && !hidden.Contains(g.Id)).ToList();
        var pinned = favourites.Select(id => shown.FirstOrDefault(g => g.Id == id)).OfType<Game>().ToList();
        return pinned.Concat(shown.Where(g => !pinned.Contains(g))).Take(count).ToList();
    }

    /// <summary>
    /// #331 Wall of Fame: every game Home shows (installed or installing, not hidden), recently played first, then the
    /// never-played ones A–Z.
    /// </summary>
    public static IReadOnlyList<Game> Wall(IEnumerable<Game> games, IReadOnlyCollection<string> hidden)
    {
        var shown = games.Where(g => (g.IsInstalled || g.Install == InstallState.Installing) && !hidden.Contains(g.Id)).ToList();
        return shown.Where(g => g.LastPlayed is not null).OrderByDescending(g => g.LastPlayed)
            .Concat(shown.Where(g => g.LastPlayed is null).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase))
            .ToList();
    }

    /// <summary>#331: the names shown in Settings, in the setting's order. No console names.</summary>
    public static readonly IReadOnlyList<string> LayoutNames = ["Top Shelf", "Footlights", "Wall of Fame", "Stage Left"];
}
