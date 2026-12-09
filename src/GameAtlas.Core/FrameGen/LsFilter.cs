namespace GameAtlas.Core.FrameGen;

/// <summary>
/// #252: what goes in an Atlas profile's app filter. The exe's name by default (it survives a library move); its full
/// path when the name is generic (game.exe, launcher.exe, …) or another game in the library runs an exe of the same name,
/// so one game's profile never applies to another.
/// </summary>
public static class LsFilter
{
    /// <summary>Exe names too common to tell games apart (compared without case; "*" matches anything).</summary>
    public static readonly IReadOnlyList<string> GenericNames =
    [
        "game.exe", "launcher.exe", "start.exe", "client.exe", "main.exe", "app.exe", "play.exe", "run.exe",
        "game-win64-shipping.exe", "win64-shipping.exe", "*-win64-shipping.exe", "*-wingdk-shipping.exe", "client-win64-shipping.exe",
        "bin.exe", "engine.exe", "player.exe", "unityplayer.exe", "godot.exe",
    ];

    public static bool IsGeneric(string exeName, IEnumerable<string>? extra = null) =>
        GenericNames.Concat(extra ?? []).Any(p => GameExeLookup.Matches(p, exeName));

    /// <summary>
    /// The filter for <paramref name="gameId"/>'s exe, given every game's resolved exe: its full path when the name is
    /// generic or shared with another game and the path is known, else its name. Null while the exe isn't known.
    /// </summary>
    public static string? For(string gameId, IReadOnlyDictionary<string, ResolvedExe> exes, IEnumerable<string>? extraGeneric = null) =>
        For(gameId, exes.GetValueOrDefault(gameId), exes, extraGeneric);

    /// <summary>As above, with the game's exe given (the broker's, just learned at this launch).</summary>
    public static string? For(string gameId, ResolvedExe? exe, IReadOnlyDictionary<string, ResolvedExe> exes, IEnumerable<string>? extraGeneric = null)
    {
        if (exe is null) return null;
        var shared = exes.Any(kv => kv.Key != gameId && kv.Value.Name.Equals(exe.Name, StringComparison.OrdinalIgnoreCase));
        return (shared || IsGeneric(exe.Name, extraGeneric)) && exe.Path is { Length: > 0 } path ? path : exe.Name;
    }

    public static bool IsPath(string filter) => filter.Contains('\\') || filter.Contains('/');

    /// <summary>
    /// Whether an LS filter entry applies to a game whose filter is <paramref name="filter"/>. LS matches a bare name
    /// against any process of that name, so a bare entry covers a path with that file name; a path entry covers only
    /// that path (or, for a bare <paramref name="filter"/>, any path ending in that name).
    /// </summary>
    public static bool Covers(string entry, string filter)
    {
        if (IsPath(entry) && IsPath(filter))
            return Normal(entry).Equals(Normal(filter), StringComparison.OrdinalIgnoreCase);
        var name = IsPath(filter) ? Normal(filter).Split('\\')[^1] : filter;
        return LsProfileSync.SameExe(entry, name);
    }

    private static string Normal(string path) => path.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
}
