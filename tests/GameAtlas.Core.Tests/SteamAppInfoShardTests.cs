using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

/// <summary>#321: Steam's app cache in format 42, split into 256 shard files.</summary>
public class SteamAppInfoShardTests
{
    /// <summary>One format 42 shard: header, index, string table, data, laid out as Steam writes it.</summary>
    internal static byte[] Shard(int shardIndex, params (uint Id, string Name, string Type)[] apps)
    {
        var table = new List<string>();
        int Index(string s) { var i = table.IndexOf(s); if (i < 0) { table.Add(s); i = table.Count - 1; } return i; }
        using var data = new MemoryStream();
        using var index = new MemoryStream();
        var iw = new BinaryWriter(index);
        foreach (var (id, name, type) in apps)
        {
            using var body = new MemoryStream();
            var b = new BinaryWriter(body);
            b.Write(new byte[20]); // binary SHA-1
            b.Write((byte)0); b.Write(Index("appinfo"));
            b.Write((byte)2); b.Write(Index("appid")); b.Write((int)id);
            b.Write((byte)0); b.Write(Index("common"));
            b.Write((byte)1); b.Write(Index("name")); b.Write(Encoding.UTF8.GetBytes(name)); b.Write((byte)0);
            b.Write((byte)1); b.Write(Index("type")); b.Write(Encoding.UTF8.GetBytes(type)); b.Write((byte)0);
            b.Write((byte)8); b.Write((byte)8); b.Write((byte)8);
            b.Flush();
            var offset = (uint)data.Length;
            data.Write(body.ToArray());
            // The summary: change number, last updated, token, prerelease, sha1, type, parent, exfgls, 0 additional
            // content, three release states, inverse, empty countries string.
            var summary = new byte[4 + 4 + 8 + 1 + 20 + 4 + 4 + 1 + 4 + 4 + 4 + 4 + 1 + 1];
            iw.Write(id); iw.Write(offset); iw.Write((uint)body.Length); iw.Write((uint)summary.Length); iw.Write(summary);
        }
        iw.Flush();
        using var strings = new MemoryStream();
        foreach (var s in table) { strings.Write(Encoding.UTF8.GetBytes(s)); strings.WriteByte(0); }

        using var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(0x0756442Au); w.Write(1u); w.Write((uint)shardIndex); w.Write(256u); w.Write((uint)apps.Length);
        w.Write((uint)index.Length); w.Write((uint)table.Count); w.Write((uint)strings.Length); w.Write((uint)data.Length);
        w.Write(0u); w.Write(0u);
        w.Write(index.ToArray()); w.Write(strings.ToArray()); w.Write(data.ToArray());
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Writes the shard files for these apps under Steam\appcache\appinfo, each app in the shard Steam picks.</summary>
    internal static void WriteShards(string steamRoot, params (uint Id, string Name, string Type)[] apps)
    {
        var folder = Path.Combine(steamRoot, "appcache", "appinfo");
        Directory.CreateDirectory(folder);
        foreach (var group in apps.GroupBy(a => SteamAppInfo.ShardIndex(a.Id)))
            File.WriteAllBytes(Path.Combine(folder, $"appinfo_{group.Key:x2}.vdf"), Shard(group.Key, [.. group]));
    }

    [Fact]
    public void ShardIndexMatchesSteams()
    {
        // MurmurHash3 finalizer, low byte: worked out by hand for these ids.
        static int Expected(uint h) { h ^= h >> 16; h *= 0x85EBCA6B; h ^= h >> 13; h *= 0xC2B2AE35; h ^= h >> 16; return (int)(h & 0xFF); }
        foreach (var id in new uint[] { 0, 1, 70, 400, 620, 228980, 1245620 })
            Assert.Equal(Expected(id), SteamAppInfo.ShardIndex(id));
        Assert.Equal(0, SteamAppInfo.ShardIndex(0));
        Assert.Matches("^appinfo_[0-9a-f]{2}\\.vdf$", SteamAppInfo.ShardFile(620));
    }

    [Fact]
    public void ReadsOnlyTheWantedAppsFromAShard()
    {
        var bytes = Shard(7, (620, "Portal 2", "Game"), (228980, "Redist", "Tool"), (400, "Portal", "game"));
        var info = SteamAppInfo.Read(new MemoryStream(bytes), new HashSet<uint> { 620, 228980 });
        Assert.Equal(2, info.Count);
        Assert.Equal("Portal 2", info[620].Name);
        Assert.Equal("Tool", info[228980].Type);
        Assert.False(info.ContainsKey(400));
    }

    [Fact]
    public void ReadsFromTheShardFilesWhenSteamHasThem()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "Steam");
        WriteShards(root, (70, "Half-Life", "game"), (400, "Portal", "Game"), (620, "Portal 2", "game"));
        var info = SteamAppInfo.ReadFromSteam(root, new HashSet<uint> { 70, 620, 999 });
        Assert.Equal(["Half-Life", "Portal 2"], info.Values.Select(e => e.Name).Order());
    }

    [Fact]
    public void StillReadsTheOldSingleFile()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "Steam");
        Directory.CreateDirectory(Path.Combine(root, "appcache"));
        File.WriteAllBytes(Path.Combine(root, "appcache", "appinfo.vdf"), OwnedGamesTests.AppInfo(true, (620, "Portal 2", "game")));
        Assert.Equal("Portal 2", SteamAppInfo.ReadFromSteam(root, new HashSet<uint> { 620 })[620].Name);
    }

    [Fact]
    public void NoCacheAtAllIsNotFound()
    {
        using var t = new TempDir();
        Assert.Throws<FileNotFoundException>(() => SteamAppInfo.ReadFromSteam(Path.Combine(t.Path, "Steam"), new HashSet<uint> { 620 }));
    }

    [Fact]
    public void ABrokenEntryIsLeftOutAndTheRestStillCount()
    {
        var bytes = Shard(3, (620, "Portal 2", "game"), (400, "Portal", "game"));
        // Corrupt the first app's value type (right after its binary SHA-1 in the data section).
        var dataAt = 44 + BitConverter.ToInt32(bytes, 20) + BitConverter.ToInt32(bytes, 28);
        bytes[dataAt + 20] = 0x42;
        var info = SteamAppInfo.Read(new MemoryStream(bytes), new HashSet<uint> { 620, 400 });
        Assert.Equal(["Portal"], info.Values.Select(e => e.Name));
    }

    [Fact]
    public async Task SteamOwnedGamesWorkWithTheShardedCache()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "Steam");
        t.Write("Steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" {}");
        t.Write("Steam/config/loginusers.vdf", """
            "users" { "76561197960265729" { "AccountName" "gordon" "PersonaName" "Gordon" "MostRecent" "1" } }
            """);
        Directory.CreateDirectory(Path.Combine(root, "appcache", "librarycache", "70"));
        Directory.CreateDirectory(Path.Combine(root, "appcache", "librarycache", "620"));
        Directory.CreateDirectory(Path.Combine(root, "appcache", "librarycache", "228980"));
        WriteShards(root, (70, "Half-Life", "game"), (620, "Portal 2", "game"), (228980, "Redist", "Tool"));

        var owned = await new SteamOwnedSource(new SteamScanner(new FakeRegistry(), root)).ReadAsync();

        Assert.Equal(AccountState.Connected, owned.Account.State);
        Assert.Equal(["Half-Life", "Portal 2"], owned.Games.Select(g => g.Title).Order());
    }
}
