using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Demo;

/// <summary>
/// Sample Analytics data for the --demo screenshots (#76–#81): sessions, achievements, a curated list and a battery
/// report for the demo library. Generic names; nothing here is real data about these games. Never used outside --demo.
/// </summary>
public static class DemoAnalytics
{
    public static AnalyticsInput Create(IReadOnlyList<Game> games, DateTimeOffset now)
    {
        var rng = new Random(7);
        var sessions = new List<PlaySession>();
        string[] played = ["steam:1145360", "steam:1245620", "steam:504230", "steam:413150", "steam:367520", "steam:1794680"];
        double[] drain = [24, 17, 11, 9, 21, 14];
        string[] mode = ["Best performance", "Balanced", "Best power efficiency", "Best power efficiency", "Balanced", "Balanced"];
        for (var day = 60; day >= 0; day--)
        {
            var count = rng.Next(0, 3);
            for (var i = 0; i < count; i++)
            {
                var g = rng.Next(0, played.Length);
                if (g > 2 && rng.NextDouble() < 0.5) g = rng.Next(0, 3); // the first three get played most
                var start = now.Date.AddDays(-day).AddHours(rng.Next(0, 2) == 0 ? 19 + rng.Next(0, 5) : 9 + rng.Next(0, 8)).AddMinutes(rng.Next(0, 60));
                var length = TimeSpan.FromMinutes(35 + rng.Next(0, 110));
                var onBattery = rng.NextDouble() < 0.7;
                var startPct = 90 - rng.Next(0, 20);
                var used = (int)Math.Round(drain[g] * length.TotalHours);
                var startAt = new DateTimeOffset(start, now.Offset);
                if (startAt + length > now) continue;
                sessions.Add(new PlaySession(played[g], startAt, startAt + length, onBattery, startPct, onBattery ? Math.Max(5, startPct - used) : startPct, mode[g]));
            }
        }
        // Each played game's last session ends when the library says it was last played, so Home's "Last session" and
        // its last-played chip agree in the screenshots.
        for (var g = 0; g < played.Length; g++)
        {
            if (games.FirstOrDefault(x => x.Id == played[g])?.LastPlayed is not { } last || last > now) continue;
            sessions.RemoveAll(s => s.GameId == played[g] && s.End > last);
            var length = TimeSpan.FromMinutes(48 + g * 13);
            sessions.Add(new PlaySession(played[g], last - length, last, true, 88, Math.Max(5, 88 - (int)Math.Round(drain[g] * length.TotalHours)), mode[g]));
        }
        // One long night for the recap's longest session.
        var longStart = new DateTimeOffset(now.Date.AddDays(-12).AddHours(21).AddMinutes(30), now.Offset);
        sessions.Add(new PlaySession(played[0], longStart, longStart.AddHours(4).AddMinutes(12), false, 100, 100, mode[0]));

        Achievement A(string id, string name, bool on, double hoursAgo, double pct) =>
            new(id, name, on, on ? now.AddHours(-hoursAgo) : null, pct);
        var achievements = new Dictionary<string, GameAchievements>
        {
            ["steam:1145360"] = new("steam:1145360",
            [
                A("E1", "First Ending", true, 300, 31), A("E2", "The Second Ending", true, 2, 8.2), A("E3", "Third Ending", false, 0, 5),
                A("E4", "Fourth Ending", false, 0, 3), A("E5", "Fifth Ending", false, 0, 1.4),
                .. Enumerable.Range(1, 35).Select(i => A($"H{i}", $"Milestone {i}", i <= 24, 20 + i * 30, 40 - i)),
            ], now),
            ["steam:1245620"] = new("steam:1245620",
            [
                .. Enumerable.Range(1, 11).Select(i => A($"C{i}", $"Chapter {i} cleared", i <= 7, 400 - i * 40, 90 - i * 6)),
                .. Enumerable.Range(1, 45).Select(i => A($"R{i}", $"Discovery {i}", i <= 16, 30 + i * 9, 50 - i)),
            ], now),
            ["steam:504230"] = new("steam:504230", [.. Enumerable.Range(1, 30).Select(i => A($"S{i}", $"Summit {i}", i <= 6, 60 + i * 20, 70 - i))], now),
            ["steam:413150"] = new("steam:413150", [.. Enumerable.Range(1, 40).Select(i => A($"F{i}", $"Season goal {i}", true, 900 + i * 30, 60 - i))], now),
            ["steam:367520"] = new("steam:367520",
            [
                A("K1", "Old Ending", true, 30, 41), A("K2", "Hidden Ending", true, 26, 12), A("K3", "True Ending", true, 25, 6.1),
                .. Enumerable.Range(1, 60).Select(i => A($"K{i + 3}", $"Charm {i}", i <= 22, 50 + i * 12, 45 - i * 0.5)),
            ], now),
        };
        // Recent unlocks for "this week".
        var week = achievements["steam:1245620"].List.Select((a, i) => i is >= 11 and < 24 && a.Unlocked ? a with { UnlockedAt = now.AddHours(-10 - i * 6) } : a).ToList();
        achievements["steam:1245620"] = achievements["steam:1245620"] with { List = week };

        var curated = new CuratedGames(
        [
            new CuratedGame { Id = "steam:1145360", Endings = ["E1", "E2", "E3", "E4", "E5"], Source = "demo" },
            new CuratedGame { Id = "steam:1245620", Chapters = [.. Enumerable.Range(1, 11).Select(i => $"C{i}")], Source = "demo" },
            new CuratedGame { Id = "steam:504230", MainStoryHours = 50, Source = "demo" },
            new CuratedGame { Id = "steam:367520", Endings = ["K1", "K2", "K3"], Source = "demo" },
            new CuratedGame { Id = "steam:620", MultiplayerOnly = true, Source = "demo" },
        ]);

        double[] perDay = [1.5, 2.2, 0.8, 3.1, 2.6, 4, 3.4];
        var usage = new List<BatteryUsage>();
        for (var i = 0; i < 7; i++)
        {
            var day = now.Date.AddDays(i - 6);
            var dayStart = new DateTimeOffset(day.AddHours(8), now.Offset);
            var batteryEnd = dayStart.AddHours(perDay[i]);
            usage.Add(new BatteryUsage(dayStart, batteryEnd, false, 0.9));
            usage.Add(new BatteryUsage(batteryEnd, dayStart.AddHours(perDay[i] + 4.4), true, 1.0)); // docked at 100 %
            usage.Add(new BatteryUsage(dayStart.AddHours(perDay[i] + 4.4), new DateTimeOffset(day.AddDays(1).AddHours(8), now.Offset), true, 0.8));
        }
        var months = Enumerable.Range(0, 12).Select(i => (new DateOnly(now.Year, i + 1, 1), 0.995 - i * 0.0077)).ToList();
        var battery = new BatteryHealth(80000, 72800, 214, months, usage);

        var input = new AnalyticsInput(games, achievements, curated, sessions, battery, 78,
            new Dictionary<string, PlayStatus> { ["steam:1091500"] = PlayStatus.Abandoned },
            new HashSet<string>(), now);
        return input with { Shelves = Shelves(input, now), Reminders = [] };
    }

    /// <summary>
    /// For You (#76) in --demo: made-up catalogue games run through the real <see cref="Recommender"/>, so the reasons
    /// are the ones the app would give for this library. The titles are invented; none is a real game.
    /// </summary>
    private static ForYouShelves Shelves(AnalyticsInput input, DateTimeOffset now)
    {
        var genres = new Dictionary<string, string[]>
        {
            ["steam:1145360"] = ["Action", "RPG", "Indie"], ["steam:1245620"] = ["Action", "RPG"], ["steam:367520"] = ["Action", "Platformer", "Indie"],
            ["steam:504230"] = ["Platformer", "Indie"], ["steam:413150"] = ["Simulation", "RPG", "Indie"], ["steam:620"] = ["Puzzle"],
            ["steam:1091500"] = ["Shooter", "Action", "RPG"], ["steam:1794680"] = ["Action", "Casual", "Indie"],
        };
        var progress = AnalyticsCalculator.AllProgress(input).ToDictionary(p => p.GameId);
        var owned = input.Games.Select(g =>
        {
            var p = progress.GetValueOrDefault(g.Id);
            return new OwnedGame(g.Title, genres.GetValueOrDefault(g.Id, []), [], [], Math.Max(p?.Minutes ?? 0, g.PlaytimeMinutes ?? 0),
                g.LastPlayed, p?.Status ?? PlayStatus.NotStarted);
        }).ToList();
        Candidate C(int id, string title, string[] g, string released, bool tba = false, int meta = 84) =>
            new(id, title, g, [], [], released, tba, null, "teen", meta);
        Candidate[] released =
        [
            C(9001, "Ember Choir", ["Action", "RPG", "Indie"], "2024-03-14", meta: 90),
            C(9002, "Saltglass Coast", ["Simulation", "RPG"], "2023-08-02", meta: 86),
            C(9003, "The Long Orbit", ["Action", "Platformer", "Indie"], "2022-11-20", meta: 88),
            C(9004, "Mossbound", ["Platformer", "Indie"], "2024-06-11", meta: 85),
            C(9005, "Cinder Rails", ["Action", "Casual"], "2025-02-03", meta: 82),
            C(9006, "Gridlock Arena", ["Shooter", "Action"], "2024-09-09", meta: 87),
        ];
        var today = DateOnly.FromDateTime(now.Date);
        Candidate[] upcoming =
        [
            C(9101, "Northbound Lights", ["Action", "RPG"], today.AddDays(95).ToString("yyyy-MM-dd")),
            C(9102, "Paperfall", ["Platformer", "Indie"], today.AddDays(140).ToString("yyyy-MM-dd"), tba: true),
            C(9103, "Harbor of Lanterns", ["Simulation", "Indie"], today.AddDays(200).ToString("yyyy-MM-dd"), tba: true),
        ];
        var suggestions = Recommender.Suggest(owned, released, [], ContentRating.Mature, now);
        var soon = Recommender.ComingSoon(owned, upcoming, [], ContentRating.Mature, now);
        return new ForYouShelves(suggestions, soon, Recommender.Qualifying(owned).Count, null);
    }
}
