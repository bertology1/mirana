using System.Text;

namespace GameAtlas.Core.Stores;

/// <summary>
/// An app in Steam's appinfo cache: its name and type ("game", "tool", "dlc", ...), and for the install screen (#281)
/// its folder name under steamapps\common and the download and disk sizes of its Windows depots, when Steam lists them.
/// </summary>
public sealed record SteamAppInfoEntry(uint AppId, string Name, string Type, string? InstallDir = null, long? DownloadBytes = null, long? DiskBytes = null);

/// <summary>
/// Reads names and types from Steam's binary app cache, only for the apps asked for; every other entry is skipped by
/// its size. Formats 39 to 41 are one file, appcache\appinfo.vdf. #321: from format 42 (Steam, November 2026) the
/// cache is 256 shard files, appcache\appinfo\appinfo_00.vdf to appinfo_ff.vdf, each with an index, a string table
/// and the data (layout from xPaw's SteamAppInfo notes). An app whose entry can't be read is left out; the rest still count.
/// </summary>
public static class SteamAppInfo
{
    private const uint MagicPrefix = 0x075644;
    private const int FirstVersion = 39, StringTableVersion = 41, ShardVersion = 42, LastVersion = 42;
    private const int ShardCount = 256;

    /// <summary>
    /// The wanted apps from the Steam installation at <paramref name="steamRoot"/>: the shard files when Steam has them,
    /// otherwise appinfo.vdf. Throws <see cref="FileNotFoundException"/> when there is neither.
    /// </summary>
    public static IReadOnlyDictionary<uint, SteamAppInfoEntry> ReadFromSteam(string steamRoot, IReadOnlySet<uint> wanted)
    {
        var folder = Path.Combine(steamRoot, "appcache", "appinfo");
        var legacy = Path.Combine(steamRoot, "appcache", "appinfo.vdf");
        if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "appinfo_*.vdf").Any())
            return ReadShards(folder, wanted);
        if (!File.Exists(legacy)) throw new FileNotFoundException("Steam has no app cache yet", legacy);
        using var stream = Open(legacy);
        return Read(stream, wanted);
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);

    /// <summary>"appinfo_3f.vdf": the shard file an app is in.</summary>
    public static string ShardFile(uint appId) => $"appinfo_{ShardIndex(appId):x2}.vdf";

    /// <summary>The low byte of the MurmurHash3 finalizer of the app id, as Steam picks the shard.</summary>
    public static int ShardIndex(uint appId)
    {
        var h = appId;
        h ^= h >> 16;
        h *= 0x85EBCA6B;
        h ^= h >> 13;
        h *= 0xC2B2AE35;
        h ^= h >> 16;
        return (int)(h & 0xFF);
    }

    /// <summary>Opens only the shard files that hold wanted apps. A shard that is missing or unreadable is skipped.</summary>
    private static Dictionary<uint, SteamAppInfoEntry> ReadShards(string folder, IReadOnlySet<uint> wanted)
    {
        var result = new Dictionary<uint, SteamAppInfoEntry>();
        var failures = 0;
        var tried = 0;
        foreach (var group in wanted.GroupBy(ShardFile, StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(folder, group.Key);
            if (!File.Exists(path)) continue;
            tried++;
            try
            {
                using var stream = Open(path);
                foreach (var (id, entry) in Read(stream, group.ToHashSet())) result[id] = entry;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException) { failures++; }
        }
        if (tried > 0 && failures == tried) throw new InvalidDataException("No shard of Steam's app cache could be read");
        return result;
    }

    /// <summary>One appinfo.vdf (formats 39 to 41) or one shard file (format 42).</summary>
    public static IReadOnlyDictionary<uint, SteamAppInfoEntry> Read(Stream stream, IReadOnlySet<uint> wanted)
    {
        var result = new Dictionary<uint, SteamAppInfoEntry>();
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var magic = r.ReadUInt32();
        var version = (int)(magic & 0xFF);
        if (magic >> 8 != MagicPrefix || version < FirstVersion || version > LastVersion)
            throw new InvalidDataException($"Unknown appinfo format 0x{magic:X8}");
        r.ReadUInt32(); // universe
        if (version >= ShardVersion)
        {
            ReadShard(stream, r, wanted, result);
            return result;
        }

        string[]? strings = null;
        if (version >= StringTableVersion)
        {
            var tableAt = r.ReadInt64();
            var back = stream.Position;
            stream.Position = tableAt;
            var count = r.ReadUInt32();
            strings = new string[count];
            for (var i = 0; i < count; i++) strings[i] = ReadCString(r);
            stream.Position = back;
        }

        while (stream.Position + 4 <= stream.Length)
        {
            var appId = r.ReadUInt32();
            if (appId == 0) break;
            var size = r.ReadUInt32();
            var end = stream.Position + size;
            if (wanted.Contains(appId))
            {
                // infoState, lastUpdated, picsToken, sha1 (text), changeNumber, then sha1 (binary) from format 40.
                stream.Position += 4 + 4 + 8 + 20 + 4 + (version >= 40 ? 20 : 0);
                if (TryEntry(appId, r, strings) is { } entry) result[appId] = entry;
            }
            stream.Position = end;
        }
        return result;
    }

    /// <summary>#321: a format 42 shard, positioned after the magic and universe.</summary>
    private static void ReadShard(Stream stream, BinaryReader r, IReadOnlySet<uint> wanted, Dictionary<uint, SteamAppInfoEntry> result)
    {
        r.ReadUInt32(); // shard index
        r.ReadUInt32(); // shard count
        var appCount = r.ReadUInt32();
        var indexSize = r.ReadUInt32();
        var stringCount = r.ReadUInt32();
        var stringTableSize = r.ReadUInt32();
        r.ReadUInt32(); // data size
        r.ReadUInt32(); // CRC of the index and string table
        r.ReadUInt32(); // CRC of the header
        var indexAt = stream.Position;
        var tableAt = indexAt + indexSize;
        var dataAt = tableAt + stringTableSize;
        if (dataAt > stream.Length) throw new InvalidDataException("Shard shorter than its header says");

        stream.Position = tableAt;
        var strings = new string[stringCount];
        for (var i = 0; i < stringCount; i++) strings[i] = ReadCString(r);

        stream.Position = indexAt;
        for (var i = 0; i < appCount && stream.Position + 16 <= tableAt; i++)
        {
            var appId = r.ReadUInt32();
            var dataOffset = r.ReadUInt32();
            var dataSize = r.ReadUInt32();
            var summarySize = r.ReadUInt32();
            var next = stream.Position + summarySize;
            if (wanted.Contains(appId) && dataAt + dataOffset + dataSize <= stream.Length)
            {
                stream.Position = dataAt + dataOffset + 20; // after the binary VDF's SHA-1
                if (TryEntry(appId, r, strings) is { } entry) result[appId] = entry;
            }
            stream.Position = next;
        }
    }

    /// <summary>The app's entry from its binary VDF; null when it has no name or can't be read (the others still count).</summary>
    private static SteamAppInfoEntry? TryEntry(uint appId, BinaryReader r, string[]? strings)
    {
        Dictionary<string, object> root;
        try { root = ReadMap(r, strings); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return null; }
        var common = (root.GetValueOrDefault("appinfo") as Dictionary<string, object>)?.GetValueOrDefault("common") as Dictionary<string, object>
            ?? root.GetValueOrDefault("common") as Dictionary<string, object>;
        if (common?.GetValueOrDefault("name") is not string name) return null;
        var appinfo = root.GetValueOrDefault("appinfo") as Dictionary<string, object> ?? root;
        var config = appinfo.GetValueOrDefault("config") as Dictionary<string, object>;
        var (download, disk) = Sizes(appinfo.GetValueOrDefault("depots") as Dictionary<string, object>);
        return new SteamAppInfoEntry(appId, name, common.GetValueOrDefault("type") as string ?? "",
            config?.GetValueOrDefault("installdir") as string, download, disk);
    }

    /// <summary>
    /// #281: the sum over the app's own depots for Windows (or any OS) of the public manifest's "download" and "size".
    /// DLC depots, shared installs and other systems' depots are left out. Null when no depot lists a size.
    /// </summary>
    internal static (long? Download, long? Disk) Sizes(Dictionary<string, object>? depots)
    {
        if (depots is null) return (null, null);
        long download = 0, disk = 0;
        var any = false;
        foreach (var (key, value) in depots)
        {
            if (!key.All(char.IsDigit) || value is not Dictionary<string, object> depot) continue;
            if (depot.ContainsKey("dlcappid") || depot.ContainsKey("sharedinstall") || depot.ContainsKey("depotfromapp")) continue;
            if (depot.GetValueOrDefault("config") is Dictionary<string, object> config
                && config.GetValueOrDefault("oslist") is string os && os.Length > 0
                && !os.Contains("windows", StringComparison.OrdinalIgnoreCase)) continue;
            if ((depot.GetValueOrDefault("manifests") as Dictionary<string, object>)?.GetValueOrDefault("public") is not Dictionary<string, object> pub) continue;
            var d = Number(pub.GetValueOrDefault("download"));
            var s = Number(pub.GetValueOrDefault("size"));
            if (d is null && s is null) continue;
            any = true;
            download += d ?? s ?? 0;
            disk += s ?? d ?? 0;
        }
        return any ? (download, disk) : (null, null);
    }

    private static long? Number(object? v) => v switch
    {
        string str when long.TryParse(str, out var n) => n,
        int i => i,
        long l => l,
        ulong u when u <= long.MaxValue => (long)u,
        _ => null,
    };

    private static Dictionary<string, object> ReadMap(BinaryReader r, string[]? strings)
    {
        var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var type = r.ReadByte();
            if (type is 0x08 or 0x0B) return map;
            var key = strings is null ? ReadCString(r) : Lookup(strings, r.ReadInt32());
            object value = type switch
            {
                0x00 => ReadMap(r, strings),
                0x01 => ReadCString(r),
                0x02 or 0x04 or 0x06 => r.ReadInt32(),
                0x03 => r.ReadSingle(),
                0x05 => ReadWString(r),
                0x07 => r.ReadUInt64(),
                0x0A => r.ReadInt64(),
                _ => throw new InvalidDataException($"Unknown value type {type}"),
            };
            map[key] = value;
        }
    }

    private static string Lookup(string[] strings, int index) =>
        index >= 0 && index < strings.Length ? strings[index] : throw new InvalidDataException("Bad string index");

    private static string ReadCString(BinaryReader r)
    {
        var bytes = new List<byte>(32);
        byte b;
        while ((b = r.ReadByte()) != 0) bytes.Add(b);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static string ReadWString(BinaryReader r)
    {
        var sb = new StringBuilder();
        char c;
        while ((c = (char)r.ReadUInt16()) != 0) sb.Append(c);
        return sb.ToString();
    }
}
