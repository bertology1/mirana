using GameAtlas.Core.Models;

namespace GameAtlas.Core.Demo;

/// <summary>
/// A fixed library for screenshots (the app's <c>--demo</c> launch argument, used by CI): well-known Steam games
/// with their public store artwork, so the home screen looks the way it does with a real library.
/// Nothing is installed, scanned or saved.
/// </summary>
public static class DemoLibrary
{
    private static readonly (string Id, string Title, int Hours, int DaysAgo)[] Games =
    [
        ("1145360", "Hades", 64, 0),
        ("1245620", "ELDEN RING", 112, 1),
        ("367520", "Hollow Knight", 41, 2),
        ("504230", "Celeste", 23, 4),
        ("413150", "Stardew Valley", 150, 6),
        ("620", "Portal 2", 18, 9),
        ("1091500", "Cyberpunk 2077", 73, 12),
        ("1794680", "Vampire Survivors", 30, 15),
    ];

    public static GameLibrary Create(DateTimeOffset now) => new()
    {
        SyncedAt = now,
        Games = Games.Select(g => new Game
        {
            Id = $"steam:{g.Id}",
            Store = StoreId.Steam,
            StoreGameId = g.Id,
            Title = g.Title,
            Launch = new UriLaunch($"steam://rungameid/{g.Id}"),
            Art = Art(g.Id),
            DefaultArt = Art(g.Id),
            PlaytimeMinutes = g.Hours * 60,
            LastPlayed = now.AddDays(-g.DaysAgo).AddHours(-3),
            // Two tiles show the update badges (#21), so the CI screenshots cover them.
            State = g.Id switch
            {
                "367520" => new InstallState { Status = InstallStatus.Updating, Progress = 0.62 },
                "620" => new InstallState { Status = InstallStatus.UpdateAvailable },
                _ => null,
            },
        }).ToList(),
    };

    private static GameArt Art(string appId)
    {
        var root = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}";
        return new GameArt(Cover: $"{root}/library_600x900.jpg", Hero: $"{root}/library_hero.jpg", Logo: $"{root}/logo.png");
    }
}
