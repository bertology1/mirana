using GameAtlas.Core.Analytics;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.ForYou;

/// <summary>What the For You shelves show (#76).</summary>
public sealed record ForYouShelves(
    IReadOnlyList<Suggestion> Suggestions,
    IReadOnlyList<Upcoming> Soon,
    int Qualifying,
    string? Problem)
{
    public static ForYouShelves Empty { get; } = new([], [], 0, null);
}

/// <summary>
/// Gathers For You's shelves (#76): the player's side from the library, Game Atlas's own records and saved game
/// details; the game database's catalogue (no personal data sent) for candidates, saved for a day. Scoring is in
/// <see cref="Recommender"/>, on the device.
/// </summary>
public sealed class ForYouSource(GameDetailsService details, string cacheFile, TimeProvider? time = null)
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private CandidateCache? _cache;

    /// <summary>The player's games as the recommender sees them: genres, tags and studio from saved details.</summary>
    public async Task<IReadOnlyList<OwnedGame>> OwnedAsync(IReadOnlyList<Game> games, IReadOnlyList<GameProgress> progress, IReadOnlyCollection<string> favourites)
    {
        var byId = progress.ToDictionary(p => p.GameId);
        var list = new List<OwnedGame>();
        foreach (var g in games)
        {
            var p = byId.GetValueOrDefault(g.Id);
            var minutes = Math.Max(p?.Minutes ?? 0, g.PlaytimeMinutes ?? 0);
            var status = p?.Status ?? PlayStatus.NotStarted;
            var favourite = favourites.Contains(g.Id);
            var d = minutes > 0 || favourite || status is PlayStatus.Beaten or PlayStatus.Completed or PlayStatus.Abandoned
                ? await details.GetCachedAsync(g.Id)
                : null;
            list.Add(new OwnedGame(g.Title, d?.Genres ?? [], d?.Tags ?? [], d?.Developers ?? [], minutes, g.LastPlayed, status, favourite));
        }
        return list;
    }

    public async Task<ForYouShelves> ShelvesAsync(IReadOnlyList<OwnedGame> owned, ForYouSettings settings, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow();
        var qualifying = Recommender.Qualifying(owned);
        var cache = await CandidatesAsync(owned, now, ct);
        var problem = cache is null ? Problem() : null;
        cache ??= new CandidateCache();
        var suggestions = Recommender.Suggest(owned, cache.Released, settings.NotForMe, settings.MaxRating, now);
        var soon = Recommender.ComingSoon(owned, cache.Upcoming, settings.NotForMe, settings.MaxRating, now);
        return new ForYouShelves(suggestions, soon, qualifying.Count, problem);
    }

    private string? Problem() => details.Client.LastStatus switch
    {
        Art.SgdbStatus.NoKey => "Suggestions need the game database, which isn't set up in this build.",
        Art.SgdbStatus.Offline => "Suggestions show up once you're online.",
        Art.SgdbStatus.RateLimited => "The game database is busy. Suggestions show up again soon.",
        Art.SgdbStatus.InvalidKey => "The game database turned the request down. Suggestions show up again soon.",
        _ => null,
    };

    /// <summary>The catalogue pages for this taste: from the saved copy when it's under a day old and for the same taste.</summary>
    private async Task<CandidateCache?> CandidatesAsync(IReadOnlyList<OwnedGame> owned, DateTimeOffset now, CancellationToken ct)
    {
        var played = owned.Where(g => g.Status != PlayStatus.Abandoned && (Recommender.Qualifies(g) || g.Minutes >= 30))
            .OrderByDescending(g => Recommender.Weight(g, now)).ToList();
        var genres = played.SelectMany(g => g.Genres.Select(x => (x, w: Recommender.Weight(g, now))))
            .GroupBy(x => x.x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Sum(x => x.w)).Select(g => g.Key).Take(3).ToList();
        var studios = played.SelectMany(g => g.Developers).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        var titles = played.Take(3).Select(g => GameDetailsService.CleanTitle(g.Title)).ToList();
        var query = string.Join('|', genres.Concat(studios).Concat(titles));
        _cache ??= await Json.ReadAsync(cacheFile, GameAtlasJson.Default.CandidateCache);
        if (_cache is { } c && c.Query == query && now - c.FetchedAt < CacheTtl) return c;
        if (genres.Count == 0 && titles.Count == 0) return _cache;
        if (!details.Client.IsAvailable) return _cache;

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var soonRange = $"dates={today.AddDays(1):yyyy-MM-dd},{today.AddYears(2):yyyy-MM-dd}";
        var released = new List<Candidate>();
        var upcoming = new List<Candidate>();
        try
        {
            if (genres.Count > 0)
            {
                var slugs = string.Join(',', genres.Select(RawgClient.Slug));
                released.AddRange(await details.Client.ListAsync($"genres={slugs}&platforms=4&metacritic=75,100&ordering=-added&page_size=40", ct: ct));
                foreach (var g in genres.Take(2))
                    released.AddRange(await details.Client.ListAsync($"genres={RawgClient.Slug(g)}&platforms=4&dates=2016-01-01,{today:yyyy-MM-dd}&ordering=-rating&page_size=30", ct: ct));
                upcoming.AddRange(await details.Client.ListAsync($"genres={slugs}&platforms=4&{soonRange}&ordering=-added&page_size=30", ct: ct));
            }
            foreach (var s in studios)
                upcoming.AddRange(await details.Client.ListAsync($"developers={RawgClient.Slug(s)}&{soonRange}&page_size=10", s, ct));
            foreach (var t in titles)
                upcoming.AddRange((await details.Client.ListAsync($"search={Uri.EscapeDataString(t)}&{soonRange}&page_size=5", ct: ct))
                    .Where(x => Recommender.IsSequel(x.Title, t)));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return _cache; }
        if (released.Count == 0 && upcoming.Count == 0) return _cache;
        _cache = new CandidateCache
        {
            FetchedAt = now, Query = query,
            Released = [.. released.GroupBy(x => x.Id).Select(g => g.First())],
            Upcoming = [.. upcoming.GroupBy(x => x.Id).Select(g => g.Aggregate((a, b) => a.Developers.Count >= b.Developers.Count ? a : b))],
        };
        try { await Json.WriteAsync(cacheFile, _cache, GameAtlasJson.Default.CandidateCache, ct); } catch (IOException) { }
        return _cache;
    }
}
