using GameAtlas.Core.ForYou;

namespace GameAtlas.Core.Analytics;

/// <summary>#450: the line under a game's status on its page: how far the player is, and how the app knows.</summary>
public static class ProgressText
{
    public static string For(GameProgress p)
    {
        var played = p.Minutes > 0 ? $"{YouTab.Hours(p.Minutes / 60.0)} played" : "";
        var done = p.AchievementsTotal > 0 ? $"{p.AchievementsUnlocked} of {p.AchievementsTotal} achievements" : "";
        var far = p switch
        {
            { Status: PlayStatus.NotTracked } => "Multiplayer only, not counted. Select to track it anyway",
            { Status: PlayStatus.Completed, EndingsTotal: > 1 } => $"All {p.EndingsTotal} endings and every achievement",
            { Status: PlayStatus.Completed } => "Every achievement",
            { EndingsFound: > 0, EndingsTotal: > 1 } => $"{p.EndingsFound} of {p.EndingsTotal} endings",
            { EndingsFound: > 0 } => "Reached the ending",
            { ToFirstEnding: { } f, Estimated: true } => $"About {Math.Round(f * 100):0}% to the first ending, from play time",
            { ToFirstEnding: { } f } => $"{Math.Round(f * 100):0}% to the first ending{(p is { Chapter: { } c, Chapters: { } n } ? $", chapter {c} of {n}" : "")}",
            _ => "",
        };
        var parts = p.Status is PlayStatus.NotTracked or PlayStatus.Completed ? [far] : new[] { far, played, done }.Where(t => t.Length > 0).Take(2).ToArray();
        return parts.Length > 0 ? string.Join(" · ", parts) : "Set by your achievements, or by you";
    }
}
