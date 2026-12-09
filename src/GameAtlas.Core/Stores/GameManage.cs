using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// #238: how a store does what Game Atlas hands to it. <see cref="Uri"/> is opened; <see cref="Toast"/> says where to
/// finish, as the store asks to confirm (or the player picks Uninstall there).
/// </summary>
public sealed record ManagePlan(string Uri, string Toast);

/// <summary>
/// #238: Game options › Manage. Game Atlas never deletes a game's files itself: Steam uninstalls through its own link
/// (it asks to confirm), Xbox games through Windows' settings page for the app, Epic and GOG in their own launchers.
/// </summary>
public static class GameManage
{
    public static ManagePlan Uninstall(Game game) => game.Store switch
    {
        StoreId.Steam => new($"steam://uninstall/{game.StoreGameId}", "Finish in Steam: it asks you to confirm"),
        StoreId.Xbox => new($"ms-settings:appsfeatures-app?{game.StoreGameId}", "Finish in Windows Settings: choose Uninstall"),
        StoreId.Epic => new("com.epicgames.launcher://library", $"Finish in Epic Games: {game.Title} › … › Uninstall"),
        StoreId.Gog => new($"goggalaxy://openGameView/{game.StoreGameId}", "Finish in GOG Galaxy: Manage installation › Uninstall"),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    /// <summary>"Check for updates": the store's own downloads or the game's page, where it updates the game.</summary>
    public static ManagePlan Updates(Game game) => game.Store switch
    {
        StoreId.Steam => new("steam://nav/downloads", "Steam's downloads are open"),
        StoreId.Xbox => new("ms-windows-store://downloadsandupdates", "Microsoft Store's updates are open"),
        StoreId.Epic => new("com.epicgames.launcher://library", "Epic Games checks for updates in its library"),
        StoreId.Gog => new($"goggalaxy://openGameView/{game.StoreGameId}", "GOG Galaxy checks for updates on the game's page"),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    /// <summary>The confirm dialog's text (#238).</summary>
    public static string ConfirmText(Game game, long? bytes)
    {
        var frees = bytes is > 0 and { } b ? $" and frees {Activity.ActivityBoard.Size(b)}" : "";
        var saves = game.Store == StoreId.Steam ? "Saves in Steam Cloud stay." : "Saves kept in the cloud stay.";
        var who = game.Store == StoreId.Xbox ? "Windows" : game.Store.Display();
        return $"{who} removes the game{frees}. {saves} The game stays in your Library as not installed.";
    }

    /// <summary>The Uninstall row's second line: "Frees 38.4 GB · handled by Steam".</summary>
    public static string RowDetail(Game game, long? bytes) =>
        (bytes is > 0 and { } b ? $"Frees {Activity.ActivityBoard.Size(b)} · " : "") + $"handled by {game.Store.Display()}";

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
    public static bool IsGone(Game game) => string.IsNullOrEmpty(game.InstallDir) || !Directory.Exists(game.InstallDir);
}
