using System.Net;
using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Profile;
using GameAtlas.Core.Stores;
using GameAtlas.Core.Updates;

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

public class RawgTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static FakeHttp Rawg() => new()
    {
        Respond = r => r.RequestUri!.AbsolutePath switch
        {
            "/api/games" => FakeHttp.Json(Fixture("rawg-search-hades.json")),
            "/api/games/274756" => FakeHttp.Json(Fixture("rawg-game-hades.json")),
            "/api/games/274755" => FakeHttp.Json("""{"id":274755,"name":"Hades II","genres":[]}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        },
    };

    private static Game G(string title, string id = "epic:hades") => new()
    {
        Id = id, Store = StoreId.Epic, StoreGameId = "x", Title = title, Launch = new UriLaunch("x:"),
    };

    [Fact]
    public void MatchingPrefersAnExactPcTitle()
    {
        IReadOnlyList<RawgGame> results =
        [
            new(1, "Hades II", null, true, null), new(2, "Hades", null, false, null), new(3, "Hades", null, true, 93),
        ];
        Assert.Equal(3, GameDetailsService.Best("Hades™", results)!.Id);
        Assert.Equal(2, GameDetailsService.Best("Hades", [results[1]])!.Id);
        Assert.Null(GameDetailsService.Best("Celeste", results));
        Assert.Equal("The Witcher 3: Wild Hunt", GameDetailsService.CleanTitle("The Witcher® 3: Wild Hunt - Game of the Year Edition"));
    }

    [Fact]
    public async Task ParsesSearchAndDetailsAndSendsTheKeyAsAQueryParameter()
    {
        var http = Rawg();
        var client = new RawgClient(new HttpClient(http), () => "k1");
        var results = await client.SearchAsync("Hades");
        Assert.Equal([274755, 274756, 1], results.Select(r => r.Id));
        Assert.True(results[1].OnPc);
        Assert.False(results[2].OnPc);
        Assert.Contains("key=k1", http.Requests[0].RequestUri!.Query);
        Assert.Contains("search_precise=true", http.Requests[0].RequestUri!.Query);

        var d = (await client.DetailsAsync(274756))!;
        Assert.Equal(["Action", "RPG"], d.Genres);
        Assert.Equal(2020, d.ReleaseYear);
        Assert.Equal(93, d.Metacritic);
        Assert.Equal(["Supergiant Games"], d.Developers);
        Assert.StartsWith("Defy the god", d.Description);
    }

    [Fact]
    public async Task CachesDetailsWorksOfflineAndRefreshesAfterTheTtl()
    {
        using var t = new TempDir();
        var http = Rawg();
        var time = new ManualTime();
        var service = new GameDetailsService(new RawgClient(new HttpClient(http), () => "k", time: time), t.Path, time);

        await service.RefreshAsync([G("Hades")]);
        Assert.Equal("Hades", (await service.GetCachedAsync("epic:hades"))!.Name);

        // A new instance (restart) while offline: the cache is used and nothing is requested.
        var requests = http.Requests.Count;
        http.Respond = _ => throw new HttpRequestException("offline");
        var restarted = new GameDetailsService(new RawgClient(new HttpClient(http), () => "k", time: time), t.Path, time);
        await restarted.RefreshAsync([G("Hades")]);
        Assert.Equal(requests, http.Requests.Count);
        Assert.Equal(93, (await restarted.GetCachedAsync("epic:hades"))!.Metacritic);

        time.Now += GameDetailsService.Ttl + TimeSpan.FromDays(1);
        await restarted.RefreshAsync([G("Hades")]);
        Assert.Equal(requests + 1, http.Requests.Count); // tried again, failed quietly
        Assert.NotNull(await restarted.GetCachedAsync("epic:hades")); // old details kept
    }

    [Fact]
    public async Task RemembersNoMatchAndTheUsersFix()
    {
        using var t = new TempDir();
        var http = Rawg();
        var service = new GameDetailsService(new RawgClient(new HttpClient(http), () => "k"), t.Path);

        await service.RefreshAsync([G("Totally Unknown Game", "epic:unknown")]);
        Assert.False((await service.GetCachedAsync("epic:unknown"))!.Found);

        var fixedDetails = await service.ChooseAsync("epic:unknown", 274755);
        Assert.Equal("Hades II", fixedDetails!.Name);

        var restarted = new GameDetailsService(new RawgClient(new HttpClient(http), () => "k"), t.Path);
        Assert.Equal("Hades II", (await restarted.GetCachedAsync("epic:unknown"))!.Name);
    }

    [Fact]
    public async Task DoesNothingWithoutAKey()
    {
        using var t = new TempDir();
        var http = Rawg();
        await new GameDetailsService(new RawgClient(new HttpClient(http), () => null), t.Path).RefreshAsync([G("Hades")]);
        Assert.Empty(http.Requests);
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
