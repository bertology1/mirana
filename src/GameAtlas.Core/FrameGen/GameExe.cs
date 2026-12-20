using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.FrameGen;

/// <summary>Where a game's exe came from (#127).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ExeSource>))]
public enum ExeSource
{
    /// <summary>Read from the store's files before the game was ever launched: a guess until a launch confirms it.</summary>
    Guessed,
    /// <summary>Seen in front, after a launch from Game Atlas.</summary>
    Launched,
    /// <summary>Picked by the player ("Game program · Change"). Never replaced automatically.</summary>
    Chosen,
}

/// <summary>
/// The exe a game really runs as (#127), stored per game. Store launches (steam://rungameid/…, Epic URIs, Xbox AUMIDs)
/// often start a launcher or stub first, so the launch command doesn't say which exe ends up in front; LS profiles
/// (#126) and Now playing need that exe.
/// </summary>
public sealed record ResolvedExe(string Name, string? Path, string? WindowTitle, DateTimeOffset ResolvedAt, ExeSource Source)
{
    /// <summary>A different exe seen at the last launch: it replaces <see cref="Name"/> if the next launch sees it again.</summary>
    public string? PendingName { get; init; }
    public string? PendingPath { get; init; }
    public string ProcessName => System.IO.Path.GetFileNameWithoutExtension(Name);
}

/// <summary>Working out and keeping a game's exe (#127).</summary>
public static class GameExeLookup
{
    /// <summary>Launchers, stubs, crash handlers and overlays: never the game. Configurable (settings add to it).</summary>
    public static readonly IReadOnlyList<string> DefaultSkip =
    [
        "steam.exe", "steamwebhelper.exe", "steamerrorreporter*.exe", "GameOverlayUI.exe",
        "EpicGamesLauncher.exe", "EpicWebHelper.exe", "EpicOnlineServices*.exe",
        "GalaxyClient*.exe", "GOG Galaxy*.exe", "EADesktop.exe", "EABackgroundService.exe", "Origin*.exe",
        "UbisoftConnect.exe", "upc.exe", "UplayWebCore.exe", "RockstarLauncher.exe", "RockstarService.exe", "SocialClubHelper.exe",
        "Battle.net*.exe", "Agent.exe",
        "*CrashHandler*.exe", "*CrashReport*.exe", "*Launcher*.exe", "UnityCrashHandler*.exe", "*Setup*.exe", "*Redist*.exe",
        "vcredist*.exe", "dxsetup.exe", "DXSETUP.exe", "*Installer*.exe", "unins*.exe",
        "ArmouryCrate*.exe", "ArmourySocketServer.exe", "GameBar*.exe", "XboxGameBar*.exe", "XboxPcApp.exe", "gamingservices*.exe",
        "LosslessScaling.exe", "GameAtlas*.exe", "explorer.exe", "ApplicationFrameHost.exe", "ShellExperienceHost.exe",
    ];

    /// <summary>Smallest window that can be the game (a 640×360 launcher splash or a tool window isn't).</summary>
    public const int MinWidth = 640, MinHeight = 360;
    /// <summary>The game must keep the foreground this long to count.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);
    /// <summary>How long after a launch to watch.</summary>
    public static readonly TimeSpan WatchFor = TimeSpan.FromSeconds(120);
    /// <summary>A Steam install folder's guess: the only exe at least this big.</summary>
    public const long GuessMinBytes = 5 * 1024 * 1024;

    public static bool IsSkipped(string exeName, IEnumerable<string>? extra = null) =>
        DefaultSkip.Concat(extra ?? []).Any(p => Wildcard(p).IsMatch(exeName));

    /// <summary>Whether <paramref name="exeName"/> matches <paramref name="pattern"/> ("*" for anything, no case).</summary>
    public static bool Matches(string pattern, string exeName) => Wildcard(pattern).IsMatch(exeName);

    private static Regex Wildcard(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace(@"\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>True when the game should be watched at its next launch: nothing known, a guess, or the exe is gone.</summary>
    public static bool NeedsWatching(ResolvedExe? stored, Func<string, bool> exists) =>
        stored is null || stored.Source == ExeSource.Guessed || stored.PendingName is not null
        || (stored.Source == ExeSource.Launched && stored.Path is { } p && !exists(p));

    /// <summary>
    /// What to store after a launch picked <paramref name="name"/>: replaces nothing-known, a guess or a missing exe
    /// at once; a different exe from a confirmed one only when the next launch picks it again; never a chosen one.
    /// </summary>
    public static ResolvedExe Learn(ResolvedExe? stored, string name, string? path, string? title, DateTimeOffset now, Func<string, bool> exists)
    {
        var seen = new ResolvedExe(name, path, title, now, ExeSource.Launched);
        if (stored is null || stored.Source == ExeSource.Guessed) return seen;
        if (stored.Source == ExeSource.Chosen) return stored;
        if (stored.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            return stored with { Path = path ?? stored.Path, WindowTitle = title ?? stored.WindowTitle, ResolvedAt = now, PendingName = null, PendingPath = null };
        if (stored.Path is { } p && !exists(p)) return seen;
        if (name.Equals(stored.PendingName, StringComparison.OrdinalIgnoreCase)) return seen;
        return stored with { PendingName = name, PendingPath = path };
    }

    /// <summary>The exe from the store's own files, without launching (#127), or null.</summary>
    public static ResolvedExe? Prefill(Game game, DateTimeOffset now, string? epicManifestDir = null)
    {
        // #307: a game from Other platforms runs as its program: known from the start, never a guess.
        if (game.Other is { ProgramPath: { Length: > 0 } program })
            return new ResolvedExe(OtherPlatforms.OtherLaunch.FileName(program), program, null, now, ExeSource.Chosen);
        // #343: a Steam shortcut runs as the program it points to (Steam only starts it); Explorer-started apps are guessed later.
        if (game.Shortcut is { Aumid: null, Program: { Length: > 0 } shortcutProgram })
            return new ResolvedExe(OtherPlatforms.OtherLaunch.FileName(shortcutProgram), shortcutProgram, null, now, ExeSource.Chosen);
        try
        {
            var path = game.Store switch
            {
                StoreId.Steam => SteamGuess(game.InstallDir),
                StoreId.Xbox => XboxConfig(game.InstallDir),
                StoreId.Epic => EpicManifestExe(game, epicManifestDir ?? EpicScanner.DefaultManifestDir),
                StoreId.Gog => GogInfo(game.InstallDir, game.StoreGameId),
                _ => null,
            };
            return path is null ? null : new ResolvedExe(Path.GetFileName(path), path, null, now, ExeSource.Guessed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or System.Xml.XmlException) { return null; }
    }

    /// <summary>Steam: the only exe of 5 MB or more in the install folder (three levels down), skipping redistributables.</summary>
    public static string? SteamGuess(string? installDir)
    {
        if (installDir is null || !Directory.Exists(installDir)) return null;
        var big = ExesIn(installDir).Where(e => new FileInfo(e).Length >= GuessMinBytes).Take(2).ToList();
        return big.Count == 1 ? big[0] : null;
    }

    /// <summary>Xbox / Game Pass: MicrosoftGame.config's first &lt;Executable Name="…"&gt;, when the package folder can be read.</summary>
    public static string? XboxConfig(string? contentDir)
    {
        if (contentDir is null) return null;
        var config = Path.Combine(contentDir, "MicrosoftGame.config");
        if (!File.Exists(config)) return null;
        var name = XDocument.Load(config).Descendants().FirstOrDefault(e => e.Name.LocalName == "Executable")?.Attribute("Name")?.Value;
        return string.IsNullOrWhiteSpace(name) ? null : Path.Combine(contentDir, name.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>Epic: LaunchExecutable from the game's .item manifest.</summary>
    public static string? EpicManifestExe(Game game, string manifestDir)
    {
        if (!Directory.Exists(manifestDir)) return null;
        foreach (var file in Directory.EnumerateFiles(manifestDir, "*.item"))
        {
            var m = JsonSerializer.Deserialize(File.ReadAllText(file), Services.GameAtlasJson.Default.EpicManifest);
            if (m?.AppName != game.StoreGameId || string.IsNullOrWhiteSpace(m.LaunchExecutable)) continue;
            var root = m.InstallLocation ?? game.InstallDir;
            return root is null ? m.LaunchExecutable : Path.Combine(root, m.LaunchExecutable.Replace('/', Path.DirectorySeparatorChar));
        }
        return null;
    }

    /// <summary>GOG: playTasks[0].path from goggame-&lt;id&gt;.info (the primary task when one is marked).</summary>
    public static string? GogInfo(string? installDir, string id)
    {
        if (installDir is null) return null;
        var info = Path.Combine(installDir, $"goggame-{id}.info");
        if (!File.Exists(info)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(info));
        if (!doc.RootElement.TryGetProperty("playTasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array) return null;
        JsonElement? pick = null;
        foreach (var t in tasks.EnumerateArray())
        {
            pick ??= t;
            if (t.TryGetProperty("isPrimary", out var p) && p.ValueKind == JsonValueKind.True) { pick = t; break; }
        }
        if (pick is not { } task || !task.TryGetProperty("path", out var path) || path.GetString() is not { Length: > 0 } rel) return null;
        return Path.Combine(installDir, rel.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>The exes in an install folder, three levels down, without redistributables and launchers (the manual pick list).</summary>
    public static IEnumerable<string> ExesIn(string installDir, int depth = 3)
    {
        if (!Directory.Exists(installDir)) yield break;
        var skipFolders = new[] { "_CommonRedist", "CommonRedist", "Redist", "Redistributables", "DirectX", "Support", "__Installer", "EasyAntiCheat", "BattlEye" };
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((installDir, 0));
        while (stack.Count > 0)
        {
            var (dir, d) = stack.Pop();
            string[] files, dirs;
            try { files = Directory.GetFiles(dir, "*.exe"); dirs = Directory.GetDirectories(dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var f in files.Order(StringComparer.OrdinalIgnoreCase))
                if (!IsSkipped(Path.GetFileName(f))) yield return f;
            if (d >= depth) continue;
            foreach (var sub in dirs.OrderDescending(StringComparer.OrdinalIgnoreCase))
                if (!skipFolders.Contains(Path.GetFileName(sub), StringComparer.OrdinalIgnoreCase)) stack.Push((sub, d + 1));
        }
    }
}

/// <summary>
/// Picks the game from what comes to the foreground after a launch (#127): the first new process (or a child of one)
/// that owns a visible, non-tool window of at least 640×360 and keeps the foreground for 3 s. Launchers, overlays and
/// Game Atlas itself never count.
/// </summary>
public sealed class GameWindowPicker(DateTimeOffset launchedAt, IReadOnlyCollection<string>? extraSkip = null)
{
    public sealed record Seen(int ProcessId, string ExeName, string? ExePath, string? Title, bool IsNewProcess, bool Visible, bool ToolWindow, int Width, int Height);

    private Seen? _candidate;
    private DateTimeOffset _since;

    public bool Expired(DateTimeOffset now) => now - launchedAt > GameExeLookup.WatchFor;

    /// <summary>Feed the foreground window, each time it changes and on a timer. Returns the game once it has settled.</summary>
    public Seen? Observe(Seen? foreground, DateTimeOffset now)
    {
        if (foreground is null || !Qualifies(foreground)) { _candidate = null; return null; }
        if (_candidate is null || _candidate.ProcessId != foreground.ProcessId) { _candidate = foreground; _since = now; return null; }
        _candidate = foreground with { Title = foreground.Title ?? _candidate.Title };
        return now - _since >= GameExeLookup.Settle ? _candidate : null;
    }

    public bool Qualifies(Seen s) =>
        s.IsNewProcess && s.Visible && !s.ToolWindow && s.Width >= GameExeLookup.MinWidth && s.Height >= GameExeLookup.MinHeight
        && !GameExeLookup.IsSkipped(s.ExeName, extraSkip);
}
