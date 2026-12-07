using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.LosslessScaling;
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
        Settings = new SettingsStore(Path.Combine(DataDir, "settings.json"));
        Lossless = new LosslessScalingService(Registries.Default);
        Details = new GameDetailsService(
            new RawgClient(http, ApiKeyVault.Rawg.EffectiveKey, ApiKeyVault.Rawg.ProxyUri()),
            Path.Combine(DataDir, "details"));
        Profile = new ProfileService(Registries.Default, http, DataDir, WindowsSid(), Environment.UserName);
        Device = new Lazy<DeviceInfo>(() => DeviceDetector.Detect(Registries.Default));
        Posters = new GameAtlas.Core.ForYou.PosterLookup(sgdb, Path.Combine(DataDir, "for-you-posters.json"));
        Analytics = new AnalyticsService(http, DataDir, Details) { CurrentSettings = () => CurrentSettings };
        Analytics.Platform = () => Device.Value.Gpus.FirstOrDefault()?.DriverVersion;
    }

    public string DataDir { get; }
    public LibraryService Library { get; }
    public SettingsStore Settings { get; }
    public ArtworkService Artwork { get; }
    public LosslessScalingService Lossless { get; }
    public GameDetailsService Details { get; }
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

    private string? _lsExe;
    private bool _lsChecked;

    /// <summary>LosslessScaling.exe, looked up once (call <see cref="RefreshLossless"/> after the path setting changes).</summary>
    public string? LosslessExe
    {
        get
        {
            if (!_lsChecked) { _lsExe = Lossless.FindExe(_settings.Lossless.ExePathOverride); _lsChecked = true; }
            return _lsExe;
        }
    }

    public void RefreshLossless() => _lsChecked = false;

    public bool IsLosslessEnabled(string gameId) =>
        LosslessExe is not null && _settings.Lossless.Games.TryGetValue(gameId, out var o) && o.Enabled;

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
