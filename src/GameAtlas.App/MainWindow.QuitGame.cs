using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;
using Windows.Graphics;

namespace GameAtlas.App;

/// <summary>
/// #369: Quit game, from the drawer and from Now playing: everything the launch started is asked to close, and "closed" is
/// only said once it has ended. Still running: the player chooses, and only a held A ends it. Never a store, never
/// anything that ran before Play.
/// </summary>
public sealed partial class MainWindow
{
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(8), ForceWait = TimeSpan.FromSeconds(5);
    private LaunchedProcesses? _launch;
    private bool _quitting;

    /// <summary>At Play, before anything starts: what's running already is never closed.</summary>
    private void TrackProcesses(Game game)
    {
        try
        {
            var now = ProcessTools.Snapshot();
            // Play again on a game that's still running keeps what its first launch started.
            if (_launch?.GameId == game.Id && _launch.Running(now, _playingProcess).Count > 0) return;
            _launch = new LaunchedProcesses(game.Id, now, _playStarted);
        }
        catch (Exception ex) { _launch = null; CrashLog.Write("Quit game", ex); }
    }

    /// <summary>From the drawer: it goes and the game is in front, so its own "Save first?" can be seen and answered.</summary>
    private async Task QuitFromDrawerAsync(Game game)
    {
        var over = _drawerOver;
        HideDrawer(over);
        _drawerModel = null; // its changes are stored, and queued for Lossless Scaling once the game has closed
        await QuitGameAsync(game, over);
    }

    /// <param name="over">The game's window when asked from the drawer; 0 from Game Atlas.</param>
    private async Task QuitGameAsync(Game game, nint over)
    {
        if (_quitting || IsDemo) return;
        _quitting = true;
        _takeover.End();
        try
        {
            if (_launch is not { } launch || launch.GameId != game.Id) { Say(QuitMessage.Line(QuitResult.NotOurs, game.Title), over, ToastKind.Attention); return; }
            Say($"Closing {game.Title}…", over, ToastKind.Info);
            var name = _playingProcess;
            var (result, left) = await Task.Run(() => AskToCloseAsync(launch, name));
            CrashLog.Note("Quit game", $"{game.Title}: {result}{(left.Count > 0 ? $" ({string.Join(", ", left.Select(p => p.Name).Distinct())})" : "")}");
            if (QuitMessage.For(result, game.Title) is { } message)
            {
                var inGame = over != 0 && !_windowActive;
                var answer = inGame ? await AskOverGameAsync(message, over) : await QuitAsk.AskAsync(new QuitMessageCard(message));
                CrashLog.Note("Quit game", $"Answer: {answer}");
                switch (answer)
                {
                    case QuitAnswer.Keep:
                        _quitting = false; // Resume waits for it
                        if (!inGame) ResumeGame();
                        return;
                    case QuitAnswer.Minimise:
                        if (PlayingWindow() is var w && w != 0) ShowWindow(w, 7 /* SW_SHOWMINNOACTIVE */);
                        return;
                }
                result = await Task.Run(() => ForceAsync(launch, name, left));
                CrashLog.Note("Quit game", $"Force quit {game.Title}: {result}");
            }
            if (result is not QuitResult.Closed) { Say(QuitMessage.Line(result, game.Title), _windowActive ? 0 : over, ToastKind.Attention); return; }
            _holds?.Stop();
            EndPause(); // #379
            _drawerModel = null; // its changes are stored, and queued for Lossless Scaling
            GameOptions.NowPlaying = null;
            if (GameOptions.IsOpen) GameOptions.Refresh(null);
            _launchedSinceActive = false;
            _launch = null;
            _services.Analytics.SessionEnded();
            if (!_windowActive) BringToFront();
            ShowToast(QuitMessage.Line(QuitResult.Closed, game.Title));
            _ = CatchUpFrameGenAsync(); // what waited for the game to close
        }
        catch (Exception ex) { CrashLog.Write("Quit game", ex); }
        finally { _quitting = false; }
    }

    private void Say(string message, nint over, ToastKind kind)
    {
        if (over != 0) OverToast(message, kind);
        else ShowToast(message);
    }

    private static async Task<(QuitResult Result, IReadOnlyList<ProcessEntry> Left)> AskToCloseAsync(LaunchedProcesses launch, string? name)
    {
        var now = ProcessTools.Snapshot();
        if (launch.WasRunning(now, name)) return (QuitResult.NotOurs, []);
        var mine = launch.Running(now, name);
        bool IsGame(ProcessEntry p) => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        if (mine.Count == 0) return (now.Any(IsGame) ? QuitResult.NotOurs : QuitResult.Closed, []);
        if (mine.Any(p => IsGame(p) && ProcessTools.IsProtected(p.Id))) return (QuitResult.Elevated, mine);

        // Each program is asked once: asking twice could answer its own "Save first?". A launcher whose window only
        // appears after the game has gone is asked then.
        var asked = new HashSet<int>();
        var left = mine;
        for (var until = DateTimeOffset.Now + CloseWait; DateTimeOffset.Now < until;)
        {
            asked.UnionWith(ProcessTools.AskToClose(left.Select(p => p.Id).Where(id => !asked.Contains(id)).ToHashSet()));
            await Task.Delay(300);
            left = StillThere(launch, name, mine);
            if (left.Count == 0) return (QuitResult.Closed, []);
        }
        return (left.Any(p => ProcessTools.IsProtected(p.Id)) ? QuitResult.Elevated : QuitResult.StillRunning, left);
    }

    private static async Task<QuitResult> ForceAsync(LaunchedProcesses launch, string? name, IReadOnlyList<ProcessEntry> left)
    {
        for (var until = DateTimeOffset.Now + ForceWait; DateTimeOffset.Now < until;)
        {
            var there = StillThere(launch, name, left);
            if (there.Count == 0) return QuitResult.Closed;
            ProcessTools.End(there);
            await Task.Delay(400);
        }
        return StillThere(launch, name, left).Count == 0 ? QuitResult.Closed : QuitResult.StillRunning;
    }

    /// <summary>What the launch started that's running now, with those seen earlier whose parent has ended meanwhile.</summary>
    private static IReadOnlyList<ProcessEntry> StillThere(LaunchedProcesses launch, string? name, IReadOnlyList<ProcessEntry> earlier)
    {
        var now = ProcessTools.Snapshot();
        var there = launch.Running(now, name).ToList();
        there.AddRange(earlier.Where(e => now.Any(n => n.Id == e.Id && n.Name == e.Name && n.Started == e.Started) && there.All(t => t.Id != e.Id)));
        return there;
    }

    /// <summary>The message over the game, which is dimmed behind it. Afterwards the game has the front, unless it's leaving.</summary>
    private async Task<QuitAnswer> AskOverGameAsync(QuitMessage message, nint over)
    {
        var card = new QuitMessageCard(message);
        card.Sound += sound => _services.Sounds.Play(sound);
        _quitCard = card;
        try
        {
            var window = OverWindow();
            var screen = OverGameWindow.ScreenOf(over);
            var scale = OverGameWindow.ScaleOf(over);
            var width = Math.Min(720, screen.Width / scale * 0.9);
            RectInt32 At(double height)
            {
                var (w, h) = ((int)Math.Round(width * scale), (int)Math.Round(Math.Min(height, screen.Height / scale * 0.9) * scale));
                return new RectInt32(screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
            }
            _services.Sounds.SetActive(true);
            _input.SetCapture(card.OnAction);
            // As tall as its words. A stack never limits its height, so the card's height doesn't depend on the window's.
            var host = new Microsoft.UI.Xaml.Controls.StackPanel();
            host.Children.Add(card);
            card.SizeChanged += (_, e) =>
            {
                var height = e.NewSize.Height;
                if (height < 120) return; // not laid out with its words yet
                DispatcherQueue.TryEnqueue(() => { if (ReferenceEquals(_quitCard, card)) window.Place(At(height), (float)(22 * scale)); });
            };
            _keptFront = 0;
            window.Show(host, At(330), slide: false, radius: (float)(22 * scale), dim: screen, cover: !IsDemo && _drawerGame is { } g && NeedsCover(g, over) ? screen : null);
            CrashLog.Note("Quit game", $"Asked over the game: {message.Title}{(window.HasFront ? "" : " (without the front)")}");
            var answer = await card.Answer;
            if (answer == QuitAnswer.Minimise)
            {
                // Before the message goes: a program that runs as administrator wouldn't let Game Atlas take the front back.
                _front.PlayerLeft();
                _drawerLeaving = true;
                BringToFront();
                HideDrawer(0);
            }
            return answer;
        }
        finally
        {
            _quitCard = null;
            HideDrawer(IsWindow(over) ? over : 0); // does nothing to the front once the window has gone
        }
    }
}
