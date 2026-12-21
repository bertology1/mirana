using GameAtlas.Core.Art;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Profile;
using GameAtlas.Core.Services;
using GameAtlas.Core.Updates;
using Windows.Storage;

namespace GameAtlas.App.Services;

public sealed class AppServices
{
    private GameAtlasSettings _settings = new();

    public AppServices()
    {
        DataDir = DataDirectory();
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"GameAtlas/{SystemIntegration.Version}");

        var sgdb = new SteamGridDbClient(http, ApiKeyVault.SteamGridDb.EffectiveKey, ApiKeyVault.SteamGridDb.ProxyUri());
        Artwork = new ArtworkService(
            sgdb,
            ArtFiles.Cache = new ArtCache(http, Path.Combine(DataDir, "art")),
            new ArtStore(Path.Combine(DataDir, "art-overrides.json"), Path.Combine(DataDir, "art-auto.json")),
            () => _settings.Artwork,
            // #64: installed games only, one at a time, about one request a second, saved game by game. (Whole
            // libraries looked up at full speed used up the shared key, so lookups were paused until this.)
            autoLookups: true);
        Library = new LibraryService(Path.Combine(DataDir, "library.json"), LibraryService.DefaultScanners(Registries.Default), Artwork,
            LibraryService.DefaultOwnedSources(Registries.Default));
        Settings = new SettingsStore(Path.Combine(DataDir, "settings.json")) { Log = m => CrashLog.Note("Settings", m) };
        Profile = new ProfileService(Registries.Default, http, DataDir, WindowsSid(), Environment.UserName);
        Device = new Lazy<DeviceInfo>(() => DeviceDetector.Detect(Registries.Default));
        Posters = new GameAtlas.Core.ForYou.PosterLookup(sgdb, Path.Combine(DataDir, "for-you-posters.json"));
        Analytics = new AnalyticsService(http, DataDir) { CurrentSettings = () => CurrentSettings };
        Analytics.Platform = () => Device.Value.Gpus.FirstOrDefault()?.DriverVersion;
        // #332: Wikimedia asks for a contactable User-Agent; the project's public support page, never anything about the player.
        var agent = $"GameAtlas/{SystemIntegration.Version} (https://github.com/bertology1/mirana/issues)";
        // #356: the Game Atlas metadata service (IGDB) by its public address only; the IGDB keys stay on the service.
        var metadata = new GameAtlas.Core.Details.GameMetadataClient(http, BuildSecrets.MetadataServiceUrl, agent);
        Synopses = new GameAtlas.Core.Details.SynopsisService(http, Path.Combine(DataDir, "synopses.json"), agent, metadata) { Log = m => CrashLog.Note("Synopsis", m) };
        AiArtwork.Init(DataDir); // #336
        AiArtwork.Log = m => CrashLog.Note("AI artwork", m);
        LosslessService.Note = CrashLog.Note;
        LosslessService.Error = CrashLog.Write;
        Lossless = new LosslessService(DataDir);
    }

    /// <summary>Lossless Scaling, for frame generation (#122–#129). Sold separately; nothing of it ships with Game Atlas.</summary>
    public LosslessService Lossless { get; }

    /// <summary>#332: short plot synopses from Wikipedia, looked up once per game.</summary>
    public GameAtlas.Core.Details.SynopsisService Synopses { get; }

    public string DataDir { get; }
    public LibraryService Library { get; }
    public SettingsStore Settings { get; }
    public ArtworkService Artwork { get; }
    public ProfileService Profile { get; }
    public Lazy<DeviceInfo> Device { get; }
    public AnalyticsService Analytics { get; }
    /// <summary>Portrait posters for For You's catalogue games, from SteamGridDB.</summary>
    public GameAtlas.Core.ForYou.PosterLookup Posters { get; }
    public IWindowsUpdateAgent WindowsUpdate { get; } = new WindowsUpdateAgent();
    public SoundService Sounds { get; } = new();

    /// <summary>The settings in effect; MainWindow keeps this current.</summary>
    public GameAtlasSettings CurrentSettings
    {
        get => _settings;
        set
        {
            _settings = value;
            Sounds.Configure(value.Sounds);
        }
    }

    private static string? WindowsSid()
    {
        try { return System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value; }
        catch (Exception) { return null; }
    }

    /// <summary>The package's LocalFolder when installed as MSIX, %LOCALAPPDATA%\GameAtlas otherwise.</summary>
    private static string DataDirectory()
    {
        try
        {
            return ApplicationData.Current.LocalFolder.Path;
        }
        catch (InvalidOperationException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameAtlas");
        }
    }
}
