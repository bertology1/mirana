using System.Globalization;
using System.Text.Json.Serialization;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.HomeInfo;

/// <summary>The cards Home's info ticker can cycle through (#334). Activity and problems always show.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TickerCardKind>))]
public enum TickerCardKind { Storage, Updates, Today, Battery, Releases }

/// <summary>Settings › Appearance › Home screen › Info ticker (#334): the main switch and one per cycle card.</summary>
public sealed class TickerSettings
{
    public bool On { get; set; } = true;
    public List<TickerCardKind> Hidden { get; set; } = [];

    public bool Shows(TickerCardKind kind) => On && !Hidden.Contains(kind);
    public TickerSettings Copy() => new() { On = On, Hidden = [.. Hidden] };
}

/// <summary>A drive as the ticker sees it. Games is the bytes the library's installed games take on it, when known. Card: an SD card or another drive that comes out.</summary>
public sealed record DriveSpace(string Name, long Total, long Free, long Games = 0, bool System = false, bool Card = false);

/// <summary>The battery now: null on a desktop.</summary>
public sealed record BatteryNow(int Percent, bool Charging);

/// <summary>
/// One ticker card: a Segoe Fluent glyph, a title and a second line. Problem cards are amber and announced.
/// Used and GamesShare (0–1 of the drive) draw the storage bar.
/// </summary>
public sealed record TickerCard(string Key, TickerCardKind? Kind, string Glyph, string Title, string? Detail, bool Problem = false,
    double? Used = null, double? GamesShare = null);

public sealed record TickerInput(
    IReadOnlyList<DriveSpace> Drives,
    IReadOnlyList<Game> Games,
    IReadOnlyList<PlaySession> Sessions,
    BatteryNow? Battery,
    IReadOnlyList<ForYou.Reminder> Reminders,
    DateTimeOffset Now);

/// <summary>
/// #334: what Home's bottom-left says when nothing is running. Problems first (amber, they stay), then the cycle,
/// only cards with something to say, in a fixed order.
/// </summary>
public static class InfoTicker
{
    public const long LowBytes = 10L * 1024 * 1024 * 1024;
    public const double LowShare = 0.05;
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan StopsAfter = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(250);
    /// <summary>Battery estimates need at least this many sessions on battery with a drain figure.</summary>
    public const int BatterySessions = 3;

    public static readonly IReadOnlyList<(TickerCardKind Kind, string Name)> CardNames =
    [
        (TickerCardKind.Storage, "Storage"),
        (TickerCardKind.Updates, "Updates waiting"),
        (TickerCardKind.Today, "Play time today"),
        (TickerCardKind.Battery, "Battery time left"),
        (TickerCardKind.Releases, "Release reminders"),
    ];

    public static bool IsLow(DriveSpace d) => d.Total > 0 && (d.Free < LowBytes || (double)d.Free / d.Total < LowShare);

    /// <summary>Problems the ticker adds itself (low storage). Failed installs and missing files come as activities.</summary>
    public static IReadOnlyList<TickerCard> Problems(TickerInput input) =>
        [.. input.Drives.Where(IsLow).OrderByDescending(d => d.System).Select(d => new TickerCard(
            "low:" + d.Name, null, "\uEDA2", $"{d.Name} is almost full", $"{Size(d.Free)} free", Problem: true,
            Used: Share(d.Total - d.Free, d.Total), GamesShare: Share(d.Games, d.Total)))];

    /// <summary>The cycle, in order, leaving out cards that are switched off or have nothing to say.</summary>
    public static IReadOnlyList<TickerCard> Cycle(TickerInput input, TickerSettings settings)
    {
        if (!settings.On) return [];
        var cards = new List<TickerCard>();
        if (settings.Shows(TickerCardKind.Storage) && Storage(input.Drives) is { } s) cards.Add(s);
        if (settings.Shows(TickerCardKind.Updates) && Updates(input.Games) is { } u) cards.Add(u);
        if (settings.Shows(TickerCardKind.Today) && Today(input) is { } t) cards.Add(t);
        if (settings.Shows(TickerCardKind.Battery) && Battery(input) is { } b) cards.Add(b);
        if (settings.Shows(TickerCardKind.Releases) && Releases(input) is { } r) cards.Add(r);
        return cards;
    }

    /// <summary>"Internal SSD: 212 GB free of 1 TB", with the other drives on the second line.</summary>
    public static TickerCard? Storage(IReadOnlyList<DriveSpace> drives)
    {
        var main = drives.FirstOrDefault(d => d.System) ?? drives.FirstOrDefault();
        if (main is null || main.Total <= 0) return null;
        var others = drives.Where(d => d != main && d.Total > 0).Select(d => $"{d.Name} {Size(d.Free)} free").ToList();
        var detail = others.Count > 0
            ? string.Join(" · ", others)
            : main.Games > 0 ? $"Games use {Size(main.Games)}" : null;
        return new TickerCard("storage", TickerCardKind.Storage, "\uEDA2", $"{main.Name}: {Size(main.Free)} free of {Size(main.Total)}", detail,
            Used: Share(main.Total - main.Free, main.Total), GamesShare: Share(main.Games, main.Total));
    }

    /// <summary>"3 game updates waiting · 4.8 GB" (the size when the stores have worked it out).</summary>
    public static TickerCard? Updates(IReadOnlyList<Game> games)
    {
        var waiting = games.Where(g => g.Install == InstallState.UpdateAvailable).ToList();
        if (waiting.Count == 0) return null;
        var bytes = waiting.Sum(g => g.UpdateBytes ?? 0);
        var title = waiting.Count == 1 ? "1 game update waiting" : $"{waiting.Count} game updates waiting";
        if (bytes > 0) title += $" · {Size(bytes)}";
        var names = string.Join(", ", waiting.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).Take(3).Select(g => g.Title));
        if (waiting.Count > 3) names += $" and {waiting.Count - 3} more";
        return new TickerCard("updates", TickerCardKind.Updates, "\uE896", title, names);
    }

    /// <summary>"Played 1 h 12 m today", "This week 6 h · most played Hades". Nothing on a day without play.</summary>
    public static TickerCard? Today(TickerInput input)
    {
        var day = input.Now.LocalDateTime.Date;
        var weekStart = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        TimeSpan Within(PlaySession s, DateTime from)
        {
            var start = s.Start.LocalDateTime < from ? from : s.Start.LocalDateTime;
            var end = s.End.LocalDateTime;
            return end > start ? end - start : TimeSpan.Zero;
        }
        var today = input.Sessions.Aggregate(TimeSpan.Zero, (t, s) => t + Within(s, day));
        if (today < TimeSpan.FromMinutes(1)) return null;
        var week = input.Sessions.Where(s => s.End.LocalDateTime > weekStart).ToList();
        var weekTime = week.Aggregate(TimeSpan.Zero, (t, s) => t + Within(s, weekStart));
        var top = week.GroupBy(s => s.GameId).OrderByDescending(g => g.Sum(s => Within(s, weekStart).Ticks)).FirstOrDefault()?.Key;
        var topTitle = top is null ? null : input.Games.FirstOrDefault(g => g.Id == top)?.Title;
        var detail = $"This week {Hours(weekTime)}" + (topTitle is null ? "" : $" · most played {topTitle}");
        return new TickerCard("today", TickerCardKind.Today, "\uE916", $"Played {Hours(today)} today", detail);
    }

    /// <summary>
    /// "About 2 h 10 m left" from the average drain of recent games on battery. On battery only: hidden while
    /// charging, on a desktop, or with fewer than <see cref="BatterySessions"/> sessions to go by.
    /// </summary>
    public static TickerCard? Battery(TickerInput input)
    {
        if (input.Battery is not { Charging: false } battery || battery.Percent <= 0) return null;
        var drains = input.Sessions.OrderByDescending(s => s.End).Select(s => s.DrainPerHour).OfType<double>().Where(d => d > 0).Take(10).ToList();
        if (drains.Count < BatterySessions) return null;
        var left = TimeSpan.FromHours(battery.Percent / drains.Average());
        return new TickerCard("battery", TickerCardKind.Battery, "\uE859", $"About {Hours(left)} left",
            $"Playing, from your last {drains.Count} games on battery");
    }

    /// <summary>The nearest release you asked to be reminded of, within a week (not past, not TBA).</summary>
    public static TickerCard? Releases(TickerInput input)
    {
        var today = DateOnly.FromDateTime(input.Now.LocalDateTime);
        var next = input.Reminders
            .Select(r => (r, Date: !r.Tba && DateOnly.TryParse(r.Released, CultureInfo.InvariantCulture, out var d) ? d : (DateOnly?)null))
            .Where(x => x.Date is { } d && d >= today && d.DayNumber - today.DayNumber <= 7)
            .OrderBy(x => x.Date).ToList();
        if (next.Count == 0) return null;
        var (first, date) = next[0];
        var days = date!.Value.DayNumber - today.DayNumber;
        var when = days switch { 0 => "Out today", 1 => "Out tomorrow", _ => $"Out in {days} days" };
        var more = next.Count > 1 ? $" · {next.Count - 1} more this week" : "";
        return new TickerCard("releases", TickerCardKind.Releases, "\uE787", $"{when}: {first.Title}",
            date.Value.ToString("dddd d MMMM", CultureInfo.CurrentCulture) + more);
    }

    /// <summary>Which card shows after <paramref name="current"/>: problems first in turn, then the cycle.</summary>
    public static int Next(int current, int count) => count <= 0 ? -1 : (current + 1) % count;

    /// <summary>"212 GB", "1 TB", "4.8 GB", "820 MB" (decimal units, as Windows' Settings shows drives).</summary>
    public static string Size(long bytes)
    {
        const double gb = 1e9, tb = 1e12;
        if (bytes >= tb) return Trim(bytes / tb) + " TB";
        if (bytes >= 10 * gb) return Math.Round(bytes / gb).ToString(CultureInfo.InvariantCulture) + " GB";
        if (bytes >= gb) return Trim(bytes / gb) + " GB";
        return Math.Max(0, Math.Round(bytes / 1e6)).ToString(CultureInfo.InvariantCulture) + " MB";
    }

    private static string Trim(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"1 h 12 m", "45 m", "6 h".</summary>
    public static string Hours(TimeSpan t)
    {
        var total = (int)Math.Round(t.TotalMinutes);
        var h = total / 60;
        var m = total % 60;
        return h == 0 ? $"{Math.Max(1, m)} m" : m == 0 ? $"{h} h" : $"{h} h {m} m";
    }

    private static double? Share(long part, long total) => total > 0 && part > 0 ? Math.Clamp((double)part / total, 0, 1) : null;
}
