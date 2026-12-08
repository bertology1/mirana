using System.Diagnostics;
using System.Runtime.InteropServices;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App;

/// <summary>
/// Coming back to Game Atlas mid-game: Game options opens on Now playing, with Resume and Close game. The running
/// game is known by its program name, worked out when it launched.
/// </summary>
public sealed partial class MainWindow
{
    private DateTimeOffset _playStarted;
    /// <summary>The running game's program name (no .exe), worked out when it launched.</summary>
    private string? _playingProcess;

    private void InitNowPlaying()
    {
        GameOptions.ResumeRequested += _ => ResumeGame();
        GameOptions.CloseGameRequested += game => _ = CloseRunningGameAsync(game);
        Settings.NowPlayingPreviewRequested += PreviewNowPlaying;
    }

    /// <summary>At Play: remember the game's program, so coming back can tell whether it's still running.</summary>
    private void TrackLaunch(Game game)
    {
        _playStarted = DateTimeOffset.Now;
        GameOptions.NowPlaying = null;
        WatchLaunch(game); // #127: the game's real exe
    }

    private bool GameStillRunning()
    {
        if (_playingProcess is not { Length: > 0 } name) return false;
        var running = Process.GetProcessesByName(name);
        foreach (var p in running) p.Dispose();
        return running.Length > 0;
    }

    /// <summary>A game took the foreground after Play.</summary>
    private async void OnGameInFront()
    {
        // #135: once the game has settled in front, check whether it's in exclusive full screen.
        if (_lastLaunched is not { } game) return;
        if (_hotkeyLaunch != _playStarted) { _hotkeyLaunch = _playStarted; _ = StartScalingByHotkeyAsync(game); }
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (_activeState == false && _launchedSinceActive && ReferenceEquals(_lastLaunched, game)) MaybeBorderlessHint(game);
    }

    /// <summary>
    /// Back in Game Atlas after Play. True when the game is still running: Game options opens on Now playing and the
    /// session stays open. False when it has ended.
    /// </summary>
    private bool OnBackFromGame()
    {
        if (_lastLaunched is { } playing && GameStillRunning())
        {
            GameOptions.NowPlaying = (playing.Id, DateTimeOffset.Now - _playStarted);
            OpenGameOptions(playing);
            return true;
        }
        GameOptions.NowPlaying = null;
        return false;
    }

    private IntPtr PlayingWindow()
    {
        if (_playingProcess is not { Length: > 0 } name) return IntPtr.Zero;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
                if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
        return IntPtr.Zero;
    }

    /// <summary>Resume: puts the game back in front (the player asked for it), restoring it if it was minimised.</summary>
    private void ResumeGame()
    {
        CloseGameOptions();
        var w = PlayingWindow();
        if (w == IntPtr.Zero || !IsWindow(w)) { ShowToast("Couldn't find the game's window"); return; }
        if (IsIconic(w)) ShowWindow(w, 9 /* SW_RESTORE */);
        SetForegroundWindow(w);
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
        var game = AllGames.FirstOrDefault(g => g.IsInstalled);
        if (game is null) return;
        GameOptions.NowPlaying = (game.Id, TimeSpan.FromMinutes(72));
        OpenGameOptions(game);
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
}
