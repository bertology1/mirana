using System.Text.RegularExpressions;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>One game found in a launcher's folder: its title and its files, one per disc (#308).</summary>
/// <param name="Key">Stable within the launcher: the first file's path under the folder, without its disc tag, lower case.</param>
public sealed record FoundGame(string Key, string Title, IReadOnlyList<string> Discs);

/// <summary>What a scan of a launcher's folder found (#306's Test and add step shows these counts).</summary>
public sealed record GameFileScan(IReadOnlyList<FoundGame> Games, int Matching, int SeveralDiscs, int Skipped, bool FolderMissing = false)
{
    public static GameFileScan Missing { get; } = new([], 0, 0, 0, FolderMissing: true);
}

/// <summary>
/// Finds game files in a folder and its subfolders (#306), merging a game's discs into one entry (#308): files named
/// "(Disc 1)", "(Disc 2)" (also "Disk" and "CD", any case), or listed in a playlist (.m3u). Files a .cue, .gdi or
/// playlist names (a .cue's .bin tracks) belong to that game, never their own entry or "skipped".
/// </summary>
public static partial class GameFiles
{
    /// <summary>Far more than any real folder: a scan never runs away on a whole drive.</summary>
    public const int MaxFiles = 50_000;

    // "(Disc 1)", "[Disk 2]", "(CD1)", "(Disc 1 of 2)", and since #323 also without brackets: "Game - Disc 1", "Game_CD2".
    [GeneratedRegex(@"\s*[\(\[]\s*(?:disc|disk|cd)\s*(\d+)(?:\s*(?:of|/)\s*\d+)?\s*[\)\]]|[\s_\-\.]+(?:disc|disk|cd)[\s_\-]*(\d+)(?:\s*(?:of|/)\s*\d+)?(?=$|[\s_\-\.\(\[])", RegexOptions.IgnoreCase)]
    private static partial Regex DiscTag();

    /// <summary>The disc number in a disc tag match (bracketed or not).</summary>
    private static int DiscNumber(Match m) =>
        int.TryParse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, out var n) ? n : 0;

    /// <summary>
    /// #323: the folder a disc's file is in, with a disc tag taken off the folder's own name, so discs kept in folders of
    /// their own ("Xenogears (USA) (Disc 1)\…", "Xenogears (USA) (Disc 2)\…") group into one game.
    /// </summary>
    private static string DiscFolder(string file)
    {
        var dir = Path.GetDirectoryName(file) ?? "";
        var name = Path.GetFileName(dir);
        if (name.Length == 0 || !DiscTag().IsMatch(name)) return dir;
        return Path.Combine(Path.GetDirectoryName(dir) ?? "", DiscTag().Replace(name, "").Trim());
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex("FILE\\s+\"([^\"]+)\"|FILE\\s+(\\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex CueFile();

    public static GameFileScan Scan(string folder, IEnumerable<string> fileTypes)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return GameFileScan.Missing;
        var files = new List<string>();
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            foreach (var f in Directory.EnumerateFiles(folder, "*", options))
            {
                files.Add(f);
                if (files.Count >= MaxFiles) break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Group(folder, files, fileTypes, ReadLines);
    }

    private static IReadOnlyList<string> ReadLines(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Length > 256 * 1024 ? [] : File.ReadAllLines(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The grouping on its own, over a list of paths: what <see cref="Scan"/> does after listing the folder.</summary>
    public static GameFileScan Group(string folder, IReadOnlyList<string> files, IEnumerable<string> fileTypes, Func<string, IReadOnlyList<string>> readLines)
    {
        var types = new HashSet<string>(fileTypes.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        var existing = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        bool Listed(string f) => types.Contains(Path.GetExtension(f));

        // Companion files: a .cue's tracks, a .gdi's tracks, a playlist's discs. Only from files that are listed types.
        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var playlists = new List<(string Path, List<string> Discs)>();
        foreach (var f in files.Where(Listed))
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            var dir = Path.GetDirectoryName(f) ?? "";
            if (ext == ".cue")
            {
                foreach (var line in readLines(f))
                    if (CueFile().Match(line) is { Success: true } m)
                        owned.Add(Path.GetFullPath(Path.Combine(dir, m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)));
            }
            else if (ext == ".gdi")
            {
                foreach (var line in readLines(f).Skip(1))
                    foreach (var token in line.Split([' ', '\t', '"'], StringSplitOptions.RemoveEmptyEntries))
                        if (token.Contains('.')) owned.Add(Path.GetFullPath(Path.Combine(dir, token)));
            }
            else if (ext == ".m3u")
            {
                var discs = readLines(f).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
                    .Select(l => Path.GetFullPath(Path.Combine(dir, l))).Where(existing.Contains).ToList();
                if (discs.Count > 0) playlists.Add((f, discs));
            }
        }
        foreach (var (_, discs) in playlists)
            foreach (var d in discs) owned.Add(d);
        // A playlist's discs are the game: the playlist itself isn't started, each disc is (Choose disc, #308).

        var games = new List<FoundGame>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (playlist, discs) in playlists)
        {
            if (!used.Add(playlist)) continue;
            games.Add(new FoundGame(KeyFor(folder, playlist), TitleFrom(playlist), discs));
        }

        var matching = 0;
        var skipped = 0;
        var groups = new Dictionary<string, List<(int Disc, string Path)>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var f in files)
        {
            var full = Path.GetFullPath(f);
            if (owned.Contains(full) && !playlists.Any(p => p.Path.Equals(f, StringComparison.OrdinalIgnoreCase))) { if (Listed(f)) matching++; continue; }
            if (!Listed(f)) { skipped++; continue; }
            matching++;
            if (Path.GetExtension(f).Equals(".m3u", StringComparison.OrdinalIgnoreCase)) continue; // a playlist: already a game, or empty
            var name = Path.GetFileNameWithoutExtension(f);
            var disc = DiscTag().Match(name);
            var number = disc.Success ? DiscNumber(disc) : 0;
            var key = disc.Success
                ? KeyFor(folder, Path.Combine(DiscFolder(f), DiscTag().Replace(name, "")))
                : KeyFor(folder, Path.Combine(Path.GetDirectoryName(f) ?? "", name));
            if (!groups.TryGetValue(key, out var list)) { groups[key] = list = []; order.Add(key); }
            list.Add((number, f));
        }
        foreach (var key in order)
        {
            var discs = groups[key].OrderBy(d => d.Disc).ThenBy(d => d.Path, StringComparer.OrdinalIgnoreCase).Select(d => d.Path).ToList();
            games.Add(new FoundGame(key, TitleFrom(discs[0]), discs));
        }
        var several = games.Count(g => g.Discs.Count > 1);
        return new GameFileScan(games.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList(), matching, several, skipped);
    }

    /// <summary>"Hollow Path (USA) (Disc 1).cue" → "Hollow Path": no disc tag, region or other bracketed tags.</summary>
    public static string TitleFrom(string path)
    {
        var name = DiscTag().Replace(Path.GetFileNameWithoutExtension(path), "").Replace('_', ' ');
        var clean = Spaces().Replace(Tags().Replace(name, " "), " ").Trim(' ', '-', '.');
        return clean.Length > 0 ? clean : name.Trim();
    }

    private static string KeyFor(string folder, string pathWithoutExtension)
    {
        var relative = Path.GetRelativePath(folder, pathWithoutExtension);
        if (Path.HasExtension(relative) && Path.GetExtension(relative).Equals(".m3u", StringComparison.OrdinalIgnoreCase))
            relative = Path.ChangeExtension(relative, null);
        return Spaces().Replace(relative.Replace('\\', '/'), " ").Trim().ToLowerInvariant();
    }

    /// <summary>".CUE", "cue", " *.cue " → ".cue".</summary>
    public static string Normalize(string type)
    {
        var t = type.Trim().TrimStart('*').Trim().ToLowerInvariant();
        return t.Length == 0 ? t : t.StartsWith('.') ? t : "." + t;
    }
}
