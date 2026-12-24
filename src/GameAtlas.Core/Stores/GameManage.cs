using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// #238: how a store does what Game Atlas hands to it. <see cref="Uri"/> is opened; <see cref="Toast"/> says where to
/// finish, as the store asks to confirm (or the player picks Uninstall there).
/// </summary>
public sealed record ManagePlan(string Uri, string Toast);

/// <summary>
/// #238: Game options › Manage. The hand-off to a store, used for Epic and as the fallback when Game Atlas can't
/// uninstall a game itself (#264-#266): Steam's own dialog, Windows' settings page for the app, GOG Galaxy's page.
/// </summary>
public static class GameManage
{
    /// <summary>Windows Settings › Apps › Installed apps.</summary>
    public const string InstalledApps = "ms-settings:appsfeatures";

    /// <summary>
    /// The store's own uninstall. An Xbox game opens on its page in Windows Settings (#373); when its package family name
    /// isn't known, the list of installed apps, as Windows would open Game Atlas's own page instead (#263).
    /// </summary>
    public static ManagePlan Uninstall(Game game, string ownFamily = "") => game.Store switch
    {
        StoreId.Steam => new($"steam://uninstall/{game.StoreGameId}", "Finish in Steam: it asks you to confirm"),
        StoreId.Xbox => XboxUninstall.SettingsLink(game.StoreGameId, ownFamily) is { } link
            ? new(link, "Finish in Windows Settings: choose Uninstall")
            : new(InstalledApps, $"Find {game.Title} in the list, then choose Uninstall"),
        StoreId.Epic => new("com.epicgames.launcher://library", $"Finish in Epic Games: {game.Title} › … › Uninstall"),
        StoreId.Gog => new($"goggalaxy://openGameView/{game.StoreGameId}", "Finish in GOG Galaxy: Manage installation › Uninstall"),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    /// <summary>#310: Game Atlas starts the update itself, with the store in the background (Steam). Other stores update in their own app.</summary>
    public static bool UpdatesInBackground(Game game) => game.Store == StoreId.Steam && game.Other is null && game.Shortcut is null;

    /// <summary>#310: the Play row's second line while an update waits or runs; null otherwise.</summary>
    public static string? PlayUpdateLine(Game game) => game.Install switch
    {
        InstallState.UpdateAvailable => game.UpdateBytes is > 0 and { } b ? $"Update available · {Activity.ActivityBoard.Size(b)}" : "Update available",
        InstallState.Updating => game.InstallProgress is { } p ? $"Updating · {Math.Round(p * 100)}%" : "Updating",
        _ => null,
    };

    /// <summary>#310: Update now's second line: "1.2 GB · Downloads in the background" (the store is the row's logo, never named).</summary>
    public static string UpdateRowDetail(Game game) =>
        game.UpdateBytes is > 0 and { } b ? $"{Activity.ActivityBoard.Size(b)} · Downloads in the background" : "Downloads in the background";

    /// <summary>#310: the toast for A on a game that's updating: "Starfall Tactics is updating · 42%".</summary>
    public static string UpdatingToast(Game game) =>
        game.InstallProgress is { } p ? $"{game.Title} is updating · {Math.Round(p * 100)}%" : $"{game.Title} is updating";

    /// <summary>The store's own downloads or the game's page, where it updates the game (stores that can't update in the background, #310).</summary>
    public static ManagePlan Updates(Game game) => game.Store switch
    {
        StoreId.Steam => new("steam://nav/downloads", "Steam's downloads are open"),
        StoreId.Xbox => new("ms-windows-store://downloadsandupdates", "Microsoft Store's updates are open"),
        StoreId.Epic => new("com.epicgames.launcher://library", "Epic Games checks for updates in its library"),
        StoreId.Gog => new($"goggalaxy://openGameView/{game.StoreGameId}", "GOG Galaxy checks for updates on the game's page"),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    /// <summary>The Uninstall row's second line: "Frees 38.4 GB" (the store is the row's logo, never named).</summary>
    public static string RowDetail(Game game, long? bytes) => FreesLine(bytes) ?? "Removes the game from this device";

    /// <summary>
    /// The size of a game's folder, for "Frees 38.4 GB"; null if it can't be read in time. Folders it can't open are
    /// skipped, and links aren't followed.
    /// </summary>
    public static long? FolderSize(string? dir, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            long total = 0;
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", options))
            {
                ct.ThrowIfCancellationRequested();
                total += file.Length;
            }
            return total;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return null; }
    }

    /// <summary>The uninstall finished: the game's folder is gone (Steam's manifest goes with it).</summary>
    public static bool IsGone(Game game) => game.Store == StoreId.Gog
        ? GogUninstall.IsGone(game.InstallDir, game.StoreGameId)
        : string.IsNullOrEmpty(game.InstallDir) || !Directory.Exists(game.InstallDir);

    /// <summary>#267: the confirm dialog's lines. The store is shown by its logo beside the title, never named.</summary>
    public const string SavesNote = "Saves in the cloud stay. Saves stored only in the game's folder will be deleted.";

    public static string? FreesLine(long? bytes) => bytes is > 0 and { } b ? $"Frees {Activity.ActivityBoard.Size(b)}" : null;
}
