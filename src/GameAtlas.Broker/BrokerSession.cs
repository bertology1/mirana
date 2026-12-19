using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GameAtlas.Core.Amdnr;
using GameAtlas.Core.Art;
using GameAtlas.Core.Display;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Windows.ApplicationModel;

namespace GameAtlas.Broker;

/// <summary>
/// What the broker knows about the game being played (#168, #170): the game the widget is over, its saved profile and
/// the values being tried, Lossless Scaling's state, and the writes. Changes apply to the game's Lossless Scaling
/// profile for this session as soon as Game Bar closes (debounced, so several quick presses cause one LS restart,
/// #132); Save profile also stores them as the game's profile in Game Atlas's settings. Unsaved values are put back
/// when the game closes.
/// </summary>
public sealed partial class BrokerSession(string dataDir)
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(700);

    private readonly SettingsStore _store = new(Path.Combine(dataDir, "settings.json")) { Log = m => GameAtlas.Broker.Log.Write($"Settings: {m}") };
    private readonly LosslessService _ls = new(dataDir);
    private GameAtlasSettings _settings = new();
    private Game? _game;
    /// <summary>The library as last read, for "Jump back in" (#220).</summary>
    private IReadOnlyList<Game> _games = [];
    private ResolvedExe? _exe;
    private WidgetModel? _model;
    private bool _paused = true;
    private bool _saveFailed;
    private bool _hintDone;
    private bool _starting = true;
    private bool _applyPending;
    /// <summary>The LS profile holds values that aren't the saved ones: put them back when the game closes.</summary>
    private bool _sessionDirty;
    private DateTime _changedAt;
    private string? _toast;
    /// <summary>#305: AMD's driver settings for the Image tab, read from the driver each time the widget opens.</summary>
    private readonly AdlxDisplay _image = new();
    private ImageState? _imageState;
    private string? _imageError;
    /// <summary>#304: the tab shown ("ls" or "image").</summary>
    private string _tab = WidgetTabs.LosslessScaling;

    public event Action<WidgetView>? Pushed;

    /// <summary>Stay running (past the idle timeout) while unsaved session values must be put back when the game closes.</summary>
    public bool KeepAlive => _sessionDirty && GameRunning();

    public async Task<WidgetView> HandleAsync(string op, string? row, int dir, long hwnd, string? target, string? action)
    {
        switch (op)
        {
            case WidgetProtocol.Tab:
                await SwitchTabAsync(action);
                break;
            case WidgetProtocol.Adjust or WidgetProtocol.Press when ImageTab.IsImageRow(row):
                ChangeImage(row!, op == WidgetProtocol.Press ? null : dir);
                break;
            case WidgetProtocol.Press when AmdnrTab.IsRow(row):
                PressAmdnr(row!);
                break;
            case WidgetProtocol.Open:
                await OpenAsync(hwnd, target);
                break;
            case WidgetProtocol.Shown:
                _paused = true;
                OpenedWith();
                AmdnrShownAgain();
                break;
            case WidgetProtocol.Hidden:
                // Back to the game: apply now, so frame generation resumes with the new values (#168: within 2 s).
                _paused = false;
                AmdnrHidden();
                if (_applyPending) await ApplyAsync();
                var restarted = _wroteSinceShown;
                if (_model?.Current.IsOn == true) StartScalingByHotkey(restarted);
                else if (_onWhenShown) StopScalingByHotkey(); // #202: Off is the same Scale hotkey, a toggle
                break;
            case WidgetProtocol.Adjust when row is not null && _model?.Adjust(row, dir) == true:
                Log.Write($"Widget: {row} {(dir > 0 ? "→" : "←")} changed");
                Changed();
                break;
            case WidgetProtocol.Adjust:
                // #203: say why nothing changed, so a widget that doesn't respond can be told apart from one that isn't heard.
                Log.Write($"Widget: {row ?? "no row"} {(dir > 0 ? "→" : "←")} changed nothing ({Why()})");
                break;
            case WidgetProtocol.Press when row is not null && _model is { } m:
                var pressed = m.Press(row);
                Log.Write($"Widget: A on {row}: {pressed}{(pressed == WidgetPress.None ? $" ({Why()})" : "")}");
                switch (pressed)
                {
                    case WidgetPress.Changed: Changed(); break;
                    case WidgetPress.Saved: await SaveAsync(); break;
                    case WidgetPress.OpenTuning: OpenGameAtlas("tuning"); break;
                }
                break;
            case WidgetProtocol.Hold when _model?.ConfirmHold() == true:
                Changed();
                break;
            case WidgetProtocol.Save:
                await SaveAsync();
                break;
            case WidgetProtocol.Undo when _model?.Undo() == true:
                Changed();
                break;
            case WidgetProtocol.RunAction:
                await RunActionAsync(action);
                break;
            case WidgetProtocol.Play when _games.FirstOrDefault(g => g.Id == action) is { } recent:
                // #220: Game Atlas starts it, the way its own Play button does (splash, store, frame gen).
                Log.Write($"Widget: play {recent.Title}");
                OpenGameAtlas("launch", recent.Id);
                break;
        }
        return View();
    }

    private string Why() => _model is null ? "no game" : _model.ReadOnly ? "read-only: untested Lossless Scaling version" : "no change";

    /// <summary>Frame generation was on when Game Bar opened (#202: turning it off presses the Scale hotkey).</summary>
    private bool _onWhenShown;
    /// <summary>LS's settings were written (and LS restarted) since Game Bar opened.</summary>
    private bool _wroteSinceShown;
    /// <summary>The values LS's profile for this game holds now, as far as the broker knows.</summary>
    private FrameGenSettings? _lsHas;

    private void OpenedWith()
    {
        _onWhenShown = _model?.Current.IsOn == true;
        _wroteSinceShown = false;
    }

    /// <summary>
    /// #202: Game Bar closed with frame generation turned off: once the game is back in front, press LS's Scale hotkey if
    /// LS is scaling (it's a toggle). Never presses when LS isn't scaling.
    /// </summary>
    private void StopScalingByHotkey()
    {
        if (_ls.Status.Install is not { } install) return;
        var gamePid = LsHotkey.ProcessId((nint)_gameHwnd);
        bool IsGame(nint w) => gamePid != 0
            ? LsHotkey.ProcessId(w) == gamePid
            : LsHotkey.ProcessName(w) is { } n && !n.StartsWith("GameAtlas", StringComparison.OrdinalIgnoreCase)
                && !n.StartsWith("GameBar", StringComparison.OrdinalIgnoreCase) && n != LsLocator.ProcessName && n != "explorer";
        _ = Task.Run(async () =>
        {
            try
            {
                var result = await LsHotkey.StopScalingAsync(install.SettingsPath, IsGame, TimeSpan.FromSeconds(1.5));
                if (result is LsHotkeyResult.NotInFront)
                    await LsHotkey.StopScalingAsync(install.SettingsPath, IsGame, TimeSpan.FromSeconds(2));
            }
            catch (Exception ex) { Log.Write($"Hotkey (off) failed: {ex.Message}"); }
        });
    }

    /// <summary>
    /// Game Bar closed and the game is back in front: press LS's own Scale hotkey once LS's auto-scale delay has passed,
    /// if LS isn't scaling yet. The hotkey is read from LS's settings each time (it can be changed in LS at any time).
    /// Never for a game with anti-cheat.
    /// </summary>
    private void StartScalingByHotkey(bool lsRestarted)
    {
        if (_game is null || _model is not { } model || !model.Current.IsOn || model.AntiCheat || _ls.Status.Install is not { } install) return;
        var gamePid = LsHotkey.ProcessId((nint)_gameHwnd);
        var wait = LsHotkey.FallbackWait(model.Current.AutoScaleDelay, lsRestarted);
        bool IsGame(nint w) => gamePid != 0
            ? LsHotkey.ProcessId(w) == gamePid
            : LsHotkey.ProcessName(w) is { } n && !n.StartsWith("GameAtlas", StringComparison.OrdinalIgnoreCase)
                && !n.StartsWith("GameBar", StringComparison.OrdinalIgnoreCase) && n != LsLocator.ProcessName && n != "explorer";
        // #196: the player is told before the press (#251: as long ahead as the wait allows, 5 s at most). The helper
        // has no window: Game Atlas shows the note.
        Action NoticeIn(TimeSpan press) => () =>
        {
            var text = LsHotkey.NoticeFor(press);
            try { OverlayNotice.Write(dataDir, text, DateTimeOffset.Now); Log.Write($"Notice: {text}"); }
            catch (Exception ex) { Log.Write($"Notice failed: {ex.Message}"); }
        };
        _ = Task.Run(async () =>
        {
            try
            {
                // LS may still be restarting with the new values: try again a little later, once.
                var result = await LsHotkey.StartScalingAsync(install.SettingsPath, IsGame, wait, NoticeIn(wait));
                if (result is LsHotkeyResult.NotRunning or LsHotkeyResult.NotInFront)
                    await LsHotkey.StartScalingAsync(install.SettingsPath, IsGame, TimeSpan.FromSeconds(4), NoticeIn(TimeSpan.FromSeconds(4)));
            }
            catch (Exception ex) { Log.Write($"Hotkey failed: {ex.Message}"); }
        });
    }

    private long _gameHwnd;

    private async Task OpenAsync(long hwnd, string? target)
    {
        _gameHwnd = hwnd;
        _settings = await _store.LoadAsync();
        _ls.AllowUntested = _settings.LsAllowUntested;
        try { await _ls.RefreshAsync(_settings.LsSetupVersion); }
        catch (Exception ex) { Log.Write($"LS refresh failed: {ex.Message}"); }
        _starting = false;
        _paused = true;

        var games = await LoadGamesAsync();
        _games = games;
        var (game, exe) = FindGame(games, hwnd);
        Log.Write($"Open over {(target ?? "?")}: {(game is null ? "no game matched" : game.Title)}");
        if (game?.Id != _game?.Id)
        {
            // A different game: the last one's unsaved values are dropped (its profile is put back if needed).
            if (_sessionDirty && _game is not null) await RevertAsync();
            _game = game;
            _exe = exe;
            _saveFailed = false;
            _hintDone = false;
            _model = game is null ? null : NewModel(game);
        }
        // #241: LS starts now, hidden, while Game Bar is still open, so turning frame gen on later only changes settings;
        // the game gets the front back when Game Bar closes.
        if (game is not null && hwnd != 0 && !_ls.IsRunning())
        {
            Log.Write("Lossless Scaling isn't running: starting it while Game Bar is open");
            _ = _ls.EnsureRunningAsync(hwnd);
        }
        OpenedWith();
        // #305: the driver's values as they are now (AMD Software may have changed them); #304: the tab used last.
        ReadImage();
        ReadAmdnr();
        _tab = WidgetTabs.Open(Tabs(), _settings.WidgetTab);
    }

    // ---- #304/#305: tabs and the Image tab --------------------------------------------------------------------

    private IReadOnlyList<string> Tabs() => WidgetTabs.Available(_imageState?.AnySupported == true, AmdnrShown);

    private void ReadImage()
    {
        _imageState = _image.Read();
        _imageError = null;
        if (_imageState is { } s)
            Log.Write($"Image: brightness {(s.BrightnessSupported ? $"{s.Brightness} ({s.BrightnessRange.Min}–{s.BrightnessRange.Max})" : "not supported")}, " +
                $"contrast {(s.ContrastSupported ? $"{s.Contrast} ({s.ContrastRange.Min}–{s.ContrastRange.Max})" : "not supported")}, " +
                $"gamma {(s.GammaSupported ? ImageTab.GammaText(s.Gamma) : "not shown (no sRGB re-gamma, e.g. HDR)")}, " +
                $"saturation {(s.SaturationSupported ? $"{s.Saturation} ({s.SaturationRange.Min}–{s.SaturationRange.Max})" : "not supported")}, " +
                $"sharpening {(s.SharpeningSupported ? $"{(s.SharpeningOn ? "on" : "off")} {s.Sharpness} ({s.SharpnessRange.Min}–{s.SharpnessRange.Max})" : "not supported")}, " +
                $"sharpen desktop {(s.SharpenDesktopSupported ? s.SharpenDesktopOn ? "on" : "off" : "not supported")}");
    }

    private async Task SwitchTabAsync(string? tab)
    {
        var tabs = Tabs();
        if (tab is null || !tabs.Contains(tab) || tab == _tab) return;
        _tab = tab;
        Log.Write($"Widget: tab {WidgetTabs.Label(tab)}");
        if (tab == WidgetTabs.Image) ReadImage();
        if (tab == WidgetTabs.Amdnr) ReadAmdnr();
        try { _settings = await _store.UpdateAsync(latest => latest with { WidgetTab = tab }); }
        catch (Exception ex) { Log.Write($"Tab not saved: {ex.Message}"); }
    }

    /// <summary>◀/▶ (<paramref name="dir"/>) or A (null) on an Image row: written to the driver at once, then read back.</summary>
    private void ChangeImage(string row, int? dir)
    {
        if (_imageState is not { } state) return;
        var change = dir is { } d ? ImageTab.Adjust(state, row, d) : ImageTab.Press(state, row);
        if (change is null) { Log.Write($"Image: {row} changed nothing"); return; }
        var ok = ImageTab.Write(_image, change);
        Log.Write($"Image: {row} → {change} {(ok ? "applied" : "refused by the driver")}");
        ReadImage();
        if (!ok) _imageError = "The driver didn't take that change. Try again, or change it in AMD Software.";
        else if (row == ImageTab.ResetId) _toast = "Driver defaults restored";
    }

    private WidgetModel NewModel(Game game)
    {
        var saved = _settings.FrameGenByGame.GetValueOrDefault(game.Id);
        var antiCheat = AntiCheat.Uses(saved?.AntiCheat ?? AntiCheatSetting.Auto, AntiCheat.Detect(game.InstallDir));
        var readOnly = _ls.Status.Availability == LsAvailability.UnsupportedVersion;
        if (readOnly) Log.Write($"Lossless Scaling {_ls.Status.Version} isn't a tested version: only On/Off can change in the widget");
        // LS's profile holds the saved values (Game Atlas writes them before the game starts); unknown without a profile.
        // #258: the upscaling fields show what LS has for the game: its Atlas profile, else LS's default profile.
        var snapshot = _ls.Status.Read?.Settings;
        var lsScaling = LsScaling.ForGame(snapshot, game.Id);
        _lsHas = saved is { State: not FrameGenState.FollowLsProfile } ? LsScaling.Fill(saved, lsScaling).Normalized() : null;
        return new WidgetModel(game.Title, saved is { State: not FrameGenState.FollowLsProfile } ? saved : null, antiCheat, readOnly, RefreshRate(),
            LsScaling.ChoicesFrom(snapshot), lsScaling);
    }

    private void Changed()
    {
        _changedAt = DateTime.UtcNow;
        _applyPending = true;
        _saveFailed = false;
    }

    /// <summary>Every 2 s from the host: a debounced apply, and putting unsaved values back once the game closes.</summary>
    public async Task TickAsync()
    {
        if (_applyPending && DateTime.UtcNow - _changedAt >= Debounce)
        {
            await ApplyAsync();
            Pushed?.Invoke(View());
        }
        if (_sessionDirty && !GameRunning()) await RevertAsync();
    }

    public async Task EndAsync()
    {
        _image.Dispose();
        if (_applyPending) await ApplyAsync();
        if (_sessionDirty && !GameRunning()) await RevertAsync();
    }

    /// <summary>Writes the values being tried to the game's LS profile (the restart path, #132).</summary>
    private async Task ApplyAsync()
    {
        _applyPending = false;
        if (_game is not { } game || _model is not { } model) return;
        if (WidgetModel.OnlyOnOff(_lsHas, model.Current))
        {
            // #202: On/Off alone is LS's Scale hotkey when Game Bar closes: no write, so LS isn't restarted.
            Log.Write($"{game.Title}: {(model.Current.IsOn ? "On" : "Off")} only, with the Scale hotkey; LS's settings unchanged");
            return;
        }
        var result = await WriteAsync(game, model.Current);
        if (result is LsWriteResult.Applied) { _lsHas = model.Current; _wroteSinceShown = true; }
        _sessionDirty = model.HasChanges && result is LsWriteResult.Applied;
        if (result is LsWriteResult.Applied && model.Current.IsOn) await _ls.EnsureRunningAsync(_gameHwnd); // #241
    }

    /// <summary>The game closed (or another game took over): its LS profile goes back to the saved values.</summary>
    private async Task RevertAsync()
    {
        _sessionDirty = false;
        if (_game is not { } game) return;
        var saved = _settings.FrameGenByGame.GetValueOrDefault(game.Id) ?? FrameGenSettings.DefaultFor(_model?.AntiCheat == true);
        Log.Write($"{game.Title} closed: unsaved values dropped");
        await WriteAsync(game, saved);
        _model = NewModel(game);
    }

    private async Task<LsWriteResult> WriteAsync(Game game, FrameGenSettings fg)
    {
        if (!_ls.Status.CanWrite || _ls.Writer is not { } writer) return LsWriteResult.NotWritable;
        var target = new FrameGenTarget(game.Id, game.Title, LsFilter.For(game.Id, _exe, _settings.GameExes), fg, _settings.LsProfileTitles.GetValueOrDefault(game.Id));
        FrameGenSyncResult? outcome = null;
        LsWriteResult result;
        try
        {
            result = await writer.ApplyAsync(doc =>
            {
                outcome = LsProfileSync.Sync(doc, target, out var changed);
                return changed;
            });
        }
        catch (Exception ex) { Log.Write($"LS write failed: {ex.Message}"); result = LsWriteResult.Failed; }
        Log.Write($"LS write for {game.Title}: {result} ({outcome?.Outcome})");
        return result;
    }

    /// <summary>X, or A on Save profile: the values become this game's profile, used on the game page and at the next launch.</summary>
    private async Task SaveAsync()
    {
        if (_game is not { } game || _model?.Save() is not { } values) return;
        try
        {
            // #214: only this game's profile changes, on the file as it is now: Game Atlas owns everything else in it.
            FrameGenSettings stored = values;
            _settings = await _store.UpdateAsync(latest =>
            {
                var previous = latest.FrameGenByGame.GetValueOrDefault(game.Id);
                stored = values with { AntiCheat = previous?.AntiCheat ?? AntiCheatSetting.Auto, AutoScaleDelay = previous?.AutoScaleDelay ?? values.AutoScaleDelay };
                var all = new Dictionary<string, FrameGenSettings>(latest.FrameGenByGame) { [game.Id] = stored };
                return latest with { FrameGenByGame = all };
            });
            _model.MarkSaved(stored);
            _saveFailed = false;
            _toast = $"Profile saved for {game.Title}";
            if (_applyPending || _sessionDirty) await ApplyAsync();
            _sessionDirty = false;
        }
        catch (Exception ex)
        {
            Log.Write($"Save failed: {ex.Message}");
            _saveFailed = true;
        }
    }

    private async Task RunActionAsync(string? action)
    {
        switch (action)
        {
            case nameof(WidgetAction.GotIt):
                _settings = await _store.UpdateAsync(latest => latest with { WidgetTipShown = true });
                break;
            case nameof(WidgetAction.RetrySave):
                await SaveAsync();
                break;
            case nameof(WidgetAction.GetLosslessScaling):
                Shell("steam://store/993090");
                break;
            case nameof(WidgetAction.SetUpInGameAtlas):
                OpenGameAtlas("framegen-setup");
                break;
            case nameof(WidgetAction.LetGameAtlasManage):
                OpenGameAtlas("game-options");
                break;
            default:
                OpenGameAtlas(null);
                break;
        }
    }

    private WidgetView View()
    {
        var status = _ls.Status;
        var fg = _game is null ? null : _settings.FrameGenByGame.GetValueOrDefault(_game.Id);
        var filter = _game is null ? null : LsFilter.For(_game.Id, _exe, _settings.GameExes);
        var userProfile = fg?.State == FrameGenState.FollowLsProfile && status.Read?.Settings is { } snapshot
            ? LsProfileSync.Followed(snapshot, fg, filter)?.Title ?? fg.LsProfileKey
            : null;
        // #253: on an untested LS version, whether the player's hand-made profile is there (read-only).
        var (manual, manualProfile) = status.Availability == LsAvailability.UnsupportedVersion
            ? LsManualSetup.Check(status.Read?.Settings, filter)
            : (LsManualState.NotSetUp, null);
        var facts = new WidgetFacts(
            BrokerStarting: _starting,
            GameRunning: _game is not null,
            ControlsEnabled: _settings.InGameControlsEnabled,
            Availability: status.Availability,
            SettingsDamaged: status.Corrupt,
            LsVersion: status.Version,
            UserProfileName: userProfile,
            ExeKnown: _exe is not null,
            SaveFailed: _saveFailed,
            BorderlessHintDue: false,
            FirstRun: !_settings.WidgetTipShown && _settings.InGameControlsEnabled,
            Manual: manual,
            Filter: filter,
            ManualProfile: manualProfile?.Title);
        var message = WidgetStates.Resolve(facts);
        var widgetGame = _game is null ? null : new WidgetGame(_game.Id, _game.Title, WidgetViews.StoreLogo(_game.Store.ToString()), ArtPath(_game));
        var toast = _toast;
        _toast = null;
        var note = _model?.Current.IsOn == true && _paused ? "Paused while Game Bar is open. Resumes with these settings when you go back." : null;
        var view = WidgetViews.Build(message, widgetGame, _model, _paused, _model?.HasChanges == true ? note : null, toast);
        view = WithImage(view);
        if (message.State != WidgetState.NoGame) return view;
        return view with
        {
            Recent = WidgetRecent.Pick(_games, _settings.FrameGenByGame)
                .Select(r => new WidgetRecentGame(r.Game.Id, r.Game.Title, ArtPath(r.Game), r.Status)).ToList(),
        };
    }

    /// <summary>#304/#305: the tab row and the Image tab's rows (they work with no game running).</summary>
    private WidgetView WithImage(WidgetView view)
    {
        var tabs = Tabs();
        if (!tabs.Contains(_tab)) _tab = tabs[0];
        if (tabs.Count < 2) return view with { Tab = WidgetTabs.LosslessScaling };
        view = WithAmdnr(view with { Tabs = tabs.Select(t => new WidgetTabView(t, WidgetTabs.Label(t))).ToList(), Tab = _tab });
        if (_imageState is not { AnySupported: true } s) return view;
        return view with
        {
            ImageTopLine = ImageTab.TopLine,
            ImageRows = ImageTab.Rows(s),
            ImageNote = ImageTab.DoubleSharpening(s, _game?.Title, _model?.Current.ScalingType),
            ImageError = _imageError,
        };
    }

    // ---- The game ----------------------------------------------------------------------------------------------

    private async Task<IReadOnlyList<Game>> LoadGamesAsync()
    {
        try
        {
            var library = await new LibraryService(Path.Combine(dataDir, "library.json"), []).LoadAsync();
            return library.Games;
        }
        catch (Exception ex) { Log.Write($"Library: {ex.Message}"); return []; }
    }

    /// <summary>
    /// The game under Game Bar: the process that owns the window Game Bar is over (its exe matched to the exes Game
    /// Atlas learned, #127), else any running process with a known game's exe, most recently played first.
    /// </summary>
    private (Game?, ResolvedExe?) FindGame(IReadOnlyList<Game> games, long hwnd)
    {
        var known = games.Select(g => (Game: g, Exe: _settings.GameExes.GetValueOrDefault(g.Id))).Where(x => x.Exe is not null).ToList();
        if (hwnd != 0 && ProcessPath((nint)hwnd) is { } path)
        {
            var name = Path.GetFileName(path);
            var match = known.FirstOrDefault(x => string.Equals(x.Exe!.Path, path, StringComparison.OrdinalIgnoreCase))
                is { Game: not null } exact ? exact
                : known.FirstOrDefault(x => string.Equals(x.Exe!.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match.Game is not null) return (match.Game, match.Exe);
            // A game Game Atlas knows by its install folder, whose exe isn't learned yet (#169: "still learning").
            var byFolder = games.FirstOrDefault(g => g.InstallDir is { Length: > 3 } dir
                && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
            if (byFolder is not null) return (byFolder, null);
        }
        foreach (var (game, exe) in known.OrderByDescending(x => x.Game.LastPlayed ?? DateTimeOffset.MinValue))
            if (Running(exe!)) return (game, exe);
        return (null, null);
    }

    private bool GameRunning() => _exe is { } exe && Running(exe);

    private static bool Running(ResolvedExe exe)
    {
        var processes = Process.GetProcessesByName(exe.ProcessName);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    /// <summary>The game's square art, if Game Atlas has it cached in the shared LocalFolder (the widget can read it there).</summary>
    private string? ArtPath(Game game)
    {
        var url = game.Art.Tile ?? game.Art.Cover;
        if (url is null) return null;
        string? full = null;
        if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            using var http = new HttpClient();
            full = new ArtCache(http, Path.Combine(dataDir, "art")).PathFor(url);
        }
        else if (Path.IsPathRooted(url)) full = url;
        if (full is null || !File.Exists(full)) return null;
        var root = dataDir.TrimEnd('\\') + "\\";
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full[root.Length..] : null;
    }

    // ---- Opening Game Atlas ----------------------------------------------------------------------------------

    /// <summary>
    /// Brings Game Atlas to the front (it leaves the game). <paramref name="page"/> tells it where to go: it reads
    /// widget-request.json when it starts or is activated.
    /// </summary>
    private void OpenGameAtlas(string? page, string? gameId = null)
    {
        try
        {
            var request = JsonSerializer.Serialize(new Dictionary<string, string?> { ["page"] = page, ["gameId"] = gameId ?? _game?.Id }, BrokerJson.Default.DictionaryStringString);
            File.WriteAllText(Path.Combine(dataDir, "widget-request.json"), request);
        }
        catch (Exception ex) { Log.Write($"Request file: {ex.Message}"); }
        Shell($@"shell:AppsFolder\{Package.Current.Id.FamilyName}!App");
    }

    private static void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = false }); }
        catch (Exception ex) { Log.Write($"Open {target}: {ex.Message}"); }
    }

    private static int? RefreshRate()
    {
        try
        {
            var mode = new DevMode { dmSize = (short)Marshal.SizeOf<DevMode>() };
            return EnumDisplaySettings(null, -1, ref mode) && mode.dmDisplayFrequency > 1 ? mode.dmDisplayFrequency : null;
        }
        catch (Exception) { return null; }
    }

    private static string? ProcessPath(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return null;
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally { CloseHandle(handle); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string? device, int mode, ref DevMode devMode);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref int size);
}

/// <summary>#316: source-generated, so the broker works as Native AOT.</summary>
[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string?>))]
internal sealed partial class BrokerJson : System.Text.Json.Serialization.JsonSerializerContext;
