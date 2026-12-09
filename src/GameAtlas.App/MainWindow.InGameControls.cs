using System.Text.Json;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>
/// In-game controls (#163, #171): asking once whether to turn on the Game Bar widget, Settings › Game improvements,
/// and coming back from the widget (its per-game saves, and the page its "Open in Game Atlas" asked for).
/// </summary>
public sealed partial class MainWindow
{
    private bool _inGameControlsAskedThisRun;

    /// <summary>
    /// Set once StartAsync has read the settings file. Before that, the window can already be active (the foreground
    /// watcher), and taking the widget's values then would mix them into the empty defaults.
    /// </summary>
    private bool _settingsLoaded;

    private void InitInGameControls()
    {
        InGameControls.Decided += choice => _ = InGameControlsDecidedAsync(choice);
        Settings.InGameControlsToggled += on => _ = SetInGameControlsAsync(on);
        Settings.InGameControlsPreviewRequested += on => { if (on) { InGameControls.ShowOn(); } else { InGameControls.ShowAsk(); } Open(InGameControls); };
        Ls.Changed += _ => _dispatcher.TryEnqueue(() =>
        {
            try { MaybeAskInGameControls(); }
            catch (Exception ex) { CrashLog.Write("In-game controls", ex); }
        });
    }

    /// <summary>
    /// #171: once, on the first launch with Lossless Scaling installed, or the first time Game Atlas finds it. Never
    /// over a game, another prompt or a page the player is busy in: Home or Library only.
    /// </summary>
    private void MaybeAskInGameControls()
    {
        if (IsDemo || !_settingsLoaded || _inGameControlsAskedThisRun) return;
        // #211: answered once per install. The marker file keeps the answer if settings.json loses it.
        var (show, restore, why) = OnceMarker.Decide(_settings.InGameControlsAsked, OnceMarker.ShownAt(_services.DataDir, OnceMarker.InGameControls));
        if (!show)
        {
            _inGameControlsAskedThisRun = true; // settled for this run
            CrashLog.Note("In-game controls", $"Card not shown: {why}");
            OnceMarker.Set(_services.DataDir, OnceMarker.InGameControls, DateTimeOffset.Now); // answered on a build without the marker
            if (restore) _ = ChangeSettingsAsync(_settings with { InGameControlsAsked = true });
            return;
        }
        if (Ls.Status.Install is null || _launching || _launchedSinceActive || !_windowActive) return;
        if (_current is not (HomeView or LibraryView) || GameOptions.IsOpen || _drawers.IsOpen) return;
        _inGameControlsAskedThisRun = true;
        // Shown once, however the card is left (an answer, B, or a game started from behind it): recorded before it opens.
        var marked = OnceMarker.Set(_services.DataDir, OnceMarker.InGameControls, DateTimeOffset.Now);
        CrashLog.Note("In-game controls", $"Card shown: {why}{(marked ? "" : " (the marker file couldn't be written)")}");
        InGameControls.ShowAsk();
        Open(InGameControls);
        _ = ChangeSettingsAsync(_settings with { InGameControlsAsked = true });
    }

    private async Task InGameControlsDecidedAsync(InGameControlsChoice choice)
    {
        switch (choice)
        {
            case InGameControlsChoice.TurnOn:
                _services.Sounds.Play(UiSound.Confirm);
                await ChangeSettingsAsync(_settings with { InGameControlsEnabled = true, InGameControlsAsked = true });
                if (IsDemo) { InGameControls.ShowOn(); return; }
                // One Windows permission prompt, so Lossless Scaling can run hidden (#123).
                if (_settings.LsSetupVersion < LsTask.SetupVersion) await RunLsSetupAsync();
                if (_settings.LsSetupVersion >= LsTask.SetupVersion) InGameControls.ShowOn();
                else GoBack(); // declined or failed: the setup's own toast says so, and the widget will offer setup
                break;
            case InGameControlsChoice.NotNow:
                _services.Sounds.Play(UiSound.Back);
                GoBack();
                await ChangeSettingsAsync(_settings with { InGameControlsEnabled = false, InGameControlsAsked = true });
                MaybeOfferLsSetup(); // frame generation needs it too: once, if never shown
                break;
            default:
                _services.Sounds.Play(UiSound.Back);
                GoBack(); // back where the player was
                MaybeOfferLsSetup();
                break;
        }
    }

    /// <summary>Settings › Game improvements › In-game controls. Turning it on runs the setup if it's needed.</summary>
    private async Task SetInGameControlsAsync(bool on)
    {
        OnceMarker.Set(_services.DataDir, OnceMarker.InGameControls, DateTimeOffset.Now); // decided in Settings: never asked
        await ChangeSettingsAsync(_settings with { InGameControlsEnabled = on, InGameControlsAsked = true });
        if (on && !IsDemo && Ls.Status.Install is not null && _settings.LsSetupVersion < LsTask.SetupVersion) await RunLsSetupAsync();
        ShowToast(on ? "In-game controls are on. Press the Xbox button in a game, then pick Game Atlas." : "In-game controls are off");
    }

    // ---- Back from the widget ----------------------------------------------------------------------------------------

    /// <summary>
    /// The widget's broker saves per-game profiles to the same settings file while a game runs, so whenever Game Atlas
    /// comes back to the front it takes those values from disk before it writes anything of its own (#168).
    /// </summary>
    private async Task BackFromWidgetAsync()
    {
        if (IsDemo || !_settingsLoaded) return;
        try
        {
            var disk = await _services.Settings.LoadAsync();
            if (!SameProfiles(disk.FrameGenByGame, _settings.FrameGenByGame) || disk.WidgetTipShown != _settings.WidgetTipShown
                || disk.InGameControlsEnabled != _settings.InGameControlsEnabled)
            {
                _settings = _settings with
                {
                    FrameGenByGame = disk.FrameGenByGame,
                    WidgetTipShown = disk.WidgetTipShown,
                    InGameControlsEnabled = disk.InGameControlsEnabled,
                    InGameControlsAsked = disk.InGameControlsAsked || _settings.InGameControlsAsked,
                };
                _services.CurrentSettings = _settings;
                RefreshSettings();
                if (GameOptions.IsOpen) GameOptions.Refresh(null);
            }
        }
        catch (Exception ex) { CrashLog.Write("Widget settings", ex); }
        try
        {
            OpenWidgetRequest();
            MaybeAskInGameControls();
        }
        catch (Exception ex) { CrashLog.Write("Back from the widget", ex); }
    }

    private static bool SameProfiles(IReadOnlyDictionary<string, FrameGenSettings> a, IReadOnlyDictionary<string, FrameGenSettings> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var other) && Equals(other, kv.Value));

    /// <summary>
    /// widget-request.json, written by the broker before it brings Game Atlas forward: {"page": …, "gameId": …}.
    /// tuning → the game's Tuning page; framegen-setup → Settings › Frame Generation; game-options → the game's frame
    /// generation panel; anything else → Home. Read once, then deleted.
    /// </summary>
    private void OpenWidgetRequest()
    {
        var file = Path.Combine(_services.DataDir, "widget-request.json");
        string? page = null, gameId = null;
        try
        {
            if (!File.Exists(file)) return;
            using (var doc = JsonDocument.Parse(File.ReadAllText(file)))
            {
                if (doc.RootElement.TryGetProperty("page", out var p) && p.ValueKind == JsonValueKind.String) page = p.GetString();
                if (doc.RootElement.TryGetProperty("gameId", out var g) && g.ValueKind == JsonValueKind.String) gameId = g.GetString();
            }
            File.Delete(file);
        }
        catch (Exception ex) { CrashLog.Note("Widget request", ex.GetType().Name); try { File.Delete(file); } catch (Exception) { } return; }

        var game = gameId is null ? null : AllGames.FirstOrDefault(g => g.Id == gameId);
        CrashLog.Note("Widget request", $"{page ?? "home"}{(game is null ? "" : " for a game")}");
        CloseDrawers();
        if (GameOptions.IsOpen) CloseGameOptions();
        switch (page)
        {
            case "tuning" when game is not null:
                var env = DisplayInfo.Environment(_hwnd);
                TuningPage.SetGame(game, env.RefreshRate, env.ScreenHeight);
                OpenForGame(game, TuningPage);
                break;
            case "game-options" when game is not null:
                if (_current is not HomeView) Show(Home);
                GameOptions.OpenFrameGen(game);
                Home.SetCovered(true);
                Library.SetCovered(true);
                Controls.HintsBar.SetCovered(true);
                break;
            case "framegen-setup":
                Open(Settings);
                Settings.FocusRow("ls-card");
                _ = RefreshLsAsync();
                break;
            default:
                if (_current is not HomeView) Show(Home);
                break;
        }
    }
}
