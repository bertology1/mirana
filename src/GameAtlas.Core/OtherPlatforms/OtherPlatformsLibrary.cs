using GameAtlas.Core.Models;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>
/// The Library's games from Other platforms (#307): each launcher's folder scanned into games, merged with what the
/// Library had, so a game whose file went missing stays (dimmed, with an amber !) instead of disappearing.
/// </summary>
public static class OtherPlatformsLibrary
{
    public const string IdPrefix = "other:";

    public static string GameId(string launcherId, string key) => $"{IdPrefix}{launcherId}:{key}";

    /// <summary>The launcher a game came from, from its id: "other:&lt;launcher&gt;:&lt;key&gt;".</summary>
    public static string? LauncherIdOf(string gameId)
    {
        if (!gameId.StartsWith(IdPrefix, StringComparison.Ordinal)) return null;
        var rest = gameId[IdPrefix.Length..];
        var colon = rest.IndexOf(':');
        return colon > 0 ? rest[..colon] : null;
    }

    public static Game ToGame(Launcher launcher, FoundGame found, bool programMissing = false)
    {
        var other = new OtherGame
        {
            LauncherId = launcher.Id,
            Platform = launcher.Platform,
            ProgramName = launcher.ProgramName,
            ProgramPath = launcher.ProgramPath,
            Arguments = launcher.Arguments,
            Discs = found.Discs,
            ProgramMissing = programMissing,
        };
        return new Game
        {
            Id = GameId(launcher.Id, found.Key),
            Store = StoreId.Other,
            StoreGameId = found.Key,
            Title = found.Title,
            InstallDir = Path.GetDirectoryName(found.Discs[0]),
            Launch = OtherLaunch.For(other),
            Install = InstallState.Installed,
            Other = other,
        };
    }

    /// <summary>
    /// Every launcher's games now. <paramref name="previous"/> is the Library before the scan: its games from a launcher
    /// that still exists, but whose files weren't found, come back marked missing (their launch kept). A removed
    /// launcher's games go. A launcher whose folder can't be reached (an SD card taken out) keeps its games, marked missing.
    /// </summary>
    public static IReadOnlyList<Game> Build(IReadOnlyList<Launcher> launchers, IEnumerable<Game> previous,
        Func<Launcher, GameFileScan> scan, Func<string, bool> programExists)
    {
        var before = previous.Where(g => g.Other is { IsAdded: false }).ToList();
        var list = new List<Game>();
        foreach (var launcher in launchers)
        {
            var programMissing = !programExists(launcher.ProgramPath);
            var result = scan(launcher);
            var found = result.Games.Select(f => ToGame(launcher, f, programMissing)).ToList();
            var ids = found.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
            list.AddRange(found);
            foreach (var old in before.Where(g => g.Other!.LauncherId == launcher.Id && !ids.Contains(g.Id)))
                list.Add(old with
                {
                    Other = old.Other! with
                    {
                        FileMissing = true,
                        ProgramMissing = programMissing,
                        ProgramName = launcher.ProgramName,
                        ProgramPath = launcher.ProgramPath,
                        Arguments = launcher.Arguments,
                        Platform = launcher.Platform,
                    },
                });
        }
        return list;
    }

    /// <summary>Settings › Other platforms' row: how many games a launcher has and how many are missing.</summary>
    public static (int Games, int Missing) Counts(string launcherId, IEnumerable<Game> games)
    {
        var mine = games.Where(g => g.Other?.LauncherId == launcherId).ToList();
        return (mine.Count, mine.Count(g => g.Other!.FileMissing));
    }

    /// <summary>The disc A plays (#308): the last one used, the first the first time.</summary>
    public static int DiscToPlay(Game game, IReadOnlyDictionary<string, int> lastDisc) =>
        game.Other is { } o && lastDisc.TryGetValue(game.Id, out var d) && d >= 0 && d < o.Discs.Count ? d : 0;

    /// <summary>The game as it starts: its launch set to <paramref name="disc"/>.</summary>
    public static Game WithDisc(Game game, int disc) =>
        game.Other is { IsAdded: false } o ? game with { Launch = OtherLaunch.For(o, disc) } : game;

    /// <summary>
    /// #319: a game started from the Library or Home whose program closed by itself within <see cref="TestLaunch.Settle"/>
    /// with an error code: what the toast says. Null when it kept running, or closed without an error (it may have passed
    /// the game to a copy that was already open).
    /// </summary>
    public static string? ClosedStraightAway(Game game, bool exitedEarly, int? exitCode) =>
        game.Other is { IsAdded: true } && exitedEarly && exitCode is not (0 or null)
            ? $"{game.Title} closed straight away (code {exitCode}). Check its program and launch options in Game options › Edit details"
        : game.Other is { } o && exitedEarly && exitCode is not (0 or null)
            ? $"{o.ProgramName} closed straight away (code {exitCode}) without opening {game.Title}. Open its launcher in Settings › Library and test it"
            : null;

    /// <summary>"Disc 1"…: rows and messages never show file names (#308).</summary>
    public static string DiscLabel(int index) => $"Disc {index + 1}";

    /// <summary>"Opens with Retroloft" (#307 hint bar).</summary>
    public static string OpensWith(OtherGame o) => o.IsAdded ? "Added by you" : $"Opens with {o.ProgramName}";

    /// <summary>The Library's platform filter row (#307): "All 169", then each platform with its count, in list order.</summary>
    public static IReadOnlyList<(string? Platform, string Label, int Count)> PlatformFilters(IEnumerable<Game> games)
    {
        var mine = games.Where(g => g.Other is { IsAdded: false }).ToList(); // #339: added games have no platform
        var list = new List<(string?, string, int)> { (null, "All", mine.Count) };
        var order = Platforms.All.Select(p => p.Name).ToList();
        foreach (var group in mine.GroupBy(g => g.Other!.Platform, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => order.FindIndex(n => n.Equals(g.Key, StringComparison.OrdinalIgnoreCase)) is var i && i < 0 ? int.MaxValue : i)
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            list.Add((group.Key, group.Key, group.Count()));
        return list;
    }

    /// <summary>What A on a missing game says (#307): where the file was expected.</summary>
    public static string MissingMessage(Game game) => game.Other switch
    {
        { ProgramMissing: true } o => $"Program not found: {o.ProgramPath}",
        { IsAdded: true } o => $"Program not found: {o.ProgramPath}",
        { FileMissing: true, Discs.Count: > 0 } o => $"Game files not found. Expected at {o.Discs[0]}",
        _ => "Game files not found.",
    };
}
