using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameAtlas.Core.ForYou;

/// <summary>One of Steam's sales or fests. <paramref name="Look"/>: the colours of our own art.</summary>
public sealed record BigSale(string Name, string Look, DateTimeOffset Starts, DateTimeOffset Ends)
{
    public string Key => $"{Name} {Starts:yyyy-MM-dd}";
    public bool IsOn(DateTimeOffset now) => Starts <= now && Ends > now;
}

/// <summary>Steam's own art for a sale, as paths on its image servers. <paramref name="Wide"/> has the title drawn in, <paramref name="Plain"/> hasn't.</summary>
public sealed record SaleArt(string Wide, string Plain);

/// <summary>The banner's words, and what A opens.</summary>
public sealed record SaleWords(BigSale? Sale, string Name, string When, string Button, string Url);

/// <summary>#451: when Steam's big sales and themed fests are. Steam has no feed for it, so it's a small list of ours: foryou/sales.json.</summary>
public sealed partial record SaleCalendar(List<BigSale> Sales, List<BigSale> Fests)
{
    /// <summary>The newest list; HEAD is the default branch.</summary>
    public const string Url = "https://raw.githubusercontent.com/bertology1/mirana/HEAD/foryou/sales.json";
    /// <summary>Steam's own announcements, for the art of a sale that's on.</summary>
    public const string ArtUrl = "https://store.steampowered.com/events/ajaxgetadjacentpartnerevents/?appid=593110&count_before=0&count_after=25&l=english";
    public const string Store = "https://store.steampowered.com/", Specials = "https://store.steampowered.com/specials";
    public const int MostComing = 4;

    public static SaleCalendar Empty { get; } = new([], []);

    public bool Fits => Sales.Concat(Fests).All(s => s is { Name.Length: > 0, Look: not null } && s.Starts < s.Ends);

    /// <summary>Null when it isn't a list of sales.</summary>
    public static SaleCalendar? Parse(string json)
    {
        try { return JsonSerializer.Deserialize(json, ShopJson.Default.SaleCalendar) is { Fits: true } c ? c : null; }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<BigSale> Ahead(List<BigSale> list, DateTimeOffset now) => list.Where(s => s.Ends > now).OrderBy(s => s.Starts);

    /// <summary>What's on now.</summary>
    public IReadOnlyList<BigSale> On(DateTimeOffset now) => [.. Sales.Concat(Fests).Where(s => s.IsOn(now))];

    /// <summary>The big sale that's on, or else the next one; null when none has been announced.</summary>
    public BigSale? Big(DateTimeOffset now) => Ahead(Sales, now).FirstOrDefault();

    /// <summary>The big sale after the banner's, large; the nearest fests; and the big sale after that. More fests where there's no sale to show.</summary>
    public IReadOnlyList<BigSale> ComingUp(DateTimeOffset now)
    {
        var sales = Ahead(Sales, now).Skip(1).Take(2).ToList();
        return [.. sales.Take(1), .. Ahead(Fests, now).Take(MostComing - sales.Count), .. sales.Skip(1)];
    }

    public SaleWords Words(DateTimeOffset now)
    {
        const string deals = "Browse today’s deals";
        if (Big(now) is not { } s) return new(null, "Steam deals", "No big sale announced yet", deals, Specials);
        if (!s.IsOn(now)) return new(s, s.Name, $"Next sale {InDays(DaysTo(s.Starts, now))} · {Span(s, now, "MMMM")}", deals, Specials);
        var left = DaysTo(s.Ends, now);
        return new(s, s.Name, left > 1 ? $"{left} days left" : $"Ends {InDays(left)}", "Browse the sale", Store);
    }

    /// <summary>A card's words: "In 82 days" and "Mar 18–25".</summary>
    public static (string Wait, string Dates) Card(BigSale s, DateTimeOffset now)
    {
        var wait = InDays(DaysTo(s.Starts, now));
        return (s.Starts <= now ? "On now" : char.ToUpperInvariant(wait[0]) + wait[1..], Span(s, now, "MMM"));
    }

    /// <summary>Days on the player's calendar, not hours.</summary>
    private static int DaysTo(DateTimeOffset at, DateTimeOffset now) => (at.ToOffset(now.Offset).Date - now.Date).Days;
    private static string InDays(int n) => n <= 0 ? "today" : n == 1 ? "tomorrow" : $"in {n} days";

    /// <summary>"March 18–25", "Jan 25–Feb 1"; the day first where the player's Windows has it so.</summary>
    private static string Span(BigSale s, DateTimeOffset now, string month)
    {
        var (a, b) = (s.Starts.ToOffset(now.Offset), s.Ends.ToOffset(now.Offset));
        var dayFirst = CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.StartsWith('d');
        string Day(DateTimeOffset d) => d.ToString(dayFirst ? $"%d {month}" : $"{month} %d");
        return a.Month != b.Month ? $"{Day(a)}–{Day(b)}" : dayFirst ? $"{a.Day}–{Day(b)}" : $"{Day(a)}–{b.Day}";
    }

    // ------------------------------------------------------------------ Steam's art

    [GeneratedRegex(@"^[0-9a-f]{40}\.(jpg|png|webp|gif)$")]
    private static partial Regex File();
    private static string Letters(string s) => new([.. s.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit)]);

    /// <summary>
    /// Each sale's art from Steam's announcements: the first with its name, made while it's on or the day before (last year's has the same
    /// name). The feed isn't documented: without an answer it understands, there's our own art. Throws <see cref="JsonException"/> when it isn't a list of events.
    /// </summary>
    public static Dictionary<string, SaleArt> Art(string json, IEnumerable<BigSale> on)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
            throw new JsonException("not a list of events");
        var found = new Dictionary<string, SaleArt>();
        foreach (var s in on)
        {
            var news = events.EnumerateArray().Select(e => (Event: e, At: SteamShop.Long(e, "rtime32_start_time")))
                .Where(x => SteamShop.Text(x.Event, "event_name") is { } name && Letters(name).Contains(Letters(s.Name))
                    && x.At > s.Starts.AddDays(-1).ToUnixTimeSeconds() && x.At < s.Ends.ToUnixTimeSeconds())
                .OrderBy(x => x.At).Select(x => x.Event).FirstOrDefault();
            if (news.ValueKind != JsonValueKind.Object || SteamShop.Text(news, "jsondata") is not { } inner || !ulong.TryParse(SteamShop.Text(news, "clan_steamid"), out var clan)) continue;
            try
            {
                using var data = JsonDocument.Parse(inner);
                string Path(string kind) => data.RootElement.TryGetProperty(kind, out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0
                    && list[0].ValueKind == JsonValueKind.String && File().IsMatch(list[0].GetString()!) ? $"images/{(uint)clan}/{list[0].GetString()}" : "";
                var art = new SaleArt(Path("localized_capsule_image"), Path("localized_title_image"));
                if (art.Wide.Length > 0 || art.Plain.Length > 0) found[s.Key] = art;
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        }
        return found;
    }
}
