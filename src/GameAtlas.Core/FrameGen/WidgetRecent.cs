using GameAtlas.Core.Models;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// The widget's "Jump back in" list (#220): the games played most recently that can be started now, each with its
/// frame generation in a few words ("Frame gen on · 2×", "Frame gen off", "Not set up").
/// </summary>
public static class WidgetRecent
{
    public const int Count = 3;

    public static IReadOnlyList<(Game Game, string Status)> Pick(IEnumerable<Game> games,
        IReadOnlyDictionary<string, FrameGenSettings> frameGen, int count = Count) =>
        games.Where(g => g.Kind == GameKind.Game && g.IsInstalled && g.LastPlayed is not null)
            .OrderByDescending(g => g.LastPlayed)
            .Take(count)
            .Select(g => (g, Status(frameGen.GetValueOrDefault(g.Id))))
            .ToList();

    public static string Status(FrameGenSettings? settings) => settings?.State switch
    {
        null => "Not set up",
        FrameGenState.On when settings.Mode == FrameGenMode.Adaptive => $"Frame gen on · Adaptive {settings.AdaptiveTargetFps}",
        FrameGenState.On => $"Frame gen on · {settings.Multiplier}×",
        FrameGenState.FollowLsProfile => "Your LS profile",
        _ => "Frame gen off",
    };
}
