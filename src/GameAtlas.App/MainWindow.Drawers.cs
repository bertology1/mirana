using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.Devices.Radios;
using Windows.System;

namespace GameAtlas.App;

/// <summary>
/// The two drawers that replaced the home dock: View opens the Device drawer on the left (device settings and
/// power), Menu opens the Game drawer on the right (the selected game's options and Lossless Scaling).
/// B goes back a level and then closes, Esc closes, and only one is open at a time. Device values are read
/// when a page opens and after each change; nothing polls.
/// </summary>
public sealed partial class MainWindow
{
    private readonly DrawerState _drawers = new();
    private Drawer? _leftDrawer;
    private Drawer? _rightDrawer;
    private Game? _drawerGame;
    private string? _drawerExe;
    private bool _drawerExeLooked;
    private bool _drawerHasOverride;
    private Game? _lastLaunched;
    private DeviceSnapshot _device = new();
    private PowerCapabilities? _powerCaps;
    private string? _runningGame;

    private sealed record DeviceSnapshot
    {
        public (int Level, bool Muted)? Volume { get; init; }
        public int? Brightness { get; init; }
        public Radio? WiFi { get; init; }
        public Radio? Bluetooth { get; init; }
        public PowerMode? PowerMode { get; init; }
        public bool Loaded { get; init; }
    }

    private void SetupDrawers()
    {
        _leftDrawer = new Drawer(left: true);
        _rightDrawer = new Drawer(left: false);
        DrawerLayer.Children.Add(_leftDrawer);
        DrawerLayer.Children.Add(_rightDrawer);
        DrawerScrim.OpacityTransition = new ScalarTransition { Duration = UiStyle.Fade(GameAtlas.Core.Ui.Motion.Drawer) };
        _drawers.Changed += RenderDrawers;
    }

    private bool DrawersAllowed => _current is HomeView or LibraryView;

    /// <summary>Handles input while a drawer is open, or View/Menu opening one. True when used.</summary>
    private bool HandleDrawerAction(GameAction action)
    {
        var sounds = _services.Sounds;
        if (!_drawers.IsOpen)
        {
            if (!DrawersAllowed) return false;
            if (action == GameAction.View) { sounds.Play(UiSound.Open); _drawers.Toggle(DrawerSide.Left); return true; }
            if (action == GameAction.Menu) { sounds.Play(UiSound.Open); _drawers.Toggle(DrawerSide.Right); return true; }
            return false;
        }

        var drawer = _drawers.Open == DrawerSide.Left ? _leftDrawer! : _rightDrawer!;
        switch (action)
        {
            case GameAction.View when _drawers.Open == DrawerSide.Left:
            case GameAction.Menu when _drawers.Open == DrawerSide.Right:
                sounds.Play(UiSound.Back);
                _drawers.Close();
                return true;
            case GameAction.View or GameAction.Menu:
                sounds.Play(UiSound.Open);
                _drawers.Toggle(action == GameAction.View ? DrawerSide.Left : DrawerSide.Right);
                return true;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                if (!_drawers.Back()) _drawers.Close();
                return true;
        }
        drawer.List.HandleAction(action); // focus never leaves the drawer while it's open
        return true;
    }

    private void CloseDrawers() => _drawers.Close();

    private void RenderDrawers()
    {
        if (_leftDrawer is null || _rightDrawer is null) return;
        var open = _drawers.Open;
        var width = Math.Clamp((Shell.XamlRoot?.Size.Width ?? 1280) * 0.25, 360, 520);
        DrawerLayer.Visibility = open == DrawerSide.None ? Visibility.Collapsed : Visibility.Visible;
        DrawerScrim.Opacity = open == DrawerSide.None ? 0 : 1;
        LeftEdge.Visibility = RightEdge.Visibility = open == DrawerSide.None && DrawersAllowed ? Visibility.Visible : Visibility.Collapsed;

        if (open == DrawerSide.Left) { RenderLeft(resetFocus: true); _leftDrawer.Open(width); } else _leftDrawer.Close();
        if (open == DrawerSide.Right) { RenderRight(resetFocus: true, newlyOpened: !_rightDrawer.IsOpen); _rightDrawer.Open(width); } else _rightDrawer.Close();
        if (open == DrawerSide.None) _drawerGame = null;
        // #18: the screen behind loses its focus ring while a drawer has the controller.
        Home.SetBackgroundFocus(open == DrawerSide.None);
    }

    /// <summary>Text size or motion changed while a drawer may be open.</summary>
    private void RestyleDrawers()
    {
        _leftDrawer?.ApplyStyle();
        _rightDrawer?.ApplyStyle();
        if (_drawers.Open == DrawerSide.Left) RenderLeft();
        else if (_drawers.Open == DrawerSide.Right) RenderRight();
    }

    // ---------------------------------------------------------------- Device drawer (left)

    private void RenderLeft(bool resetFocus = false)
    {
        var d = _leftDrawer!;
        d.SetFooter(null);
        switch (_drawers.Page)
        {
            case "device":
                d.SetHeader("All device settings", submenu: true);
                d.SetHints(("B", "Back"), ("A", "Open"));
                d.List.SetRows(MoreDeviceRows(), resetFocus);
                break;
            case "power":
                d.SetHeader("Power", submenu: true);
                d.SetHints(("B", "Back"), ("A", "Select"));
                d.List.SetRows(PowerRows(), resetFocus);
                if (resetFocus) _ = RefreshPowerAsync();
                break;
            default:
                d.SetHeader("Device", BatteryLine());
                d.SetFooter($"Game Atlas {VersionText.Text}".Trim());
                d.SetHints(("◀▶", "Adjust"), ("B", "Close"), ("A", "Select"));
                d.List.SetRows(DeviceRows(), resetFocus);
                if (resetFocus) _ = RefreshDeviceAsync();
                break;
        }
    }

    /// <summary>"76 % · About 2 h 10 min left" (or "· Charging"), under "Device" (#24).</summary>
    private static string? BatteryLine()
    {
        if (PowerInfo.Status() is not { } b) return null;
        var rest = b.Charging ? "Charging" : !b.OnBattery ? "Plugged in" : GameAtlas.Core.Ui.BatteryText.TimeLeft(b.TimeLeft, false);
        return rest is null ? $"{b.Percent} %" : $"{b.Percent} % · {rest}";
    }

    /// <summary>
    /// The Device drawer's first page (#24): Brightness and Volume are the first two rows, so either is two presses
    /// from Home (⧉, then ◀▶). Then power mode as a 3-way choice, the radios (A toggles, X opens their settings),
    /// and the two submenus.
    /// </summary>
    private IEnumerable<OptionRow> DeviceRows()
    {
        var d = _device;
        if (!d.Loaded) yield return new OptionRow("loading", "Reading device settings…") { Glyph = "\uE895", Enabled = false, Detail = "Just a moment" };
        if (d.Brightness is { } bright)
        {
            yield return new OptionRow("brightness", "Brightness")
            {
                Glyph = "\uE706",
                Value = $"{bright} %",
                Slider = bright / 100.0,
                Help = "◀▶ 5 % steps · LB/RB 20 %",
                Adjust = delta => ChangeDevice(() => DeviceControls.SetBrightness(Math.Clamp(bright + Step(delta), 5, 100))),
            };
        }
        if (d.Volume is { } vol)
        {
            yield return new OptionRow("volume", "Volume")
            {
                Glyph = vol.Muted || vol.Level == 0 ? "\uE74F" : "\uE767",
                Value = vol.Muted ? "Muted" : $"{vol.Level} %",
                Slider = vol.Muted ? 0 : vol.Level / 100.0,
                Help = "◀▶ 5 % steps · A mutes or unmutes",
                Adjust = delta => ChangeDevice(() => DeviceControls.SetVolume(Math.Clamp(vol.Level + Step(delta), 0, 100))),
                Activate = () => ChangeDevice(() => DeviceControls.SetMute(!vol.Muted)),
            };
        }
        if (d.PowerMode is { } mode)
        {
            yield return new OptionRow("powermode", "Power mode")
            {
                Glyph = "\uEC48",
                Choices = ["Battery saver", "Balanced", "Performance"],
                SelectedChoice = (int)mode,
                Help = "Battery saver lasts longest; Performance for demanding games.",
                Adjust = delta => ChangeDevice(() =>
                    DeviceControls.SetPowerMode((PowerMode)Math.Clamp((int)mode + Math.Sign(delta), 0, 2))),
                Activate = () => ChangeDevice(() => DeviceControls.SetPowerMode((PowerMode)(((int)mode + 1) % 3))),
            };
        }
        if (d.WiFi is { } wifi) yield return RadioRow("wifi", "Wi-Fi", "\uE701", wifi, "ms-settings:network-wifi");
        if (d.Bluetooth is { } bt) yield return RadioRow("bluetooth", "Bluetooth", "\uE702", bt, "ms-settings:bluetooth");
        yield return new OptionRow("device", "All device settings")
        {
            Glyph = "\uE713", Opens = true, Detail = "Game Atlas, updates, profile, Windows",
            Activate = () => _drawers.Push("device"),
        };
        yield return new OptionRow("power", "Power")
        {
            Glyph = "\uE7E8", Opens = true, Detail = "Restart, sleep, hibernate, desktop mode",
            Activate = () => _drawers.Push("power"),
        };
    }

    private IEnumerable<OptionRow> MoreDeviceRows()
    {
        yield return new OptionRow("settings", "Game Atlas settings")
        {
            Section = "Game Atlas", Glyph = "\uE713", Opens = true,
            Activate = () => { CloseDrawers(); Open(Settings); },
        };
        yield return new OptionRow("sync", _syncing ? "Syncing library…" : "Sync library")
        {
            Section = "Game Atlas", Glyph = "\uE895",
            Enabled = !_syncing,
            Detail = _syncing ? "A sync is already running" : null,
            Activate = _syncing ? null : () => { CloseDrawers(); _ = SyncAsync(announce: true); },
        };
        yield return new OptionRow("updates", "Updates")
        {
            Section = "Game Atlas", Glyph = "\uE777", Opens = true,
            Value = UpdateDot.Visibility == Visibility.Visible ? "Available" : null,
            Activate = () => { CloseDrawers(); Open(Updates); },
        };
        yield return new OptionRow("profile", "Profile")
        {
            Section = "Game Atlas", Glyph = "\uE77B", Opens = true,
            Activate = () => { CloseDrawers(); OpenProfileSettings(); },
        };
        yield return new OptionRow("windows", "Windows Settings")
        {
            Section = "Windows", Glyph = "\uE770", Opens = true,
            Help = "Opens the Windows Settings app.",
            Activate = () => { CloseDrawers(); _ = Launcher.LaunchUriAsync(new Uri("ms-settings:")); },
        };
    }

    private static int Step(int delta) => Math.Sign(delta) * (Math.Abs(delta) > 1 ? 20 : 5);

    /// <summary>A radio tile: A toggles it, X opens its page in Windows Settings (#24).</summary>
    private OptionRow RadioRow(string key, string label, string glyph, Radio radio, string settingsUri)
    {
        var on = radio.State == RadioState.On;
        return new OptionRow(key, label)
        {
            Glyph = glyph,
            Value = on ? "On" : "Off",
            Help = $"A turns {label} {(on ? "off" : "on")} · X opens {label} settings",
            Activate = () => _ = ToggleRadioAsync(radio, !on),
            Adjust = d => _ = ToggleRadioAsync(radio, !on),
            Secondary = () => { CloseDrawers(); _ = Launcher.LaunchUriAsync(new Uri(settingsUri)); },
        };
    }

    private async Task ToggleRadioAsync(Radio radio, bool on)
    {
        if (!await DeviceControls.SetRadioAsync(radio, on)) ShowToast($"Couldn't turn {radio.Name} {(on ? "on" : "off")}.");
        await RefreshDeviceAsync();
    }

    /// <summary>Applies a device change off the UI thread, then re-reads the values.</summary>
    private async void ChangeDevice(Action change)
    {
        await Task.Run(change);
        await RefreshDeviceAsync();
    }

    private async Task RefreshDeviceAsync()
    {
        if (IsDemo && !_device.Loaded)
        {
            // The CI runner has no screen backlight, audio or radios: show typical values so the screenshots
            // cover every row. Changing them does nothing in the demo.
            _device = new DeviceSnapshot { Volume = (60, false), Brightness = 70, PowerMode = PowerMode.Balanced, Loaded = true };
            if (_drawers.Open == DrawerSide.Left && _drawers.Page == "root") RenderLeft();
            return;
        }
        try
        {
            var (volume, brightness, mode) = await Task.Run(() =>
                (DeviceControls.GetVolume(), DeviceControls.GetBrightness(), DeviceControls.GetPowerMode()));
            var wifi = await DeviceControls.GetRadioAsync(RadioKind.WiFi);
            var bt = await DeviceControls.GetRadioAsync(RadioKind.Bluetooth);
            _device = new DeviceSnapshot
            {
                Volume = volume, Brightness = brightness, PowerMode = mode, WiFi = wifi, Bluetooth = bt, Loaded = true,
            };
        }
        catch (Exception ex)
        {
            CrashLog.Write("Device drawer", ex);
            _device = _device with { Loaded = true };
        }
        if (_drawers.Open == DrawerSide.Left && _drawers.Page == "root") RenderLeft();
    }

    private IEnumerable<OptionRow> PowerRows()
    {
        var caps = _powerCaps ?? new PowerCapabilities(false, false, false, false);
        foreach (var entry in PowerMenu.Entries(caps, _runningGame))
        {
            var e = entry;
            yield return new OptionRow(e.Action.ToString(), e.Label)
            {
                Glyph = e.Glyph,
                Detail = e.Action == PowerAction.DesktopMode ? "Minimise Game Atlas and use the Windows desktop" : e.Warning,
                Activate = () => _ = RunPowerAsync(e, caps),
            };
        }
    }

    private async Task RefreshPowerAsync()
    {
        var last = _lastLaunched;
        var (caps, running) = await Task.Run(() => (DeviceControls.Capabilities(), IsRunning(last)));
        _powerCaps = caps;
        _runningGame = running ? last!.Title : null;
        if (_drawers.Open == DrawerSide.Left && _drawers.Page == "power") RenderLeft();
    }

    /// <summary>Whether the last game started from Game Atlas still has its program running.</summary>
    private static bool IsRunning(Game? game)
    {
        if (game is null) return false;
        try
        {
            var exe = GameExecutables.Guess(game);
            if (exe is null) return false;
            var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe));
            foreach (var p in processes) p.Dispose();
            return processes.Length > 0;
        }
        catch (Exception) { return false; }
    }

    private async Task RunPowerAsync(PowerEntry entry, PowerCapabilities caps)
    {
        if (entry.Confirm)
        {
            var text = entry.Action == PowerAction.Restart
                ? "Restarting closes everything that's open."
                : "Hibernating saves what's open and turns the PC off.";
            if (entry.Warning is not null) text = entry.Warning + " " + text;
            if (!await ConfirmAsync($"{entry.Label} now?", text, entry.Label)) return;
        }
        CloseDrawers();
        switch (entry.Action)
        {
            case PowerAction.Restart: DeviceControls.Restart(); break;
            case PowerAction.Sleep: await Task.Run(() => DeviceControls.Sleep(caps, _hwnd)); break;
            case PowerAction.Hibernate:
                if (!await Task.Run(DeviceControls.Hibernate)) ShowToast("Couldn't hibernate. Use Start › Power.");
                break;
            case PowerAction.DesktopMode: Minimize(); break;
        }
    }

    private void Minimize()
    {
        try
        {
            if (AppWindow.Presenter.Kind == Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen)
                AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
            if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p) p.Minimize();
            _restoreFullScreen = true;
        }
        catch (Exception ex) { CrashLog.Write("Desktop mode", ex); }
    }

    private bool _restoreFullScreen;

    private async Task<bool> ConfirmAsync(string title, string text, string primary)
    {
        if (_dialog is not null) return false;
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        try { return await _dialog.ShowAsync() == ContentDialogResult.Primary; }
        catch (Exception) { return false; }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
    }

    // ---------------------------------------------------------------- Game drawer (right)

    private Game? DrawerGameNow() => _current switch
    {
        HomeView => Home.Selected,
        LibraryView => Library.Selected,
        _ => null,
    };

    /// <summary>
    /// The Game options drawer (#23): "GAME OPTIONS" / title / "Steam · 112 h played", the game's own entries,
    /// then its Lossless Scaling profile. Changed values say "Modified" and Y resets them; a setting that can't work
    /// says why, with the fix as the next row. X, ☰ and the Game options button all open this drawer, so it has no
    /// "Game options" entry of its own.
    /// </summary>
    private void RenderRight(bool resetFocus = false, bool newlyOpened = false)
    {
        var d = _rightDrawer!;
        if (newlyOpened)
        {
            _drawerGame = DrawerGameNow();
            _drawerExe = null;
            _drawerExeLooked = _drawerGame is null;
            _drawerHasOverride = false;
            if (_drawerGame is { } g) { _ = GuessExeAsync(g); _ = CheckOverrideAsync(g); }
        }
        var game = _drawerGame;
        var ls = _settings.Lossless;
        var env = DisplayInfo.Environment(_hwnd);
        var rows = new List<OptionRow>();
        d.SetFooter(null);
        if (game is null)
        {
            d.SetHeader("Lossless Scaling", "Defaults for new games", overline: "Game options");
            if (_services.LosslessExe is null) rows.AddRange(LosslessMissingRows());
            else rows.AddRange(LosslessRows.Build(null, ls.Defaults, null, env, null, true, SetDrawerLossless).Select(Sectioned));
        }
        else
        {
            var played = game.PlaytimeMinutes is int m and > 0 ? (m >= 60 ? $"{m / 60} h played" : $"{m} min played") : null;
            d.SetHeader(game.Title, string.Join(" · ", new[] { game.Store.Display(), played }.OfType<string>()), overline: "Game options");
            rows.Add(new OptionRow("artwork", "Change artwork")
            {
                Section = "Game", Glyph = "\uE91B", Opens = true, Detail = "Cover, background, logo or icon",
                Activate = () => { CloseDrawers(); ArtPicker.SetGame(game); OpenForGame(game, ArtPicker); },
            });
            if (_drawerHasOverride)
                rows.Add(new OptionRow("resetArt", "Reset artwork")
                {
                    Section = "Game", Glyph = "\uE7A7", Detail = "Go back to the store's artwork",
                    Activate = () => { _drawerHasOverride = false; _ = ResetArtworkAsync(game); RenderRight(); },
                });
            rows.Add(new OptionRow("match", "Wrong game?")
            {
                Section = "Game", Glyph = "\uE946", Opens = true, Detail = "Fix the description and details",
                Activate = () => { CloseDrawers(); DetailsMatch.SetGame(game); OpenForGame(game, DetailsMatch); },
            });
            if (_services.LosslessExe is null) rows.AddRange(LosslessMissingRows());
            else
                rows.AddRange(LosslessRows.Build(game, ls.For(game.Id), ls.Defaults, env, _drawerExe, _drawerExeLooked, SetDrawerLossless,
                    () => _ = ChooseProgramFileAsync(game)).Select(Sectioned));
        }
        // Four hints don't fit 480 px at 125 %+; ◀▶ shows on the values themselves (‹ ›).
        d.SetHints(("Y", "Reset"), ("B", "Back"), ("A", "Select"));
        d.List.SetRows(rows, resetFocus);
    }

    /// <summary>Lossless Scaling isn't installed: say so, and the fix (Settings, where its program is chosen).</summary>
    private IEnumerable<OptionRow> LosslessMissingRows()
    {
        yield return new OptionRow("lsWarning", "Lossless Scaling isn't installed")
        {
            Section = "Lossless Scaling", Warning = true,
            Detail = "Install it from Steam, or show Game Atlas where it is",
        };
        yield return new OptionRow("lsFix", "Set up Lossless Scaling")
        {
            Section = "Lossless Scaling", Glyph = "\uE713", Opens = true,
            Activate = () => { CloseDrawers(); Open(Settings); Settings.FocusRow("lsMissing"); },
        };
    }

    private async Task CheckOverrideAsync(Game game)
    {
        var has = false;
        try { has = await _services.Artwork.HasOverrideAsync(game.Id); }
        catch (Exception) { }
        if (!ReferenceEquals(game, _drawerGame) || has == _drawerHasOverride) return;
        _drawerHasOverride = has;
        if (_drawers.Open == DrawerSide.Right) RenderRight();
    }

    /// <summary>The fix for "Couldn't find this game's program file": pick the .exe; it's saved in the game's profile.</summary>
    private async Task ChooseProgramFileAsync(Game game)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder,
            };
            picker.FileTypeFilter.Add(".exe");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file is null || !ReferenceEquals(game, _drawerGame)) return;
            SetDrawerLossless(_settings.Lossless.For(game.Id) with { ProgramFile = file.Path });
            await GuessExeAsync(game);
        }
        catch (Exception)
        {
            ShowToast("Couldn't open the file picker.");
        }
    }

    /// <summary>Lossless Scaling rows sit under their own heading in the drawer.</summary>
    private static OptionRow Sectioned(OptionRow row) =>
        row.Section is null ? row with { Section = "Lossless Scaling" } : row;

    private async Task GuessExeAsync(Game game)
    {
        string? exe = null;
        var options = _settings.Lossless.For(game.Id);
        try { exe = await Task.Run(() => GameExecutables.For(game, options)); }
        catch (Exception) { }
        if (!ReferenceEquals(game, _drawerGame)) return;
        _drawerExe = exe;
        _drawerExeLooked = true;
        if (_drawers.Open == DrawerSide.Right) RenderRight();
    }

    private void SetDrawerLossless(LsOptions options)
    {
        var next = LsForm.Normalize(options);
        var ls = _settings.Lossless;
        var game = _drawerGame;
        _ = ChangeSettingsAsync(_settings with
        {
            Lossless = game is null ? ls with { Defaults = next with { Enabled = false } } : ls.WithGame(game.Id, next),
        });
        // ChangeSettingsAsync updates _settings synchronously before it saves, so the rows show the new values.
        if (_drawers.Open == DrawerSide.Right) RenderRight();
    }

    // ---------------------------------------------------------------- Touch

    private void DrawerScrim_Tapped(object sender, TappedRoutedEventArgs e)
    {
        _services.Sounds.Play(UiSound.Back);
        CloseDrawers();
    }

    private void Edge_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        if (_drawers.IsOpen || !DrawersAllowed || _launching) return;
        var dx = e.Cumulative.Translation.X;
        if (ReferenceEquals(sender, LeftEdge) && dx > 40) { _services.Sounds.Play(UiSound.Open); _drawers.Toggle(DrawerSide.Left); }
        else if (ReferenceEquals(sender, RightEdge) && dx < -40) { _services.Sounds.Play(UiSound.Open); _drawers.Toggle(DrawerSide.Right); }
    }
}
