using System.Text;
using System.Text.Json.Serialization;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// #343: a game added to Steam with "Add a Non-Steam Game", read from the account's shortcuts.vdf. Kept on the
/// <see cref="Game"/> so it starts and shows without reading Steam's files again.
/// </summary>
public sealed record SteamShortcut
{
    /// <summary>Steam's 32-bit id for the shortcut (unsigned), used for its grid art and its 64-bit game id.</summary>
    public required uint AppId { get; init; }
    public required string Name { get; init; }
    /// <summary>The program, without the quotes Steam keeps around it.</summary>
    public required string Program { get; init; }
    /// <summary>The folder it starts in; null: the program's own folder.</summary>
    public string? StartIn { get; init; }
    public string LaunchOptions { get; init; } = "";
    /// <summary>The program isn't on this PC any more: the tile stays, dimmed, with "Program not found".</summary>
    public bool ProgramMissing { get; init; }

    /// <summary>steam://rungameid/ takes the 64-bit id: the shortcut's id in the top half, 0x02000000 (a shortcut) below.</summary>
    [JsonIgnore]
    public ulong GameId64 => ((ulong)AppId << 32) | 0x02000000;

    /// <summary>A packaged app started through Explorer (shell:AppsFolder\…), as Steam adds Xbox app games.</summary>
    [JsonIgnore]
    public string? Aumid
    {
        get
        {
            if (!SteamShortcuts.FileName(Program).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return null;
            const string prefix = "shell:AppsFolder\\";
            var opts = LaunchOptions.Trim().Trim('"');
            return opts.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && opts.Length > prefix.Length ? opts[prefix.Length..] : null;
        }
    }
}

/// <summary>#343: Steam's non-Steam game shortcuts (userdata\&lt;account&gt;\config\shortcuts.vdf, binary VDF). Read only.</summary>
public static class SteamShortcuts
{
    /// <summary>The prefix of a shortcut's game id: "steam:shortcut:&lt;app id&gt;".</summary>
    public const string IdPrefix = "steam:shortcut:";

    public static string GameIdOf(SteamShortcut s) => IdPrefix + s.AppId;

    public static bool IsShortcutId(string gameId) => gameId.StartsWith(IdPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Programs people add to Steam that aren't games: browsers, chat, music, other stores' launchers and the like. They go
    /// to Apps; Move to games puts one back.
    /// </summary>
    internal static readonly HashSet<string> KnownApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "librewolf.exe", "zen.exe",
        "discord.exe", "update.exe", "spotify.exe", "vlc.exe", "mpc-hc64.exe", "plex.exe", "kodi.exe", "obs64.exe",
        "xboxpcapp.exe", "epicgameslauncher.exe", "galaxyclient.exe", "eadesktop.exe", "upc.exe", "ubisoftconnect.exe",
        "battle.net.exe", "battle.net launcher.exe", "playnite.desktopapp.exe", "playnite.fullscreenapp.exe",
        "launchbox.exe", "bigbox.exe", "heroic.exe", "rockstar games launcher.exe", "launcher.exe", "losslessscaling.exe",
        "armourycrate.exe", "legionspace.exe", "msi center m.exe", "handheld companion.exe", "steamrom manager.exe",
        "cmd.exe", "powershell.exe", "pwsh.exe", "notepad.exe", "control.exe", "taskmgr.exe", "gamebar.exe",
    };

    /// <summary>Shown as an app (Apps tab), not a game.</summary>
    public static bool IsKnownApp(SteamShortcut s) =>
        s.Aumid is null && (KnownApps.Contains(FileName(s.Program)) || s.Name.Contains("Browser", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The shortcuts of every Steam account signed in on this PC (loginusers.vdf), each once: the same program and name
    /// in two accounts is one game. Unreadable files are skipped.
    /// </summary>
    public static IReadOnlyList<(SteamShortcut Shortcut, string GridDir, DateTimeOffset? LastPlayed)> ReadAll(string steamRoot, Func<string, bool> fileExists)
    {
        var accounts = new List<string>();
        var loginUsers = Path.Combine(steamRoot, "config", "loginusers.vdf");
        try
        {
            if (File.Exists(loginUsers))
                accounts.AddRange(SteamAccount.ParseLoginUsers(File.ReadAllText(loginUsers))
                    .OrderByDescending(u => u.MostRecent).ThenByDescending(u => u.Timestamp).Select(u => u.AccountId).Where(a => a.Length > 0));
        }
        catch (IOException) { }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(SteamShortcut, string, DateTimeOffset?)>();
        foreach (var account in accounts.Distinct())
        {
            var config = Path.Combine(steamRoot, "userdata", account, "config");
            var file = Path.Combine(config, "shortcuts.vdf");
            if (!File.Exists(file)) continue;
            IReadOnlyList<Entry> entries;
            try { entries = Parse(File.ReadAllBytes(file)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException) { continue; }
            foreach (var e in entries)
            {
                if (e.Hidden || e.Program.Length == 0 || e.Name.Length == 0) continue;
                if (!seen.Add(e.Program + "|" + e.Name)) continue;
                var shortcut = e.ToShortcut(fileExists);
                list.Add((shortcut, Path.Combine(config, "grid"), e.LastPlayed));
            }
        }
        return list;
    }

    /// <summary>The game Home and the Library show: a Steam game (Steam's icon) that Steam starts, unless set to launch directly.</summary>
    public static Game ToGame(SteamShortcut s, GameArt art, DateTimeOffset? lastPlayed) => new()
    {
        Id = GameIdOf(s),
        Store = StoreId.Steam,
        StoreGameId = s.AppId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Title = s.Name,
        InstallDir = s.Aumid is null ? StartFolder(s) : null,
        Launch = ViaSteam(s),
        Art = art,
        LastPlayed = lastPlayed,
        Install = InstallState.Installed,
        Kind = IsKnownApp(s) ? GameKind.App : GameKind.Game,
        Shortcut = s,
    };

    /// <summary>Through Steam (default): the controller layout set for it in Steam Input and the overlay apply.</summary>
    public static UriLaunch ViaSteam(SteamShortcut s) => new($"steam://rungameid/{s.GameId64}");

    /// <summary>Game options › Launch directly: the program itself, in its start-in folder, with its launch options.</summary>
    public static ExeLaunch Direct(SteamShortcut s) =>
        new(s.Program, OtherPlatforms.OtherLaunch.Split(s.LaunchOptions), StartFolder(s));

    /// <summary>How this shortcut starts, given the games set to launch directly.</summary>
    public static LaunchTarget LaunchFor(SteamShortcut s, IEnumerable<string> launchDirectly) =>
        launchDirectly.Contains(GameIdOf(s)) && s.Aumid is null ? Direct(s) : ViaSteam(s);

    private static string? StartFolder(SteamShortcut s) =>
        string.IsNullOrWhiteSpace(s.StartIn) ? OtherPlatforms.AddedGames.DirectoryOf(s.Program) : s.StartIn;

    /// <summary>
    /// The art set in Steam for the shortcut (config\grid\&lt;id&gt;p, _hero, _logo, _icon; .png or .jpg). Missing slots
    /// stay empty for SteamGridDB (by name) and then the generated title tile.
    /// </summary>
    public static GameArt GridArt(string gridDir, uint appId, Func<string, bool> fileExists)
    {
        string? Find(string suffix)
        {
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
            {
                var path = Path.Combine(gridDir, appId + suffix + ext);
                if (fileExists(path)) return path;
            }
            return null;
        }
        return new GameArt(Cover: Find("p"), Hero: Find("_hero"), Logo: Find("_logo"), Icon: Find("_icon"));
    }

    /// <summary>
    /// Shortcuts that point to a game already in Game Atlas (a store game, Other platforms, one added with #339, or an
    /// Xbox game started through Explorer) are dropped: each game shows once.
    /// </summary>
    public static IReadOnlyList<Game> DropDuplicates(IReadOnlyList<Game> games)
    {
        var others = games.Where(g => g.Shortcut is null && g.Install != InstallState.NotInstalled).ToList();
        if (others.Count == games.Count) return games;
        var aumids = others.Select(g => g.Launch).OfType<AppxLaunch>().Select(a => a.Aumid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. games.Where(g => g.Shortcut is not { } s
            || (s.Aumid is { } aumid ? !aumids.Contains(aumid) : OtherPlatforms.AddedGames.Existing(others, s.Program) is null))];
    }

    public static string FileName(string path)
    {
        var i = path.LastIndexOfAny(['\\', '/']);
        return i >= 0 ? path[(i + 1)..] : path;
    }

    /// <summary>One entry of shortcuts.vdf.</summary>
    public sealed record Entry(uint AppId, string Name, string Program, string StartIn, string LaunchOptions, bool Hidden, DateTimeOffset? LastPlayed)
    {
        public SteamShortcut ToShortcut(Func<string, bool> fileExists) => new()
        {
            AppId = AppId,
            Name = Name,
            Program = Program,
            StartIn = StartIn.Length == 0 ? null : StartIn,
            LaunchOptions = LaunchOptions,
            ProgramMissing = !SafeExists(fileExists, Program),
        };

        private static bool SafeExists(Func<string, bool> exists, string path)
        {
            try { return exists(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return true; } // can't tell
        }
    }

    // Binary VDF: 0x00 map, 0x01 string, 0x02 int32, 0x07 uint64, 0x08 end of map; keys and strings end with 0x00.
    private const byte Map = 0x00, Str = 0x01, Int = 0x02, Float = 0x03, Ptr = 0x04, WStr = 0x05, Color = 0x06, UInt64 = 0x07, End = 0x08, Int64 = 0x0A, AltEnd = 0x0B;

    /// <summary>The shortcuts in a shortcuts.vdf file, in Steam's order. Field names are matched in any case.</summary>
    public static IReadOnlyList<Entry> Parse(byte[] data)
    {
        var pos = 0;
        var root = ReadMap(data, ref pos, depth: 0);
        var shortcuts = root.Maps.FirstOrDefault(m => m.Key.Equals("shortcuts", StringComparison.OrdinalIgnoreCase)).Value;
        if (shortcuts is null) return [];
        var list = new List<Entry>();
        foreach (var (_, m) in shortcuts.Maps)
        {
            var name = m.String("AppName") ?? m.String("appname") ?? "";
            var exe = Unquote(m.String("Exe") ?? "");
            var appId = m.Int("appid") is { } id ? unchecked((uint)id) : LegacyAppId(m.String("Exe") ?? "", name);
            var last = m.Int("LastPlayTime") is { } t and > 0 ? DateTimeOffset.FromUnixTimeSeconds(t) : (DateTimeOffset?)null;
            list.Add(new Entry(appId, name.Trim(), exe, Unquote(m.String("StartDir") ?? ""), m.String("LaunchOptions") ?? "",
                m.Int("IsHidden") is { } h && h != 0, last));
        }
        return list;
    }

    /// <summary>Older shortcuts have no appid: Steam's is CRC-32 of the exe (as stored, with quotes) and name, top bit set.</summary>
    public static uint LegacyAppId(string exe, string name) => Crc32(Encoding.UTF8.GetBytes(exe + name)) | 0x80000000;

    private static string Unquote(string s) => s.Trim().Trim('"').Trim();

    private sealed class Node
    {
        public List<KeyValuePair<string, Node>> Maps { get; } = [];
        public Dictionary<string, string> Strings { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> Ints { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string? String(string key) => Strings.GetValueOrDefault(key);
        public long? Int(string key) => Ints.TryGetValue(key, out var v) ? v : null;
    }

    private static Node ReadMap(byte[] d, ref int pos, int depth)
    {
        if (depth > 16) throw new InvalidDataException("shortcuts.vdf is nested too deeply");
        var node = new Node();
        while (pos < d.Length)
        {
            var type = d[pos++];
            if (type is End or AltEnd) return node;
            var key = ReadString(d, ref pos);
            switch (type)
            {
                case Map: node.Maps.Add(new(key, ReadMap(d, ref pos, depth + 1))); break;
                case Str: node.Strings[key] = ReadString(d, ref pos); break;
                case Int or Float or Ptr or Color: node.Ints[key] = BitConverter.ToInt32(Take(d, ref pos, 4)); break;
                case UInt64 or Int64: node.Ints[key] = BitConverter.ToInt64(Take(d, ref pos, 8)); break;
                case WStr:
                    var start = pos;
                    while (pos + 1 < d.Length && (d[pos] != 0 || d[pos + 1] != 0)) pos += 2;
                    node.Strings[key] = Encoding.Unicode.GetString(d, start, pos - start);
                    pos += 2;
                    break;
                default: throw new InvalidDataException($"Unknown field type {type} in shortcuts.vdf");
            }
        }
        if (depth > 0) throw new EndOfStreamException("shortcuts.vdf ended inside a map");
        return node;
    }

    private static byte[] Take(byte[] d, ref int pos, int n)
    {
        if (pos + n > d.Length) throw new EndOfStreamException("shortcuts.vdf ended inside a value");
        var bytes = d[pos..(pos + n)];
        pos += n;
        return bytes;
    }

    private static string ReadString(byte[] d, ref int pos)
    {
        var end = Array.IndexOf(d, (byte)0, pos);
        if (end < 0) throw new EndOfStreamException("shortcuts.vdf ended inside a string");
        var s = Encoding.UTF8.GetString(d, pos, end - pos);
        pos = end + 1;
        return s;
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }
}
