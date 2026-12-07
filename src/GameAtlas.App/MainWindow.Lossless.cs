using System.Diagnostics;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;

namespace GameAtlas.App;

/// <summary>
/// Lossless Scaling while you play: silent in the background (#111) and switchable in game (#112). LS is started once,
/// hidden, when Game Atlas starts; profiles are written when you change them, never mid-game; Hold View+RB in a game
/// presses LS's own shortcut; coming back mid-game opens Game options on Now playing.
/// </summary>
public sealed partial class MainWindow
{
    private InGameButtons? _inGame;
    private readonly OverlayToast _overlay = new();
    private DateTimeOffset _playStarted;
    /// <summary>The running game's program name (no .exe), worked out when it launched.</summary>
    private string? _playingProcess;

    private void InitLosslessLive()
    {
        _inGame = new InGameButtons(_dispatcher);
        _inGame.Held += () => _ = ToggleInGameAsync();
        GameOptions.ResumeRequested += _ => ResumeGame();
        GameOptions.LiveLosslessToggled += game => _ = ToggleFromGameAtlasAsync();
        GameOptions.CloseGameRequested += game => _ = CloseRunningGameAsync(game);
        Settings.NowPlayingPreviewRequested += PreviewNowPlaying;
        Settings.InGameToastPreviewRequested += () =>
            _overlay.Show("Lossless Scaling on", ToastKind.Done, _settings.NotificationPosition);
    }

    /// <summary>At Game Atlas start (#111): start LS hidden, in the tray, if any game uses it.</summary>
    private void WarmUpLossless()
    {
        if (IsDemo) return;
        var ls = _settings.Lossless;
        _ = Task.Run(async () =>
        {
            try { if (_services.Lossless.WarmUp(ls)) await LosslessLive.WatchStartAsync(_hwnd); }
            catch (Exception ex) { CrashLog.Write("Lossless warm-up", ex); }
        });
    }

    /// <summary>At Play: remember the game's program, so coming back can tell whether it's still running.</summary>
    private void TrackLaunch(Game game)
    {
        _playStarted = DateTimeOffset.Now;
        _playingProcess = null;
        GameOptions.NowPlaying = null;
        _ = Task.Run(() =>
        {
            try { _playingProcess = GameExecutables.Guess(game) is { } exe ? Path.GetFileNameWithoutExtension(exe) : null; }
            catch (Exception) { }
        });
    }

    private bool GameStillRunning()
    {
        if (_playingProcess is not { Length: > 0 } name) return false;
        var running = Process.GetProcessesByName(name);
        foreach (var p in running) p.Dispose();
        return running.Length > 0;
    }

    /// <summary>A game took the foreground: watch for the toggle buttons, and keep LS's window out of sight.</summary>
    private void OnGameInFront()
    {
        if (_services.LosslessExe is null) return;
        _inGame?.Watch(true, _settings.Lossless.ToggleButtons);
        _ = Task.Run(() => LosslessLive.WatchStartAsync(_hwnd));
    }

    /// <summary>
    /// Back in Game Atlas after Play. True when the game is still running: Game options opens on Now playing and the
    /// session stays open. False when it has ended, and LS's pending profiles and Close on return are handled.
    /// </summary>
    private bool OnBackFromGame()
    {
        _inGame?.Watch(false, "");
        if (_lastLaunched is { } playing && GameStillRunning())
        {
            GameOptions.NowPlaying = (playing.Id, DateTimeOffset.Now - _playStarted, LosslessLive.IsScaling());
            OpenGameOptions(playing);
            return true;
        }
        GameOptions.NowPlaying = null;
        var ls = _settings.Lossless;
        var games = _services.Library.Current.Games;
        var env = DisplayInfo.Environment(_hwnd);
        _ = Task.Run(() => _services.Lossless.OnReturnedToGameAtlas(ls, games, env, gameRunning: false));
        return false;
    }

    /// <summary>Settings changed: write the profiles of games whose LS options changed (#111), or keep them for later.</summary>
    private void ApplyLosslessChanges(LosslessSettings before, LosslessSettings after)
    {
        if (IsDemo || _services.LosslessExe is null) return;
        var ids = before.Games.Keys.Union(after.Games.Keys).Where(id => before.For(id) != after.For(id)).ToHashSet();
        if (ids.Count == 0) return;
        var games = _services.Library.Current.Games.Where(g => ids.Contains(g.Id)).ToList();
        var env = DisplayInfo.Environment(_hwnd);
        var running = _launchedSinceActive && GameStillRunning();
        _ = Task.Run(async () =>
        {
            var waits = false;
            try
            {
                foreach (var game in games) waits |= _services.Lossless.ApplyProfile(game, after, env, running);
                if (!running) await LosslessLive.WatchStartAsync(_hwnd);
            }
            catch (Exception ex) { CrashLog.Write("Lossless profile", ex); }
            if (waits) _dispatcher.TryEnqueue(() => ShowToast("Lossless Scaling changes apply the next time you play"));
        });
    }

    /// <summary>Hold View+RB in a game (#112): LS's shortcut for the game in front; the toast shows over the game.</summary>
    private async Task ToggleInGameAsync()
    {
        var game = LosslessLive.GameWindow(_hwnd);
        var hotkey = _services.Lossless.ReadHotkey();
        var result = await Task.Run(() => LosslessLive.ToggleAsync(game, hotkey));
        ShowLosslessResult(result, hotkey);
    }

    /// <summary>Now playing › Lossless Scaling: back to the game and toggle it there.</summary>
    private async Task ToggleFromGameAtlasAsync()
    {
        CloseGameOptions();
        var game = PlayingWindow();
        var hotkey = _services.Lossless.ReadHotkey();
        var result = await Task.Run(() => LosslessLive.ToggleAsync(game, hotkey));
        ShowLosslessResult(result, hotkey);
    }

    private void ShowLosslessResult(LsToggleResult result, LsHotkey hotkey)
    {
        var (text, kind) = result switch
        {
            LsToggleResult.TurnedOn => ("Lossless Scaling on", ToastKind.Done),
            LsToggleResult.TurnedOff => ("Lossless Scaling off", ToastKind.Info),
            LsToggleResult.ExclusiveFullscreen => ("Can't scale exclusive fullscreen. Set the game to borderless or windowed", ToastKind.Attention),
            LsToggleResult.GameIsAdmin => ("Can't scale this game: it runs as administrator", ToastKind.Error),
            LsToggleResult.NoGameWindow => ("Can't scale: no game window in front", ToastKind.Error),
            LsToggleResult.NotRunning => ("Lossless Scaling isn't running", ToastKind.Error),
            _ => ($"Lossless Scaling didn't respond to {hotkey.Display}", ToastKind.Error),
        };
        // The one toast allowed over a game: its own always-on-top window that never takes focus.
        if (_windowActive) Toasts.Show(new Toast(text, kind, ShowDuringGame: true));
        else _overlay.Show(text, kind, _settings.NotificationPosition);
    }

    private IntPtr PlayingWindow()
    {
        if (_playingProcess is not { Length: > 0 } name) return IntPtr.Zero;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
        return IntPtr.Zero;
    }

    private void ResumeGame()
    {
        CloseGameOptions();
        var w = PlayingWindow();
        if (w != IntPtr.Zero) LosslessLive.BringToFront(w);
        else ShowToast("Couldn't find the game's window");
    }

    private async Task CloseRunningGameAsync(Game game)
    {
        CloseGameOptions();
        var name = _playingProcess;
        await Task.Run(() =>
        {
            if (name is not { Length: > 0 }) return;
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    try
                    {
                        if (p.CloseMainWindow() && p.WaitForExit(5000)) continue;
                        p.Kill();
                    }
                    catch (Exception) { }
                }
            }
        });
        GameOptions.NowPlaying = null;
        _launchedSinceActive = false;
        _services.Analytics.SessionEnded();
        ShowToast($"{game.Title} closed");
        OnBackFromGame();
    }

    /// <summary>Demo only (CI screenshots): Game options as it opens when you come back mid-game.</summary>
    private void PreviewNowPlaying()
    {
        var game = _services.Library.Current.Games.FirstOrDefault(g => g.IsInstalled);
        if (game is null) return;
        GameOptions.NowPlaying = (game.Id, TimeSpan.FromMinutes(72), true);
        OpenGameOptions(game);
    }
}
