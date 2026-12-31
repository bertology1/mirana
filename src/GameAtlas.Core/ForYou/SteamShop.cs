using System.Text.Json;
using GameAtlas.Core.Details;

namespace GameAtlas.Core.ForYou;

/// <param name="Off">The discount, in percent.</param>
/// <param name="Ends">Null when Steam doesn't tell.</param>
public sealed record StorePrice(int Off, string Price, string Was, DateTimeOffset? Ends)
{
    /// <summary>A discount without a known end isn't shown for longer.</summary>
    public static readonly TimeSpan Unsure = TimeSpan.FromHours(24);
    public bool IsOn(DateTimeOffset asked, DateTimeOffset now) => Ends is { } e ? e > now : now - asked < Unsure;
}

/// <summary>A game of the wishlist that's on sale. <paramref name="Art"/>: its poster, as a path on Steam's image servers.</summary>
public sealed record WishSale(int AppId, string Name, string Art, StorePrice Price);

/// <summary>A game on one of Steam's charts.</summary>
/// <param name="Moved">How many places it went up since last week, or down; null for one that wasn't on it.</param>
/// <param name="Players">The most at once in the last day; only for what's played.</param>
/// <param name="Price">What it costs, "Free", or empty when Steam doesn't tell.</param>
public sealed record RankedGame(int AppId, string Name, string Art, List<int> Tags, int? Moved, int? Players, string Price, StorePrice? Sale);

/// <summary>What's played most, and what of that climbs fastest: from the same answer.</summary>
public sealed record PlayedCharts(List<RankedGame> Trending, List<RankedGame> Playing);

/// <summary>#451, #452, #441: the questions to Steam's open web API, without a key, and its answers.</summary>
public static class SteamShop
{
    /// <summary>Popular games: this many pages, and what a game needs to be suggested.</summary>
    public const int PopularPage = 200, PopularPages = 4, MinReviews = 200, MinGood = 75;
    public const int Batch = 50, MostWishes = 1000, MostSales = 50, MostRanked = 7;
    private const int GameType = 0, AdultsOnly = 3, FrequentSexualContent = 4;

    public const string Wishlist = "IWishlistService/GetWishlist", Items = "IStoreBrowseService/GetItems",
        MostPlayed = "ISteamChartsService/GetMostPlayedGames", TopSellers = "IStoreTopSellersService/GetWeeklyTopSellers",
        Popular = "IStoreQueryService/Query";

    private static string Url(string service, string input) => $"https://api.steampowered.com/{service}/v1/?input_json={Uri.EscapeDataString(input)}";

    /// <summary>The only question with something of the player in it: their public account number.</summary>
    public static string WishlistUrl(string steamId64) => Url(Wishlist, $$"""{"steamid":"{{steamId64}}"}""");

    public static string ItemsUrl(IEnumerable<int> appIds, string country, bool pictures) =>
        Url(Items, $$"""{"ids":[{{string.Join(',', appIds.Select(id => $$"""{"appid":{{id}}}"""))}}],{{Context(country)}},"data_request":{{(pictures ? """{"include_assets":true}""" : "{}")}}}""");

    public static string ChartUrl(string chart, string country) =>
        Url(chart, $$"""{{{Context(country)}},"data_request":{"include_assets":true,"include_tag_count":12}{{(chart == TopSellers ? ",\"page_count\":30" : "")}}}""");

    private const string Released = """{"released_only":true,"type_filters":{"include_games":true}}""";
    private const string AllOfIt = """{"include_assets":true,"include_tag_count":12,"include_reviews":true}""";

    /// <summary>#453: Steam's most popular released games, a page at a time: the same questions for everyone. With <paramref name="prices"/> only their prices.</summary>
    public static string PopularUrl(int page, string country, bool prices) => Url(Popular,
        $$"""{"query":{"start":{{page * PopularPage}},"count":{{PopularPage}},"sort":11,"filters":""" + Released + $$"""},{{Context(country)}},"data_request":{{(prices ? "{}" : AllOfIt)}}}""");

    private static string Context(string country) => $$"""
        "context":{"language":"english","country_code":"{{country}}"}
        """;

    /// <summary>Two letters, or null: a price for another country would be wrong.</summary>
    public static string? Country(string? region) => region is { Length: 2 } r && r.All(char.IsAsciiLetter) ? r.ToUpperInvariant() : null;

    // ------------------------------------------------------------------ Answers. All throw JsonException when it isn't one.

    private static T Answer<T>(string json, Func<JsonElement, T> read)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("response", out var answer) || answer.ValueKind != JsonValueKind.Object)
            throw new JsonException("not an answer");
        return read(answer);
    }

    /// <summary>The wishlist's games, the player's order first. Empty: it's private, or there's nothing on it.</summary>
    public static IReadOnlyList<int> Wishes(string json) => Answer(json, a => List(a, "items")
        .Select(i => (Id: Int(i, "appid"), Priority: Int(i, "priority"))).Where(i => i.Id > 0)
        .OrderBy(i => i.Priority > 0 ? i.Priority : int.MaxValue).Take(MostWishes).Select(i => i.Id).ToList());

    /// <summary>What of these is on sale, without pictures, and how many games Steam told about.</summary>
    public static (List<WishSale> Sales, int Told) Sales(string json) => Answer(json, a =>
    {
        var items = List(a, "store_items").ToList();
        var sales = items.Where(i => Int(i, "success") == 1 && Flag(i, "visible") && Text(i, "name") is { Length: > 0 })
            .Select(i => (Item: i, Price: Price(i))).Where(x => x.Price is not null)
            .Select(x => new WishSale(Int(x.Item, "appid"), Text(x.Item, "name")!.Trim(), "", x.Price!)).ToList();
        return (sales, items.Count);
    });

    /// <summary>Each game's poster.</summary>
    public static Dictionary<int, string> Posters(string json) => Answer(json, a =>
    {
        var found = new Dictionary<int, string>();
        foreach (var i in List(a, "store_items")) if (Int(i, "appid") is > 0 and var id) found[id] = Art(i, "library_capsule");
        return found;
    });

    /// <summary>A chart's games in order, without Steam's hardware and tools and without adults-only titles.</summary>
    private static List<(JsonElement Rank, int At, int Before)> Games(JsonElement answer)
    {
        var all = List(answer, "ranks").Where(r => Int(r, "rank") > 0 && r.TryGetProperty("item", out var i) && Fits(i))
            .Select(r => (Rank: r, At: Int(r, "rank"), Before: Int(r, "last_week_rank"))).OrderBy(r => r.At).ToList();
        return all.Count > 0 ? all : throw new JsonException("nothing told");
    }

    private static bool Fits(JsonElement i) => i.ValueKind == JsonValueKind.Object && Int(i, "success") == 1 && Flag(i, "visible") && i.TryGetProperty("type", out _) && Int(i, "type") == GameType
        && Text(i, "name") is { Length: > 0 } && !List(i, "content_descriptorids").Any(d => d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var n) && n is AdultsOnly or FrequentSexualContent);

    /// <summary>The first has a wide card, so it gets art without a title in it.</summary>
    private static List<RankedGame> Top(IEnumerable<(JsonElement Rank, int At, int Before)> ranks) => [.. ranks.Take(MostRanked).Select((r, n) =>
    {
        var i = r.Rank.GetProperty("item");
        var price = Flag(i, "is_free") ? "Free" : i.TryGetProperty("best_purchase_option", out var b) && b.ValueKind == JsonValueKind.Object ? Text(b, "formatted_final_price") ?? "" : "";
        return new RankedGame(Int(i, "appid"), Text(i, "name")!.Trim(), n == 0 ? Art(i, "library_hero", "header") : Art(i, "header", "main_capsule"),
            Numbers(i, "tagids"),
            r.Before > 0 ? r.Before - r.At : null, Int(r.Rank, "peak_in_game") is > 0 and var players ? players : null, price, Price(i));
    })];

    public static List<RankedGame> Sellers(string json) => Answer(json, a => Top(Games(a)));

    /// <summary>
    /// Steam has no list of what's rising. It's what climbed most since a week ago among the 100 played most; from 40 to 20 counts as much as
    /// from 4 to 2, and one that's new on the list came from below it.
    /// </summary>
    public static PlayedCharts Played(string json) => Answer(json, a =>
    {
        var all = Games(a);
        static int From((JsonElement Rank, int At, int Before) r) => r.Before > 0 ? r.Before : 101;
        return new PlayedCharts(Top(all.Where(r => From(r) > r.At).OrderByDescending(r => (double)From(r) / r.At)), Top(all));
    });

    /// <summary>The well reviewed ones of a page.</summary>
    public static List<PopularGame> PopularGames(string json) => Answer(json, a => List(a, "store_items").Where(Fits)
        .Select(i => (Item: i, Reviews: i.TryGetProperty("reviews", out var r) && r.ValueKind == JsonValueKind.Object && r.TryGetProperty("summary_filtered", out var s) ? s : default))
        .Where(x => Int(x.Item, "appid") > 0 && Int(x.Reviews, "review_count") >= MinReviews && Int(x.Reviews, "percent_positive") >= MinGood)
        .Select(x => new PopularGame(Int(x.Item, "appid"), Text(x.Item, "name")!.Trim(), Art(x.Item, "library_capsule"), Numbers(x.Item, "tagids"), Int(x.Reviews, "percent_positive"))).ToList());

    /// <summary>What of a page is on sale, and how many games Steam told about.</summary>
    public static (Dictionary<int, StorePrice> Prices, int Told) PopularPrices(string json) => Answer(json, a =>
    {
        var items = List(a, "store_items").ToList();
        var found = new Dictionary<int, StorePrice>();
        foreach (var i in items) if (Int(i, "appid") is > 0 and var id && Price(i) is { } price) found[id] = price;
        return (found, items.Count);
    });

    private static List<int> Numbers(JsonElement e, string name) => [.. List(e, name).Where(t => t.ValueKind == JsonValueKind.Number).Select(t => t.GetInt32())];

    /// <summary>Null when it isn't on sale.</summary>
    private static StorePrice? Price(JsonElement item)
    {
        if (!item.TryGetProperty("best_purchase_option", out var b) || b.ValueKind != JsonValueKind.Object || Int(b, "discount_pct") is not (> 0 and var off)
            || Flag(b, "hide_discount_pct_for_compliance") || Text(b, "formatted_final_price") is not { Length: > 0 } price) return null;
        var ends = List(b, "active_discounts").Select(d => Long(d, "discount_end_date")).Where(t => t > 0).ToList();
        return new StorePrice(off, price, Text(b, "formatted_original_price") ?? "", ends.Count > 0 ? DateTimeOffset.FromUnixTimeSeconds(ends.Min()) : null);
    }

    /// <summary>Where a picture is: `steam/apps/620/header.jpg?t=1`, the first of these kinds the game has; empty for none.</summary>
    private static string Art(JsonElement item, params string[] kinds)
    {
        if (!item.TryGetProperty("assets", out var a) || a.ValueKind != JsonValueKind.Object || Text(a, "asset_url_format") is not { } format) return "";
        return kinds.Select(k => Text(a, k)).FirstOrDefault(f => !string.IsNullOrEmpty(f)) is { } file ? format.Replace("${FILENAME}", file) : "";
    }

    internal static string? Text(JsonElement e, string name) => StoreJson.Text(e, name);
    /// <summary>Steam writes some numbers as text.</summary>
    internal static long Long(JsonElement e, string name) => e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v) ? 0
        : v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), out var t) ? t : 0;
    private static int Int(JsonElement e, string name) => Long(e, name) is >= int.MinValue and <= int.MaxValue and var n ? (int)n : 0;
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static IEnumerable<JsonElement> List(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    // ------------------------------------------------------------------ Where A goes, and words

    /// <summary>The game's page: in Steam's own app when it's there, else on the web.</summary>
    public static string PageInSteam(int appId) => $"steam://store/{appId}";
    public static string Page(int appId) => $"https://store.steampowered.com/app/{appId}/";

    /// <summary>"₱329.00" as "₱329", so both prices fit under a poster.</summary>
    public static string Short(string price)
    {
        for (var i = 0; i + 2 < price.Length; i++)
            if (price[i] is '.' or ',' && price[i + 1] == '0' && price[i + 2] == '0' && (i + 3 == price.Length || !char.IsAsciiDigit(price[i + 3]))) return price.Remove(i, 3);
        return price;
    }

    /// <summary>"1.3M", "912K", "640"</summary>
    public static string Many(int n) => n switch
    {
        >= 999_500 => (n / 1e6).ToString(n < 9_950_000 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture) + "M",
        >= 1000 => (n / 1e3).ToString(n < 9_950 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture) + "K",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
