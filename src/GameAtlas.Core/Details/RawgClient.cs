using System.Net;
using System.Text.Json;
using GameAtlas.Core.Art;

namespace GameAtlas.Core.Details;

/// <summary>A search result from RAWG.</summary>
public sealed record RawgGame(int Id, string Name, string? Released, bool OnPc, int? Metacritic);

/// <summary>What the home screen shows about a game. Cached per game id.</summary>
public sealed record GameDetails
{
    /// <summary>False when RAWG had no match: cached too, so the lookup isn't repeated every sync.</summary>
    public bool Found { get; set; }
    public int RawgId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<string> Genres { get; set; } = [];
    public string? Released { get; set; }
    public int? Metacritic { get; set; }
    /// <summary>RAWG's average play time in hours (not the user's own).</summary>
    public int? AveragePlaytimeHours { get; set; }
    public List<string> Developers { get; set; } = [];
    public List<string> Publishers { get; set; } = [];
    /// <summary>The game database's tags (English), for For You (#76). Empty in details saved before 0.6.</summary>
    public List<string> Tags { get; set; } = [];
    public DateTimeOffset FetchedAt { get; set; }

    public int? ReleaseYear => Released is { Length: >= 4 } r && int.TryParse(r[..4], out var y) ? y : null;
}

/// <summary>
/// Minimal RAWG API client (api.rawg.io). Like the SteamGridDB client it never logs, fails quietly
/// and backs off after errors. The key goes in the "key" query parameter, as RAWG requires.
/// </summary>
public sealed class RawgClient(HttpClient http, Func<string?> apiKey, Uri? baseUri = null, TimeProvider? time = null)
{
    public static readonly Uri DefaultBaseUri = new("https://api.rawg.io/api/");

    private readonly Uri _base = baseUri is null ? DefaultBaseUri
        : baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;

    private bool IsProxy => !string.Equals(_base.Host, DefaultBaseUri.Host, StringComparison.OrdinalIgnoreCase);

    public bool IsAvailable => IsProxy || !string.IsNullOrWhiteSpace(apiKey());

    /// <summary>Why the last request returned nothing.</summary>
    public SgdbStatus LastStatus { get; private set; } = SgdbStatus.Ok;

    public void ResetBackoff() { _blockedUntil = DateTimeOffset.MinValue; LastStatus = SgdbStatus.Ok; }

    public async Task<IReadOnlyList<RawgGame>> SearchAsync(string title, bool precise = true, CancellationToken ct = default)
    {
        var json = await GetAsync($"games?search={Uri.EscapeDataString(title)}{(precise ? "&search_precise=true" : "")}&page_size=10", ct);
        if (json is not { } root || !root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) return [];
        var list = new List<RawgGame>();
        foreach (var r in results.EnumerateArray())
        {
            if (!r.TryGetProperty("id", out var id) || !id.TryGetInt32(out var n)) continue;
            var onPc = r.TryGetProperty("platforms", out var platforms) && platforms.ValueKind == JsonValueKind.Array &&
                       platforms.EnumerateArray().Any(p => p.TryGetProperty("platform", out var pl) && Str(pl, "slug") == "pc");
            list.Add(new RawgGame(n, Str(r, "name") ?? "", Str(r, "released"), onPc, Int(r, "metacritic")));
        }
        return list;
    }

    public async Task<GameDetails?> DetailsAsync(int rawgId, CancellationToken ct = default)
    {
        if (await GetAsync($"games/{rawgId}", ct) is not { } r) return null;
        return new GameDetails
        {
            Found = true,
            RawgId = rawgId,
            Name = Str(r, "name") ?? "",
            Description = Str(r, "description_raw")?.Trim(),
            Genres = Names(r, "genres"),
            Released = Str(r, "released"),
            Metacritic = Int(r, "metacritic"),
            AveragePlaytimeHours = Int(r, "playtime") is > 0 and var p ? p : null,
            Developers = Names(r, "developers"),
            Publishers = Names(r, "publishers"),
            Tags = r.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array
                ? tg.EnumerateArray().Where(x => Str(x, "language") is null or "eng").Select(x => Str(x, "name")).OfType<string>().Take(20).ToList()
                : [],
            FetchedAt = _time.GetUtcNow(),
        };
    }

    /// <summary>
    /// A page of the game database's catalogue (#76), for For You's candidates: e.g. "genres=indie&amp;ordering=-rating".
    /// Only catalogue data comes back; nothing about the player is sent. <paramref name="developer"/> is added to each
    /// result's developers when the query was for one studio (list results don't carry developers).
    /// </summary>
    public async Task<IReadOnlyList<ForYou.Candidate>> ListAsync(string query, string? developer = null, CancellationToken ct = default)
    {
        var json = await GetAsync($"games?{query}", ct);
        if (json is not { } root || !root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) return [];
        var list = new List<ForYou.Candidate>();
        foreach (var r in results.EnumerateArray())
        {
            if (!r.TryGetProperty("id", out var id) || !id.TryGetInt32(out var n)) continue;
            var tags = r.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array
                ? t.EnumerateArray().Where(x => Str(x, "language") is null or "eng").Select(x => Str(x, "name")).OfType<string>().ToList()
                : [];
            var rating = r.TryGetProperty("esrb_rating", out var e) && e.ValueKind == JsonValueKind.Object ? Str(e, "slug") : null;
            var tba = r.TryGetProperty("tba", out var b) && b.ValueKind == JsonValueKind.True;
            list.Add(new ForYou.Candidate(n, Str(r, "name") ?? "", Names(r, "genres"), tags, developer is null ? [] : [developer],
                Str(r, "released"), tba, Str(r, "background_image"), rating, Int(r, "metacritic"), Str(r, "slug")));
        }
        return list;
    }

    /// <summary>The game database's slug for a genre or studio name: "RPG" is "role-playing-games-rpg".</summary>
    public static string Slug(string name) => name.Trim().ToLowerInvariant() switch
    {
        "rpg" => "role-playing-games-rpg",
        var n => string.Join('-', new string(n.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)),
    };

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static List<string> Names(JsonElement e, string name) =>
        e.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array
            ? arr.EnumerateArray().Select(x => Str(x, "name")).OfType<string>().ToList()
            : [];

    private async Task<JsonElement?> GetAsync(string relative, CancellationToken ct)
    {
        if (_time.GetUtcNow() < _blockedUntil) return null;
        var key = apiKey();
        if (!IsProxy && string.IsNullOrWhiteSpace(key)) { LastStatus = SgdbStatus.NoKey; return null; }
        var withKey = string.IsNullOrWhiteSpace(key) ? relative
            : relative + (relative.Contains('?') ? '&' : '?') + "key=" + Uri.EscapeDataString(key);
        var url = new Uri(_base, withKey);
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return Block(SgdbStatus.RateLimited, response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return Block(SgdbStatus.InvalidKey, TimeSpan.FromMinutes(10));
            if (response.StatusCode == HttpStatusCode.NotFound) { LastStatus = SgdbStatus.Ok; return null; }
            if (!response.IsSuccessStatusCode) { LastStatus = SgdbStatus.Failed; return null; }
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            LastStatus = SgdbStatus.Ok;
            return doc.RootElement.Clone();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return Block(SgdbStatus.Offline, TimeSpan.FromMinutes(2));
        }
    }

    private JsonElement? Block(SgdbStatus status, TimeSpan wait)
    {
        _blockedUntil = _time.GetUtcNow() + wait;
        LastStatus = status;
        return null;
    }
}
