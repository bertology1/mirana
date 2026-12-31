using System.Globalization;
using System.Net;
using GameAtlas.Core.ForYou;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#441, #451, #452, #454: Steam's answers, what's kept, and when it's asked.</summary>
public class ShopTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ga-shop-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = Start;
    private readonly Steam _steam = new();
    private const string Dates = """
        { "sales": [ { "name": "Winter Sale", "look": "winter", "starts": "2026-12-17T18:00:00Z", "ends": "2027-01-04T18:00:00Z" },
                     { "name": "Spring Sale", "look": "spring", "starts": "2027-03-18T17:00:00Z", "ends": "2027-03-25T17:00:00Z" } ],
          "fests": [ { "name": "Shop Keeper Fest", "look": "amber", "starts": "2027-01-25T18:00:00Z", "ends": "2027-02-01T18:00:00Z" } ] }
        """;

    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private Shop Make(string? account = "76561190000000001", string? country = "PH") => new(new HttpClient(_steam), _folder, Dates, () => _now) { Account = () => account, Country = () => country };

    /// <summary>Answers by what the address has in it, and remembers what was asked.</summary>
    private sealed class Steam : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        public readonly Dictionary<string, string> Answers = new()
        {
            ["GetWishlist"] = """{"response":{"items":[{"appid":30,"priority":2,"date_added":1},{"appid":20,"priority":1},{"appid":10,"priority":0}]}}""",
            ["GetItems"] = """
                {"response":{"store_items":[
                  {"success":1,"visible":true,"name":"Ten","appid":10,"best_purchase_option":{"discount_pct":50,"formatted_final_price":"₱329.00","formatted_original_price":"₱658.00","active_discounts":[{"discount_end_date":1799085600}]},"assets":{"asset_url_format":"steam/apps/10/${FILENAME}?t=1","library_capsule":"abc/library_600x900.jpg"}},
                  {"success":1,"visible":true,"name":"Twenty","appid":20,"best_purchase_option":{"discount_pct":50,"formatted_final_price":"₱100.00","formatted_original_price":"₱200.00"}},
                  {"success":1,"visible":true,"name":"Thirty","appid":30,"best_purchase_option":{"formatted_final_price":"₱500.00"}}]}}
                """,
            ["GetMostPlayedGames"] = Chart(("One", 1, 1, ""), ("Riser", 5, 50, ""), ("New", 20, 0, ""), ("Faller", 6, 3, "")),
            ["IStoreQueryService"] = """
                {"response":{"store_items":[
                  {"success":1,"visible":true,"type":0,"name":"Good","appid":70,"tagids":[19,21,122],"reviews":{"summary_filtered":{"review_count":200,"percent_positive":75}},"assets":{"asset_url_format":"steam/apps/70/${FILENAME}","library_capsule":"c.jpg"},"best_purchase_option":{"discount_pct":40,"formatted_final_price":"₱60.00","formatted_original_price":"₱100.00"}},
                  {"success":1,"visible":true,"type":0,"name":"Few","appid":71,"reviews":{"summary_filtered":{"review_count":199,"percent_positive":99}}},
                  {"success":1,"visible":true,"type":0,"name":"Bad","appid":72,"reviews":{"summary_filtered":{"review_count":9000,"percent_positive":74}}},
                  {"success":1,"visible":true,"type":0,"name":"Unknown","appid":73}]}}
                """,
            ["GetWeeklyTopSellers"] = Chart(("One", 1, 1, ""), ("Deck", 2, 2, "\"type\":10,"), ("Adult", 3, 3, "\"content_descriptorids\":[3],"), ("Four", 4, 6, "")),
        };
        public HttpStatusCode? Fails;

        public static string Chart(params (string Name, int Rank, int Before, string More)[] games) => "{\"response\":{\"ranks\":[" + string.Join(',', games.Select(g =>
            $$"""{"rank":{{g.Rank}},"last_week_rank":{{g.Before}},"peak_in_game":1311202,"item":{{{(g.More.Contains("\"type\"") ? "" : "\"type\":0,")}}{{g.More}}"success":1,"visible":true,"appid":{{g.Rank * 10}},"name":"{{g.Name}}","is_free":{{(g.Rank == 1 ? "true" : "false")}},"tagids":[19,21],"assets":{"asset_url_format":"steam/apps/{{g.Rank * 10}}/${FILENAME}","header":"header.jpg","library_hero":"library_hero.jpg"} } }""")) + "]}}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.ToString());
            lock (Asked) Asked.Add(url);
            if (Fails is { } f) return Task.FromResult(new HttpResponseMessage(f));
            var answer = Answers.FirstOrDefault(a => url.Contains(a.Key)).Value;
            return Task.FromResult(answer is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) });
        }
        public int Times(string what) => Asked.Count(a => a.Contains(what));
    }

    [Fact]
    public async Task What_steam_tells_is_shown_kept_and_asked_again_after_six_hours()
    {
        var shop = Make();
        Assert.Equal("Looking at your wishlist…", shop.WishlistSays().Title);
        await shop.LookAsync();
        var shown = shop.Now();
        Assert.Equal(["Twenty", "Ten"], shown.Sales.Select(s => s.Name)); // equal discounts: the wishlist's order
        Assert.Equal("steam/apps/10/abc/library_600x900.jpg?t=1", shown.Sales[1].Art);
        Assert.Equal(["One", "Riser", "Faller", "New"], shown.Charts[Chart.Playing].Select(g => g.Name));
        Assert.Equal(["Riser", "New"], shown.Charts[Chart.Trending].Select(g => g.Name)); // 50 → 5 before 101 → 20
        Assert.Equal(["One", "Four"], shown.Charts[Chart.Sellers].Select(g => g.Name)); // no hardware, no adults-only
        Assert.Equal([(int?)0, 45, -3, null], shown.Charts[Chart.Playing].Select(g => g.Moved));
        Assert.Equal("Free", shown.Charts[Chart.Playing][0].Price);
        Assert.Equal("steam/apps/10/library_hero.jpg", shown.Charts[Chart.Playing][0].Art);
        Assert.Equal("steam/apps/50/header.jpg", shown.Charts[Chart.Playing][1].Art);

        _now = Start.AddHours(3);
        var again = Make(); // a restart
        Assert.Equal("Wishlist prices updated 3 h ago", again.Now().DealsAge(_now));
        Assert.Equal("Charts updated 3 h ago", again.Now().ChartsAge(_now));
        await again.LookAsync();
        Assert.Equal(1, _steam.Times("GetWishlist"));
        _now = Start.AddHours(6);
        await again.LookAsync();
        Assert.Equal((2, 2, 2), (_steam.Times("GetWishlist"), _steam.Times("GetMostPlayedGames"), _steam.Times("GetWeeklyTopSellers")));
    }

    [Fact]
    public async Task Popular_games_are_asked_once_a_week_and_their_prices_every_six_hours()
    {
        var shop = Make();
        Assert.Equal("Asking Steam… This can take up to a minute.", shop.LikesSays());
        await shop.LookAsync();
        var shown = shop.Now();
        var good = Assert.Single(shown.Popular); // enough reviews, and good ones
        Assert.Equal((70, "Good", "steam/apps/70/c.jpg", 75), (good.AppId, good.Name, good.Art, good.Good));
        Assert.Equal([19, 21, 122], good.Tags);
        Assert.Equal(40, shown.Prices[70].Off);
        Assert.Equal(8, _steam.Times("IStoreQueryService")); // four pages, each way
        Assert.DoesNotContain(_steam.Asked, a => a.Contains("IStoreQueryService") && a.Contains("76561190000000001"));

        _now = Start.AddDays(2);
        var again = Make();
        Assert.Equal("Suggestions updated 2 days ago", again.Now().LikesAge(_now));
        Assert.Empty(again.Now().Prices); // no known end, and a day old
        await again.LookAsync();
        Assert.Equal(12, _steam.Times("IStoreQueryService"));
        Assert.Equal("Nothing popular is like the games you play right now.", again.LikesSays());
        _now = Start.AddDays(7);
        await again.LookAsync();
        Assert.Equal(20, _steam.Times("IStoreQueryService"));
    }

    [Fact]
    public async Task Nothing_is_asked_during_a_game_offline_or_without_a_country()
    {
        var shop = Make();
        shop.GameRuns = () => true;
        await shop.LookAsync();
        shop.GameRuns = () => false;
        shop.Online = () => false;
        await shop.LookAsync();
        Assert.Empty(_steam.Asked);
        Assert.Equal("Your device is offline", shop.WishlistSays().Title);
        var nowhere = Make(country: null);
        await nowhere.LookAsync();
        Assert.Equal(0, _steam.Times("api.steampowered.com"));
        Assert.Equal("Windows has no country set", nowhere.WishlistSays().Title);
    }

    [Fact]
    public async Task After_a_failure_it_waits_half_an_hour_and_what_was_kept_stays()
    {
        var shop = Make();
        await shop.LookAsync();
        _now = Start.AddHours(7);
        _steam.Fails = HttpStatusCode.ServiceUnavailable;
        _steam.Asked.Clear();
        await shop.LookAsync();
        await shop.LookAsync();
        Assert.Equal(1, _steam.Times("GetWishlist"));
        Assert.Equal(2, shop.Now().Sales.Count);
    }

    [Fact]
    public async Task An_offer_that_ended_is_gone_also_offline()
    {
        var shop = Make();
        await shop.LookAsync();
        shop.Online = () => false;
        _now = Start.AddHours(25);
        Assert.Equal(["Ten"], shop.Now().Sales.Select(s => s.Name)); // Twenty has no known end
        _now = DateTimeOffset.FromUnixTimeSeconds(1799085600);
        Assert.Empty(shop.Now().Sales);
    }

    [Fact]
    public async Task Each_account_has_its_own_wishlist_and_a_private_one_says_so()
    {
        await Make().LookAsync();
        var other = Make("76561190000000002");
        Assert.Empty(other.Now().Sales);
        _steam.Answers["GetWishlist"] = """{"response":{}}""";
        await other.LookAsync();
        Assert.Equal("Steam shares no wishlist for your account", other.WishlistSays().Title);
        Assert.Equal("", other.Now().DealsAge(_now));
        _now = Start.AddMinutes(6); // the player may be changing it right now
        var asked = _steam.Times("GetWishlist");
        await other.LookAsync();
        Assert.Equal(asked + 1, _steam.Times("GetWishlist"));
        Assert.Equal("No Steam account on this device", Make(account: null).WishlistSays().Title);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"At":"2026-12-31T00:00:00Z","Value":null}""")]
    [InlineData("""{"At":"2026-12-31T00:00:00Z","Value":[{"AppId":5}]}""")]
    public void A_damaged_file_counts_as_empty(string text)
    {
        Directory.CreateDirectory(_folder);
        foreach (var name in (string[])["wishlist-76561190000000001", "played", "sellers", "popular", "prices", "sale-dates", "sale-art"]) File.WriteAllText(Path.Combine(_folder, name + ".json"), text);
        var shown = Make().Now();
        Assert.Empty(shown.Sales);
        Assert.All(shown.Charts.Values, Assert.Empty);
        Assert.Empty(shown.Popular);
        Assert.Empty(shown.Prices);
        Assert.Equal("Winter Sale", shown.Calendar.Big(_now)!.Name);
    }

    [Fact]
    public async Task Only_what_was_never_there_comes_in_while_a_tab_is_open()
    {
        var shop = Make();
        var empty = shop.Now();
        await shop.LookAsync();
        var first = empty.Fill(shop.Now());
        Assert.Equal(2, first.Sales.Count);
        var later = shop.Now() with { Sales = [], SalesAt = null };
        Assert.Same(first.Sales, first.Fill(later).Sales);
        Assert.Equal(first.SalesAt, first.Fill(later).SalesAt);
    }

    [Fact]
    public void Requests_name_only_the_account_number_the_games_and_the_country()
    {
        Assert.Equal("""https://api.steampowered.com/IWishlistService/GetWishlist/v1/?input_json={"steamid":"765"}""", Uri.UnescapeDataString(SteamShop.WishlistUrl("765")));
        foreach (var url in (string[])[SteamShop.ItemsUrl([1, 2], "PH", true), SteamShop.ItemsUrl([1], "PH", false), SteamShop.ChartUrl(SteamShop.MostPlayed, "PH"), SteamShop.ChartUrl(SteamShop.TopSellers, "PH"), SteamShop.PopularUrl(1, "PH", false), SteamShop.PopularUrl(3, "PH", true)])
        {
            using var json = System.Text.Json.JsonDocument.Parse(Uri.UnescapeDataString(url[(url.IndexOf('=') + 1)..]));
            Assert.Equal("PH", json.RootElement.GetProperty("context").GetProperty("country_code").GetString());
        }
        Assert.Null(SteamShop.Country("001"));
        Assert.Equal("PH", SteamShop.Country("ph"));
    }

    [Theory]
    [InlineData("₱329.00", "₱329")]
    [InlineData("59,00€", "59€")]
    [InlineData("$1,000.00", "$1,000")]
    [InlineData("$19.99", "$19.99")]
    public void Prices_lose_their_empty_cents(string price, string shown) => Assert.Equal(shown, SteamShop.Short(price));

    [Theory]
    [InlineData(1311202, "1.3M")]
    [InlineData(912_400, "912K")]
    [InlineData(8_250, "8.3K")]
    [InlineData(999_900, "1M")]
    [InlineData(640, "640")]
    public void Players_are_short(int n, string shown) => Assert.Equal(shown, SteamShop.Many(n));

    [Fact]
    public void The_banner_and_coming_up_have_plain_words()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            var dates = SaleCalendar.Parse(Dates)!;
            Assert.Equal(("Winter Sale", "4 days left", "Browse the sale"), (dates.Words(_now).Name, dates.Words(_now).When, dates.Words(_now).Button));
            Assert.Equal("Ends tomorrow", dates.Words(Start.AddDays(3)).When);
            var after = new DateTimeOffset(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal("Next sale in 72 days · March 18–25", dates.Words(after).When);
            Assert.Equal(["Spring Sale", "Shop Keeper Fest"], dates.ComingUp(_now).Select(s => s.Name));
            Assert.Equal(("In 25 days", "Jan 25–Feb 1"), SaleCalendar.Card(dates.Fests[0], _now));
            Assert.Equal("No big sale announced yet", dates.Words(Start.AddYears(1)).When);
            Assert.Empty(dates.ComingUp(Start.AddYears(1))); // a sale that has ended is never shown
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void The_dates_that_ship_are_in_order_and_have_a_known_look()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "foryou", "sales.json"))) dir = Path.GetDirectoryName(dir)!;
        var dates = SaleCalendar.Parse(File.ReadAllText(Path.Combine(dir, "foryou", "sales.json")));
        Assert.NotNull(dates);
        Assert.All(dates.Sales, s => Assert.Contains(s.Look, (string[])["winter", "spring", "summer", "autumn"]));
        Assert.All(dates.Fests, s => Assert.Contains(s.Look, (string[])["violet", "amber", "teal", "rose"]));
    }

    [Fact]
    public void Steams_art_is_the_first_announcement_with_the_sales_name()
    {
        const string hash = "84fc04d1f2bbb15ace64ccf15e426e174026ae24";
        string Event(string name, long at, string image) => $$"""{"event_name":"{{name}}","rtime32_start_time":{{at}},"clan_steamid":"103582791457287600","jsondata":"{\"localized_capsule_image\":[\"{{image}}\",null],\"localized_title_image\":[null]}"}""";
        var sale = SaleCalendar.Parse(Dates)!.Sales[0];
        var start = sale.Starts.ToUnixTimeSeconds();
        var json = "{\"events\":[" + string.Join(',', Event("The Steam Winter Sale is here!", start - 100, hash + ".jpg"), Event("Steam Winter Sale 2025", start - 31_000_000, new string('a', 40) + ".jpg"), Event("Steam Client Update", start, "x")) + "]}";
        var art = Assert.Single(SaleCalendar.Art(json, [sale]));
        Assert.Equal($"images/{103582791457287600UL & 0xFFFFFFFF}/{hash}.jpg", art.Value.Wide);
        Assert.Equal("", art.Value.Plain);
        Assert.Empty(SaleCalendar.Art("{\"events\":[" + Event("Winter Sale", start, "../../x.jpg") + "]}", [sale]));
    }

    [Fact]
    public void Pictures_go_when_there_are_too_many_or_they_are_no_longer_needed()
    {
        var folder = Path.Combine(_folder, "pictures");
        Directory.CreateDirectory(folder);
        foreach (var (name, days) in new[] { ("old", 20), ("mid", 3), ("new", 1) })
        {
            File.WriteAllBytes(Path.Combine(folder, name), new byte[100]);
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), Start.AddDays(-days).UtcDateTime);
        }
        var pictures = new ShopPictures(new HttpClient(_steam), folder);
        pictures.Prune(Start);
        Assert.Equal(["mid", "new"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
        pictures.Prune(Start, most: 150);
        Assert.Equal(["new"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }
}
