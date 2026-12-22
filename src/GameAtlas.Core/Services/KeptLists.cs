using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;

namespace GameAtlas.Core.Services;

/// <summary>
/// #313: the apps added on the Apps tab and the launchers added under Other platforms, kept a second time beside
/// settings.json (kept-lists.json), written with every save Game Atlas makes. A settings file that comes back from a
/// restart without them (read as the defaults, or saved over by a start that couldn't read it) gets them back, as the
/// Beta Terms (#289) and Square artwork (#302) already do with their markers.
/// </summary>
public sealed record KeptLists
{
    public List<UserApp> UserApps { get; init; } = [];
    public List<Launcher> Launchers { get; init; } = [];
    public List<AddedGame> AddedGames { get; init; } = [];

    /// <summary>#372: the player's collections.</summary>
    public List<Library.GameCollection> Collections { get; init; } = [];

    public static KeptLists Of(GameAtlasSettings s) => new()
    {
        UserApps = [.. s.UserApps], Launchers = [.. s.Launchers], AddedGames = [.. s.AddedGames], Collections = [.. s.Collections],
    };

    /// <summary>
    /// The settings with anything they lost put back, and what was put back (null: nothing). Only a list that lost
    /// everything the player added is restored: an Apps tab holding just what Game Atlas added for them (Microsoft
    /// Store) or nothing, or no launchers at all, while the kept copy has more. A list the player changed is left alone.
    /// </summary>
    public static (GameAtlasSettings Settings, string? Restored) Restore(GameAtlasSettings loaded, KeptLists? kept)
    {
        if (kept is null) return (loaded, null);
        var result = loaded;
        var restored = new List<string>();
        var ownApps = kept.UserApps.Count(a => !a.AddedForYou);
        if (ownApps > 0 && loaded.UserApps.All(a => a.AddedForYou))
        {
            result = result with { UserApps = [.. kept.UserApps], AppsSeeded = true };
            restored.Add($"{ownApps} app{(ownApps == 1 ? "" : "s")}");
        }
        if (kept.Launchers.Count > 0 && loaded.Launchers.Count == 0)
        {
            result = result with { Launchers = [.. kept.Launchers] };
            restored.Add($"{kept.Launchers.Count} launcher{(kept.Launchers.Count == 1 ? "" : "s")}");
        }
        if (kept.AddedGames is { Count: > 0 } added && loaded.AddedGames.Count == 0)
        {
            result = result with { AddedGames = [.. added] };
            restored.Add($"{added.Count} added game{(added.Count == 1 ? "" : "s")}");
        }
        if (kept.Collections is { Count: > 0 } collections && loaded.Collections.Count == 0)
        {
            result = result with { Collections = [.. collections] };
            restored.Add($"{collections.Count} collection{(collections.Count == 1 ? "" : "s")}");
        }
        return restored.Count == 0 ? (loaded, null) : (result, string.Join(" and ", restored));
    }
}
