using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Ui;

/// <summary>
/// The two text lines under the game's logo on Home (#22): what you've done with it (play time, last played,
/// store, critic score) and what it is (genres, year). Text, not chips.
/// </summary>
public static class DetailsText
{
    public sealed record StatsLine(IReadOnlyList<string> Parts, int? CriticScore);

    public static StatsLine Stats(Game game, GameDetails? details, DateTime today)
    {
        var parts = new List<string>();
        if (game.PlaytimeMinutes is int minutes and > 0)
            parts.Add(minutes >= 60 ? $"{minutes / 60} h played" : $"{minutes} min played");
        if (game.LastPlayed is { } last) parts.Add(LastPlayed(last, today));
        parts.Add(game.Store.Display());
        return new StatsLine(parts, details?.Metacritic);
    }

    /// <summary>"Action · Roguelike · 2021", or null when nothing is known.</summary>
    public static string? Facts(GameDetails? details)
    {
        if (details is null) return null;
        var parts = details.Genres.Take(3).ToList();
        if (details.ReleaseYear is { } year) parts.Add(year.ToString());
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    public static string LastPlayed(DateTimeOffset when, DateTime today)
    {
        var local = when.ToLocalTime();
        var days = (today.Date - local.Date).Days;
        return days switch
        {
            <= 0 => "Played today",
            1 => "Played yesterday",
            < 7 => $"Played {days} days ago",
            _ => $"Played {local:d MMM yyyy}",
        };
    }

    /// <summary>The critic score's label, so the number says what it is.</summary>
    public static string ScoreLabel(int score) => $"{score} Critic score";
}
