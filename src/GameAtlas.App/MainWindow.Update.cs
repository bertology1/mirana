using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;
using GameAtlas.Core.Stores;
using Microsoft.UI.Xaml;

namespace GameAtlas.App;

/// <summary>
/// #310: update a game without starting it. Steam games: Game Atlas marks the game's existing manifest "update started"
/// (only its StateFlags number) with Steam running hidden, the way #281 installs; Steam's window never opens and Steam is
/// never closed or restarted (#271). If Steam hasn't taken it within 30 s, the manifest is put back (only if Steam never
/// touched it) and marked once more; then Game Atlas says "Steam didn't start the update" with Try again. Game Atlas
/// never starts an update on its own. Other stores open their downloads page, only when the player presses A.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Updates being started now (the row's spinner).</summary>
    private readonly HashSet<string> _updateStarting = [];
    /// <summary>Why an update didn't start or finish, per game, until the next try.</summary>
    private readonly Dictionary<string, string> _updateProblems = [];
    /// <summary>Steam updates seen running, so the end can say "is up to date" (or that it didn't finish).</summary>
    private readonly Dictionary<string, string> _updatesRunning = [];

    private void InitUpdates()
    {
        GameOptions.UpdateRequested += game => _ = UpdateGameAsync(game);
        GameOptions.UpdateStateOf = game => (_updateStarting.Contains(game.Id), _updateProblems.GetValueOrDefault(game.Id));
        Library.UpdateRequested += game => _ = UpdateGameAsync(game);
        Library.UpdateAllRequested += games => _ = UpdateAllAsync(games);
    }

    private void RefreshUpdateRows(Game game)
    {
        if (GameOptions.Game?.Id == game.Id) GameOptions.Refresh(_services.Library.Find(game.Id) ?? game);
    }

    /// <summary>Y in Library › Updates: every Steam game with an update waiting, one after another. Other stores' games say where they update.</summary>
    private async Task UpdateAllAsync(IReadOnlyList<Game> games)
    {
        var waiting = games.Where(g => g.Install == InstallState.UpdateAvailable).ToList();
        var steam = waiting.Where(GameManage.UpdatesInBackground).ToList();
        var others = waiting.Count - steam.Count;
        if (waiting.Count == 0) { ShowToast("Every update here has already started"); return; }
        CrashLog.Note("Update", $"Update all: {steam.Count} Steam, {others} in their own store");
        foreach (var game in steam) await UpdateGameAsync(game, quiet: true);
        if (others > 0)
            ShowToast(others == 1 ? "1 game updates in its own store: Game options › Updates in" : $"{others} games update in their own store: Game options › Updates in");
    }

    private async Task UpdateGameAsync(Game game, bool quiet = false)
    {
        if (IsDemo) { ShowToast($"Updating {game.Title}", game.Store); return; }
        if (!GameManage.UpdatesInBackground(game))
        {
            var plan = GameManage.Updates(game);
            CloseGameOptions();
            await OpenStoreAsync(plan.Uri, plan.Toast);
            return;
        }
        if (!_updateStarting.Add(game.Id)) return; // already starting
        _updateProblems.Remove(game.Id);
        RefreshUpdateRows(game);
        try { await StartSteamUpdateAsync(game, quiet); }
        catch (Exception ex) { CrashLog.Write("Update", ex); UpdateFailed(game, "Steam didn't start the update"); }
        finally
        {
            _updateStarting.Remove(game.Id);
            RefreshUpdateRows(game);
        }
    }

    private async Task StartSteamUpdateAsync(Game game, bool quiet)
    {
        var appId = game.StoreGameId;
        var root = GameUninstaller.SteamRoot();
        if (root is null || string.IsNullOrEmpty(appId)) { UpdateFailed(game, "Steam isn't installed on this PC"); return; }

        var running = GameUninstaller.SteamRunning();
        if (running ? !SteamSignedIn() : SteamAccount.CurrentUser(root) is null)
        {
            ShowToast(new Toast("Sign in to Steam to update", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
            return;
        }

        var folders = await Task.Run(() => SteamDownloads.Folders(root));
        if (SteamInstaller.ExistingManifest(folders, appId) is not { } path) { UpdateFailed(game, "Steam doesn't list this game as installed"); return; }
        var steamapps = Path.GetDirectoryName(path)!;
        var startSteam = !running;

        for (var attempt = 1; attempt <= SteamInstaller.Attempts; attempt++)
        {
            string original;
            try { original = await Task.Run(() => File.ReadAllText(path)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { UpdateFailed(game, "Couldn't read Steam's file for this game"); return; }
            if (SteamUpdater.IsUpdating(original))
            {
                if (!quiet) ShowToast(GameManage.UpdatingToast(game), StoreId.Steam);
                StartActivityPolling();
                return;
            }
            if (SteamUpdater.MarkStarted(original) is not { } marked)
            {
                // No update waiting any more (Steam updated it meanwhile): the tile catches up with a quiet sync.
                if (!quiet) ShowToast(new Toast($"{game.Title} is up to date", ToastKind.Done, Store: StoreId.Steam));
                if (!_syncing) _ = SyncAsync(announce: false);
                return;
            }
            var folderWasThere = Directory.Exists(SteamInstaller.DownloadFolder(steamapps, appId));
            if (!await Task.Run(() => SteamUpdater.Write(path, original, marked)))
            {
                CrashLog.Note("Update", $"{game.Title}: manifest changed or not writable; try {attempt}");
                await Task.Delay(1000);
                continue;
            }
            CrashLog.Note("Update", $"{game.Title}: marked update started (try {attempt} of {SteamInstaller.Attempts}; Steam {(startSteam ? "not running" : "running")}; {SteamInstaller.Describe(marked)})");
            if (startSteam && attempt == 1 && !await StartSteamHiddenAsync(root))
            {
                await Task.Run(() => SteamUpdater.RestoreIfUntouched(path, marked, original));
                CrashLog.Note("Update", $"{game.Title}: Steam didn't sign in");
                ShowToast(new Toast("Sign in to Steam to update", ToastKind.Attention, Store: StoreId.Steam, HasAction: true), ShowSteam);
                return;
            }
            StartActivityPolling();

            var until = DateTime.UtcNow + SteamInstaller.PickupWait;
            var result = UpdatePickup.Waiting;
            while (DateTime.UtcNow < until && result == UpdatePickup.Waiting)
            {
                await Task.Delay(500);
                result = await Task.Run(() =>
                {
                    string? now = null;
                    try { now = File.ReadAllText(path); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    return SteamUpdater.Pickup(now, marked, folderWasThere, Directory.Exists(SteamInstaller.DownloadFolder(steamapps, appId)));
                });
            }
            if (result == UpdatePickup.Started)
            {
                CrashLog.Note("Update", $"{game.Title}: Steam took the update ({await Task.Run(() => ManifestState(steamapps, appId))})");
                _updatesRunning[game.Id] = game.Title;
                if (!quiet) ShowToast(new Toast($"Updating {game.Title}", Store: StoreId.Steam));
                StartActivityPolling();
                if (!_syncing) _ = SyncAsync(announce: false); // the tile shows ↻ %
                return;
            }
            var restored = await Task.Run(() => SteamUpdater.RestoreIfUntouched(path, marked, original));
            CrashLog.Note("Update", $"{game.Title}: Steam {(result == UpdatePickup.Refused ? "didn't take" : "didn't pick up")} the update in {SteamInstaller.PickupWait.TotalSeconds:0} s; manifest {(restored ? "as it was" : "couldn't be put back")}");
            if (attempt < SteamInstaller.Attempts) await Task.Delay(1000);
        }
        UpdateFailed(game, "Steam didn't start the update");
    }

    /// <summary>
    /// Says why, in Game Atlas: on Update now's row (A tries again) and in a toast that opens Game options. Steam is
    /// never opened instead.
    /// </summary>
    private void UpdateFailed(Game game, string reason)
    {
        CrashLog.Note("Update", $"{game.Title}: {reason}; Try again shown");
        _updateProblems[game.Id] = reason;
        RefreshUpdateRows(game);
        ShowToast(new Toast(reason, ToastKind.Attention, Detail: game.Title, Store: game.Store, HasAction: true),
            () => OpenGameOptions(_services.Library.Find(game.Id) ?? game));
    }

    /// <summary>
    /// From the activity poll: a Steam update seen running that has left Steam's downloads. Up to date: a toast says so.
    /// Still waiting (it stopped: no space, a download error): the reason, with Try again on Update now.
    /// </summary>
    private void NoteUpdatesFinished(IReadOnlyCollection<string> runningIds, IReadOnlyList<SteamDownload> downloads)
    {
        foreach (var d in downloads.Where(d => d.State == InstallState.Updating))
            _updatesRunning.TryAdd(d.GameId, d.Name);
        foreach (var (id, title) in _updatesRunning.Where(p => !runningIds.Contains(p.Key)).ToList())
        {
            _updatesRunning.Remove(id);
            _ = Task.Run(() => StillWaiting(id)).ContinueWith(t => _dispatcher.TryEnqueue(() =>
            {
                var game = _services.Library.Find(id);
                if (t.Result is true)
                {
                    var reason = t.Result is true && game is not null && LowOnSpace(game) ? "Not enough space to update" : "Steam stopped the update";
                    if (game is not null) UpdateFailed(game, reason);
                    return;
                }
                _updateProblems.Remove(id);
                ShowToast(new Toast($"{title} is up to date", ToastKind.Done, Store: StoreId.Steam));
            }));
        }
    }

    /// <summary>Whether the game's manifest still has an update waiting (null when it can't be read).</summary>
    private bool? StillWaiting(string gameId)
    {
        if (_steamRoot is null || !gameId.StartsWith("steam:", StringComparison.Ordinal)) return null;
        var appId = gameId["steam:".Length..];
        if (SteamInstaller.ExistingManifest(_steamFolders, appId) is not { } path) return null;
        try { return SteamUpdater.StillWaiting(File.ReadAllText(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The game's drive has less free space than the update needs (when Steam says how much).</summary>
    private static bool LowOnSpace(Game game)
    {
        try
        {
            if (game.UpdateBytes is not > 0 || string.IsNullOrEmpty(game.InstallDir) || Path.GetPathRoot(game.InstallDir) is not { Length: > 0 } drive) return false;
            return new DriveInfo(drive).AvailableFreeSpace < game.UpdateBytes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
}
