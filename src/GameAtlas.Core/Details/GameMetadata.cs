using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Details;

/// <summary>#356: what the Game Atlas metadata service knows about a game (from IGDB), as the app uses it.</summary>
public sealed record ServiceGame(string? Title, string? Synopsis, IReadOnlyList<string> Genres, string? Released, string? Developer);

/// <summary>
/// #356: asks the Game Atlas metadata service (our own Cloudflare Worker, which holds the IGDB keys) about one game. The
/// app never talks to IGDB or Twitch itself and holds no key: only the service's public address, set at build time.
/// Sends the Steam app id of a real Steam game, else the title; nothing about the player.
/// </summary>
public sealed partial class GameMetadataClient(HttpClient http, string? serviceUrl, string userAgent)
{
    private readonly string? _base = BaseUrl(serviceUrl);

    /// <summary>Off when the build has no service address: the lookups then fall back to Steam and Wikipedia.</summary>
    public bool Enabled => _base is not null;

    /// <summary>The service address as given at build time, or null when it's missing or not https.</summary>
    public static string? BaseUrl(string? url)
    {
        var u = (url ?? "").Trim().TrimEnd('/');
        return Uri.TryCreate(u, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps && parsed.Query.Length == 0 ? u : null;
    }

    /// <summary>
    /// The Steam app id to send for a game, or null: only a game Steam itself sells. A non-Steam shortcut sits in Steam
    /// too, but its id is Steam's shortcut number, not an app id, so it goes by name.
    /// </summary>
    public static string? SteamAppId(Game game) =>
        game.Store == StoreId.Steam && game.Shortcut is null && game.Other is null
        && game.StoreGameId is { Length: > 0 and < 12 } id && id.All(char.IsAsciiDigit) ? id : null;

    /// <summary>The query for a game, or null when it isn't one the service covers (Other platforms are not PC games).</summary>
    public static string? Query(Game game)
    {
        if (game.Other is not null) return null;
        if (SteamAppId(game) is { } app) return "steamAppId=" + app;
        var name = SynopsisText.SearchTitle(game.Title);
        return name.Length == 0 ? null : "name=" + Uri.EscapeDataString(name) + "&platform=pc";
    }

    /// <summary>(reached, game): reached is false when the service couldn't answer, so the game is tried again later.</summary>
    public async Task<(bool Reached, ServiceGame? Game)> GetAsync(Game game, CancellationToken ct)
    {
        if (_base is null || Query(game) is not { } query) return (false, null);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{_base}/v1/game?{query}");
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return (true, null);
            if (!response.IsSuccessStatusCode) return (false, null);
            return (true, Parse(await response.Content.ReadAsStringAsync(ct)));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return (false, null); }
    }

    /// <summary>The service's compact game, or null when the answer isn't one.</summary>
    public static ServiceGame? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) return null;
        string? S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
        var genres = r.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array
            ? g.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0).ToList()
            : [];
        return new ServiceGame(S("title"), S("synopsis"), genres, S("released"), S("developer"));
    }

    /// <summary>IGDB's genre names, shortened like Wikidata's for the facts line: "Role-playing (RPG)" → "Role-playing".</summary>
    public static string? Genre(IReadOnlyList<string> genres)
    {
        foreach (var g in genres)
        {
            var name = Parenthesised().Replace(g, "").Trim();
            if (SynopsisText.Genre(name) is { } short_) return short_;
        }
        return null;
    }

    [GeneratedRegex(@"\s*\([^)]*\)")]
    private static partial Regex Parenthesised();
}

/// <summary>#356: the short description on a game's Steam store page, as plain text.</summary>
public static partial class SteamDescription
{
    public static string Url(string appId) => $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic&l=english";

    /// <summary>The app's short_description from Steam's appdetails answer, decoded and trimmed to whole sentences.</summary>
    public static string? Parse(string json, string appId)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var app) || !app.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True
            || !app.TryGetProperty("data", out var data) || !data.TryGetProperty("short_description", out var d) || d.GetString() is not { } raw)
            return null;
        return Clean(raw);
    }

    /// <summary>#358: the whole short_description, as plain text, untrimmed.</summary>
    public static string? Whole(string json, string appId)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(appId, out var app) && app.TryGetProperty("data", out var data)
            && data.TryGetProperty("short_description", out var d) && d.GetString() is { Length: > 0 } raw
            ? SynopsisText.Plain(WebUtility.HtmlDecode(Tags().Replace(raw, " ")))
            : null;
    }

    /// <summary>Tags out, entities decoded, whole sentences up to the usual length.</summary>
    public static string? Clean(string raw)
    {
        var text = WebUtility.HtmlDecode(Tags().Replace(raw, " "));
        return SynopsisText.Trim(text);
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();
}
