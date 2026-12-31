using System.Text.Json;

namespace GameAtlas.Core.ForYou;

public enum Chart { Trending, Playing, Sellers }

/// <summary>What the store told, as it was when a tab opened: nothing moves while it's in use (#450).</summary>
public sealed record ShopShown(IReadOnlyList<WishSale> Sales, DateTimeOffset? SalesAt, IReadOnlyDictionary<Chart, IReadOnlyList<RankedGame>> Charts, IReadOnlyDictionary<Chart, DateTimeOffset?> ChartsAt,
    SaleCalendar Calendar, IReadOnlyDictionary<string, SaleArt> Art, IReadOnlyList<PopularGame> Popular, DateTimeOffset? PopularAt, IReadOnlyDictionary<int, StorePrice> Prices)
{
    /// <summary>What was there before stays; only what was never there comes in from <paramref name="now"/>.</summary>
    public ShopShown Fill(ShopShown now)
    {
        IReadOnlyDictionary<Chart, T> Pick<T>(IReadOnlyDictionary<Chart, T> old, IReadOnlyDictionary<Chart, T> next) => Enum.GetValues<Chart>().ToDictionary(c => c, c => (Charts[c].Count > 0 ? old : next)[c]);
        var from = Sales.Count > 0 ? this : now;
        var popular = Popular.Count > 0 ? this : now;
        return this with { Sales = from.Sales, SalesAt = from.SalesAt, Charts = Pick(Charts, now.Charts), ChartsAt = Pick(ChartsAt, now.ChartsAt),
            Popular = popular.Popular, PopularAt = popular.PopularAt, Prices = Prices.Count > 0 ? Prices : now.Prices };
    }

    /// <summary>"Wishlist prices updated 3 h ago"; empty while Steam hasn't told.</summary>
    public string DealsAge(DateTimeOffset now) => SalesAt is { } at ? $"Wishlist prices updated {Ago.Since(at, now)}" : "";

    /// <summary>"Suggestions updated 2 days ago"</summary>
    public string LikesAge(DateTimeOffset now) => PopularAt is { } at ? $"Suggestions updated {Ago.Since(at, now)}" : "";

    /// <summary>With several charts, the oldest one that shows counts.</summary>
    public string ChartsAge(DateTimeOffset now) =>
        ChartsAt.Where(c => Charts[c.Key].Count > 0 && c.Value is not null).Select(c => c.Value).Min() is { } at ? $"Charts updated {Ago.Since(at, now)}" : "";
}

/// <summary>
/// #451, #452, #454: what For You shows of Steam's store. Asked from Steam's own open web API, without a key: the player's public wishlist by
/// the number of their account, prices for their country and Steam's charts. Kept on the device; asked again only when it's old, in the
/// background, and never while a game runs or the device is offline. The numbers and rules are the SteamOS version's.
/// </summary>
public sealed class Shop
{
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(6), Daily = TimeSpan.FromDays(1), Weekly = TimeSpan.FromDays(7), Again = TimeSpan.FromMinutes(30),
        /// <summary>After a wishlist that isn't shared: the player may be changing it right now.</summary>
        AgainUnshared = TimeSpan.FromMinutes(5);

    private enum Job { Calendar, Art, Sales, Played, Sellers, Popular, Prices }

    private readonly HttpClient _http;
    private readonly string _folder;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SaleCalendar _built;
    private readonly Dictionary<string, Kept<List<WishSale>>> _sales = [];
    private readonly Kept<PlayedCharts> _played;
    private readonly Kept<List<RankedGame>> _sellers;
    private readonly Kept<List<PopularGame>> _popular;
    private readonly Kept<Dictionary<int, StorePrice>> _prices;
    private readonly Kept<SaleCalendar> _calendar;
    private readonly Kept<Dictionary<string, SaleArt>> _art;
    private readonly Dictionary<Job, DateTimeOffset> _waits = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Job, bool> _failed = [];
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (string Id, bool Shared)? _shared;

    /// <param name="calendar">The sale dates that come with the app.</param>
    public Shop(HttpClient http, string folder, string calendar, Func<DateTimeOffset>? clock = null)
    {
        (_http, _folder, _clock) = (http, folder, clock ?? (() => DateTimeOffset.Now));
        _built = SaleCalendar.Parse(calendar) ?? SaleCalendar.Empty;
        string At(string name) => Path.Combine(folder, name + ".json");
        _played = new(At("played"), ShopJson.Default.KeptFilePlayedCharts, p => Fits(p.Playing) && p.Playing.Count > 0 && Fits(p.Trending));
        _sellers = new(At("sellers"), ShopJson.Default.KeptFileListRankedGame, s => Fits(s) && s.Count > 0);
        _popular = new(At("popular"), ShopJson.Default.KeptFileListPopularGame, p => p.Count > 0 && p.All(g => g is { AppId: > 0, Name: not null, Art: not null, Tags: not null }));
        _prices = new(At("prices"), ShopJson.Default.KeptFileDictionaryInt32StorePrice, p => p.Values.All(v => v is { Off: > 0, Price: not null, Was: not null }));
        _calendar = new(At("sale-dates"), ShopJson.Default.KeptFileSaleCalendar, c => c.Fits);
        _art = new(At("sale-art"), ShopJson.Default.KeptFileDictionaryStringSaleArt, a => a.Values.All(v => v is { Wide: not null, Plain: not null }));
        Pictures = new ShopPictures(http, Path.Combine(folder, "pictures"));
    }

    private static bool Fits(List<RankedGame> list) => list.All(g => g is { AppId: > 0, Name: not null, Art: not null, Tags: not null, Price: not null });

    public ShopPictures Pictures { get; }

    /// <summary>The Steam account number the wishlist is asked by; null without a Steam account on this device.</summary>
    public Func<string?> Account { get; set; } = () => null;
    /// <summary>The player's country, two letters; null when it isn't known, and then no price is asked or shown.</summary>
    public Func<string?> Country { get; set; } = () => null;
    public Func<bool> Online { get; set; } = () => true;
    public Func<bool> GameRuns { get; set; } = () => false;
    public Action<string>? Log { get; set; }

    /// <summary>The pictures of the suggestions, which are chosen outside, so they're here offline too.</summary>
    public Func<IEnumerable<string>>? Chosen { get; set; }

    /// <summary>--demo: a fixed answer; nothing is asked.</summary>
    public ShopShown? Demo { get; set; }

    /// <summary>Steam has told something new. On any thread.</summary>
    public event Action? Arrived;

    /// <summary>Each account has its own.</summary>
    private Kept<List<WishSale>>? Sales(string? id)
    {
        if (id is null) return null;
        lock (_sales)
        {
            if (!_sales.TryGetValue(id, out var kept))
                _sales[id] = kept = new(Path.Combine(_folder, $"wishlist-{id}.json"), ShopJson.Default.KeptFileListWishSale, l => l.All(s => s is { AppId: > 0, Name: not null, Art: not null, Price: { Off: > 0, Price: not null, Was: not null } }));
            return kept;
        }
    }

    private bool MayAsk() => Demo is null && !GameRuns() && Online();

    /// <summary>What's kept, without the offers that have ended.</summary>
    public ShopShown Now()
    {
        if (Demo is { } demo) return demo;
        var now = _clock();
        var id = Account();
        var sales = Sales(id)?.Get();
        var played = _played.Get();
        var sellers = _sellers.Get();
        var (popular, prices) = (_popular.Get(), _prices.Get());
        IReadOnlyList<RankedGame> Of(List<RankedGame>? all, DateTimeOffset at) =>
            [.. (all ?? []).Select(g => g.Sale is { } s && !s.IsOn(at, now) ? g with { Price = s.Was.Length > 0 ? s.Was : g.Price, Sale = null } : g)];
        return new ShopShown([.. (sales?.Value ?? []).Where(s => s.Price.IsOn(sales!.At, now))], _shared is { Shared: false } u && u.Id == id ? null : sales?.At,
            new Dictionary<Chart, IReadOnlyList<RankedGame>>
            {
                [Chart.Trending] = Of(played?.Value.Trending, played?.At ?? default), [Chart.Playing] = Of(played?.Value.Playing, played?.At ?? default), [Chart.Sellers] = Of(sellers?.Value, sellers?.At ?? default),
            },
            new Dictionary<Chart, DateTimeOffset?> { [Chart.Trending] = played?.At, [Chart.Playing] = played?.At, [Chart.Sellers] = sellers?.At },
            Dates, _art.Get()?.Value ?? [], popular?.Value ?? [], popular?.At, (prices?.Value ?? []).Where(p => p.Value.IsOn(prices!.At, now)).ToDictionary());
    }

    private SaleCalendar Dates => _calendar.Get()?.Value ?? _built;

    // ------------------------------------------------------------------ Why there's nothing

    /// <summary>A title, and what to do about it.</summary>
    public (string Title, string Text) WishlistSays()
    {
        var id = Account();
        if (id is null) return ("No Steam account on this device", "Sign in to the Steam app, and what’s on sale from your wishlist shows here.");
        if (_shared is { Shared: false } s && s.Id == id)
            return ("Steam shares no wishlist for your account", "It’s private, for friends only, or empty. To share it: your Steam profile › Edit Profile › Privacy Settings › Game details to Public.");
        if (Sales(id) is { } kept && !kept.IsOld(Fresh, _clock())) return ("Nothing on your wishlist is on sale right now", "Game Atlas looks again every 6 hours.");
        if (!Online()) return ("Your device is offline", "What’s on sale from your wishlist shows here once it’s online.");
        if (Country() is null) return ("Windows has no country set", "Prices are for your country: Windows Settings › Time & language › Language & region.");
        return _failed.GetValueOrDefault(Job.Sales) ? ("Steam didn’t answer", "Game Atlas tries again in half an hour.") : ("Looking at your wishlist…", "This can take up to a minute.");
    }

    public string ChartSays(Chart chart)
    {
        var told = chart == Chart.Sellers ? _sellers.Get() is not null : _played.Get() is not null;
        return told ? "Nothing climbs right now." : Waits(chart == Chart.Sellers ? Job.Sellers : Job.Played);
    }

    /// <summary>Why there's nothing under You might like, for a player with enough games to go by.</summary>
    public string LikesSays() => Now().Popular.Count > 0 ? "Nothing popular is like the games you play right now." : Waits(Job.Popular);

    private string Waits(Job job)
    {
        if (!Online()) return "Your device is offline. This shows once it’s online.";
        if (Country() is null) return "Prices are for your country, and Windows has none set: Windows Settings › Time & language › Language & region.";
        return _failed.GetValueOrDefault(job) ? "Steam didn’t answer. Game Atlas tries again in half an hour." : "Asking Steam… This can take up to a minute.";
    }

    // ------------------------------------------------------------------ Asking

    /// <summary>Asks for what's old, one after another, unless it's no time for it. Returns at once while it's already busy.</summary>
    public async Task LookAsync(CancellationToken ct = default)
    {
        if (!MayAsk() || !await _gate.WaitAsync(0, ct)) return;
        try
        {
            foreach (var job in Enum.GetValues<Job>())
            {
                var now = _clock();
                if (!MayAsk()) return;
                if (_waits.TryGetValue(job, out var until) && now < until && until - now <= Again || !IsOld(job, now)) continue;
                _waits[job] = now + Again;
                try
                {
                    await AskAsync(job, ct);
                    _failed[job] = false;
                }
                catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or OperationCanceledException && !ct.IsCancellationRequested)
                {
                    _failed[job] = true;
                    Log?.Invoke($"{job}: {e.GetType().Name} {(e as HttpRequestException)?.StatusCode}"); // no address: it can have the account number in it
                }
                Arrived?.Invoke();
            }
            await Pictures.KeepAsync(Paths(), MayAsk, _clock(), ct);
        }
        finally { _gate.Release(); }
    }

    private IEnumerable<string> Paths()
    {
        var now = Now();
        var time = _clock();
        IEnumerable<string> events = [];
        if (now.Calendar.Big(time) is { } big && now.Art.GetValueOrDefault(big.Key) is { } banner) events = [banner.Wide, banner.Plain];
        return events.Concat(now.Calendar.ComingUp(time).Select(s => now.Art.GetValueOrDefault(s.Key)?.Plain ?? ""))
            .Concat(now.Sales.Select(s => s.Art)).Concat(now.Charts.Values.SelectMany(c => c.Select(g => g.Art))).Concat(Chosen?.Invoke() ?? []);
    }

    private bool IsOld(Job job, DateTimeOffset now)
    {
        switch (job)
        {
            case Job.Calendar: return _calendar.IsOld(Daily, now);
            case Job.Art: // only while something's on: once an hour until its art is there, then once a day, as Steam can change it
                var on = Dates.On(now);
                return on.Count > 0 && _art.IsOld(on.All(s => _art.Get()?.Value.ContainsKey(s.Key) == true) ? Daily : Daily / 24, now);
            case Job.Sales: return Country() is not null && Sales(Account())?.IsOld(Fresh, now) == true;
            case Job.Played: return Country() is not null && _played.IsOld(Fresh, now);
            case Job.Popular: return Country() is not null && _popular.IsOld(Weekly, now); // names and tags hardly change, prices do
            case Job.Prices: return Country() is not null && _prices.IsOld(Fresh, now);
            default: return Country() is not null && _sellers.IsOld(Fresh, now);
        }
    }

    private async Task AskAsync(Job job, CancellationToken ct)
    {
        switch (job)
        {
            case Job.Calendar:
                using (var answer = await _http.GetAsync(SaleCalendar.Url, ct))
                {
                    // Not on the default branch: the dates that came with the app, until tomorrow.
                    var told = answer.StatusCode == System.Net.HttpStatusCode.NotFound ? _built : SaleCalendar.Parse(await answer.EnsureSuccessStatusCode().Content.ReadAsStringAsync(ct)) ?? throw new JsonException("not a calendar");
                    _calendar.Set(told, _clock());
                }
                break;
            case Job.Art:
                var on = Dates.On(_clock());
                var found = SaleCalendar.Art(await _http.GetStringAsync(SaleCalendar.ArtUrl, ct), on);
                foreach (var s in on) if (!found.ContainsKey(s.Key) && _art.Get()?.Value.GetValueOrDefault(s.Key) is { } old) found[s.Key] = old;
                _art.Set(found, _clock());
                break;
            case Job.Sales: await AskSalesAsync(Account()!, Country()!, ct); break;
            case Job.Played: _played.Set(SteamShop.Played(await _http.GetStringAsync(SteamShop.ChartUrl(SteamShop.MostPlayed, Country()!), ct)), _clock()); break;
            case Job.Popular:
                var popular = new List<PopularGame>();
                await EachPopularAsync(prices: false, json => popular.AddRange(SteamShop.PopularGames(json)), ct);
                if (popular.Count == 0) throw new JsonException("nothing told");
                _popular.Set([.. popular.DistinctBy(p => p.AppId)], _clock());
                break;
            case Job.Prices:
                var prices = new Dictionary<int, StorePrice>();
                var games = 0;
                await EachPopularAsync(prices: true, json =>
                {
                    var (some, n) = SteamShop.PopularPrices(json);
                    foreach (var (id, price) in some) prices[id] = price;
                    games += n;
                }, ct);
                if (games == 0) throw new JsonException("no prices told");
                _prices.Set(prices, _clock());
                break;
            default: _sellers.Set(SteamShop.Sellers(await _http.GetStringAsync(SteamShop.ChartUrl(SteamShop.TopSellers, Country()!), ct)), _clock()); break;
        }
    }

    private async Task EachPopularAsync(bool prices, Action<string> see, CancellationToken ct)
    {
        for (var page = 0; page < SteamShop.PopularPages; page++)
        {
            if (!MayAsk()) throw new InvalidOperationException("stopped");
            see(await _http.GetStringAsync(SteamShop.PopularUrl(page, Country()!, prices), ct));
        }
    }

    private async Task AskSalesAsync(string id, string country, CancellationToken ct)
    {
        var wishes = SteamShop.Wishes(await _http.GetStringAsync(SteamShop.WishlistUrl(id), ct));
        _shared = (id, wishes.Count > 0);
        if (wishes.Count == 0) { _waits[Job.Sales] = _clock() + AgainUnshared; return; } // what's kept stays until those sales end
        var found = new List<WishSale>();
        var told = 0;
        foreach (var some in wishes.Chunk(SteamShop.Batch))
        {
            if (!MayAsk()) throw new InvalidOperationException("stopped");
            var (sales, n) = SteamShop.Sales(await _http.GetStringAsync(SteamShop.ItemsUrl(some, country, pictures: false), ct));
            found.AddRange(sales);
            told += n;
        }
        if (told == 0) throw new JsonException("no prices told");
        // The biggest discount first, and the wishlist's own order among equals; pictures only for those that show.
        var order = wishes.Select((w, i) => (w, i)).ToDictionary(x => x.w, x => x.i);
        var best = found.DistinctBy(s => s.AppId).OrderByDescending(s => s.Price.Off).ThenBy(s => order.GetValueOrDefault(s.AppId, int.MaxValue)).Take(SteamShop.MostSales).ToList();
        if (best.Count > 0)
        {
            var posters = SteamShop.Posters(await _http.GetStringAsync(SteamShop.ItemsUrl(best.Select(s => s.AppId), country, pictures: true), ct));
            best = [.. best.Select(s => s with { Art = posters.GetValueOrDefault(s.AppId, "") })];
        }
        Sales(id)!.Set(best, _clock());
    }
}
