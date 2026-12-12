using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.ForYou;

/// <summary>What the For You shelves show (#76).</summary>
public sealed record ForYouShelves(
    IReadOnlyList<Suggestion> Suggestions,
    IReadOnlyList<Upcoming> Soon,
    int Qualifying,
    string? Problem)
{
    public static ForYouShelves Empty { get; } = new([], [], 0, null);
}

/// <summary>
/// Gathers For You's shelves (#76) from the player's library and Game Atlas's own records. The catalogue the
/// suggestions and "Coming soon" were picked from is switched off for now (#285: no game database), so the shelves are
/// empty and For You shows what's built from the player's own play. Scoring stays in <see cref="Recommender"/>.
/// </summary>
public sealed class ForYouSource
{
    /// <summary>False while there's no game database to pick suggestions from (#285).</summary>
    public static bool HasCatalogue => false;

    /// <summary>The player's games as the recommender sees them. No genres, tags or studios without a game database.</summary>
    public Task<IReadOnlyList<OwnedGame>> OwnedAsync(IReadOnlyList<Game> games, IReadOnlyList<GameProgress> progress, IReadOnlyCollection<string> favourites)
    {
        var byId = progress.ToDictionary(p => p.GameId);
        var list = new List<OwnedGame>();
        foreach (var g in games)
        {
            var p = byId.GetValueOrDefault(g.Id);
            var minutes = Math.Max(p?.Minutes ?? 0, g.PlaytimeMinutes ?? 0);
            list.Add(new OwnedGame(g.Title, [], [], [], minutes, g.LastPlayed, p?.Status ?? PlayStatus.NotStarted, favourites.Contains(g.Id)));
        }
        return Task.FromResult<IReadOnlyList<OwnedGame>>(list);
    }

    public Task<ForYouShelves> ShelvesAsync(IReadOnlyList<OwnedGame> owned, ForYouSettings settings, CancellationToken ct = default) =>
        Task.FromResult(new ForYouShelves([], [], Recommender.Qualifying(owned).Count, null));
}
