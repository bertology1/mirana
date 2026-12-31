using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace GameAtlas.Core.Analytics;

/// <summary>
/// Steam achievements without an API key (#76, #77): the player's public achievement page
/// (steamcommunity.com/profiles/&lt;id&gt;/stats/&lt;app&gt;/achievements?xml=1) and Steam's public global
/// percentages (rarity). A private profile gives nothing; Analytics then says so instead of guessing.
/// Results are saved per game and refetched at most every 12 hours.
/// </summary>
public sealed class SteamAchievements(HttpClient http, string folder)
{
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(12);

    /// <summary>True after a fetch found the profile's game details private.</summary>
    public bool ProfilePrivate { get; private set; }

    public static Uri PlayerUrl(string steamId64, string appId) =>
        new($"https://steamcommunity.com/profiles/{steamId64}/stats/{appId}/achievements/?xml=1&l=english");

    public static Uri GlobalUrl(string appId) =>
        new($"https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2/?gameid={appId}");

    /// <summary>Parses the community XML. Null when the page has no achievements (private, or a game without any).</summary>
    public static IReadOnlyList<Achievement>? ParsePlayerXml(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { return null; }
        var list = doc.Root?.Element("achievements")?.Elements("achievement").Select(a =>
        {
            var id = ((string?)a.Element("apiname"))?.Trim() ?? "";
            var name = ((string?)a.Element("name"))?.Trim() ?? id;
            var closed = (string?)a.Attribute("closed") == "1";
            DateTimeOffset? at = long.TryParse((string?)a.Element("unlockTimestamp"), out var ts) && ts > 0 ? DateTimeOffset.FromUnixTimeSeconds(ts) : null;
            return new Achievement(id, name, closed, closed ? at : null, Icon: closed ? Picture((string?)a.Element("iconClosed")) : null);
        }).Where(a => a.Id.Length > 0).ToList();
        return list is { Count: > 0 } ? list : null;
    }

    /// <summary>#453: an achievement's picture, only from Steam's own image servers.</summary>
    private static string? Picture(string? address) =>
        Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
        && (uri.Host.EndsWith(".steamstatic.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".akamaihd.net", StringComparison.OrdinalIgnoreCase))
            ? new UriBuilder(uri) { Scheme = "https", Port = -1 }.Uri.ToString() : null;

    /// <summary>Whether the XML says the profile is private (rather than the game having no achievements).</summary>
    public static bool IsPrivate(string xml) =>
        xml.Contains("<privacyState>private</privacyState>", StringComparison.OrdinalIgnoreCase)
        || xml.Contains("This profile is private", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses the global percentages: apiname → percent of players.</summary>
    public static IReadOnlyDictionary<string, double> ParseGlobal(string json)
    {
        var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("achievementpercentages", out var root) || !root.TryGetProperty("achievements", out var list)) return map;
            foreach (var a in list.EnumerateArray())
            {
                if (!a.TryGetProperty("name", out var n) || n.GetString() is not { } name) continue;
                if (!a.TryGetProperty("percent", out var p)) continue;
                double? percent = p.ValueKind switch
                {
                    JsonValueKind.Number => p.GetDouble(),
                    JsonValueKind.String when double.TryParse(p.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
                    _ => null,
                };
                if (percent is { } v) map[name] = v;
            }
        }
        catch (JsonException) { }
        return map;
    }

    public static IReadOnlyList<Achievement> WithRarity(IReadOnlyList<Achievement> list, IReadOnlyDictionary<string, double> global) =>
        list.Select(a => global.TryGetValue(a.Id, out var p) ? a with { GlobalPercent = p } : a).ToList();

    private string PathFor(string gameId) => Path.Combine(folder, gameId.Replace(':', '_') + ".json");

    public GameAchievements? Cached(string gameId)
    {
        try
        {
            var p = PathFor(gameId);
            return File.Exists(p) ? JsonSerializer.Deserialize(File.ReadAllText(p), GameAtlas.Core.Services.CamelJson.Default.GameAchievements) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public IReadOnlyDictionary<string, GameAchievements> AllCached(IEnumerable<string> gameIds) =>
        gameIds.Select(Cached).OfType<GameAchievements>().ToDictionary(a => a.GameId);

    /// <summary>
    /// Fetches the games that are due, one at a time. Returns how many were updated. Stops early on a private profile.
    /// </summary>
    public async Task<int> RefreshAsync(string steamId64, IEnumerable<(string GameId, string AppId)> games, DateTimeOffset now, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var updated = 0;
        ProfilePrivate = false;
        foreach (var (gameId, appId) in games)
        {
            ct.ThrowIfCancellationRequested();
            if (Cached(gameId) is { } c && now - c.FetchedAt < Fresh) continue;
            if (await FetchAsync(steamId64, gameId, appId, now, ct: ct)) updated++;
            if (ProfilePrivate) break;
            await Task.Delay(400, ct); // gentle on Steam
        }
        return updated;
    }

    /// <summary>One game's, unless what's kept is fresh and from after <paramref name="since"/> (its last session, #459). True when they were fetched.</summary>
    public async Task<bool> FetchAsync(string steamId64, string gameId, string appId, DateTimeOffset now, DateTimeOffset since = default, CancellationToken ct = default)
    {
        if (Cached(gameId) is { } c && now - c.FetchedAt < Fresh && c.FetchedAt >= since) return false;
        try
        {
            var xml = await http.GetStringAsync(PlayerUrl(steamId64, appId), ct);
            if (IsPrivate(xml)) { ProfilePrivate = true; return false; }
            var list = ParsePlayerXml(xml) ?? [];
            if (list.Count > 0)
            {
                try { list = WithRarity(list, ParseGlobal(await http.GetStringAsync(GlobalUrl(appId), ct))); }
                catch (HttpRequestException) { }
            }
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(PathFor(gameId), JsonSerializer.Serialize(new GameAchievements(gameId, list, now), GameAtlas.Core.Services.CamelJson.Default.GameAchievements), ct);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException && !ct.IsCancellationRequested) { return false; }
    }
}
