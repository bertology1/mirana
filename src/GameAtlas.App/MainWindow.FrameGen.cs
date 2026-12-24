using System.Xml.Linq;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>
/// Frame generation with Lossless Scaling (#122–#129, #135): the game's row and panel in Game options, the cards in
/// Settings, the one-time setup, and writing each game's LS profile. Changes are kept in Game Atlas's settings at
/// once and written to LS when the panel closes, never while a game is running; a write that fails is retried later.
/// </summary>
public sealed partial class MainWindow
{
    private LosslessService Ls => _services.Lossless;
    private readonly LsChangeBatch _lsBatch = new();
    private readonly Dictionary<string, string> _lsNotes = [];
    private readonly Dictionary<string, string?> _antiCheat = [];
    private bool _lsBusy;
    private bool _lsSetupRunning;
    /// <summary>Demo only (CI screenshots): the LS state shown, stepped by Settings › Frame Generation's preview row.</summary>
    private int _lsDemoState;

    private const string WriteFailed = "Couldn't update Lossless Scaling. Your change is saved and will retry.";
    private const string NextLaunch = "Applies from the next launch";

    private void InitFrameGen()
    {
        GameOptions.FrameGenInfoFor = FrameGenInfoFor;
        GameOptions.ExeChoicesFor = game => game.InstallDir is { } dir && Directory.Exists(dir) ? GameExeLookup.ExesIn(dir).ToList() : [];
        GameOptions.FrameGenChanged += (game, next) => _ = SetFrameGenAsync(game, next);
        GameOptions.FrameGenDone += () => _ = FlushFrameGenAsync();
        GameOptions.LsSetupRequested += () => _ = RunLsSetupAsync();
        GameOptions.LsRestoreRequested += () => _ = OfferLsRestoreAsync();
        GameOptions.LsOpenRequested += OpenLosslessScaling;
        GameOptions.UpdateCheckRequested += () => { CloseGameOptions(); OpenUpdates(); };
        GameOptions.GameExeChosen += (game, path) => _ = ChooseGameExeAsync(game, path);
        Settings.LsStoreRequested += OpenLsStorePage;
        Settings.LsSetupRequested += () => _ = RunLsSetupAsync();
        Settings.LsRestoreRequested += () => _ = OfferLsRestoreAsync();
        Settings.LsRemoveSetupRequested += () => _ = RemoveLsSetupAsync();
        Settings.LsRefreshRequested += () => _ = RefreshLsAsync();
        Settings.FrameGenPreviewRequested += () => { if (AllGames.FirstOrDefault(g => g.IsInstalled) is { } g) PreviewFrameGen(g); };
        Settings.LsPreviewRequested += d => { _lsDemoState = ((_lsDemoState + Math.Sign(d)) % 5 + 5) % 5; ShowLsState(); };
        Settings.DeveloperMode = File.Exists(Path.Combine(_services.DataDir, "developer"));
        WatchOverlayNotices(); // #196
        Ls.Changed += _ => _dispatcher.TryEnqueue(() =>
        {
            ShowLsState();
            try { MaybeOfferLsSetup(); }
            catch (Exception ex) { CrashLog.Write("Lossless Scaling setup", ex); }
        });
    }

    // ---- State ------------------------------------------------------------------------------------------------------

    /// <summary>LS's state, or in the demo the state the preview row picked (Ready unless stepped).</summary>
    private LsStatus LsNow => IsDemo ? DemoLsStatus() : Ls.Status;

    private LsStatus DemoLsStatus()
    {
        var install = new LsInstall(@"C:\Program Files (x86)\Steam\steamapps\common\Lossless Scaling\LosslessScaling.exe",
            new Version(3, 2, 2, 0), "17312345", @"C:\Users\Player\AppData\Local\Lossless Scaling\Settings.xml", true);
        return _lsDemoState switch
        {
            1 => LsStatus.NotInstalled,
            2 => new LsStatus(LsAvailability.SetupNeeded, install, null, false),
            3 => new LsStatus(LsAvailability.UnsupportedVersion, install with { FileVersion = new Version(3, 3, 0, 1) }, null, true),
            4 => new LsStatus(LsAvailability.Ready, install, new LsReadResult(LsWriteGate.Corrupt, null, [], "The settings file is empty"), true),
            _ => new LsStatus(LsAvailability.Ready, install, null, true),
        };
    }

    private DateTime? LsRestoreFrom()
    {
        if (IsDemo) return DateTime.Today.AddHours(-3.5);
        var backups = Ls.Writer?.Backups() ?? [];
        return backups.Count > 0 ? backups[0].Taken : null;
    }

    /// <summary>Works out LS's state again: at start, on resume and when Settings › Frame Generation opens (#122, #129).</summary>
    private async Task RefreshLsAsync()
    {
        if (IsDemo) { ShowLsState(); return; }
        Ls.AllowUntested = _settings.LsAllowUntested;
        try { await Ls.RefreshAsync(_settings.LsSetupVersion); }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling", ex); }
        ShowLsState();
    }

    private void ShowLsState()
    {
        Settings.SetLossless(LsNow, LsRestoreFrom(), _lsSetupRunning);
        if (GameOptions.IsOpen) GameOptions.Refresh(null);
    }

    private FrameGenSettings FrameGenOf(Game game)
    {
        if (_settings.FrameGenByGame.TryGetValue(game.Id, out var fg)) return fg;
        return FrameGenSettings.DefaultFor(AntiCheat.Uses(AntiCheatSetting.Auto, AntiCheatIn(game)));
    }

    private string? AntiCheatIn(Game game)
    {
        if (_antiCheat.TryGetValue(game.Id, out var found)) return found;
        found = IsDemo ? null : AntiCheat.Detect(game.InstallDir);
        _antiCheat[game.Id] = found;
        if (found is not null) CrashLog.Note("Anti-cheat", $"{game.Title}: {found}");
        return found;
    }

    private FrameGenInfo? FrameGenInfoFor(Game game)
    {
        var status = LsNow;
        var fg = FrameGenOf(game);
        var exe = StoredExe(game);
        var filter = LsFilter.For(game.Id, _settings.GameExes);
        var followed = status.Read?.Settings is { } snapshot && fg.State == FrameGenState.FollowLsProfile
            ? LsProfileSync.Followed(snapshot, fg, filter)
            : null;
        var note = _lsNotes.GetValueOrDefault(game.Id);
        if (note is null && fg.IsOn && exe is null) note = NextLaunch;
        if (note is null && _settings.LsPendingGames.Contains(game.Id) && !IsDemo) note = WriteFailed;
        return new FrameGenInfo(status, fg, exe, AntiCheatIn(game), followed, note, _lsBusy || _lsSetupRunning, status.Corrupt ? LsRestoreFrom() : null,
            IsDemo && filter is null ? "Hollow Knight.exe" : filter);
    }

    // ---- Changes and writes (#125, #126) ----------------------------------------------------------------------------

    private async Task SetFrameGenAsync(Game game, FrameGenSettings next)
    {
        _lsNotes.Remove(game.Id);
        // #202: the running game's On/Off is LS's Scale hotkey (a toggle), pressed when the game is back in front.
        if (FrameGenOf(game).IsOn != next.IsOn && _launchedSinceActive && ReferenceEquals(_lastLaunched, game) && GameStillRunning())
        {
            if (next.IsOn && !_launchFrameGenOn)
                ShowToast($"Frame generation turns on the next time you start {game.Title}");
            else
            {
                _toggleOnResume = next.IsOn;
                CrashLog.Note("Frame generation", $"{game.Title}: {(next.IsOn ? "On" : "Off")} with the Scale hotkey when the game is back in front");
            }
        }
        var all = new Dictionary<string, FrameGenSettings>(_settings.FrameGenByGame) { [game.Id] = next };
        await ChangeSettingsAsync(_settings with { FrameGenByGame = all });
        QueueFrameGen(game);
        GameOptions.Refresh(null);
    }

    /// <summary>Queues the game's profile sync; it's written at the next flush.</summary>
    private void QueueFrameGen(Game game)
    {
        if (IsDemo) return;
        var target = new FrameGenTarget(game.Id, game.Title, LsFilter.For(game.Id, _settings.GameExes), FrameGenOf(game), _settings.LsProfileTitles.GetValueOrDefault(game.Id));
        _lsBatch.Queue(game.Id, doc =>
        {
            var result = LsProfileSync.Sync(doc, target, out var changed);
            _lsOutcomes[game.Id] = (game, result);
            return changed;
        });
        if (!_settings.LsPendingGames.Contains(game.Id))
            _ = ChangeSettingsAsync(_settings with { LsPendingGames = [.. _settings.LsPendingGames, game.Id] });
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (Game Game, FrameGenSyncResult Result)> _lsOutcomes = new();

    /// <summary>Writes what's queued: when the panel or drawer closes and when you're back from a game. Never during play.</summary>
    private async Task FlushFrameGenAsync()
    {
        if (IsDemo || _lsBusy || _lsBatch.IsEmpty) return;
        if (GameStillRunning()) { CrashLog.Note("LS settings", "A game is running: the write waits until it closes"); return; }
        if (!Ls.Status.CanWrite || Ls.Writer is not { } writer) return; // kept; retried when LS is ready
        _lsBusy = true;
        GameOptions.Refresh(null);
        LsWriteResult result;
        try { result = await _lsBatch.FlushAsync(writer); }
        catch (Exception ex) { CrashLog.Write("LS settings", ex); result = LsWriteResult.Failed; }
        _lsBusy = false;
        await AfterLsWriteAsync(result);
    }

    private async Task AfterLsWriteAsync(LsWriteResult result)
    {
        CrashLog.Note("LS settings", $"Write: {result}");
        var ok = result is LsWriteResult.Applied or LsWriteResult.NoChange;
        var settings = _settings;
        var fgs = new Dictionary<string, FrameGenSettings>(settings.FrameGenByGame);
        var titles = new Dictionary<string, string>(settings.LsProfileTitles);
        var pending = settings.LsPendingGames.ToList();
        foreach (var (id, (game, outcome)) in _lsOutcomes.ToList())
        {
            _lsOutcomes.TryRemove(id, out _);
            if (!ok) { _lsNotes[id] = result == LsWriteResult.PrivateCopy ? "Windows kept the change away from Lossless Scaling" : WriteFailed; continue; }
            pending.Remove(id);
            _lsNotes.Remove(id);
            switch (outcome.Outcome)
            {
                case FrameGenSyncOutcome.Conflict:
                    // The player's own profile already covers this exe: follow it instead of adding a second one.
                    fgs[id] = (fgs.GetValueOrDefault(id) ?? FrameGenSettings.Defaults) with { State = FrameGenState.FollowLsProfile, LsProfileKey = outcome.ProfileTitle };
                    _lsNotes[id] = $"Using your Lossless Scaling profile '{outcome.ProfileTitle}'";
                    break;
                case FrameGenSyncOutcome.ExeUnknown:
                    _lsNotes[id] = NextLaunch;
                    pending.Add(id); // written once a launch has taught the exe
                    break;
                case FrameGenSyncOutcome.Written or FrameGenSyncOutcome.Unchanged when outcome.ProfileTitle is { } title:
                    titles[id] = title;
                    break;
            }
        }
        if (!ok) foreach (var id in _lsNotes.Keys.ToList()) if (!pending.Contains(id)) pending.Add(id);
        await ChangeSettingsAsync(_settings with { FrameGenByGame = fgs, LsProfileTitles = titles, LsPendingGames = pending.Distinct().ToList() });
        await RefreshLsAsync();
        if (result == LsWriteResult.Applied && _settings.FrameGenByGame.Values.Any(f => f.IsOn)) _ = Ls.EnsureRunningAsync();
    }

    /// <summary>
    /// At start and when back from a game: re-queue changes that weren't written, remove profiles of games that left
    /// the library, the one-time cleanup of the old integration's profiles, and start LS if a game uses it.
    /// </summary>
    /// <summary>
    /// Lossless Scaling is installed but not set up, and Game Atlas has never shown the setup on its own: show it now,
    /// once. Never over a game or the in-game controls card (whose Turn on runs the same setup); never again after.
    /// </summary>
    private void MaybeOfferLsSetup()
    {
        if (IsDemo || !_settingsLoaded || _lsSetupRunning) return;
        var offered = _settings.LsSetupPromptShown || OnceMarker.Has(_services.DataDir, OnceMarker.LsSetup); // #211: once per install
        if (!LsSetupPrompt.ShouldShow(Ls.Status, offered)) return;
        if (_launching || _launchedSinceActive || !_windowActive || _current is InGameControlsView) return;
        if (!_settings.InGameControlsAsked && !OnceMarker.Has(_services.DataDir, OnceMarker.InGameControls)) return; // the card comes first; its answer brings this back
        CrashLog.Note("Lossless Scaling", "Setup: not set up and never offered; showing it once");
        _ = RunLsSetupAsync();
    }

    private async Task CatchUpFrameGenAsync()
    {
        if (IsDemo) return;
        await RefreshLsAsync();
        MaybeOfferLsSetup();
        if (!Ls.Status.CanWrite) return;
        var games = AllGames;
        foreach (var id in _settings.LsPendingGames)
            if (games.FirstOrDefault(g => g.Id == id) is { } game) QueueFrameGen(game);
        if (games.Count > 0)
        {
            var ids = games.Select(g => g.Id).ToHashSet();
            var titles = _settings.LsProfileTitles;
            var legacy = !_settings.LsLegacyCleaned;
            _lsBatch.Queue("_housekeeping", doc =>
            {
                var removed = LsProfileSync.RemoveGames(doc, ids, titles);
                var old = legacy ? LsProfileSync.RemoveLegacy(doc) : 0;
                if (removed > 0) CrashLog.Note("LS settings", $"Removing {removed} profile(s) of games no longer in the library");
                if (legacy) CrashLog.Note("LS settings", $"Removing {old} profile(s) left by the old integration");
                return removed + old > 0;
            });
            if (legacy) await ChangeSettingsAsync(_settings with { LsLegacyCleaned = true });
        }
        await FlushFrameGenAsync();
        if (_settings.FrameGenByGame.Values.Any(f => f.IsOn)) await Ls.EnsureRunningAsync();
    }

    /// <summary>
    /// Before a launch: LS must be running for a game with frame generation on (#123). #241: with in-game controls on, it
    /// starts hidden for every game, so turning frame gen on from the widget later never has to start it over the game.
    /// </summary>
    private async Task PrepareFrameGenAsync(Game game)
    {
        if (IsDemo || !FrameGenOf(game).IsOn && !_settings.InGameControlsEnabled) return;
        if (!_lsBatch.IsEmpty) await FlushFrameGenAsync();
        var start = Ls.EnsureRunningAsync();
        await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(3)));
    }

    /// <summary>The launch the hotkey was last tried for (its start time), so it's pressed once per launch.</summary>
    private DateTimeOffset _hotkeyLaunch;

    /// <summary>
    /// The game is in front after Play: once LS's auto-scale delay has passed, press LS's own Scale hotkey if it isn't
    /// scaling yet (LS's auto scale alone didn't start on the device). The hotkey is read from LS's settings each time.
    /// Never for a game with anti-cheat.
    /// </summary>
    private async Task StartScalingByHotkeyAsync(Game game)
    {
        if (IsDemo || !FrameGenOf(game).IsOn || AntiCheatIn(game) is not null || Ls.Status.Install is not { } install) return;
        var wait = LsHotkey.FallbackWait(FrameGenOf(game).AutoScaleDelay);
        try
        {
            // LS may still be starting (the task starts it at Play): try again a little later, three times at most.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var press = attempt == 0 ? wait : TimeSpan.FromSeconds(4);
                var result = await Task.Run(() => LsHotkey.StartScalingAsync(install.SettingsPath, CanScale,
                    press, () => _dispatcher.TryEnqueue(() => ShowFrameGenNotice(press))));
                if (result is not (LsHotkeyResult.NotRunning or LsHotkeyResult.NotInFront)) break;
                if (!ReferenceEquals(_lastLaunched, game) || !GameStillRunning() && _playingProcess is { Length: > 0 }) break;
            }
        }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling hotkey", ex); }
    }

    /// <summary>
    /// The game is in front and Lossless Scaling can scale it. In exclusive full screen it can't, and trying makes the
    /// screen flicker, so its hotkey isn't pressed there.
    /// </summary>
    private bool CanScale(nint window) => IsPlayingWindow(window) && !InExclusiveFullScreen();

    /// <summary>Frame generation was on when the running game launched, so LS's profile for it has frame generation.</summary>
    private bool _launchFrameGenOn;
    /// <summary>#202: On or Off asked for in Game options while the game ran; done when the game is back in front.</summary>
    private bool? _toggleOnResume;

    /// <summary>#202: the game is back in front after Game options changed On/Off: press LS's Scale hotkey (a toggle).</summary>
    private async Task ToggleOnResumeAsync(Game game)
    {
        if (_toggleOnResume is not { } on || Ls.Status.Install is not { } install || IsDemo) return;
        _toggleOnResume = null;
        if (on && AntiCheatIn(game) is not null) return;
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                // #251: the game is already in front and LS has nothing to wait for: press after the short grace.
                var press = on ? LsHotkey.FallbackWait(0) : TimeSpan.FromSeconds(1.5);
                var result = await Task.Run(() => LsHotkey.SetScalingAsync(on, install.SettingsPath, on ? CanScale : IsPlayingWindow,
                    press, on ? () => _dispatcher.TryEnqueue(() => ShowFrameGenNotice(press)) : null));
                if (result is not LsHotkeyResult.NotInFront) break;
            }
        }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling hotkey", ex); }
    }

    /// <summary>#196: over the game, before the hotkey is pressed (#251: up to 5 s ahead). A toast that never takes focus.</summary>
    private void ShowFrameGenNotice(TimeSpan press) => ShowOverGame(LsHotkey.NoticeFor(press));

    private void ShowOverGame(string message)
    {
        try
        {
            CrashLog.Note("Frame generation", $"Over the game: {message}");
            (_overlay ??= new()).Show(message, GameAtlas.Core.Notifications.ToastKind.Info, _settings.NotificationPosition, TimeSpan.FromSeconds(4));
        }
        catch (Exception ex) { CrashLog.Write("Overlay toast", ex); }
    }

    private FileSystemWatcher? _noticeWatcher;
    private DateTimeOffset _lastNotice;

    /// <summary>
    /// #196: the background helper (no window of its own) leaves overlay-notice.json when Game Bar closes and frame
    /// generation is about to start; Game Atlas shows it over the game.
    /// </summary>
    private void WatchOverlayNotices()
    {
        if (IsDemo) return;
        try
        {
            var watcher = new FileSystemWatcher(_services.DataDir, OverlayNotice.FileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };
            void Changed(object? _, FileSystemEventArgs __) => _dispatcher.TryEnqueue(ShowOverlayNotice);
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Renamed += (_, _) => _dispatcher.TryEnqueue(ShowOverlayNotice);
            watcher.EnableRaisingEvents = true;
            _noticeWatcher = watcher;
            Closed += (_, _) => watcher.Dispose();
        }
        catch (Exception ex) { CrashLog.Write("Overlay notices", ex); }
    }

    private void ShowOverlayNotice()
    {
        if (OverlayNotice.ReadFresh(Path.Combine(_services.DataDir, OverlayNotice.FileName), DateTimeOffset.Now) is not { } note) return;
        if (note.At <= _lastNotice) return; // the watcher reports one write more than once
        _lastNotice = note.At;
        ShowOverGame(note.Message);
    }

    /// <summary>#127 → #126: a launch taught the exe of a game with frame generation on; written once the game closes.</summary>
    partial void OnGameExeLearned(Game game, ResolvedExe exe)
    {
        if (FrameGenOf(game).IsOn || _settings.LsProfileTitles.ContainsKey(game.Id)) QueueFrameGen(game);
        _lsNotes.Remove(game.Id);
        // #252: another game whose exe has the same name now needs its full path in its filter, so its profile is
        // never applied to this one.
        foreach (var other in AllGames)
            if (other.Id != game.Id && _settings.GameExes.GetValueOrDefault(other.Id) is { } theirs
                && theirs.Name.Equals(exe.Name, StringComparison.OrdinalIgnoreCase)
                && (FrameGenOf(other).IsOn || _settings.LsProfileTitles.ContainsKey(other.Id)))
                QueueFrameGen(other);
    }

    /// <summary>#253: Lossless Scaling's own window, for setting a profile up by hand on an untested version.</summary>
    private void OpenLosslessScaling()
    {
        if (IsDemo) { ShowToast("Demo: opens Lossless Scaling"); return; }
        if (Ls.Status.Install is not { } install || !File.Exists(install.ExePath)) { ShowToast("Lossless Scaling wasn't found"); return; }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(install.ExePath) { UseShellExecute = true, WorkingDirectory = install.InstallDir });
            CrashLog.Note("Lossless Scaling", "Opened for setting up auto scale by hand (#253)");
        }
        catch (Exception ex)
        {
            CrashLog.Write("Lossless Scaling", ex);
            ShowToast("Lossless Scaling couldn't be opened");
        }
    }

    private async Task ChooseGameExeAsync(Game game, string? path)
    {
        var exe = path is null ? null : new ResolvedExe(Path.GetFileName(path), path, null, DateTimeOffset.Now, ExeSource.Chosen);
        await SetGameExeAsync(game.Id, exe);
        CrashLog.Note("Game exe", $"{game.Title}: {(exe is null ? "work it out at the next launch" : $"chosen {exe.Name}")}");
        if (exe is not null) OnGameExeLearned(game, exe);
        GameOptions.Refresh(null);
    }

    // ---- Setup, restore, store page (#123, #125, #129) --------------------------------------------------------------

    private async Task RunLsSetupAsync()
    {
        if (_lsSetupRunning) return;
        if (IsDemo) { ShowToast("Demo: setup asks Windows for permission once, then Lossless Scaling runs hidden."); return; }
        _lsSetupRunning = true;
        ShowLsState();
        try
        {
            // The task is already registered for this Lossless Scaling (only the record of it was lost): no prompt.
            await RefreshLsAsync();
            if (Ls.Status.Install is not null && Ls.Status.TaskOk)
            {
                CrashLog.Note("Lossless Scaling", "Setup: the task is already there; no permission prompt");
                await ChangeSettingsAsync(_settings with { LsSetupVersion = LsTask.SetupVersion });
                return;
            }
            // Shown: Game Atlas never shows it on its own again (MaybeOfferLsSetup).
            OnceMarker.Set(_services.DataDir, OnceMarker.LsSetup, DateTimeOffset.Now);
            if (!_settings.LsSetupPromptShown) await ChangeSettingsAsync(_settings with { LsSetupPromptShown = true });
            switch (await Ls.SetupAsync())
            {
                case LosslessService.SetupResult.Done:
                    await ChangeSettingsAsync(_settings with { LsSetupVersion = LsTask.SetupVersion });
                    ShowToast("Lossless Scaling is set up. It runs hidden in the background.");
                    break;
                case LosslessService.SetupResult.Declined:
                    ShowToast("Setup needs Windows' permission. Try again when you're ready.");
                    break;
                default:
                    ShowToast("Couldn't set up Lossless Scaling. Details are in crash.txt.");
                    break;
            }
        }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling setup", ex); ShowToast("Couldn't set up Lossless Scaling."); }
        finally
        {
            _lsSetupRunning = false;
            await CatchUpFrameGenAsync();
            ShowLsState();
        }
    }

    private async Task RemoveLsSetupAsync()
    {
        if (IsDemo) return;
        if (!await ConfirmAsync("Remove the Lossless Scaling setup?",
                "Game Atlas deletes its hidden start task. Your Lossless Scaling settings and profiles stay. Windows asks for permission.",
                "Remove", "Not now")) return;
        if (await Ls.RemoveSetupAsync())
        {
            await ChangeSettingsAsync(_settings with { LsSetupVersion = 0 });
            ShowToast("Removed the Lossless Scaling setup");
        }
        else ShowToast("The setup wasn't removed");
        await RefreshLsAsync();
    }

    /// <summary>Never silent (#125): "Restore Lossless Scaling settings from &lt;date&gt;?" with A Restore · B Not now.</summary>
    private async Task OfferLsRestoreAsync()
    {
        if (IsDemo) { ShowToast("Demo: restores the copy Game Atlas kept before its last change."); return; }
        var backups = Ls.Writer?.Backups() ?? [];
        if (Ls.Writer is not { } writer || backups.Count == 0)
        {
            ShowToast("There's no copy to restore yet");
            return;
        }
        var backup = backups[0];
        if (!await ConfirmAsync("Restore Lossless Scaling settings", $"Restore Lossless Scaling settings from {backup.Taken:d MMM yyyy, HH:mm}?", "Restore", "Not now")) return;
        var result = await writer.RestoreAsync(backup.Path);
        ShowToast(result == LsWriteResult.Applied ? "Lossless Scaling settings restored" : "Couldn't restore the settings");
        await RefreshLsAsync();
    }

    /// <summary>#129: LS's store page in the Steam client, else on the web.</summary>
    private async void OpenLsStorePage()
    {
        try
        {
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri($"steam://store/{LsLocator.AppId}"))) return;
        }
        catch (Exception) { }
        try { await Windows.System.Launcher.LaunchUriAsync(new Uri($"https://store.steampowered.com/app/{LsLocator.AppId}")); }
        catch (Exception ex) { CrashLog.Write("LS store page", ex); }
    }

    /// <summary>Demo only (CI screenshots): Game options opened on the frame generation panel.</summary>
    internal void PreviewFrameGen(Game game)
    {
        if (!_settings.FrameGenByGame.ContainsKey(game.Id))
        {
            var all = new Dictionary<string, FrameGenSettings>(_settings.FrameGenByGame) { [game.Id] = new FrameGenSettings { State = FrameGenState.On, Multiplier = 3 } };
            _settings = _settings with { FrameGenByGame = all };
            _services.CurrentSettings = _settings;
        }
        GameOptions.OpenFrameGen(game);
        Home.SetCovered(true);
        Library.SetCovered(true);
    }
}
