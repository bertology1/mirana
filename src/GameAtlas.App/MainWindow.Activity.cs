using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;
using Microsoft.UI.Dispatching;

namespace GameAtlas.App;

/// <summary>
/// #237: what the stores are doing, on the left of the bottom bar and on the tiles. Steam's installs and updates are read
/// from its appmanifest files once a second while one is running; a file watcher on Steam's libraries wakes the polling
/// when a download starts, so nothing is read while nothing runs, and nothing while a game is in front.
/// </summary>
public sealed partial class MainWindow
{
    private DispatcherQueueTimer? _activityTimer;
    private IReadOnlyList<string> _steamFolders = [];
    private readonly List<FileSystemWatcher> _steamWatchers = [];
    private readonly Dictionary<string, DownloadRate> _downloadRates = [];
    private HashSet<string> _downloading = [];
    private bool _activityPolling;

    /// <summary>At start (not in --demo): finds Steam's libraries, watches them, and reads once.</summary>
    private async Task InitActivityAsync()
    {
        try
        {
            _steamFolders = await Task.Run(() =>
                new SteamScanner(Registries.Default).FindSteamRoot() is { } root ? SteamDownloads.Folders(root) : []);
        }
        catch (Exception ex) { CrashLog.Write("Activity", ex); }
        _activityTimer = _dispatcher.CreateTimer();
        _activityTimer.Interval = TimeSpan.FromSeconds(1); // never more often (#237)
        _activityTimer.Tick += (_, _) => _ = PollActivityAsync();
        foreach (var folder in _steamFolders)
        {
            try
            {
                var watcher = new FileSystemWatcher(folder, "appmanifest_*.acf")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                watcher.Changed += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Created += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Deleted += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.Renamed += (_, _) => _dispatcher.TryEnqueue(StartActivityPolling);
                watcher.EnableRaisingEvents = true;
                _steamWatchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { CrashLog.Note("Activity", $"Can't watch {folder}: {ex.Message}"); }
        }
        Closed += (_, _) => { foreach (var w in _steamWatchers) w.Dispose(); };
        StartActivityPolling();
    }

    /// <summary>Polls once a second until nothing runs. Not while a game (or anything else) is in front.</summary>
    private void StartActivityPolling()
    {
        if (_activityTimer is null || !_windowActive || _activityTimer.IsRunning) return;
        _activityTimer.Start();
        _ = PollActivityAsync();
    }

    private async Task PollActivityAsync()
    {
        if (_activityPolling) return;
        _activityPolling = true;
        try
        {
            var downloads = _steamFolders.Count == 0 ? [] : await Task.Run(() => SteamDownloads.Read(_steamFolders));
            var now = DateTimeOffset.Now;
            var items = new List<ActivityItem>();
            foreach (var d in downloads)
            {
                if (!_downloadRates.TryGetValue(d.AppId, out var rate)) _downloadRates[d.AppId] = rate = new DownloadRate();
                if (!d.Paused) rate.Add(now, d.Downloaded);
                items.Add(SteamDownloads.Describe(d, d.Paused ? null : rate.Left(d.ToDownload)));
                GameTile.SetLive(d.GameId, d.State, d.Progress);
            }
            HintsBar.SetActivities("steam:", items);
            var ids = downloads.Select(d => d.GameId).ToHashSet();
            foreach (var id in GameTile.LiveIds.Where(i => i.StartsWith("steam:", StringComparison.Ordinal) && !ids.Contains(i)).ToList())
                GameTile.SetLive(id, null, null);
            foreach (var appId in _downloadRates.Keys.Where(a => !ids.Contains($"steam:{a}")).ToList()) _downloadRates.Remove(appId);

            // A new install the library doesn't have yet, or one that finished: a quiet sync puts it on Home and in the
            // Library (marked as installing) or makes it a normal installed tile.
            var started = ids.Except(_downloading).Any(id => AllGames.All(g => g.Id != id));
            var finished = _downloading.Except(ids).Any();
            _downloading = ids;
            if ((started || finished) && !_syncing) _ = SyncAsync(announce: false);

            var more = PollUninstalls();
            if (downloads.Count == 0 && !more || !_windowActive) _activityTimer?.Stop();
        }
        catch (Exception ex) { CrashLog.Write("Activity", ex); _activityTimer?.Stop(); }
        finally { _activityPolling = false; }
    }

    /// <summary>Uninstalls handed to a store that are still running (#238); true while any is.</summary>
    private bool PollUninstalls() => false;
}
