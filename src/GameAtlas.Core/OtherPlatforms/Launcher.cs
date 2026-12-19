using System.Text;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>
/// #306: one launcher = one program the user already installed + one platform + one folder of game files. Set up in
/// Settings › Other platforms › Add launcher and kept in the settings file. Game Atlas only starts the program the user
/// picked; it never installs or downloads programs or game files.
/// </summary>
public sealed record Launcher
{
    /// <summary>Stable id, part of each game's id: "l" + a short random string.</summary>
    public required string Id { get; init; }
    /// <summary>The program's .exe, as the user picked it.</summary>
    public required string ProgramPath { get; init; }
    /// <summary>The program's name as shown: "Opens with [name]".</summary>
    public required string ProgramName { get; init; }
    /// <summary>A text badge such as "PS1" (<see cref="Platforms"/>).</summary>
    public required string Platform { get; init; }
    /// <summary>The folder that holds the game files; subfolders are included.</summary>
    public required string Folder { get; init; }
    /// <summary>File types that count as game files, lower case with the dot: ".cue", ".chd".</summary>
    public List<string> FileTypes { get; init; } = [];
    /// <summary>The command line after the program, with {file} where the game file goes: <c>-fullscreen "{file}"</c>.</summary>
    public string Arguments { get; init; } = OtherLaunch.DefaultArguments;

    public static string NewId() => "l" + Guid.NewGuid().ToString("N")[..8];
}

/// <summary>
/// A game from a launcher, kept on the <see cref="Game"/> (#307). Everything needed to start it again, so the Library
/// works from its saved copy even before the next scan.
/// </summary>
public sealed record OtherGame
{
    public required string LauncherId { get; init; }
    public required string Platform { get; init; }
    public required string ProgramName { get; init; }
    public required string ProgramPath { get; init; }
    public string Arguments { get; init; } = OtherLaunch.DefaultArguments;
    /// <summary>The game's files, one per disc, in disc order (#308). One entry for a game with a single file.</summary>
    public IReadOnlyList<string> Discs { get; init; } = [];
    /// <summary>The game's file was there before and isn't now (#307): the tile stays, dimmed, with an amber !.</summary>
    public bool FileMissing { get; init; }
    /// <summary>The launcher's program is gone (#306): "Program not found"; the games stay, dimmed.</summary>
    public bool ProgramMissing { get; init; }

    /// <summary>#339: a game the user added from its program, not one from a launcher's folder.</summary>
    public bool IsAdded => LauncherId == AddedGames.LauncherId;
    public bool HasSeveralDiscs => Discs.Count > 1;
    public bool CanStart => !FileMissing && !ProgramMissing && Discs.Count > 0;
}

/// <summary>Building the command line that starts a game with its program.</summary>
public static class OtherLaunch
{
    public const string FilePlaceholder = "{file}";
    public const string DefaultArguments = "\"{file}\"";

    /// <summary>Starts <paramref name="o"/>'s disc <paramref name="disc"/> (0-based; out of range means the first).</summary>
    public static ExeLaunch For(OtherGame o, int disc = 0)
    {
        var file = o.Discs.Count == 0 ? "" : o.Discs[disc >= 0 && disc < o.Discs.Count ? disc : 0];
        return For(o.ProgramPath, o.Arguments, file);
    }

    public static ExeLaunch For(string programPath, string arguments, string file) =>
        new(programPath, Arguments(arguments, file), Path.GetDirectoryName(programPath));

    /// <summary>
    /// The arguments, split like a command line (double quotes group words and are removed), with {file} replaced by
    /// the game file. When the template has no {file}, the file goes last.
    /// </summary>
    public static IReadOnlyList<string> Arguments(string? template, string file)
    {
        template = string.IsNullOrWhiteSpace(template) ? DefaultArguments : template;
        var parts = Split(template);
        var hasFile = parts.Any(p => p.Contains(FilePlaceholder, StringComparison.OrdinalIgnoreCase));
        var list = parts.Select(p => p.Replace(FilePlaceholder, file, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!hasFile) list.Add(file);
        return list;
    }

    public static IReadOnlyList<string> Split(string commandLine)
    {
        var list = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var any = false;
        foreach (var c in commandLine)
        {
            if (c == '"') { inQuotes = !inQuotes; any = true; continue; }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (any) list.Add(current.ToString());
                current.Clear();
                any = false;
                continue;
            }
            current.Append(c);
            any = true;
        }
        if (any) list.Add(current.ToString());
        return list;
    }

    /// <summary>The file name after the last \ or /: paths in settings are Windows paths wherever they're read.</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>"Opens with Retroloft": the program name as people know it, from the exe's file name.</summary>
    public static string ProgramNameFrom(string exePath, string? productName = null)
    {
        if (!string.IsNullOrWhiteSpace(productName)) return productName.Trim();
        var name = Path.GetFileNameWithoutExtension(FileName(exePath));
        // "duckstation-qt-x64-ReleaseLTCG" → "duckstation"; "PPSSPPWindows64" stays as it is.
        var dash = name.IndexOf('-');
        if (dash > 2) name = name[..dash];
        return name.Length == 0 ? "Program" : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
