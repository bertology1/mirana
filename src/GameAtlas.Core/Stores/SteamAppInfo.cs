using System.Text;

namespace GameAtlas.Core.Stores;

/// <summary>
/// An app in Steam's appinfo cache: its name and type ("game", "tool", "dlc", ...), and for the install screen (#281)
/// its folder name under steamapps\common and the download and disk sizes of its Windows depots, when Steam lists them.
/// </summary>
public sealed record SteamAppInfoEntry(uint AppId, string Name, string Type, string? InstallDir = null, long? DownloadBytes = null, long? DiskBytes = null);

/// <summary>
/// Reads names and types from Steam's binary app cache (appcache\appinfo.vdf, formats 27 to 29), only for the apps
/// asked for; every other entry is skipped by its size.
/// </summary>
public static class SteamAppInfo
{
    private const uint V27 = 0x07564427, V28 = 0x07564428, V29 = 0x07564429;

    public static IReadOnlyDictionary<uint, SteamAppInfoEntry> Read(Stream stream, IReadOnlySet<uint> wanted)
    {
        var result = new Dictionary<uint, SteamAppInfoEntry>();
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var magic = r.ReadUInt32();
        if (magic is not (V27 or V28 or V29)) throw new InvalidDataException("Unknown appinfo.vdf format");
        r.ReadUInt32(); // universe
        string[]? strings = null;
        if (magic == V29)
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
            if (!wanted.Contains(appId))
            {
                stream.Position = end;
                continue;
            }
            // infoState, lastUpdated, picsToken, sha1 (text), changeNumber, then sha1 (binary) from format 28.
            stream.Position += 4 + 4 + 8 + 20 + 4 + (magic == V27 ? 0 : 20);
            var root = ReadMap(r, strings);
            var common = (root.GetValueOrDefault("appinfo") as Dictionary<string, object>)?.GetValueOrDefault("common") as Dictionary<string, object>
                ?? root.GetValueOrDefault("common") as Dictionary<string, object>;
            if (common?.GetValueOrDefault("name") is string name)
            {
                var appinfo = root.GetValueOrDefault("appinfo") as Dictionary<string, object> ?? root;
                var config = appinfo.GetValueOrDefault("config") as Dictionary<string, object>;
                var (download, disk) = Sizes(appinfo.GetValueOrDefault("depots") as Dictionary<string, object>);
                result[appId] = new SteamAppInfoEntry(appId, name, common.GetValueOrDefault("type") as string ?? "",
                    config?.GetValueOrDefault("installdir") as string, download, disk);
            }
            stream.Position = end;
        }
        return result;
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
