using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Art;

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

    private void OnSquareArtRequested()
    {
        if (_squareSync is { } running) { running.Cancel(); return; }
        if (_settings.Artwork.SquareTiles)
        {
            // Off: posters at once; the square art stays cached for next time.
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
                if (result.Games is { } updated && _demoLibrary is null) await _services.Library.UpdateArtAsync(updated);
                Home.SetSquare(true, animate: true);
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

    /// <summary>Reports progress on the UI thread.</summary>
    private sealed class UiProgress<T>(Microsoft.UI.Dispatching.DispatcherQueue dispatcher, Action<T> report) : IProgress<T>
    {
        public void Report(T value) => dispatcher.TryEnqueue(() => report(value));
    }
}
