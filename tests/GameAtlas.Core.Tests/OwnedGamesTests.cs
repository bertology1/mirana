using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using GameAtlas.Core.Stores;
using Microsoft.Data.Sqlite;

namespace GameAtlas.Core.Tests;

public class OwnedGamesTests
{
    /// <summary>Writes a minimal appinfo.vdf in format 28 (string keys) or 29 (string table).</summary>
    internal static byte[] AppInfo(bool v29, params (uint Id, string Name, string Type)[] apps)
    {
        var table = new List<string>();
        int Index(string s) { var i = table.IndexOf(s); if (i < 0) { table.Add(s); i = table.Count - 1; } return i; }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        void CStr(string s) { w.Write(Encoding.UTF8.GetBytes(s)); w.Write((byte)0); }
        void Key(BinaryWriter bw, string k) { if (v29) bw.Write(Index(k)); else { bw.Write(Encoding.UTF8.GetBytes(k)); bw.Write((byte)0); } }

        w.Write(v29 ? 0x07564429u : 0x07564428u);
        w.Write(1u);
        long tablePos = 0;
        if (v29) { tablePos = ms.Position; w.Write(0L); }
        foreach (var (id, name, type) in apps)
        {
            using var body = new MemoryStream();
            using var b = new BinaryWriter(body);
            b.Write(new byte[4 + 4 + 8 + 20 + 4 + 20]);
            b.Write((byte)0); Key(b, "appinfo");
            b.Write((byte)2); Key(b, "appid"); b.Write((int)id);
            b.Write((byte)0); Key(b, "common");
            b.Write((byte)1); Key(b, "name"); b.Write(Encoding.UTF8.GetBytes(name)); b.Write((byte)0);
            b.Write((byte)1); Key(b, "type"); b.Write(Encoding.UTF8.GetBytes(type)); b.Write((byte)0);
            b.Write((byte)7); Key(b, "gameid"); b.Write((ulong)id);
            b.Write((byte)8); // end common
            b.Write((byte)8); // end appinfo
            b.Write((byte)8); // end root
            b.Flush();
            w.Write(id);
            w.Write((uint)body.Length);
            w.Write(body.ToArray());
        }
        w.Write(0u);
        if (v29)
        {
            var at = ms.Position;
            w.Write((uint)table.Count);
            foreach (var s in table) CStr(s);
            ms.Position = tablePos;
            w.Write(at);
        }
        w.Flush();
        return ms.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsOnlyTheWantedAppsFromAppInfo(bool v29)
    {
        var bytes = AppInfo(v29, (620, "Portal 2", "Game"), (228980, "Steamworks Common Redistributables", "Tool"), (400, "Portal", "game"));
        var info = SteamAppInfo.Read(new MemoryStream(bytes), new HashSet<uint> { 620, 228980 });
        Assert.Equal(2, info.Count);
        Assert.Equal("Portal 2", info[620].Name);
        Assert.Equal("Game", info[620].Type);
        Assert.Equal("Tool", info[228980].Type);
        Assert.False(info.ContainsKey(400));
    }

    [Fact]
    public void RejectsAnUnknownAppInfoFormat() =>
        Assert.Throws<InvalidDataException>(() => SteamAppInfo.Read(new MemoryStream(new byte[16]), new HashSet<uint>()));

    [Fact]
    public async Task SteamOwnedGamesComeFromTheLibraryCacheAndLocalConfigAndKeepOnlyGames()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "Steam");
        t.Write("Steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" {}");
        t.Write("Steam/config/loginusers.vdf", """
            "users" { "76561197960265729" { "AccountName" "gordon" "PersonaName" "Gordon" "MostRecent" "1" } }
            """);
        t.Write("Steam/userdata/1/config/localconfig.vdf", """
            "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" {
              "400" { "Playtime" "95" "LastPlayed" "1700000000" }
            } } } } }
            """);
        t.Touch("Steam/appcache/librarycache/620_library_600x900.jpg");
        Directory.CreateDirectory(Path.Combine(root, "appcache", "librarycache", "70"));
        Directory.CreateDirectory(Path.Combine(root, "appcache", "librarycache", "228980"));
        File.WriteAllBytes(Path.Combine(root, "appcache", "appinfo.vdf"),
            AppInfo(true, (70, "Half-Life", "game"), (400, "Portal", "Game"), (620, "Portal 2", "game"), (228980, "Redist", "Tool"), (999, "Not mine", "game")));

        var owned = await new SteamOwnedSource(new SteamScanner(new FakeRegistry(), root)).ReadAsync();

        Assert.Equal(AccountState.Connected, owned.Account.State);
        Assert.Equal("Gordon", owned.Account.Name);
        Assert.Equal(3, owned.Account.Owned);
        Assert.Equal(["Half-Life", "Portal", "Portal 2"], owned.Games.Select(g => g.Title).Order());
        var portal = owned.Games.Single(g => g.StoreGameId == "400");
        Assert.Equal(InstallState.NotInstalled, portal.Install);
        Assert.Equal(95, portal.PlaytimeMinutes);
        Assert.Equal(new UriLaunch("steam://install/400"), portal.Launch);
    }

    [Fact]
    public async Task SteamWithoutASignedInAccountSaysSo()
    {
        using var t = new TempDir();
        t.Write("Steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" {}");
        var owned = await new SteamOwnedSource(new SteamScanner(new FakeRegistry(), Path.Combine(t.Path, "Steam"))).ReadAsync();
        Assert.Equal(AccountState.NotSignedIn, owned.Account.State);
        Assert.Empty(owned.Games);
    }

    internal static string GalaxyDb(string path, bool withProperties = true)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        var sql = """
            CREATE TABLE LibraryReleases (releaseKey TEXT, userId INTEGER);
            CREATE TABLE GamePieceTypes (id INTEGER, type TEXT);
            CREATE TABLE GamePieces (releaseKey TEXT, gamePieceTypeId INTEGER, value TEXT);
            INSERT INTO GamePieceTypes VALUES (1, 'originalTitle'), (2, 'title'), (3, 'meta');
            INSERT INTO LibraryReleases VALUES ('gog_1207658924', 1), ('gog_2', 1), ('gog_3', 1), ('steam_620', 1);
            INSERT INTO GamePieces VALUES
              ('gog_1207658924', 1, '{"title":"The Witcher (original)"}'),
              ('gog_1207658924', 2, '{"title":"The Witcher: Enhanced Edition"}'),
              ('gog_2', 1, '{"title":"Some DLC"}'),
              ('gog_3', 1, '{"title":"Disco Elysium"}'),
              ('gog_3', 3, '{"x":1}'),
              ('steam_620', 2, '{"title":"Portal 2"}');
            """;
        if (withProperties)
            sql += """
                CREATE TABLE ReleaseProperties (releaseKey TEXT, isDlc INTEGER, isVisibleInLibrary INTEGER);
                INSERT INTO ReleaseProperties VALUES ('gog_1207658924', 0, 1), ('gog_2', 1, 1), ('gog_3', 0, 1);
                """;
        using var c = db.CreateCommand();
        c.CommandText = sql;
        c.ExecuteNonQuery();
        return path;
    }

    [Fact]
    public async Task GogOwnedGamesComeFromGalaxysDatabaseWithoutDlc()
    {
        using var t = new TempDir();
        var owned = await new GogOwnedSource(GalaxyDb(Path.Combine(t.Path, "galaxy-2.0.db"))).ReadAsync();
        Assert.Equal(AccountState.Connected, owned.Account.State);
        Assert.Equal(["Disco Elysium", "The Witcher: Enhanced Edition"], owned.Games.Select(g => g.Title));
        Assert.Equal("gog:1207658924", owned.Games[1].Id);
        Assert.Equal(new UriLaunch("goggalaxy://openGameView/1207658924"), owned.Games[1].Launch);
        Assert.All(owned.Games, g => Assert.Equal(InstallState.NotInstalled, g.Install));
    }

    [Fact]
    public async Task GogWithoutGalaxyOrWithAnEmptyLibrarySaysSo()
    {
        using var t = new TempDir();
        Assert.Equal(AccountState.AppNotInstalled, (await new GogOwnedSource(Path.Combine(t.Path, "none.db")).ReadAsync()).Account.State);

        var empty = Path.Combine(t.Path, "empty.db");
        using (var db = new SqliteConnection($"Data Source={empty};Pooling=False"))
        {
            db.Open();
            using var c = db.CreateCommand();
            c.CommandText = "CREATE TABLE LibraryReleases (releaseKey TEXT); CREATE TABLE GamePieces (releaseKey TEXT, gamePieceTypeId INTEGER, value TEXT); CREATE TABLE GamePieceTypes (id INTEGER, type TEXT);";
            c.ExecuteNonQuery();
        }
        Assert.Equal(AccountState.NotSignedIn, (await new GogOwnedSource(empty).ReadAsync()).Account.State);
    }

    [Theory]
    [InlineData("{\"title\":\"  Gwent \"}", "Gwent")]
    [InlineData("{\"title\":\"\"}", null)]
    [InlineData("not json", null)]
    [InlineData("[1]", null)]
    public void ParsesGalaxyTitles(string json, string? expected) => Assert.Equal(expected, GogOwnedSource.ParseTitle(json));

    private static Game G(string id, InstallState state = InstallState.Installed, int? minutes = null) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("x"), Install = state, PlaytimeMinutes = minutes,
    };

    [Fact]
    public void MergeKeepsInstalledCopiesAndAddsTheRest()
    {
        var merged = LibraryService.Merge(
            [G("steam:1"), G("steam:1"), G("steam:2")],
            [G("steam:2", InstallState.NotInstalled, 30), G("steam:3", InstallState.NotInstalled)]);
        Assert.Equal(["steam:1", "steam:2", "steam:3"], merged.Select(g => g.Id));
        Assert.Equal(InstallState.Installed, merged[1].Install);
        Assert.Equal(30, merged[1].PlaytimeMinutes);
        Assert.False(merged[2].IsInstalled);
    }

    [Fact]
    public void AccountsListEveryStoreWithEpicAndXboxComingLater()
    {
        var accounts = LibraryService.Accounts([new StoreAccount(StoreId.Gog, AccountState.Connected, Owned: 2), new StoreAccount(StoreId.Steam, AccountState.NotSignedIn)]);
        Assert.Equal([StoreId.Steam, StoreId.Epic, StoreId.Gog, StoreId.Xbox], accounts.Select(a => a.Store));
        Assert.Equal(AccountState.ComingLater, accounts[1].State);
        Assert.Equal(AccountState.ComingLater, accounts[3].State);
    }

    private sealed class FakeOwned(OwnedGames result) : IOwnedGamesSource
    {
        public StoreId Store => result.Account.Store;
        public int Reads { get; private set; }
        public Task<OwnedGames> ReadAsync(CancellationToken ct = default) { Reads++; return Task.FromResult(result); }
    }

    private sealed class FakeScanner(StoreId store, params Game[] games) : IStoreScanner
    {
        public StoreId Store => store;
        public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Game>>(games);
    }

    [Fact]
    public async Task SyncAddsOwnedGamesAndDropsThemWhenTurnedOff()
    {
        using var t = new TempDir();
        var source = new FakeOwned(new OwnedGames(new StoreAccount(StoreId.Steam, AccountState.Connected, "Gordon", 2),
            [G("steam:1", InstallState.NotInstalled), G("steam:2", InstallState.NotInstalled)]));
        var library = new LibraryService(Path.Combine(t.Path, "library.json"), [new FakeScanner(StoreId.Steam, G("steam:1"))], owned: [source]);
        var settings = new GameAtlasSettings();

        var synced = await library.SyncAsync(settings);
        Assert.Equal(2, synced.Games.Count);
        Assert.True(synced.Games.Single(g => g.Id == "steam:1").IsInstalled);
        Assert.Equal(AccountState.Connected, synced.Accounts.Single(a => a.Store == StoreId.Steam).State);

        settings.OwnedGames[StoreId.Steam] = false;
        synced = await library.SyncAsync(settings);
        Assert.Equal(["steam:1"], synced.Games.Select(g => g.Id));
        Assert.Equal(AccountState.Off, synced.Accounts.Single(a => a.Store == StoreId.Steam).State);
        Assert.Equal(1, source.Reads);

        // The cached library is used with no store available at all.
        var offline = await new LibraryService(Path.Combine(t.Path, "library.json"), []).LoadAsync();
        Assert.Single(offline.Games);
    }
}

public class OwnedGamesInTheLibraryTests
{
    [Fact]
    public void FiltersAndSortsHandleOwnedGamesWithNoArtInstallFolderOrPlayTime()
    {
        var games = GameAtlas.Core.Demo.DemoLibrary.Create(DateTimeOffset.UnixEpoch).Games;
        var bare = games.Single(g => g.Id == "gog:demo-no-art");
        Assert.True(bare.Art.IsEmpty);
        Assert.Null(bare.InstallDir);
        Assert.False(bare.IsInstalled);

        var filters = GameAtlas.Core.Navigation.LibraryGrid.Filters(games);
        Assert.Contains(filters, f => f.Filter.Store == StoreId.Gog && f.Count == 2);
        foreach (var sort in Enum.GetValues<GameAtlas.Core.Navigation.LibrarySort>())
        foreach (var (filter, count) in filters)
            Assert.Equal(count, GameAtlas.Core.Navigation.LibraryGrid.Apply(games, filter, sort).Count);
        Assert.Equal(games.Count(g => g.IsInstalled),
            filters.Single(f => f.Filter.Key == GameAtlas.Core.Navigation.LibraryFilter.Installed.Key).Count);
    }
}
