using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

public sealed record SgdbGame(int Id, string Name);

public sealed record SgdbImage
{
    public int Id { get; init; }
    public string Url { get; init; } = "";
    public string Thumb { get; init; } = "";
    public string? Style { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public bool Nsfw { get; init; }
    public bool Humor { get; init; }
    public bool Epilepsy { get; init; }
    public int Score { get; init; }
}

/// <summary>Why the last request returned nothing, so the UI can say what to fix.</summary>
public enum SgdbStatus { Ok, NoKey, InvalidKey, RateLimited, Offline, Failed }

/// <summary>Which SteamGridDB collection to browse. Square and portrait grids both become the game's cover.</summary>
public enum SgdbCategory { SquareGrid, PortraitGrid, Hero, Logo, Icon }

public static class SgdbCategories
{
    public static ArtKind Kind(this SgdbCategory c) => c switch
    {
        SgdbCategory.Hero => ArtKind.Hero,
        SgdbCategory.Logo => ArtKind.Logo,
        SgdbCategory.Icon => ArtKind.Icon,
        _ => ArtKind.Cover,
    };

    public static string Label(this SgdbCategory c) => c switch
    {
        SgdbCategory.SquareGrid => "Grid (square)",
        SgdbCategory.PortraitGrid => "Grid (portrait)",
        SgdbCategory.Hero => "Hero",
        SgdbCategory.Logo => "Logo",
        _ => "Icon",
    };

    /// <summary>The style filters SteamGridDB offers for each collection.</summary>
    public static IReadOnlyList<string> Styles(this SgdbCategory c) => c switch
    {
        SgdbCategory.SquareGrid or SgdbCategory.PortraitGrid => ["alternate", "blurred", "white_logo", "material", "no_logo"],
        SgdbCategory.Hero => ["alternate", "blurred", "material"],
        SgdbCategory.Logo => ["official", "white", "black", "custom"],
        _ => ["official", "custom"],
    };
}

/// <summary>
/// Minimal SteamGridDB API v2 client. It talks either to steamgriddb.com with an API key, or to a
/// proxy that holds the key (then no key is needed here). It never logs requests or headers, and it
/// fails quietly: offline, rate-limited or without a key it returns nothing, and backs off after
/// errors so a sync doesn't hammer the service.
/// </summary>
public sealed class SteamGridDbClient
{
    public static readonly Uri DefaultBaseUri = new("https://www.steamgriddb.com/api/v2/");

    private readonly HttpClient _http;
    private readonly Func<string?> _apiKey;
    private readonly Uri _baseUri;
    private readonly bool _isProxy;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _concurrency = new(2, 2);
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;
    private SgdbStatus _blockedStatus = SgdbStatus.Ok;

    /// <summary>The outcome of the most recent request (or of the back-off that skipped it).</summary>
    public SgdbStatus LastStatus { get; private set; } = SgdbStatus.Ok;

    /// <summary>Call after the key changes, so a rejected key doesn't keep blocking a new one.</summary>
    public void ResetBackoff()
    {
        _blockedUntil = DateTimeOffset.MinValue;
        _blockedStatus = SgdbStatus.Ok;
        LastStatus = SgdbStatus.Ok;
    }

    /// <summary>
    /// Call when the device comes back online: drops an offline back-off so lookups can resume at once.
    /// A rate-limit or rejected-key back-off is kept.
    /// </summary>
    public void NetworkRestored()
    {
        if (_blockedStatus != SgdbStatus.Offline) return;
        _blockedUntil = DateTimeOffset.MinValue;
        _blockedStatus = SgdbStatus.Ok;
        if (LastStatus == SgdbStatus.Offline) LastStatus = SgdbStatus.Ok;
    }

    /// <param name="apiKey">Called for each request, so a key the user enters applies at once.</param>
    /// <param name="baseUri">The SteamGridDB API, or a proxy that adds the key itself.</param>
    public SteamGridDbClient(HttpClient http, Func<string?> apiKey, Uri? baseUri = null, TimeProvider? time = null)
    {
        _http = http;
        _apiKey = apiKey;
        _baseUri = baseUri ?? DefaultBaseUri;
        if (!_baseUri.AbsoluteUri.EndsWith('/')) _baseUri = new Uri(_baseUri.AbsoluteUri + "/");
        _isProxy = !string.Equals(_baseUri.Host, DefaultBaseUri.Host, StringComparison.OrdinalIgnoreCase);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>False when there is no key and no proxy, so nothing can be fetched.</summary>
    public bool IsAvailable => _isProxy || !string.IsNullOrWhiteSpace(_apiKey());

    public async Task<SgdbGame?> GameBySteamAppIdAsync(string appId, CancellationToken ct = default)
    {
        var data = await GetAsync($"games/steam/{Uri.EscapeDataString(appId)}", ct);
        return data is { ValueKind: JsonValueKind.Object } d ? ToGame(d) : null;
    }

    public async Task<IReadOnlyList<SgdbGame>> SearchAsync(string title, CancellationToken ct = default)
    {
        var data = await GetAsync($"search/autocomplete/{Uri.EscapeDataString(title)}", ct);
        return data is { ValueKind: JsonValueKind.Array } d
            ? d.EnumerateArray().Select(ToGame).OfType<SgdbGame>().ToList()
            : [];
    }

    public async Task<IReadOnlyList<SgdbImage>> ImagesAsync(int gameId, SgdbCategory category, string? style = null,
        bool hideFlagged = true, CancellationToken ct = default)
    {
        var path = category switch
        {
            SgdbCategory.Hero => "heroes",
            SgdbCategory.Logo => "logos",
            SgdbCategory.Icon => "icons",
            _ => "grids",
        };
        var query = new List<string>();
        if (category == SgdbCategory.SquareGrid) query.Add("dimensions=512x512,1024x1024");
        if (category == SgdbCategory.PortraitGrid) query.Add("dimensions=600x900,342x482,660x930");
        if (!string.IsNullOrEmpty(style)) query.Add("styles=" + Uri.EscapeDataString(style));
        var flag = hideFlagged ? "false" : "any";
        query.Add($"nsfw={flag}");
        query.Add($"humor={flag}");
        query.Add($"epilepsy={flag}");

        var data = await GetAsync($"{path}/game/{gameId}?{string.Join('&', query)}", ct);
        if (data is not { ValueKind: JsonValueKind.Array } d) return [];
        var images = new List<SgdbImage>();
        foreach (var e in d.EnumerateArray())
        {
            var image = e.Deserialize(SgdbJson.Default.SgdbImage);
            if (image is null || string.IsNullOrEmpty(image.Url)) continue;
            if (hideFlagged && (image.Nsfw || image.Humor || image.Epilepsy)) continue;
            images.Add(image);
        }
        return images;
    }

    private static SgdbGame? ToGame(JsonElement e) =>
        e.TryGetProperty("id", out var id) && id.TryGetInt32(out var n)
            ? new SgdbGame(n, e.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "")
            : null;

    /// <summary>Returns the response's "data", or null on any failure.</summary>
    private async Task<JsonElement?> GetAsync(string relative, CancellationToken ct)
    {
        if (_time.GetUtcNow() < _blockedUntil) { LastStatus = _blockedStatus; return null; }
        var key = _apiKey();
        if (!_isProxy && string.IsNullOrWhiteSpace(key)) { LastStatus = SgdbStatus.NoKey; return null; }

        await _concurrency.WaitAsync(ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_baseUri, relative));
            if (!string.IsNullOrWhiteSpace(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await _http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60);
                return Block(SgdbStatus.RateLimited, wait);
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Block(SgdbStatus.InvalidKey, TimeSpan.FromMinutes(10)); // bad key: don't retry every game
            }
            if (response.StatusCode == HttpStatusCode.NotFound) { LastStatus = SgdbStatus.Ok; return null; } // no such game
            if (!response.IsSuccessStatusCode) { LastStatus = SgdbStatus.Failed; return null; }
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;
            if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False) { LastStatus = SgdbStatus.Failed; return null; }
            LastStatus = SgdbStatus.Ok;
            return root.TryGetProperty("data", out var data) ? data.Clone() : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Block(SgdbStatus.Offline, TimeSpan.FromMinutes(2)); // offline: try again later
        }
        finally
        {
            _concurrency.Release();
        }
    }

    private JsonElement? Block(SgdbStatus status, TimeSpan wait)
    {
        _blockedUntil = _time.GetUtcNow() + wait;
        _blockedStatus = LastStatus = status;
        return null;
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SgdbImage))]
internal sealed partial class SgdbJson : JsonSerializerContext;
