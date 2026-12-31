using GameAtlas.Core.Models;

namespace GameAtlas.Core.Analytics;

/// <summary>Everything Analytics reads (#76–#81), gathered once per refresh.</summary>
public sealed record AnalyticsInput(
    IReadOnlyList<Game> Games,
    IReadOnlyDictionary<string, GameAchievements> Achievements,
    CuratedGames Curated,
    IReadOnlyList<PlaySession> Sessions,
    BatteryHealth? Battery,
    int? BatteryPercentNow,
    IReadOnlyDictionary<string, PlayStatus> StatusOverrides,
    IReadOnlySet<string> TrackAnyway,
    DateTimeOffset Now,
    ForYou.ForYouShelves? Shelves = null,
    IReadOnlyList<ForYou.Reminder>? Reminders = null,
    /// <summary>#453: minutes in the last two weeks by game id, from Steam's own totals: also for games started elsewhere.</summary>
    IReadOnlyDictionary<string, int>? Recent = null,
    /// <summary>#453: what the player owns besides <see cref="Games"/> (hidden, or not listed), so it's never suggested: game ids and <see cref="ForYou.InstallPicks.Key"/>s.</summary>
    IReadOnlySet<string>? Owned = null);

public sealed record MostPlayed(IReadOnlyList<(Game Game, double Hours)> Top, bool FromSessions);

public sealed record BeatRate(int Beaten, int Started, IReadOnlyDictionary<PlayStatus, int> ByStatus, int EndingsFound)
{
    public double Rate => Started > 0 ? (double)Beaten / Started : 0;
}

public sealed record LatestAchievement(Game Game, Achievement Achievement, int ThisWeek, GameProgress Progress);

public sealed record GameDrain(Game Game, double PercentPerHour, TimeSpan FullCharge, string? Profile, double Hours);

public sealed record ExpeditionSlide(string Kicker, string Big, string Line, IReadOnlyList<(string Value, string Label)> Stats, Game? Game);

public sealed record Expedition(string Title, bool SinceInstalled, double Hours, int GamesBeaten, IReadOnlyList<ExpeditionSlide> Slides);

/// <summary>
/// The numbers behind the Analytics tab (#76–#81). Pure functions of <see cref="AnalyticsInput"/>, so they're tested
/// without Windows. Rules: Beaten is set when an ending achievement unlocks; Completed only at 100 % of achievements;
/// progress never shows above 100 %; progress to the first ending uses chapter achievements first, then play time
/// against a main-story length (then it's "Estimated").
/// </summary>
public static class AnalyticsCalculator
{
    public static GameProgress Progress(Game game, AnalyticsInput input)
    {
        var ach = input.Achievements.GetValueOrDefault(game.Id);
        var cur = input.Curated.Find(game.Id);
        var unlocked = ach?.List.Where(a => a.Unlocked).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var total = ach?.Total ?? 0;
        double? completion = total > 0 ? Math.Min(1, (double)unlocked.Count / total) : null;
        var endingsTotal = cur?.EndingTotal ?? 0;
        var endingsFound = Math.Min(endingsTotal, cur?.Endings.Count(unlocked.Contains) ?? 0);
        int? chapter = null, chapters = null;
        double? toFirst = null;
        var estimated = false;
        var minutes = Math.Max(game.PlaytimeMinutes ?? 0, (int)Math.Round(input.Sessions.Where(s => s.GameId == game.Id).Sum(s => s.Length.TotalMinutes)));
        if (cur is { Chapters.Count: > 0 } && ach is not null)
        {
            chapters = cur.Chapters.Count;
            chapter = cur.Chapters.Count(unlocked.Contains);
            toFirst = (double)chapter.Value / chapters.Value;
        }
        else if (cur?.MainStoryHours is > 0 && minutes > 0)
        {
            toFirst = Math.Min(0.99, minutes / 60.0 / cur.MainStoryHours.Value); // play time alone never says "done"
            estimated = true;
        }
        if (endingsFound > 0) toFirst = 1;
        if (toFirst is { } t) toFirst = Math.Clamp(t, 0, 1);

        var multiplayer = cur?.MultiplayerOnly == true;
        var status =
            completion >= 1 ? PlayStatus.Completed
            : endingsFound > 0 ? PlayStatus.Beaten
            : multiplayer && !input.TrackAnyway.Contains(game.Id) ? PlayStatus.NotTracked
            : minutes > 0 || unlocked.Count > 0 ? PlayStatus.Playing
            : PlayStatus.NotStarted;
        if (input.StatusOverrides.TryGetValue(game.Id, out var chosen))
            status = chosen == PlayStatus.Completed && completion < 1 ? PlayStatus.Beaten : chosen; // Completed is 100 % only
        return new GameProgress(game.Id, game.Title, status, minutes, completion, unlocked.Count, total, endingsFound, endingsTotal,
            chapter, chapters, toFirst, estimated, multiplayer);
    }

    public static IReadOnlyList<GameProgress> AllProgress(AnalyticsInput input) =>
        input.Games.Select(g => Progress(g, input)).ToList();

    /// <summary>Top 5 by hours in the last 30 days, from recorded sessions; before any, the recently played by total hours.</summary>
    public static MostPlayed MostPlayed(AnalyticsInput input)
    {
        var since = input.Now.AddDays(-30);
        var byGame = input.Games.ToDictionary(g => g.Id);
        var recent = input.Sessions.Where(s => s.End > since && byGame.ContainsKey(s.GameId))
            .GroupBy(s => s.GameId)
            .Select(g => (Game: byGame[g.Key], Hours: g.Sum(s => (s.End - (s.Start > since ? s.Start : since)).TotalHours)))
            .Where(x => x.Hours > 0)
            .OrderByDescending(x => x.Hours).Take(5).ToList();
        if (recent.Count > 0) return new MostPlayed(recent, true);
        var fallback = input.Games.Where(g => g.LastPlayed > since && g.PlaytimeMinutes > 0)
            .OrderByDescending(g => g.PlaytimeMinutes).Take(5)
            .Select(g => (g, g.PlaytimeMinutes!.Value / 60.0)).ToList();
        return new MostPlayed(fallback, false);
    }

    public static BeatRate BeatRate(IReadOnlyList<GameProgress> all)
    {
        var by = Enum.GetValues<PlayStatus>().ToDictionary(s => s, s => all.Count(p => p.Status == s));
        var beaten = by[PlayStatus.Beaten] + by[PlayStatus.Completed];
        var started = beaten + by[PlayStatus.Playing] + by[PlayStatus.Abandoned];
        return new BeatRate(beaten, started, by, all.Sum(p => p.EndingsFound));
    }

    public static LatestAchievement? Latest(AnalyticsInput input)
    {
        var byGame = input.Games.ToDictionary(g => g.Id);
        var all = input.Achievements.Values.Where(a => byGame.ContainsKey(a.GameId))
            .SelectMany(a => a.List.Where(x => x.Unlocked && x.UnlockedAt is not null).Select(x => (a.GameId, x))).ToList();
        if (all.Count == 0) return null;
        var (gameId, latest) = all.MaxBy(x => x.x.UnlockedAt!.Value);
        var week = all.Count(x => x.x.UnlockedAt > input.Now.AddDays(-7));
        return new LatestAchievement(byGame[gameId], latest, week, Progress(byGame[gameId], input));
    }

    /// <summary>Average drain per game, weighted by time on battery (#79). Needs 10 minutes on battery.</summary>
    public static IReadOnlyList<GameDrain> DrainByGame(AnalyticsInput input)
    {
        var byGame = input.Games.ToDictionary(g => g.Id);
        return input.Sessions.Where(s => s.DrainPerHour is not null && byGame.ContainsKey(s.GameId))
            .GroupBy(s => s.GameId)
            .Select(g =>
            {
                var hours = g.Sum(s => s.Length.TotalHours);
                var drain = g.Sum(s => s.DrainPerHour!.Value * s.Length.TotalHours) / hours;
                var profile = g.Where(s => s.Profile is not null).GroupBy(s => s.Profile).MaxBy(p => p.Count())?.Key;
                return new GameDrain(byGame[g.Key], drain, drain > 0 ? TimeSpan.FromHours(100 / drain) : TimeSpan.Zero, profile, hours);
            })
            .Where(d => d.PercentPerHour > 0)
            .OrderByDescending(d => d.PercentPerHour).ToList();
    }

    /// <summary>Average drain over every session on battery, %/h.</summary>
    public static double? AverageDrain(AnalyticsInput input)
    {
        var s = input.Sessions.Where(x => x.DrainPerHour is not null).ToList();
        var hours = s.Sum(x => x.Length.TotalHours);
        return hours > 0 ? s.Sum(x => x.DrainPerHour!.Value * x.Length.TotalHours) / hours : null;
    }

    /// <summary>
    /// "~N sessions left on battery" (#77): battery now ÷ this game's drain, in this game's usual session length
    /// (the median; every game's when it has fewer than three). Null without a battery reading or drain data.
    /// </summary>
    public static int? SessionsLeft(Game game, AnalyticsInput input)
    {
        if (input.BatteryPercentNow is not { } now) return null;
        var drain = DrainByGame(input).FirstOrDefault(d => d.Game.Id == game.Id)?.PercentPerHour ?? AverageDrain(input);
        if (drain is not > 0) return null;
        var own = input.Sessions.Where(s => s.GameId == game.Id).Select(s => s.Length.TotalHours).ToList();
        var lengths = own.Count >= 3 ? own : input.Sessions.Select(s => s.Length.TotalHours).ToList();
        if (lengths.Count == 0) return null;
        lengths.Sort();
        var usual = lengths[lengths.Count / 2];
        if (usual <= 0) return null;
        return (int)Math.Floor(now / drain.Value / usual);
    }

    /// <summary>Hours on battery per day for the last 7 days: the battery report's, else the recorded sessions'.</summary>
    public static IReadOnlyList<(DateOnly Day, double Hours)> BatteryWeek(AnalyticsInput input)
    {
        if (input.Battery is { Usage.Count: > 0 } b) return BatteryReport.HoursOnBatteryByDay(b, input.Now);
        var today = DateOnly.FromDateTime(input.Now.LocalDateTime);
        return Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).Select(d =>
            (d, Math.Round(input.Sessions.Where(s => s.OnBattery && DateOnly.FromDateTime(s.Start.LocalDateTime) == d).Sum(s => s.Length.TotalHours), 1))).ToList();
    }

    /// <summary>Share of play time between 10 PM and 4 AM, counted in 5-minute steps.</summary>
    public static double NightOwl(IEnumerable<PlaySession> sessions)
    {
        double night = 0, all = 0;
        foreach (var s in sessions)
            for (var t = s.Start; t < s.End; t = t.AddMinutes(5))
            {
                all++;
                var h = t.LocalDateTime.Hour;
                if (h >= 22 || h < 4) night++;
            }
        return all > 0 ? night / all : 0;
    }

    /// <summary>The yearly recap (#80). Never called "Wrapped" or "Wrap-Up".</summary>
    public static Expedition Expedition(AnalyticsInput input)
    {
        var year = input.Now.Year;
        var start = new DateTimeOffset(year, 1, 1, 0, 0, 0, input.Now.Offset);
        var since = input.Sessions.Count > 0 ? input.Sessions.Min(s => s.Start) : input.Now;
        var sinceInstalled = input.Now - since < TimeSpan.FromDays(365);
        var span = sinceInstalled ? "since you installed Game Atlas" : $"in {year}";
        var sessions = input.Sessions.Where(s => s.End > start).ToList();
        var byGame = input.Games.ToDictionary(g => g.Id);
        var hours = sessions.Sum(s => s.Length.TotalHours);
        var progress = AllProgress(input);
        var unlockedThisYear = input.Achievements.Values.Where(a => byGame.ContainsKey(a.GameId))
            .SelectMany(a => a.List.Where(x => x.Unlocked && x.UnlockedAt >= start).Select(x => (Game: byGame[a.GameId], A: x))).ToList();
        var endingIds = input.Games.ToDictionary(g => g.Id, g => input.Curated.Find(g.Id)?.Endings.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? []);
        var endingsThisYear = unlockedThisYear.Count(x => endingIds[x.Game.Id].Contains(x.A.Id));
        var beatenThisYear = unlockedThisYear.Where(x => endingIds[x.Game.Id].Contains(x.A.Id)).Select(x => x.Game.Id).Distinct().Count();
        var title = $"Expedition {year}";
        var slides = new List<ExpeditionSlide>();

        string H(double h) => h >= 10 ? $"{Math.Round(h):0}" : $"{h:0.#}";
        slides.Add(new ExpeditionSlide(title, $"{H(hours)} hours", $"Your time on the map {span}, across {sessions.Select(s => s.GameId).Distinct().Count()} games.",
            [], null));

        var top = sessions.Where(s => byGame.ContainsKey(s.GameId)).GroupBy(s => s.GameId)
            .Select(g => (Game: byGame[g.Key], Hours: g.Sum(s => s.Length.TotalHours))).OrderByDescending(x => x.Hours).FirstOrDefault();
        var longest = sessions.Where(s => byGame.ContainsKey(s.GameId)).MaxBy(s => s.Length);
        var night = NightOwl(sessions);
        var rarest = unlockedThisYear.Where(x => x.A.GlobalPercent is not null).OrderBy(x => x.A.GlobalPercent)
            .Select(x => ((Game Game, Achievement A)?)x).FirstOrDefault();
        if (top.Game is not null)
        {
            var p = progress.First(x => x.GameId == top.Game.Id);
            var endings = p.EndingsTotal > 0 ? $", and you found {p.EndingsFound} of its {p.EndingsTotal} endings" : "";
            var stats = new List<(string, string)>();
            if (longest is not null) stats.Add((Duration(longest.Length), "longest session"));
            stats.Add(($"{Math.Round(night * 100):0}%", "played after 10 PM"));
            if (rarest is { } r) stats.Add(($"Top {Math.Max(0.1, Math.Round(r.A.GlobalPercent!.Value, 1)):0.#}%", "rarest achievement"));
            slides.Add(new ExpeditionSlide("Your most explored world", $"{H(top.Hours)} hours",
                $"That's {Math.Round(100 * top.Hours / Math.Max(hours, 0.01)):0}% of your {H(hours)}-hour {(sinceInstalled ? "time" : "year")} in {top.Game.Title}{endings}.", stats, top.Game));
        }
        if (longest is not null && byGame.TryGetValue(longest.GameId, out var lg))
            slides.Add(new ExpeditionSlide("Your longest session", Duration(longest.Length),
                $"{lg.Title}, on {longest.Start.LocalDateTime:dddd d MMMM}.", [], lg));
        slides.Add(new ExpeditionSlide("Night owl", $"{Math.Round(night * 100):0}%",
            night >= 0.25 ? "of your play time was after 10 PM. The best stories happen late." : "of your play time was after 10 PM. Mostly a daytime explorer.", [], null));
        if (rarest is { } rare)
            slides.Add(new ExpeditionSlide("Your rarest achievement", rare.A.Name,
                $"{rare.Game.Title}. Only {rare.A.GlobalPercent:0.#}% of players have it.", [], rare.Game));
        slides.Add(new ExpeditionSlide("Games beaten", $"{beatenThisYear}",
            endingsThisYear > 0 ? $"and {endingsThisYear} {(endingsThisYear == 1 ? "ending" : "endings")} found {span}." : $"games reached an ending {span}.", [], null));
        return new Expedition(title, sinceInstalled, hours, beatenThisYear, slides);
    }

    public static string Duration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{Math.Max(1, t.Minutes)}m";
}
