using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

public sealed class EpicScanner(string? manifestDirOverride = null) : IStoreScanner
{
    public StoreId Store => StoreId.Epic;

    public static string DefaultManifestDir =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");

    public sealed class EpicManifest
    {
        public string? DisplayName { get; set; }
        public string? AppName { get; set; }
        public string? CatalogNamespace { get; set; }
        public string? CatalogItemId { get; set; }
        public string? InstallLocation { get; set; }
        /// <summary>The game's exe, relative to InstallLocation (#127).</summary>
        public string? LaunchExecutable { get; set; }
        public string? MainGameAppName { get; set; }
        public List<string>? AppCategories { get; set; }
        [JsonPropertyName("bIsIncompleteInstall")] public bool IsIncompleteInstall { get; set; }
    }

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.Run(() => Scan(ct), ct);

    private IReadOnlyList<Game> Scan(CancellationToken ct)
    {
        var dir = manifestDirOverride ?? DefaultManifestDir;
        if (!Directory.Exists(dir)) throw new StoreNotInstalledException(Store);
        var games = new List<Game>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.item"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var m = JsonSerializer.Deserialize(File.ReadAllText(file), Services.GameAtlasJson.Default.EpicManifest);
                if (m is not null && ToGame(m) is { } g) games.Add(g);
            }
            catch (Exception e) when (e is IOException or JsonException) { /* skip broken manifest */ }
        }
        return games;
    }

    /// <summary>Returns null for DLC and incomplete installs; Epic "applications" are returned as apps (#73).</summary>
    public static Game? ToGame(EpicManifest m)
    {
        if (string.IsNullOrEmpty(m.AppName) || string.IsNullOrEmpty(m.DisplayName) || m.IsIncompleteInstall) return null;
        if (!string.IsNullOrEmpty(m.MainGameAppName) && m.MainGameAppName != m.AppName) return null; // DLC
        var kind = GameKind.Game;
        if (m.AppCategories is { Count: > 0 } cats && !cats.Contains("games"))
        {
            if (!cats.Contains("applications")) return null;
            kind = GameKind.App;
        }
        var key = Uri.EscapeDataString($"{m.CatalogNamespace}:{m.CatalogItemId}:{m.AppName}");
        return new Game
        {
            Id = $"epic:{m.AppName}",
            Store = StoreId.Epic,
            StoreGameId = m.AppName,
            Title = m.DisplayName,
            InstallDir = m.InstallLocation,
            Launch = new UriLaunch($"com.epicgames.launcher://apps/{key}?action=launch&silent=true"),
            Kind = kind,
        };
    }
}
