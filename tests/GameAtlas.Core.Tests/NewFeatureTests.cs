using System.Net;
using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Profile;
using GameAtlas.Core.Stores;
using GameAtlas.Core.Updates;
using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

public class SgdbStatusTests
{
    [Fact]
    public async Task ReportsARejectedKeyUntilTheKeyChanges()
    {
        var http = new FakeHttp { Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) };
        var client = new SteamGridDbClient(new HttpClient(http), () => "bad");
        Assert.Null(await client.GameBySteamAppIdAsync("620"));
        Assert.Equal(SgdbStatus.InvalidKey, client.LastStatus);
        Assert.Empty(await client.SearchAsync("x")); // backed off, still reported
        Assert.Equal(SgdbStatus.InvalidKey, client.LastStatus);
        Assert.Single(http.Requests);

        client.ResetBackoff();
        http.Respond = _ => FakeHttp.Json("""{"success":true,"data":[]}""");
        Assert.Empty(await client.SearchAsync("x"));
        Assert.Equal(SgdbStatus.Ok, client.LastStatus);

        Assert.Equal(SgdbStatus.NoKey, await Status(new SteamGridDbClient(new HttpClient(http), () => "")));
        static async Task<SgdbStatus> Status(SteamGridDbClient c) { await c.SearchAsync("x"); return c.LastStatus; }
    }
}

public class SteamAccountTests
{
    private const string LoginUsers = """
        "users"
        {
            "76561197960287930" { "AccountName" "gaben" "PersonaName" "Gabe" "MostRecent" "0" "Timestamp" "1700000000" }
            "76561198000000001" { "AccountName" "player" "PersonaName" "Player One" "MostRecent" "1" "Timestamp" "1600000000" }
        }
        """;

    [Fact]
    public void ParsesLoginUsersAndPicksTheMostRecent()
    {
        var users = SteamAccount.ParseLoginUsers(LoginUsers);
        Assert.Equal(2, users.Count);
        Assert.Equal("Player One", users.Single(u => u.MostRecent).PersonaName);
        Assert.Equal("22202", users[0].AccountId); // 76561197960287930 - 76561197960265728
    }

    [Fact]
    public void ResolvesAvatarAndPlaytime()
    {
        using var t = new TempDir();
        t.Write("Steam/config/loginusers.vdf", LoginUsers);
        var avatar = t.Write("Steam/config/avatarcache/76561198000000001.png", "png");
        t.Write("Steam/userdata/39734273/config/localconfig.vdf",
            "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"620\" { \"Playtime\" \"754\" } \"400\" { \"Playtime\" \"0\" } } } } } }");
        var root = Path.Combine(t.Path, "Steam");

        var user = SteamAccount.CurrentUser(root)!;
        Assert.Equal("player", user.AccountName);
        Assert.Equal(avatar, SteamAccount.AvatarPath(root, user));
        Assert.Equal(new Dictionary<string, int> { ["620"] = 754 }, SteamAccount.Playtimes(root, user));
        Assert.Equal("https://steamcommunity.com/profiles/76561198000000001?xml=1", SteamAccount.ProfileXmlUrl(user));
        Assert.Equal("https://avatars.example/full.jpg",
            SteamAccount.ParseAvatarFull("<profile><avatarFull><![CDATA[https://avatars.example/full.jpg]]></avatarFull></profile>"));
    }

    [Fact]
    public async Task ScannerAddsPlaytime()
    {
        using var t = new TempDir();
        t.Write("Steam/config/loginusers.vdf", LoginUsers);
        t.Write("Steam/userdata/39734273/config/localconfig.vdf",
            "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"620\" { \"Playtime\" \"90\" } } } } } }");
        t.Write("Steam/steamapps/appmanifest_620.acf", "\"AppState\" { \"appid\" \"620\" \"name\" \"Portal 2\" \"StateFlags\" \"4\" }");
        var games = await new SteamScanner(new FakeRegistry(), Path.Combine(t.Path, "Steam")).ScanAsync();
        Assert.Equal(90, games.Single().PlaytimeMinutes);
    }
}

internal sealed class ManualTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

public class ProfileTests
{
    [Fact]
    public async Task UsesTheWindowsPictureByDefaultAndCachesIt()
    {
        using var t = new TempDir();
        var picture = t.Write("AccountPictures/S-1-5-21-1/image448.png", "windows-picture");
        var reg = new FakeRegistry();
        reg.Keys[$@"{ProfileService.AccountPictureKey}\S-1-5-21-1"] = new() { ["Image448"] = picture };
        var service = new ProfileService(reg, new HttpClient(new FakeHttp()), Path.Combine(t.Path, "data"), "S-1-5-21-1", "Alex Doe",
            Path.Combine(t.Path, "NoSteam"));

        var info = await service.RefreshAsync(new ProfileSettings());

        Assert.Equal(ProfileSource.Windows, info.Source);
        Assert.Equal("windows-picture", File.ReadAllText(info.ImagePath!));
        Assert.Equal("AD", info.Initials);
        Assert.Equal(ProfileSource.Windows, service.Cached().Source); // offline, from the cache

        var candidates = service.Candidates(new ProfileSettings());
        Assert.Equal("Steam isn't installed.", candidates.Single(c => c.Source == ProfileSource.Steam).Reason);
        Assert.False(candidates.Single(c => c.Source == ProfileSource.Xbox).Available);
    }

    [Fact]
    public async Task UsesTheSteamAvatarOrACustomPictureWhenChosen()
    {
        using var t = new TempDir();
        t.Write("Steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" { }");
        t.Write("Steam/config/loginusers.vdf", "\"users\" { \"76561198000000001\" { \"PersonaName\" \"Player One\" \"MostRecent\" \"1\" } }");
        t.Write("Steam/config/avatarcache/76561198000000001.png", "steam-avatar");
        var custom = t.Write("me.png", "custom");
        var service = new ProfileService(new FakeRegistry(), new HttpClient(new FakeHttp()), Path.Combine(t.Path, "data"), null, "alex",
            Path.Combine(t.Path, "Steam"));

        var steam = await service.RefreshAsync(new ProfileSettings { Source = ProfileSource.Steam });
        Assert.Equal("Player One", steam.DisplayName);
        Assert.Equal("steam-avatar", File.ReadAllText(steam.ImagePath!));

        var mine = await service.RefreshAsync(new ProfileSettings { Source = ProfileSource.Custom, CustomImage = custom });
        Assert.Equal("custom", File.ReadAllText(mine.ImagePath!));

        // No Windows picture and the default order: falls back to Steam.
        Assert.Equal(ProfileSource.Steam, (await service.RefreshAsync(new ProfileSettings())).Source);
    }

    [Fact]
    public async Task FallsBackToInitialsWhenNothingIsAvailable()
    {
        using var t = new TempDir();
        var service = new ProfileService(new FakeRegistry(), new HttpClient(new FakeHttp()), t.Path, null, "sam", Path.Combine(t.Path, "x"));
        var info = await service.RefreshAsync(new ProfileSettings());
        Assert.Null(info.ImagePath);
        Assert.Equal("S", info.Initials);
    }
}

public class UpdatesTests
{
    [Fact]
    public void DetectsGpusAndHandhelds()
    {
        var reg = new FakeRegistry();
        reg.Keys[$@"{DeviceDetector.DisplayClassKey}\0000"] = new() { ["DriverDesc"] = "AMD Radeon(TM) Graphics", ["ProviderName"] = "Advanced Micro Devices, Inc.", ["DriverVersion"] = "32.0.12011.1036" };
        reg.Keys[$@"{DeviceDetector.DisplayClassKey}\0001"] = new() { ["DriverDesc"] = "Microsoft Basic Display Adapter", ["ProviderName"] = "Microsoft" };
        reg.Keys[$@"{DeviceDetector.DisplayClassKey}\Properties"] = new() { ["DriverDesc"] = "not a device" };
        reg.Keys[DeviceDetector.BiosKey] = new() { ["SystemManufacturer"] = "ASUSTeK COMPUTER INC.", ["SystemProductName"] = "ROG Ally RC71L_RC71L" };

        var device = DeviceDetector.Detect(reg);

        var gpu = Assert.Single(device.Gpus);
        Assert.Equal(GpuVendor.Amd, gpu.Vendor);
        Assert.Equal("32.0.12011.1036", gpu.DriverVersion);
        Assert.Equal("ROG Ally", device.HandheldName);
        Assert.Equal("Armoury Crate SE", DeviceDetector.OemTool(device)!.Name);
        Assert.Equal("AMD Software: Adrenalin Edition", DeviceDetector.GpuTool(gpu.Vendor)!.Name);

        Assert.Equal("Legion Go", Handhelds.Name("LENOVO", "83E1"));
        Assert.Equal("ROG Ally X", Handhelds.Name("ASUSTeK COMPUTER INC.", "ROG Ally X RC72LA"));
        Assert.Equal("MSI Claw", Handhelds.Name("Micro-Star International Co., Ltd.", "Claw A1M"));
        // #120: the ROG Xbox Allys, whose Armoury Crate and Library buttons open the drawers.
        Assert.Equal("ROG Xbox Ally X", Handhelds.Name("ASUSTeK COMPUTER INC.", "ROG Xbox Ally X RC73XA"));
        Assert.Equal("ROG Xbox Ally", Handhelds.Name("ASUSTeK COMPUTER INC.", "ROG Xbox Ally RC73YA"));
        Assert.True(Handhelds.IsXboxAlly(Handhelds.Name("ASUSTeK COMPUTER INC.", "RC73XA")));
        Assert.False(Handhelds.IsXboxAlly(Handhelds.Name("ASUSTeK COMPUTER INC.", "ROG Ally X RC72LA")));
        Assert.Equal(GpuVendor.Nvidia, DeviceDetector.Vendor("NVIDIA GeForce RTX 4060"));
        Assert.Equal(GpuVendor.Intel, DeviceDetector.Vendor("Intel(R) Arc(TM) Graphics"));
    }

    [Fact]
    public async Task MapsWindowsUpdateResultsFromAMockedAgent()
    {
        IWindowsUpdateAgent agent = new FakeAgent();
        var software = (await agent.SearchAsync(UpdateKind.Software)).Select(UpdateMapper.Map).ToList();
        var drivers = (await agent.SearchAsync(UpdateKind.Driver)).Select(UpdateMapper.Map).ToList();

        var cu = software[0];
        Assert.Equal("KB5046617", cu.Kb);
        Assert.True(cu.MayNeedRestart);
        Assert.False(cu.HandOffToSettings);
        Assert.Equal("620.5 MB", cu.SizeText);
        Assert.True(software[1].HandOffToSettings); // feature update
        Assert.Equal(UpdateKind.Driver, drivers[0].Kind);
        Assert.Equal("Display", drivers[0].DriverClass);

        Assert.Equal(UpdateOutcome.Succeeded, UpdateMapper.Outcome(2));
        Assert.Equal(UpdateOutcome.SucceededWithErrors, UpdateMapper.Outcome(3));
        Assert.Equal(UpdateOutcome.Failed, UpdateMapper.Outcome(4));
        Assert.Equal(UpdateOutcome.Aborted, UpdateMapper.Outcome(5));
        Assert.Equal("Installed", UpdateMapper.Describe(UpdateOutcome.Succeeded));
    }

    [Fact]
    public void ChecksOncePerDayOnlyWhenItWontGetInTheWay()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        Assert.True(UpdatePolicy.ShouldAutoCheck(null, now, foreground: true, batterySaver: false, gameRunning: false));
        Assert.False(UpdatePolicy.ShouldAutoCheck(now.AddHours(-2), now, true, false, false));
        Assert.True(UpdatePolicy.ShouldAutoCheck(now.AddDays(-1), now, true, false, false));
        Assert.False(UpdatePolicy.ShouldAutoCheck(null, now, foreground: false, false, false));
        Assert.False(UpdatePolicy.ShouldAutoCheck(null, now, true, batterySaver: true, false));
        Assert.False(UpdatePolicy.ShouldAutoCheck(null, now, true, false, gameRunning: true));

        Assert.False(UpdatePolicy.CanInstall(onBattery: true, 20, 1).Allowed);
        Assert.Equal((true, (string?)null), UpdatePolicy.CanInstall(onBattery: false, 10, 1));
        Assert.Contains("large download", UpdatePolicy.CanInstall(true, 80, 2L * 1024 * 1024 * 1024).Message);
        Assert.Equal("Restart required", UpdatePolicy.Status(3, restartPending: true));
        Assert.Equal("Up to date", UpdatePolicy.Status(0, false));
    }

    private sealed class FakeAgent : IWindowsUpdateAgent
    {
        public bool IsAvailable => true;
        public bool RebootRequired => false;

        public Task<IReadOnlyList<RawUpdate>> SearchAsync(UpdateKind kind, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RawUpdate>>(kind == UpdateKind.Software
                ? [
                    new RawUpdate { Title = "2026-12 Cumulative Update for Windows 11 (KB5046617)", KbArticleIds = ["5046617"], MaxDownloadSize = 650_643_456, RebootBehavior = 1 },
                    new RawUpdate { Title = "Feature update to Windows 11, version 25H2", Categories = ["Upgrades"], BrowseOnly = true },
                  ]
                : [new RawUpdate { Title = "Advanced Micro Devices, Inc. - Display - 32.0.12011.1036", Type = 2, DriverClass = "Display" }]);
    }
}

public class ShellTests
{
    [Fact]
    public void DrawersOpenOneAtATimeAndBGoesBackThenCloses()
    {
        var d = new GameAtlas.Core.Navigation.DrawerState();
        var changes = 0;
        d.Changed += () => changes++;
        Assert.False(d.Back());

        d.Toggle(GameAtlas.Core.Navigation.DrawerSide.Left);
        d.Push("power");
        Assert.Equal("power", d.Page);
        d.Toggle(GameAtlas.Core.Navigation.DrawerSide.Right); // opening the other closes this one
        Assert.Equal(GameAtlas.Core.Navigation.DrawerSide.Right, d.Open);
        Assert.Equal("root", d.Page);

        d.Push("artwork");
        Assert.True(d.Back());
        Assert.Equal("root", d.Page);
        Assert.True(d.IsOpen);
        Assert.True(d.Back());
        Assert.False(d.IsOpen);

        d.Toggle(GameAtlas.Core.Navigation.DrawerSide.Left);
        d.Toggle(GameAtlas.Core.Navigation.DrawerSide.Left); // same button closes
        Assert.False(d.IsOpen);
        Assert.Equal(8, changes);
    }

    [Fact]
    public void PowerMenuHidesHibernateWhenUnavailableAndWarnsDuringAGame()
    {
        var raw = new byte[80];
        raw[5] = 1; // S3
        var caps = PowerCapabilities.FromRaw(raw);
        Assert.True(caps.CanSleep);
        Assert.False(caps.CanHibernate);
        Assert.Equal([PowerAction.Restart, PowerAction.Sleep, PowerAction.DesktopMode], PowerMenu.Entries(caps, null).Select(e => e.Action));

        raw[5] = 0; raw[20] = 1; raw[6] = 1; raw[8] = 1; // modern standby + hibernate
        caps = PowerCapabilities.FromRaw(raw);
        var entries = PowerMenu.Entries(caps, "Hades");
        Assert.Equal([PowerAction.Restart, PowerAction.Sleep, PowerAction.Hibernate, PowerAction.DesktopMode], entries.Select(e => e.Action));
        Assert.True(entries[0].Confirm);
        Assert.Equal("Hades is running. Unsaved progress may be lost.", entries[0].Warning);
        Assert.NotNull(entries[2].Warning);
        Assert.Null(entries[1].Warning);
    }

    [Fact]
    public void FormatsTheVersion()
    {
        Assert.Equal("v0.4.0", GameAtlas.Core.Navigation.VersionLabel.Format(new Version(0, 4, 0, 0), GameAtlas.Core.Navigation.BuildKind.Store));
        Assert.Equal("v0.4.1 · test", GameAtlas.Core.Navigation.VersionLabel.Format(new Version(0, 4, 1, 0), GameAtlas.Core.Navigation.BuildKind.Test));
        Assert.Equal("v1.2.3.4 · dev", GameAtlas.Core.Navigation.VersionLabel.Format(new Version(1, 2, 3, 4), GameAtlas.Core.Navigation.BuildKind.Dev));
    }
}

public class SquareArtTests
{
    private static byte[] Png(int w, int h)
    {
        var b = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), h);
        return b;
    }

    private static byte[] Jpeg(int w, int h) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, // APP0 with a 2-byte body
        0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 0x03,
    ];

    [Fact]
    public void ReadsSizesFromHeaders()
    {
        Assert.Equal((600, 900), ImageSize.Read(new MemoryStream(Png(600, 900))));
        Assert.Equal((920, 430), ImageSize.Read(new MemoryStream(Jpeg(920, 430))));
        var gif = "GIF89a"u8.ToArray().Concat(new byte[] { 0x20, 0x00, 0x10, 0x00, 0, 0, 0, 0 }).ToArray();
        Assert.Equal((32, 16), ImageSize.Read(new MemoryStream(gif)));
        Assert.Null(ImageSize.Read(new MemoryStream("not an image at all"u8.ToArray())));
        Assert.True(ImageSize.IsSquare(1.05));
        Assert.False(ImageSize.IsSquare(600.0 / 900));
    }

    [Fact]
    public void TilesPreferTheSquareVersion()
    {
        var art = new GameArt(Cover: "portrait.jpg");
        Assert.Equal("portrait.jpg", art.Tile);
        Assert.Equal("square.png", art.With(ArtKind.Square, "square.png").Tile);
        Assert.Equal("mine.png", art.With(ArtKind.Square, "square.png").Overlay(new GameArt(Cover: "mine.png", Square: "mine.png")).Tile);
    }

    [Fact]
    public async Task FetchesASquareGridWhenTheCoverIsntSquare()
    {
        using var t = new TempDir();
        var fake = new FakeSgdb();
        var inner = fake.Http.Respond;
        fake.Http.Respond = r => r.RequestUri!.AbsolutePath == "/api/v2/grids/game/11"
            ? FakeHttp.Json("""{"success":true,"data":[{"id":7,"style":"white_logo","url":"https://cdn2.steamgriddb.com/grid/w.png","thumb":"t","width":512,"height":512},{"id":8,"style":"official","url":"https://cdn2.steamgriddb.com/grid/o.png","thumb":"t","width":512,"height":512}]}""")
            : inner(r);
        var http = new HttpClient(fake.Http);
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")),
            new ArtStore(Path.Combine(t.Path, "o.json"), Path.Combine(t.Path, "a.json")), () => new ArtworkSettings { SquareTiles = true }, pace: TimeSpan.Zero);
        var squareCover = t.Write("square.png", "");
        File.WriteAllBytes(squareCover, Png(512, 512));
        Game Steam(string id, string cover) => new()
        {
            Id = $"steam:{id}", Store = StoreId.Steam, StoreGameId = id, Title = "Portal 2", Launch = new UriLaunch("x:"),
            Art = new GameArt(cover, "h", "l"),
        };
        IReadOnlyList<Game> games = [Steam("620", @"C:\Steam\appcache\librarycache\620\library_600x900.jpg"), Steam("400", squareCover)];

        var result = await service.FetchMissingAsync(await service.ApplyKnownAsync(games, default), default);

        var portal = result!.Single(g => g.Id == "steam:620");
        Assert.Equal("png:https://cdn2.steamgriddb.com/grid/o.png", File.ReadAllText(portal.Art.Tile!)); // official style preferred
        Assert.EndsWith("library_600x900.jpg", portal.Art.Cover); // the portrait cover is kept
        Assert.Null(result!.Single(g => g.Id == "steam:400").Art.Square); // already square: nothing fetched
        Assert.DoesNotContain(fake.Http.Requests, r => r.RequestUri!.AbsolutePath.Contains("/400"));

        // Checked once: a later sync doesn't ask again.
        Assert.Null(await service.FetchMissingAsync(result, default));
    }

    [Fact]
    public async Task PickingACoverAlsoSetsTheTileAndResetClearsBoth()
    {
        using var t = new TempDir();
        var fake = new FakeSgdb();
        var http = new HttpClient(fake.Http);
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")),
            new ArtStore(Path.Combine(t.Path, "o.json"), Path.Combine(t.Path, "a.json")), () => new ArtworkSettings(), pace: TimeSpan.Zero);
        var game = new Game
        {
            Id = "epic:hk", Store = StoreId.Epic, StoreGameId = "hk", Title = "Hollow Knight", Launch = new UriLaunch("x:"),
            Art = new GameArt("cover", Square: "auto-square"),
        };
        var choices = await service.ChoicesAsync(game, SgdbCategory.PortraitGrid, null);
        var picked = await service.ApplyAsync(game, SgdbCategory.PortraitGrid, choices[0]);
        Assert.Equal(picked!.Art.Cover, picked.Art.Tile);
        Assert.False(await service.HasOverrideAsync(game.Id, ArtKind.Hero)); // #294: Reset shows only on the changed tab
        Assert.True(await service.HasOverrideAsync(game.Id, ArtKind.Cover));
        var reset = await service.ResetAsync(picked, ArtKind.Cover);
        Assert.Equal("auto-square", reset.Art.Tile);
        Assert.False(await service.HasOverrideAsync(game.Id, ArtKind.Cover));
    }
}

/// <summary>#287: posters on Home by default; square art only with the setting, after a sync that finishes.</summary>
public class SquareSettingTests
{
    private static (ArtworkService Service, FakeSgdb Fake, ArtworkSettings Settings) Create(TempDir t, Func<HttpRequestMessage, HttpResponseMessage?>? before = null)
    {
        var fake = new FakeSgdb();
        var inner = fake.Http.Respond;
        fake.Http.Respond = r =>
        {
            if (before?.Invoke(r) is { } early) return early;
            return r.RequestUri!.AbsolutePath == "/api/v2/grids/game/11"
                ? FakeHttp.Json("""{"success":true,"data":[{"id":8,"style":"official","url":"https://cdn2.steamgriddb.com/grid/o.png","thumb":"t","width":512,"height":512}]}""")
                : inner(r);
        };
        var http = new HttpClient(fake.Http);
        var settings = new ArtworkSettings();
        var service = new ArtworkService(new SteamGridDbClient(http, () => "k"), new ArtCache(http, Path.Combine(t.Path, "art")),
            new ArtStore(Path.Combine(t.Path, "o.json"), Path.Combine(t.Path, "a.json")), () => settings, pace: TimeSpan.Zero);
        return (service, fake, settings);
    }

    private static Game Portal() => new()
    {
        Id = "steam:620", Store = StoreId.Steam, StoreGameId = "620", Title = "Portal 2", Launch = new UriLaunch("x:"),
        Art = new GameArt(@"C:\Steam\appcache\librarycache\620\library_600x900.jpg", "h", "l"),
    };

    [Fact]
    public async Task ByDefaultASyncAsksForNoSquareArt()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);
        await service.FetchMissingAsync(await service.ApplyKnownAsync([Portal()], default), default);
        Assert.DoesNotContain(fake.Http.Requests, r => r.RequestUri!.AbsolutePath.Contains("/grids/"));
        Assert.False(ArtworkService.NeedsLookup(Portal(), null, DateTimeOffset.UtcNow, square: false));
    }

    [Fact]
    public async Task TheSquareSyncFindsEveryInstalledGameThenNeedsNoRequests()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);
        var games = await service.ApplyKnownAsync([Portal()], default);
        var seen = new List<SquareSyncProgress>();

        var result = await service.SquareSyncAsync(games, new SyncProgress(seen), default);

        Assert.Equal(SquareSyncOutcome.Complete, result.Outcome);
        Assert.Equal((1, 1), (result.Done, result.Total));
        Assert.NotNull(result.Games!.Single().Art.Square);
        Assert.EndsWith("library_600x900.jpg", result.Games!.Single().Art.Cover); // the poster stays the poster
        Assert.Contains(seen, p => p.Done == 1 && p.Total == 1);

        // Turned off and on again: everything is cached, nothing is asked.
        var before = fake.Http.Requests.Count;
        var again = await service.SquareSyncAsync(result.Games!, null, default);
        Assert.Equal(SquareSyncOutcome.Complete, again.Outcome);
        Assert.Equal(before, fake.Http.Requests.Count);
    }

    [Fact]
    public async Task OfflineStopsTheSyncAndSavesNothingForThatGame()
    {
        using var t = new TempDir();
        var (service, _, _) = Create(t, r => r.RequestUri!.AbsolutePath == "/api/v2/grids/game/11"
            ? throw new HttpRequestException("offline") : null);
        var games = await service.ApplyKnownAsync([Portal()], default);

        var result = await service.SquareSyncAsync(games, null, default);

        Assert.Equal(SquareSyncOutcome.Interrupted, result.Outcome);
        Assert.Equal(0, result.Done);
    }

    [Fact]
    public async Task CancellingEndsAsCancelled()
    {
        using var t = new TempDir();
        var (service, _, _) = Create(t);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = await service.SquareSyncAsync(await service.ApplyKnownAsync([Portal()], default), null, cts.Token);
        Assert.Equal(SquareSyncOutcome.Cancelled, result.Outcome);
    }

    [Fact]
    public async Task ANotInstalledGameIsNotPartOfTheSync()
    {
        using var t = new TempDir();
        var (service, fake, _) = Create(t);
        var game = Portal() with { Install = InstallState.NotInstalled };
        var result = await service.SquareSyncAsync([game], null, default);
        Assert.Equal((SquareSyncOutcome.Complete, 0, 0), (result.Outcome, result.Done, result.Total));
        Assert.Empty(fake.Http.Requests);
    }

    private sealed class SyncProgress(List<SquareSyncProgress> into) : IProgress<SquareSyncProgress>
    {
        public void Report(SquareSyncProgress value) => into.Add(value);
    }
}

public class DemoLibraryTests
{
    [Fact]
    public void Demo_library_has_ordered_steam_games_with_art()
    {
        var now = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
        var lib = GameAtlas.Core.Demo.DemoLibrary.Create(now);
        Assert.True(lib.Games.Count >= 6);
        // Two GOG games deliberately have no art (#34) or art that doesn't load (#109); every other demo game is a
        // Steam game with art.
        Assert.All(lib.Games.Where(g => g.Store != StoreId.Gog), g =>
        {
            Assert.Equal(StoreId.Steam, g.Store);
            Assert.StartsWith("https://", g.Art.Cover);
            Assert.NotNull(g.Art.Hero);
        });
        Assert.Equal(lib.Games.OrderByDescending(g => g.LastPlayed).Select(g => g.Id), lib.Games.Select(g => g.Id));
        Assert.Equal(lib.Games.Count, lib.Games.Select(g => g.Id).Distinct().Count());
    }
}

public class DemoStoreTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

    [Fact]
    public void Store_demo_has_no_test_tiles()
    {
        var lib = GameAtlas.Core.Demo.DemoLibrary.Create(Now, testTiles: false);
        Assert.DoesNotContain(lib.Games, g => g.Store == StoreId.Gog);
        Assert.All(lib.Games, g => Assert.StartsWith("https://", g.Art.Cover));
        Assert.True(GameAtlas.Core.Demo.DemoLibrary.Create(Now).Games.Count(g => g.Store == StoreId.Gog) == 2);
    }

    [Fact]
    public void Each_played_games_last_session_ends_when_it_was_last_played()
    {
        var games = GameAtlas.Core.Demo.DemoLibrary.Create(Now).Games;
        var sessions = GameAtlas.Core.Demo.DemoAnalytics.Create(games, Now).Sessions;
        foreach (var id in sessions.Select(s => s.GameId).Distinct())
        {
            var last = games.Single(g => g.Id == id).LastPlayed;
            Assert.Equal(last, sessions.Where(s => s.GameId == id).Max(s => s.End));
        }
    }
}

public class ReadabilityTests
{
    private static byte[] Solid(int w, int h, byte r, byte g, byte b)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < px.Length; i += 4) { px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255; }
        return px;
    }

    [Theory]
    [InlineData(4, 100, 0, 0, InstallState.Installed)]
    [InlineData(6, 100, 0, 0, InstallState.UpdateAvailable)]
    [InlineData(1026, 100, 62, 100, InstallState.Updating)]
    [InlineData(1026, 0, 40, 100, InstallState.Installing)]
    [InlineData(1542, 0, 1, 2, InstallState.Updating)] // paused, with the installed bit: an update
    [InlineData(2, 0, 0, 0, InstallState.NotInstalled)]
    public void Steam_state_flags_map_to_install_states(int flags, long lastUpdated, long done, long total, InstallState expected)
    {
        var (state, progress) = GameAtlas.Core.Stores.SteamScanner.ReadState(flags, lastUpdated, done, total);
        Assert.Equal(expected, state);
        if (total > 0) Assert.Equal(done / (double)total, progress);
    }

    [Fact]
    public void A_game_mid_update_is_still_listed_with_its_progress()
    {
        var m = GameAtlas.Core.Stores.SteamScanner.ParseAppManifest("""
            "AppState" { "appid" "620" "name" "Portal 2" "installdir" "Portal 2" "StateFlags" "1026"
              "LastUpdated" "1700000000" "BytesDownloaded" "310" "BytesToDownload" "500" }
            """)!;
        Assert.Equal(InstallState.Updating, m.State);
        Assert.Equal(0.62, m.Progress);
    }

    [Fact]
    public void Alpha_bounds_find_the_visible_part_of_a_logo()
    {
        const int w = 10, h = 10;
        var px = new byte[w * h * 4];
        for (var y = 2; y < 5; y++) for (var x = 1; x < 9; x++) px[(y * w + x) * 4 + 3] = 255;
        Assert.Equal((0.1, 0.2, 0.9, 0.5), Readability.AlphaBounds(px, w, h));
        Assert.Null(Readability.AlphaBounds(new byte[w * h * 4], w, h)); // empty
        var full = Enumerable.Repeat((byte)255, w * h * 4).ToArray();
        Assert.Null(Readability.AlphaBounds(full, w, h)); // nothing to trim
    }

    [Fact]
    public void Accent_colour_comes_from_the_saturated_pixels()
    {
        // Mostly grey with an orange quarter: the accent is orange, brightened.
        const int w = 8, h = 8;
        var px = Solid(w, h, 90, 90, 90);
        for (var i = 0; i < w * h * 4 / 4; i += 4) { px[i] = 30; px[i + 1] = 90; px[i + 2] = 200; }
        var c = Readability.AccentColor(px, w, h)!.Value;
        Assert.Equal(230, c.R);
        Assert.True(c.R > c.G && c.G > c.B);
        Assert.Null(Readability.AccentColor(Solid(4, 4, 120, 120, 120), 4, 4)); // grey: no accent
        Assert.Null(Readability.AccentColor(Solid(4, 4, 5, 5, 5), 4, 4)); // black: no accent
    }

    [Fact]
    public void Luminance_and_contrast_match_wcag()
    {
        Assert.Equal(1.0, Readability.Luminance(255, 255, 255), 3);
        Assert.Equal(0.0, Readability.Luminance(0, 0, 0), 3);
        Assert.Equal(21.0, Readability.Contrast(1, 0), 1);
    }

    [Fact]
    public void Mean_luminance_reads_only_the_region()
    {
        // Left half black, right half white.
        const int w = 40, h = 20;
        var px = Solid(w, h, 0, 0, 0);
        for (var y = 0; y < h; y++)
        for (var x = w / 2; x < w; x++)
        {
            var i = (y * w + x) * 4;
            px[i] = px[i + 1] = px[i + 2] = 255;
        }
        Assert.Equal(0.0, Readability.MeanLuminance(px, w, h, 0, 0, 0.5, 1), 3);
        Assert.Equal(1.0, Readability.MeanLuminance(px, w, h, 0.5, 0, 1, 1), 3);
        Assert.Equal(0.5, Readability.MeanLuminance(px, w, h), 2);
        Assert.Equal(0.0, Readability.MeanLuminance(px, 0, 0));
    }

    [Fact]
    public void Scrim_is_stronger_on_bright_art()
    {
        var dark = Readability.ScrimOpacity(Readability.MeanLuminance(Solid(8, 8, 20, 20, 30), 8, 8));
        var bright = Readability.ScrimOpacity(Readability.MeanLuminance(Solid(8, 8, 240, 140, 60), 8, 8)); // Hades orange
        Assert.Equal(Readability.MinScrim, dark, 2);
        Assert.Equal(Readability.MaxScrim, bright, 2);
        Assert.Equal(Readability.MaxScrim, Readability.ScrimOpacity(null));
    }

    [Fact]
    public void Strong_scrim_gives_aa_contrast_for_white_text_on_bright_art()
    {
        // White text over bright orange art darkened by the scrim's black at full strength.
        var art = Readability.Luminance(240, 140, 60);
        var scrim = Readability.ScrimOpacity(art);
        byte Dim(byte c) => (byte)Math.Round(c * (1 - scrim));
        var behind = Readability.Luminance(Dim(240), Dim(140), Dim(60));
        Assert.True(Readability.Contrast(1.0, behind) >= 4.5);
    }
}

public class LibrarySearchTests
{
    private static Game G(string title, int daysAgo = 10) => new()
    {
        Id = "steam:" + title, Store = StoreId.Steam, StoreGameId = title, Title = title,
        Launch = new UriLaunch("steam://x"), LastPlayed = DateTimeOffset.UnixEpoch.AddDays(1000 - daysAgo),
    };

    private static readonly Game[] Games =
    [
        G("Hollow Knight"), G("Hades", 1), G("Resident Evil 4"), G("Pokémon Legends"), G("Half-Life 2", 3),
        G("Hades II", 5), G("Celeste"),
    ];

    private static string[] Titles(string q) => LibrarySearch.Find(Games, q).Select(g => g.Title).ToArray();

    [Fact]
    public void Empty_query_finds_nothing() => Assert.Empty(Titles("  "));

    [Fact]
    public void Title_start_beats_word_start_beats_anywhere()
    {
        // "ha": Hades and Hades II start with it (Hades played more recently), Half-Life 2 too; none merely contain it.
        Assert.Equal(["Hades", "Half-Life 2", "Hades II"], Titles("ha"));
        Assert.Equal("Hollow Knight", Titles("knight").Single());
        Assert.Equal("Celeste", Titles("lest").Single());
    }

    [Fact]
    public void Exact_title_comes_first() => Assert.Equal("Hades II", Titles("hades ii")[0]);

    [Fact]
    public void Ignores_case_accents_and_punctuation()
    {
        Assert.Equal("Pokémon Legends", Titles("POKEMON").Single());
        Assert.Equal("Hollow Knight", Titles("hollowknight").Single());
        Assert.Equal("Half-Life 2", Titles("half life").Single());
    }

    [Fact]
    public void Matches_initials() => Assert.Equal("Resident Evil 4", Titles("re4").Single());
}

public class LibraryGridTests
{
    private static Game G(string title, StoreId store, int? days = null, int? minutes = null, InstallState install = InstallState.Installed) => new()
    {
        Id = $"{store}:{title}", Store = store, StoreGameId = title, Title = title, Launch = new UriLaunch("x://"),
        LastPlayed = days is { } d ? DateTimeOffset.UnixEpoch.AddDays(1000 - d) : null, PlaytimeMinutes = minutes, Install = install,
    };

    private static readonly Game[] Games =
    [
        G("Zeta", StoreId.Steam, 1, 60), G("Alpha", StoreId.Gog, null, 600), G("Mid", StoreId.Steam, 5, null, InstallState.NotInstalled),
        G("Beta", StoreId.Xbox, 3, 30),
    ];

    [Fact]
    public void Filters_list_all_installed_and_each_store_with_counts()
    {
        var f = LibraryGrid.Filters(Games).Select(x => $"{x.Filter.Label} {x.Count}");
        Assert.Equal(["All 4", "Installed 3", "Steam 2", "Xbox 1", "GOG 1"], f);
    }

    [Fact]
    public void Sorts_by_recent_title_and_play_time()
    {
        string[] Titles(LibrarySort s) => LibraryGrid.Apply(Games, LibraryFilter.All, s).Select(g => g.Title).ToArray();
        Assert.Equal(["Zeta", "Beta", "Mid", "Alpha"], Titles(LibrarySort.RecentlyPlayed));
        Assert.Equal(["Alpha", "Beta", "Mid", "Zeta"], Titles(LibrarySort.Title));
        Assert.Equal(["Alpha", "Zeta", "Beta", "Mid"], Titles(LibrarySort.PlayTime));
    }

    [Fact]
    public void Installed_filter_hides_games_not_on_this_pc() =>
        Assert.DoesNotContain(LibraryGrid.Apply(Games, LibraryFilter.Installed, LibrarySort.Title), g => g.Title == "Mid");
}

/// <summary>#62: Favourite pins a game to the start of Home; Hide from Home leaves it out.</summary>
public class HomeRowTests
{
    private static Game G(string id, int daysAgo, bool installed = true) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"),
        LastPlayed = DateTimeOffset.UnixEpoch.AddDays(1000 - daysAgo),
        Install = installed ? InstallState.Installed : InstallState.NotInstalled,
    };

    [Fact]
    public void Favourites_lead_hidden_games_are_left_out_and_owned_only_games_stay_in_the_library()
    {
        IReadOnlyList<Game> games = [G("a", 1), G("b", 2), G("c", 3), G("d", 4), G("owned", 0, installed: false)];

        var row = GameAtlas.Core.Navigation.HomeRow.Pick(games, favourites: ["c", "owned", "gone"], hidden: ["b"], count: 16);

        Assert.Equal(["c", "a", "d"], row.Select(g => g.Id));
    }

    [Fact]
    public void Settings_keep_favourites_and_hidden_games_across_a_save()
    {
        var s = new GameAtlasSettings { Favourites = ["x"], HiddenFromHome = ["y"] };
        var json = System.Text.Json.JsonSerializer.Serialize(s, GameAtlas.Core.Services.GameAtlasJson.Default.GameAtlasSettings);
        var back = System.Text.Json.JsonSerializer.Deserialize(json, GameAtlas.Core.Services.GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.Equal(["x"], back.Favourites);
        Assert.Equal(["y"], back.HiddenFromHome);
    }
}

/// <summary>#331: Home layouts.</summary>
public class HomeLayoutTests
{
    private static Game G(string id, int? daysAgo, bool installed = true) => new()
    {
        Id = id, Store = StoreId.Steam, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"),
        LastPlayed = daysAgo is { } d ? DateTimeOffset.UnixEpoch.AddDays(1000 - d) : null,
        Install = installed ? InstallState.Installed : InstallState.NotInstalled,
    };

    [Fact]
    public void Wall_of_fame_puts_recently_played_first_then_the_rest_A_to_Z()
    {
        IReadOnlyList<Game> games = [G("zelda", null), G("old", 30), G("alpha", null), G("new", 1), G("hidden", 0), G("owned", 2, installed: false)];

        var wall = HomeRow.Wall(games, hidden: ["hidden"]);

        Assert.Equal(["new", "old", "alpha", "zelda"], wall.Select(g => g.Id));
    }

    [Fact]
    public void The_home_layout_is_top_shelf_by_default_and_kept_across_a_save()
    {
        Assert.Equal(HomeLayout.TopShelf, new GameAtlasSettings().HomeLayout);
        var s = new GameAtlasSettings { HomeLayout = HomeLayout.WallOfFame };
        var json = System.Text.Json.JsonSerializer.Serialize(s, GameAtlas.Core.Services.GameAtlasJson.Default.GameAtlasSettings);
        Assert.Contains("\"WallOfFame\"", json);
        var back = System.Text.Json.JsonSerializer.Deserialize(json, GameAtlas.Core.Services.GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.Equal(HomeLayout.WallOfFame, back.HomeLayout);
        var old = System.Text.Json.JsonSerializer.Deserialize("{}", GameAtlas.Core.Services.GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.Equal(HomeLayout.TopShelf, old.HomeLayout);
    }

    [Fact]
    public void The_wall_strip_shows_genre_and_play_time()
    {
        // #349: the same facts as Home's facts line: genre · play time (the store's logo follows; platforms as text).
        Assert.Equal("Action role-playing · 64 h played", GameAtlas.Core.Details.HomeFacts.WallLine("Action role-playing", 64 * 60 + 5));
        Assert.Equal("45 min played", GameAtlas.Core.Details.HomeFacts.WallLine(null, 45));
        Assert.Equal("Platform", GameAtlas.Core.Details.HomeFacts.WallLine("Platform", null));
        Assert.Equal("Not played yet", GameAtlas.Core.Details.HomeFacts.WallLine(null, null));
        Assert.Equal("Platform · 2 h played · SNES", GameAtlas.Core.Details.HomeFacts.WallLine("Platform", 130, "SNES"));
        Assert.Equal("14 h played", GameAtlas.Core.Details.HomeFacts.Played(14 * 60));
        Assert.Null(GameAtlas.Core.Details.HomeFacts.Played(0));
    }

    [Fact]
    public void Layout_names_follow_the_setting_and_name_no_console()
    {
        Assert.Equal(Enum.GetValues<HomeLayout>().Length, HomeRow.LayoutNames.Count);
        Assert.Equal("Wall of Fame", HomeRow.LayoutNames[(int)HomeLayout.WallOfFame]);
        foreach (var name in HomeRow.LayoutNames)
            Assert.DoesNotContain(["Xbox", "PlayStation", "Switch", "Steam", "Wii"], c => name.Contains(c, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>#303: the smoke drifts only when nothing keeps it still, and says what does.</summary>
public class SmokeDriftTests
{
    [Fact]
    public void Drifts_when_plugged_in_active_and_shown() =>
        Assert.Null(GameAtlas.Core.Models.SmokeDrift.PausedBecause(true, true, false, false, false, true, false));

    [Theory]
    [InlineData(false, true, false, false, false, true, false, "not shown")]
    [InlineData(true, false, false, false, false, true, false, "battery")]
    [InlineData(true, true, true, false, false, true, false, "Reduce motion")]
    [InlineData(true, true, false, true, false, true, false, "energy saver")]
    [InlineData(true, true, false, false, true, true, false, "animation effects")]
    [InlineData(true, true, false, false, false, false, false, "background")]
    [InlineData(true, true, false, false, false, true, true, "idle")]
    public void Says_why_it_is_still(bool shown, bool plugged, bool reduce, bool saver, bool animOff, bool active, bool idle, string why) =>
        Assert.Contains(why, GameAtlas.Core.Models.SmokeDrift.PausedBecause(shown, plugged, reduce, saver, animOff, active, idle));
}
