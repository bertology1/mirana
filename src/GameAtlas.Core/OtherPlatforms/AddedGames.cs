using System.Globalization;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>
/// #339: a game the user added from its program (.exe): a standalone game or a community PC port that isn't on any
/// store. Kept in the settings file (and kept-lists.json, #313). Game Atlas only starts the program the user picked.
/// </summary>
public sealed record AddedGame
{
    /// <summary>Stable id, part of the game's id: "a" + a short random string.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ProgramPath { get; init; }
    /// <summary>The folder it starts in; null: the program's own folder.</summary>
    public string? StartIn { get; init; }
    /// <summary>Text added after the program, as typed.</summary>
    public string LaunchOptions { get; init; } = "";

    public static string NewId() => "a" + Guid.NewGuid().ToString("N")[..8];
}

public static class AddedGames
{
    /// <summary>The launcher id added games carry on their <see cref="OtherGame"/>.</summary>
    public const string LauncherId = "added";
    /// <summary>The Library's "Add a game" tile at the end of Installed: not a game.</summary>
    public const string AddTileId = "add-game";

    public const string Disclaimer = "Game Atlas only starts programs you already have. It doesn't install programs or provide game files.";

    public static readonly Game AddTile = new()
    {
        Id = AddTileId, Store = StoreId.Other, StoreGameId = AddTileId, Title = "Add a game",
        Launch = new UriLaunch(""), Install = InstallState.Installed,
    };

    public static bool IsAddTile(Game? g) => g?.Id == AddTileId;

    public static string GameId(AddedGame a) => OtherPlatformsLibrary.GameId(LauncherId, a.Id);

    /// <summary>The added game's id from a game id ("other:added:a1b2c3d4"), or null.</summary>
    public static string? AddedIdOf(string gameId) =>
        OtherPlatformsLibrary.LauncherIdOf(gameId) == LauncherId ? gameId[(OtherPlatformsLibrary.IdPrefix.Length + LauncherId.Length + 1)..] : null;

    public static ExeLaunch Launch(AddedGame a) =>
        new(a.ProgramPath, OtherLaunch.Split(a.LaunchOptions ?? ""), string.IsNullOrWhiteSpace(a.StartIn) ? DirectoryOf(a.ProgramPath) : a.StartIn);

    public static Game ToGame(AddedGame a, bool programMissing) => new()
    {
        Id = GameId(a),
        Store = StoreId.Other,
        StoreGameId = a.Id,
        Title = a.Name,
        InstallDir = DirectoryOf(a.ProgramPath),
        Launch = Launch(a),
        Install = InstallState.Installed,
        Other = new OtherGame
        {
            LauncherId = LauncherId,
            Platform = "",
            ProgramName = a.Name,
            ProgramPath = a.ProgramPath,
            Arguments = a.LaunchOptions ?? "",
            Discs = [a.ProgramPath],
            ProgramMissing = programMissing,
        },
    };

    public static IReadOnlyList<Game> ToGames(IEnumerable<AddedGame> added, Func<string, bool> programExists) =>
        [.. added.Select(a => ToGame(a, !programExists(a.ProgramPath)))];

    /// <summary>
    /// A game already in the library that starts this program: a store game installed in the program's folder (or one
    /// under it), a game started by this .exe, or one added before. Null when it's new.
    /// </summary>
    public static Game? Existing(IEnumerable<Game> games, string programPath, string? exceptId = null)
    {
        var folder = DirectoryOf(programPath);
        foreach (var g in games)
        {
            if (g.Id == exceptId || IsAddTile(g)) continue;
            if (g.Launch is ExeLaunch e && Same(e.Path, programPath)) return g;
            if (g.Other is { IsAdded: true } o && Same(o.ProgramPath, programPath)) return g;
            if (g.Other is null && g.InstallDir is { Length: > 3 } dir && folder is not null && Inside(folder, dir)) return g;
        }
        return null;
    }

    private static bool Same(string a, string b) => string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    private static bool Inside(string folder, string root)
    {
        var f = Normal(folder) + "\\";
        var r = Normal(root) + "\\";
        return f.StartsWith(r, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normal(string path) => path.Replace('/', '\\').TrimEnd('\\');

    /// <summary>The folder of a Windows path, wherever this runs.</summary>
    public static string? DirectoryOf(string path)
    {
        var i = path.LastIndexOfAny(['\\', '/']);
        return i > 0 ? path[..i] : null;
    }

    private static readonly string[] Noise =
        ["win64", "win32", "x64", "x86", "shipping", "release", "launcher", "dx11", "dx12", "vulkan", "64bit", "32bit", "game"];

    /// <summary>
    /// The name to start from: the .exe's product name when it has a real one, else the file name tidied:
    /// "sm64_port-win64.exe" → "Sm64 Port", "HollowKnightRemix.exe" → "Hollow Knight Remix".
    /// </summary>
    public static string SuggestName(string programPath, string? productName = null)
    {
        if (!string.IsNullOrWhiteSpace(productName) && !productName.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)
            && !productName.Contains("Unreal Engine", StringComparison.OrdinalIgnoreCase) && productName.Trim().Length > 1)
            return productName.Trim();
        var name = OtherLaunch.FileName(programPath);
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        name = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
        var words = Regex.Split(name, @"[\s_\-\.]+").Where(w => w.Length > 0).ToList();
        while (words.Count > 1 && Noise.Contains(words[^1], StringComparer.OrdinalIgnoreCase)) words.RemoveAt(words.Count - 1);
        var text = string.Join(" ", words.Select(w => w.Length > 1 && char.IsLower(w[0]) && !w.Skip(1).Any(char.IsUpper) ? char.ToUpper(w[0], CultureInfo.InvariantCulture) + w[1..] : w));
        return text.Length == 0 ? "Game" : text;
    }

    /// <summary>Adds the game, or replaces the one with the same id (Edit details).</summary>
    public static List<AddedGame> Save(IEnumerable<AddedGame> list, AddedGame game)
    {
        var next = list.ToList();
        var at = next.FindIndex(a => a.Id == game.Id);
        if (at >= 0) next[at] = game; else next.Add(game);
        return next;
    }

    /// <summary>Remove from Game Atlas: the entry only; the files stay where they are.</summary>
    public static List<AddedGame> Remove(IEnumerable<AddedGame> list, string id) => [.. list.Where(a => a.Id != id)];

    /// <summary>Folders recently picked from, newest first (at most 5).</summary>
    public static List<string> RememberFolder(IEnumerable<string> recent, string folder) =>
        [.. new[] { folder }.Concat(recent.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase))).Take(5)];
}
