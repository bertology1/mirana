using GameAtlas.Core.Art;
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

        // #332: Wikimedia asks for a contactable User-Agent; the project's public support page, never anything about the player.
        var agent = $"GameAtlas/{SystemIntegration.Version} (https://github.com/bertology1/mirana/issues)";
        Synopses = new GameAtlas.Core.Details.SynopsisService(http, Path.Combine(DataDir, "synopses.json"), agent, WindowsLocale()) { Log = m => CrashLog.Note("Synopsis", m) };
        News = new GameAtlas.Core.Details.UpdateNews(http, Path.Combine(DataDir, "update-news.json"));
        Artwork = new ArtworkService(
            ArtFiles.Cache = new ArtCache(http, Path.Combine(DataDir, "art")),
            new ArtStore(Path.Combine(DataDir, "art-overrides.json"), Path.Combine(DataDir, "art-auto.json")),
            Synopses.Art); // #468: an Xbox game's poster and background from the Microsoft Store
        Library = new LibraryService(Path.Combine(DataDir, "library.json"), LibraryService.DefaultScanners(Registries.Default), Artwork,
            LibraryService.DefaultOwnedSources(Registries.Default));
        Settings = new SettingsStore(Path.Combine(DataDir, "settings.json")) { Log = m => CrashLog.Note("Settings", m) };
        Profile = new ProfileService(Registries.Default, http, DataDir, WindowsSid(), Environment.UserName);
        Device = new Lazy<DeviceInfo>(() => DeviceDetector.Detect(Registries.Default));
        Analytics = new AnalyticsService(http, DataDir) { CurrentSettings = () => CurrentSettings };
        Analytics.Platform = () => Device.Value.Gpus.FirstOrDefault()?.DriverVersion;
        Shop = new GameAtlas.Core.ForYou.Shop(http, Path.Combine(DataDir, "foryou"), SaleDates()) { Account = SteamAccountId, Country = HomeCountry, Online = IsOnline };
        AiArtwork.Init(DataDir); // #336
        AiArtwork.Log = m => CrashLog.Note("AI artwork", m);
    }


    /// <summary>#468: Windows' first language and the home region, as the stores are asked for them.</summary>
    private static GameAtlas.Core.Details.StoreLocale WindowsLocale()
    {
        try
        {
            var language = Windows.System.UserProfile.GlobalizationPreferences.Languages.FirstOrDefault() ?? "en-US";
            return GameAtlas.Core.Details.StoreLocale.From(System.Globalization.CultureInfo.GetCultureInfo(language),
                Windows.System.UserProfile.GlobalizationPreferences.HomeGeographicRegion);
        }
        catch (Exception) { return GameAtlas.Core.Details.StoreLocale.English; }
    }

    /// <summary>#468: each game's description, genre, year and developer (and an Xbox game's artwork), from its own store.</summary>
    public GameAtlas.Core.Details.SynopsisService Synopses { get; }

    /// <summary>#459: a Steam game's latest update.</summary>
    public GameAtlas.Core.Details.UpdateNews News { get; }

    /// <summary>#454: what Steam's store tells For You.</summary>
    public GameAtlas.Core.ForYou.Shop Shop { get; }

    /// <summary>The Steam account signed in last on this device; looked up again after a minute.</summary>
    private string? SteamAccountId()
    {
        if (DateTime.UtcNow - _accountAt < TimeSpan.FromMinutes(1)) return _account;
        try
        {
            var root = new GameAtlas.Core.Stores.SteamScanner(Registries.Default).FindSteamRoot();
            _account = root is null ? null : GameAtlas.Core.Stores.SteamAccount.CurrentUser(root)?.SteamId64;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _account = null; }
        _accountAt = DateTime.UtcNow;
        return _account;
    }
    private string? _account;
    private DateTime _accountAt;

    private static bool IsOnline()
    {
        try { return Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess; }
        catch (Exception) { return true; }
    }

    private static string? HomeCountry()
    {
        try { return GameAtlas.Core.ForYou.SteamShop.Country(Windows.System.UserProfile.GlobalizationPreferences.HomeGeographicRegion); }
        catch (Exception) { return null; }
    }

    private static string SaleDates()
    {
        try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "sales.json")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    public string DataDir { get; }
    public LibraryService Library { get; }
    public SettingsStore Settings { get; }
    public ArtworkService Artwork { get; }
    public ProfileService Profile { get; }
    public Lazy<DeviceInfo> Device { get; }
    public AnalyticsService Analytics { get; }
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
