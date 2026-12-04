using GameAtlas.Core.Art;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Services;
using Windows.Storage;

namespace GameAtlas.App.Services;

public sealed class AppServices
{
    private GameAtlasSettings _settings = new();

    public AppServices()
    {
        var dataDir = DataDirectory();
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"GameAtlas/{SystemIntegration.Version}");

        var sgdb = new SteamGridDbClient(http, ApiKeyVault.EffectiveKey, ApiKeyVault.ProxyUri());
        Artwork = new ArtworkService(
            sgdb,
            new ArtCache(http, Path.Combine(dataDir, "art")),
            new ArtStore(Path.Combine(dataDir, "art-overrides.json"), Path.Combine(dataDir, "art-auto.json")),
            () => _settings.Artwork);
        Library = new LibraryService(Path.Combine(dataDir, "library.json"), LibraryService.DefaultScanners(Registries.Default), Artwork);
        Settings = new SettingsStore(Path.Combine(dataDir, "settings.json"));
        Lossless = new LosslessScalingService(Registries.Default);
    }

    public LibraryService Library { get; }
    public SettingsStore Settings { get; }
    public ArtworkService Artwork { get; }
    public LosslessScalingService Lossless { get; }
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
