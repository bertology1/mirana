using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// Games the user owns in a store, installed or not (#27), read from the store's own app on this PC. Nothing here
/// signs in or calls a web API: Steam's games come from the Steam app's local cache for the account signed in to it,
/// GOG's from GOG Galaxy's local database.
/// </summary>
public interface IOwnedGamesSource
{
    StoreId Store { get; }
    /// <summary>The account's state and every game it owns, as not-installed games (the library keeps installed ones).</summary>
    Task<OwnedGames> ReadAsync(CancellationToken ct = default);
}

public sealed record OwnedGames(StoreAccount Account, IReadOnlyList<Game> Games)
{
    public static OwnedGames None(StoreId store, AccountState state, string? detail = null) =>
        new(new StoreAccount(store, state, Detail: detail), []);
}
