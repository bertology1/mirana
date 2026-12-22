using GameAtlas.App.Services;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.App;

/// <summary>
/// Each game's real exe (#127): guessed from the store's files after a sync, then learned from what comes to the
/// front after Play. Frame generation profiles (#126) and Now playing use it.
/// </summary>
public sealed partial class MainWindow
{
    private GameProcessResolver? _resolver;

    private void InitGameExe()
    {
        _resolver = new GameProcessResolver(_dispatcher);
        _foreground.ForegroundWindowChanged += _resolver.OnForeground;
        _resolver.Resolved += OnGameExeResolved;
        Closed += (_, _) => _resolver.Dispose();
    }

    private ResolvedExe? StoredExe(Game game) => _settings.GameExes.GetValueOrDefault(game.Id);

    /// <summary>At Play: Now playing uses what's known; then watch the launch unless the player chose the exe.</summary>
    private void WatchLaunch(Game game)
    {
        var stored = StoredExe(game);
        _playingProcess = stored?.ProcessName;
        // Every launch is watched (not only unknown ones), so a game whose exe changed is noticed: a different exe
        // replaces a confirmed one when two launches in a row pick it (GameExeLookup.Learn).
        if (stored?.Source != ExeSource.Chosen && !IsDemo) _resolver?.Start(game, _settings.ExeSkipList);
    }

    private GameAtlas.App.Controls.OverlayToast? _overlay;
    private bool _borderlessHintShown;

    /// <summary>
    /// #135: frame generation needs a borderless or windowed game. When a game with it on runs in exclusive full screen,
    /// say so once per session, in a 4 s toast over the game that never takes focus.
    /// </summary>
    private void MaybeBorderlessHint(Game game)
    {
        if (_borderlessHintShown || !FrameGenOf(game).IsOn || !LsNow.ShowsRow) return;
        if (SHQueryUserNotificationState(out var state) != 0 || state != QunsRunningD3dFullScreen) return;
        _borderlessHintShown = true;
        CrashLog.Note("Frame generation", $"{game.Title} is in exclusive full screen: showed the borderless hint");
        (_overlay ??= new()).Show("Set the game to Borderless or Windowed for frame generation.",
            GameAtlas.Core.Notifications.ToastKind.Attention, _settings.NotificationPosition, TimeSpan.FromSeconds(4));
    }

    private const int QunsRunningD3dFullScreen = 3;
    [System.Runtime.InteropServices.DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    private void OnGameExeResolved(Game game, GameWindowPicker.Seen picked)
    {
        MaybeBorderlessHint(game);
        if (_lastLaunched?.Id == game.Id) {
            _playingProcess = Path.GetFileNameWithoutExtension(picked.ExeName);
            _launch?.AddFront(picked.ProcessId); // #369
            WatchForDrawer();
        }
        var stored = StoredExe(game);
        var learned = GameExeLookup.Learn(stored, picked.ExeName, picked.ExePath, picked.Title, DateTimeOffset.Now, File.Exists);
        if (learned == stored) return;
        if (stored is not null && learned.Name != stored.Name)
            CrashLog.Note("Game exe", $"{game.Title}: {stored.Name} → {learned.Name}");
        _ = SetGameExeAsync(game.Id, learned);
        OnGameExeLearned(game, learned);
    }

    /// <summary>Stores one game's exe (or forgets it with null).</summary>
    private Task SetGameExeAsync(string gameId, ResolvedExe? exe)
    {
        var exes = new Dictionary<string, ResolvedExe>(_settings.GameExes);
        if (exe is null) exes.Remove(gameId); else exes[gameId] = exe;
        return ChangeSettingsAsync(_settings with { GameExes = exes });
    }

    /// <summary>After a sync: a guess from the store's files for each installed game with nothing stored yet.</summary>
    private async Task PrefillGameExesAsync(IReadOnlyList<Game> games)
    {
        var known = _settings.GameExes;
        // #307: an Other platforms game follows its launcher's program, also after the launcher is edited.
        bool Stale(Game g) => g.Other is { } o && known.TryGetValue(g.Id, out var had)
            && !string.Equals(had.Path, o.ProgramPath, StringComparison.OrdinalIgnoreCase);
        var todo = games.Where(g => g.IsInstalled && (!known.ContainsKey(g.Id) || Stale(g))).ToList();
        if (todo.Count == 0) return;
        var found = await Task.Run(() =>
        {
            var now = DateTimeOffset.Now;
            var result = new Dictionary<string, ResolvedExe>();
            foreach (var g in todo)
            {
                try
                {
                    if (GameExeLookup.Prefill(g, now, EpicScanner.DefaultManifestDir) is { } exe) result[g.Id] = exe;
                }
                catch (Exception) { } // an unreadable folder: learned at the first launch instead
            }
            return result;
        });
        if (found.Count == 0) return;
        var exes = new Dictionary<string, ResolvedExe>(_settings.GameExes);
        foreach (var (id, exe) in found)
            if (exe.Source == ExeSource.Chosen && id.StartsWith(GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.IdPrefix, StringComparison.Ordinal)) exes[id] = exe;
            else exes.TryAdd(id, exe);
        CrashLog.Note("Game exe", $"Guessed {found.Count} game exe(s) from the stores' files");
        await ChangeSettingsAsync(_settings with { GameExes = exes });
    }

    /// <summary>A launch taught a game's exe: frame generation can now write its profile (#126).</summary>
    partial void OnGameExeLearned(Game game, ResolvedExe exe);
}
