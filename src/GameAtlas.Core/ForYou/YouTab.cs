using GameAtlas.Core.Analytics;
using GameAtlas.Core.HomeInfo;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.ForYou;

/// <param name="Watts">The whole device's; null when the battery's size isn't known.</param>
public sealed record GamePower(Game Game, double PercentPerHour, double? Watts)
{
    /// <summary>"24 W", or "24% an hour" without the battery's size.</summary>
    public string Draw => Watts is { } w ? $"{Math.Round(w):0} W" : $"{Math.Round(PercentPerHour):0}% an hour";

    /// <summary>"about 3.1 h": what a full charge lasts.</summary>
    public string Lasts => 100 / PercentPerHour is var h && h < 10 ? $"about {h.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} h" : $"about {Math.Round(h):0} h";
}

/// <summary>#453: a figure under Device health: "88%", "44 of 50 Wh" and how full its bar is; null for no bar.</summary>
public sealed record DeviceFigure(string Name, string Kind, string Value, string? More, double? Share);

/// <summary>#453: what the You tab shows, from the library, the recorded sessions, the achievements and Windows' battery report. Nothing here is sent anywhere.</summary>
public static class YouTab
{
    public const int MostGames = 20, MostPower = 4;

    /// <summary>A game to go back to: played for an hour or more, not beaten, and left alone for two weeks. The last one played of those that are installed; without one, of the others.</summary>
    public static Game? PickUpAgain(AnalyticsInput input, IReadOnlyList<GameProgress> progress)
    {
        var done = progress.Where(p => p.Status is PlayStatus.Beaten or PlayStatus.Completed or PlayStatus.Abandoned).Select(p => p.GameId).ToHashSet();
        var minutes = progress.GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First().Minutes);
        var last = LastPlayed(input);
        return input.Games.Where(g => (g.IsInstalled || g.Install == InstallState.NotInstalled) && !done.Contains(g.Id) && Math.Max(minutes.GetValueOrDefault(g.Id), g.PlaytimeMinutes ?? 0) >= 60
                && last.GetValueOrDefault(g.Id) is { } at && at < input.Now.AddDays(-14))
            .OrderByDescending(g => g.IsInstalled).ThenByDescending(g => last[g.Id]).FirstOrDefault();
    }

    /// <summary>By the store or by Game Atlas, whichever is later.</summary>
    public static Dictionary<string, DateTimeOffset?> LastPlayed(AnalyticsInput input)
    {
        var sessions = input.Sessions.GroupBy(s => s.GameId).ToDictionary(g => g.Key, g => (DateTimeOffset?)g.Max(s => s.End));
        return input.Games.DistinctBy(g => g.Id).ToDictionary(g => g.Id, g => new[] { g.LastPlayed, sessions.GetValueOrDefault(g.Id) }.Max());
    }

    /// <summary>Hours in the last two weeks by game id: what Game Atlas recorded or what Steam counted, whichever is more.</summary>
    public static IReadOnlyDictionary<string, double> RecentHours(AnalyticsInput input)
    {
        var since = input.Now.AddDays(-14);
        var hours = input.Sessions.Where(s => s.End > since).GroupBy(s => s.GameId).ToDictionary(g => g.Key, g => g.Sum(s => (s.End - (s.Start > since ? s.Start : since)).TotalHours));
        foreach (var (id, minutes) in input.Recent ?? new Dictionary<string, int>()) hours[id] = Math.Max(hours.GetValueOrDefault(id), minutes / 60.0);
        return hours;
    }

    /// <summary>The most played games of the last two weeks, at most two.</summary>
    public static IReadOnlyList<(Game Game, double Hours)> MostPlayed(AnalyticsInput input)
    {
        var byGame = input.Games.DistinctBy(g => g.Id).ToDictionary(g => g.Id);
        return [.. RecentHours(input).Where(x => byGame.ContainsKey(x.Key) && x.Value > 1 / 60.0).Select(x => (Game: byGame[x.Key], Hours: x.Value)).OrderByDescending(x => x.Hours).Take(2)];
    }

    /// <summary>The whole device's power per game over the last 30 days, the heaviest first. Needs 30 minutes on battery in all.</summary>
    public static IReadOnlyList<GamePower> Power(AnalyticsInput input, int most = MostPower)
    {
        var full = input.Battery?.FullChargeCapacity / 1000.0;
        return [.. AnalyticsCalculator.DrainByGame(input with { Sessions = [.. input.Sessions.Where(s => s.End > input.Now.AddDays(-30))] })
            .Where(d => d.Hours >= 0.5).Take(most).Select(d => new GamePower(d.Game, d.PercentPerHour, full is > 0 ? full * d.PercentPerHour / 100 : null))];
    }

    /// <summary>A figure the device doesn't report isn't there.</summary>
    public static IReadOnlyList<DeviceFigure> Device(BatteryHealth? battery, IReadOnlyList<DriveSpace> drives)
    {
        var list = new List<DeviceFigure>();
        if (battery is { Health: > 0 } b)
        {
            string Wh(long mwh) => (mwh / 1000.0).ToString(b.DesignCapacity < 60_000 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture);
            list.Add(new("Battery health", "battery", $"{Math.Round(b.Health * 100):0}%", $"{Wh(b.FullChargeCapacity)} of {Wh(b.DesignCapacity)} Wh", b.Health));
            if (b.CycleCount is > 0 and var cycles) list.Add(new("Charge cycles", "cycles", $"{cycles}", null, null));
        }
        void Room(DriveSpace? d, string name, string kind)
        {
            if (d is { Total: > 0 }) list.Add(new(name, kind, Size(d.Free), $"free of {Size(d.Total)}", 1 - (double)d.Free / d.Total));
        }
        Room(drives.FirstOrDefault(d => d.System), "Internal storage", "drive");
        if (drives.FirstOrDefault(d => d.Card) is { } card) Room(card, "SD card", "card");
        else if (drives.FirstOrDefault(d => !d.System) is { } other) Room(other, other.Name, "drive");
        return list;
    }

    /// <summary>"212 GB", "1 TB", as Windows counts them.</summary>
    public static string Size(long bytes)
    {
        var gb = bytes / (double)(1L << 30);
        var c = System.Globalization.CultureInfo.InvariantCulture;
        return gb >= 999.5 ? (gb / 1024).ToString("0.#", c) + " TB" : gb.ToString(gb < 10 ? "0.#" : "0", c) + " GB";
    }

    /// <summary>"40 min", "4.2 h", "112 h".</summary>
    public static string Hours(double hours) => hours * 60 < 59.5 ? $"{Math.Max(1, Math.Round(hours * 60)):0} min"
        : hours < 9.95 ? hours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " h" : $"{Math.Round(hours):0} h";
}
