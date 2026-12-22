using GameAtlas.Core.Models;

namespace GameAtlas.Core.Library;

/// <summary>#372: a collection the player made: a name and the games in it. Kept in the settings file, on the device.</summary>
public sealed record GameCollection
{
    /// <summary>Stable id: "c" + a short random string. Never shown.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>
    /// The games' ids, in the order they were added. A game that isn't in the library right now (a store that didn't
    /// answer, a drive that's out) keeps its place, so a sync never empties a collection.
    /// </summary>
    public List<string> Games { get; set; } = [];
}

/// <summary>#372: the rules for collections. Every change returns new settings; nothing is changed in place.</summary>
public static class GameCollections
{
    public const int MaxName = 40;
    /// <summary>Posters on a collection's tile; with fewer games it shows a gradient and an icon.</summary>
    public const int Posters = 4;

    public static string NewId() => "c" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>The name as it's stored: no spaces at the ends, one between words.</summary>
    public static string Clean(string? name) => string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>Why a name can't be used, or null. <paramref name="exceptId"/>: the collection being renamed.</summary>
    public static string? Problem(string? name, IEnumerable<GameCollection> existing, string? exceptId = null)
    {
        var clean = Clean(name);
        if (clean.Length == 0) return "Type a name first";
        if (clean.Length > MaxName) return $"Use {MaxName} characters or fewer";
        return existing.Any(c => c.Id != exceptId && string.Equals(c.Name, clean, StringComparison.CurrentCultureIgnoreCase))
            ? "You already have a collection with this name" : null;
    }

    public static GameAtlasSettings Create(GameAtlasSettings s, string id, string name, IEnumerable<string>? games = null) =>
        Problem(name, s.Collections) is not null ? s
            : s with { Collections = [.. s.Collections, new GameCollection { Id = id, Name = Clean(name), Games = [.. (games ?? []).Distinct()] }] };

    public static GameAtlasSettings Rename(GameAtlasSettings s, string id, string name) =>
        Problem(name, s.Collections, id) is not null ? s : Change(s, id, c => c with { Name = Clean(name) });

    public static GameAtlasSettings Delete(GameAtlasSettings s, string id) =>
        s with { Collections = [.. s.Collections.Where(c => c.Id != id)] };

    /// <summary>Adds the game to the collection, or takes it out.</summary>
    public static GameAtlasSettings Toggle(GameAtlasSettings s, string id, string gameId) =>
        Change(s, id, c => c with { Games = c.Games.Contains(gameId) ? [.. c.Games.Where(g => g != gameId)] : [.. c.Games, gameId] });

    /// <summary>The collection's games that are in the library now.</summary>
    public static IReadOnlyList<Game> In(GameCollection c, IEnumerable<Game> games)
    {
        var ids = c.Games.ToHashSet();
        return games.Where(g => ids.Contains(g.Id)).ToList();
    }

    /// <summary>"Favourites, Couch co-op": what a game is in, for Game options; null for nothing.</summary>
    public static string? Names(GameAtlasSettings s, string gameId)
    {
        var names = s.Collections.Where(c => c.Games.Contains(gameId)).Select(c => c.Name).ToList();
        if (s.Favourites.Contains(gameId)) names.Insert(0, "Favourites");
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    private static GameAtlasSettings Change(GameAtlasSettings s, string id, Func<GameCollection, GameCollection> change) =>
        s with { Collections = [.. s.Collections.Select(c => c.Id == id ? change(c) : c)] };
}
