using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>
/// #287: Settings › Appearance › Square artwork on Home. A starts a sync that gets SteamGridDB's square art for every
/// installed game; nothing is saved until it has finished, and Home keeps its posters until then. A again cancels.
/// Leaving Settings doesn't: the sync carries on in the background. When it's on, A turns it off at once.
/// </summary>
public sealed partial class MainWindow
{
    private const string SquareActivity = "square-art";
    /// <summary>Segoe Fluent Icons' grid (▣) for the bottom bar while square art is fetched.</summary>
    private const string SquareGlyph = "";

    private CancellationTokenSource? _squareSync;
    /// <summary>#328: the next settings change is the Square artwork row's own.</summary>
    private bool _squareToggled;

    private void OnSquareArtRequested()
    {
        if (_squareSync is { } running) { running.Cancel(); return; }
        if (_settings.Artwork.SquareTiles)
        {
            // Off: posters at once; the square art stays cached for next time.
            if (_demoLibrary is null) OnceMarker.SetChoice(_services.DataDir, OnceMarker.SquareTiles, false);
            CrashLog.Note("Square artwork", "Turned off");
            _squareToggled = true;
            _ = ChangeSettingsAsync(_settings with { Artwork = _settings.Artwork with { SquareTiles = false } });
            return;
        }
        _ = RunSquareSyncAsync();
    }

    private async Task RunSquareSyncAsync()
    {
        var cts = new CancellationTokenSource();
        _squareSync = cts;
        var artwork = _services.Artwork;
        artwork.SquarePending = true;
        Settings.SquareArt = new SettingsView.SquareArtState(true, 0, 0, false);
        var progress = new UiProgress<SquareSyncProgress>(_dispatcher, p =>
        {
            if (_squareSync != cts) return;
            Settings.SquareArt = new SettingsView.SquareArtState(true, p.Done, p.Total, false);
            HintsBar.SetActivity(SquareActivity, new ActivityItem(SquareActivity, ActivityKind.Sync,
                p.Total > 0 ? $"Getting square artwork · {p.Done} of {p.Total} {(p.Total == 1 ? "game" : "games")}" : "Getting square artwork",
                "SteamGridDB", p.Total > 0 ? Math.Clamp((double)p.Done / p.Total, 0, 1) : null, Glyph: SquareGlyph));
        });
        SquareSyncResult result;
        try
        {
            var games = (_demoLibrary ?? _services.Library.Current).Games;
            result = await Task.Run(() => artwork.SquareSyncAsync(games, progress, cts.Token));
        }
        catch (Exception ex)
        {
            CrashLog.Write("Square artwork", ex);
            result = new SquareSyncResult(SquareSyncOutcome.Interrupted, 0, 0, null);
        }
        finally
        {
            artwork.SquarePending = false;
            _squareSync = null;
            HintsBar.SetActivity(SquareActivity, null);
        }

        switch (result.Outcome)
        {
            case SquareSyncOutcome.Complete:
                Settings.SquareArt = null;
                // #302: the choice is kept first, before the library is saved, so a restart or a failed save can't lose it.
                if (_demoLibrary is null) OnceMarker.SetChoice(_services.DataDir, OnceMarker.SquareTiles, true);
                CrashLog.Note("Square artwork", $"Sync complete ({result.Done} of {result.Total}); turned on");
                if (result.Games is { } updated && _demoLibrary is null) await _services.Library.UpdateArtAsync(updated);
                Home.SetSquare(true, animate: true);
                _squareToggled = true;
                await ChangeSettingsAsync(_settings with { Artwork = _settings.Artwork with { SquareTiles = true } });
                ShowToast("Square artwork is on");
                break;
            case SquareSyncOutcome.Cancelled:
                Settings.SquareArt = null; // back to Off; what was found stays cached
                break;
            default:
                Settings.SquareArt = new SettingsView.SquareArtState(false, result.Done, result.Total, true);
                break;
        }
    }

    /// <summary>
    /// #302: at start-up, after settings.json is read. If the file lost Square artwork (the marker says otherwise), it
    /// gets it back and is saved, so Home opens with the shape the player chose and no new sync is needed.
    /// </summary>
    private void RestoreSquareTiles()
    {
        if (IsDemo) return;
        var choice = OnceMarker.Choice(_services.DataDir, OnceMarker.SquareTiles);
        var inSettings = _settings.Artwork.SquareTiles;
        CrashLog.Note("Square artwork", $"Loaded: {(inSettings ? "On" : "Off")}{(choice is { } c ? $" (last choice: {(c ? "On" : "Off")})" : "")}");
        if (choice is null) // chosen on a build without the marker: keep it now
        {
            if (inSettings) OnceMarker.SetChoice(_services.DataDir, OnceMarker.SquareTiles, true);
            return;
        }
        var (square, restored) = OnceMarker.SquareTilesAtStart(inSettings, choice);
        if (!restored) return;
        CrashLog.Note("Square artwork", $"The settings file had lost the choice; back to {(square ? "On" : "Off")}");
        _settings = _settings with { Artwork = _settings.Artwork with { SquareTiles = square } };
        _ = _services.Settings.SaveAsync(_settings).ContinueWith(t => CrashLog.Write("Saving settings", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <summary>
    /// #328: only the Square artwork row turns square tiles on or off, and it writes its marker first. A settings change
    /// from anywhere else that disagrees with the marker was built from a stale copy, so the marker's choice is kept.
    /// </summary>
    private GameAtlasSettings KeepSquareChoice(GameAtlasSettings next)
    {
        if (_squareToggled) { _squareToggled = false; return next; } // the row's own change, even if its marker didn't save
        if (IsDemo || !_settingsLoaded) return next;
        var (square, kept) = OnceMarker.SquareTilesAtStart(next.Artwork.SquareTiles, OnceMarker.Choice(_services.DataDir, OnceMarker.SquareTiles));
        if (!kept) return next;
        CrashLog.Note("Square artwork", $"A settings change would have turned it {(next.Artwork.SquareTiles ? "on" : "off")}; kept {(square ? "On" : "Off")}");
        return next with { Artwork = next.Artwork with { SquareTiles = square } };
    }

    /// <summary>Reports progress on the UI thread.</summary>
    private sealed class UiProgress<T>(Microsoft.UI.Dispatching.DispatcherQueue dispatcher, Action<T> report) : IProgress<T>
    {
        public void Report(T value) => dispatcher.TryEnqueue(() => report(value));
    }
}
