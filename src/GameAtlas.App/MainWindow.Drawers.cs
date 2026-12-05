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
        DrawerScrim.OpacityTransition = new ScalarTransition { Duration = Motion.Drawer };
        _leftDrawer.HintsChanged += ShowDrawerHints;
        _rightDrawer.HintsChanged += ShowDrawerHints;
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
        var width = Math.Clamp((Shell.XamlRoot?.Size.Width ?? 1280) * 0.26, 320, 380);
        DrawerLayer.Visibility = open == DrawerSide.None ? Visibility.Collapsed : Visibility.Visible;
        DrawerScrim.Opacity = open == DrawerSide.None ? 0 : 1;
        LeftEdge.Visibility = RightEdge.Visibility = open == DrawerSide.None && DrawersAllowed ? Visibility.Visible : Visibility.Collapsed;

        if (open == DrawerSide.Left) { RenderLeft(resetFocus: true); _leftDrawer.Open(width); } else _leftDrawer.Close();
        if (open == DrawerSide.Right) { RenderRight(resetFocus: true, newlyOpened: !_rightDrawer.IsOpen); _rightDrawer.Open(width); } else _rightDrawer.Close();
        if (open == DrawerSide.None) _drawerGame = null;
        Home.SetCovered(open != DrawerSide.None);
        ShowDrawerHints();
    }

    private void ShowDrawerHints()
    {
        var drawer = _drawers.Open switch { DrawerSide.Left => _leftDrawer, DrawerSide.Right => _rightDrawer, _ => null };
        DrawerHints.Visibility = drawer is null ? Visibility.Collapsed : Visibility.Visible;
        if (drawer is not null) DrawerHints.SetHints(drawer.Hints);
    }

    // ---------------------------------------------------------------- Device drawer (left)

    private void RenderLeft(bool resetFocus = false)
    {
        var d = _leftDrawer!;
        switch (_drawers.Page)
        {
            case "device":
                d.SetHeader("Device Settings", submenu: true);
                d.SetHints(("◀▶", "Adjust"), ("B", "Back"), ("A", "Select"));
                d.List.SetRows(DeviceRows(), resetFocus);
                if (resetFocus) _ = RefreshDeviceAsync();
                break;
            case "power":
                d.SetHeader("Power", submenu: true);
                d.SetHints(("B", "Back"), ("A", "Select"));
                d.List.SetRows(PowerRows(), resetFocus);
                if (resetFocus) _ = RefreshPowerAsync();
                break;
            default:
                d.SetHeader("Device", VersionText.Text);
                d.SetHints(("B", "Close"), ("A", "Select"));
                d.List.SetRows(
                [
                    new OptionRow("device", "Device Settings")
                    {
                        Glyph = "", Opens = true, Detail = "Volume, brightness, Wi-Fi, power mode",
                        Activate = () => _drawers.Push("device"),
                    },
                    new OptionRow("power", "Power")
                    {
                        Glyph = "", Opens = true, Detail = "Restart, sleep, desktop mode",
                        Activate = () => _drawers.Push("power"),
                    },
                ], resetFocus);
                break;
        }
    }

    private IEnumerable<OptionRow> DeviceRows()
    {
        var d = _device;
        if (!d.Loaded) yield return new OptionRow("loading", "Reading device settings…") { Glyph = "" };
        if (d.Volume is { } vol)
        {
            yield return new OptionRow("volume", "Volume")
            {
                Glyph = vol.Muted || vol.Level == 0 ? "" : "",
                Value = vol.Muted ? "Muted" : $"{vol.Level} %",
                Help = "◀▶ change the volume · A mutes or unmutes",
                Adjust = delta => ChangeDevice(() => DeviceControls.SetVolume(vol.Level + Step(delta))),
                Activate = () => ChangeDevice(() => DeviceControls.SetMute(!vol.Muted)),
            };
        }
        if (d.Brightness is { } bright)
        {
            yield return new OptionRow("brightness", "Brightness")
            {
                Glyph = "",
                Value = $"{bright} %",
                Adjust = delta => ChangeDevice(() => DeviceControls.SetBrightness(Math.Max(5, bright + Step(delta)))),
            };
        }
        if (d.WiFi is { } wifi) yield return RadioRow("wifi", "Wi-Fi", "", wifi);
        if (d.Bluetooth is { } bt) yield return RadioRow("bluetooth", "Bluetooth", "", bt);
        if (d.PowerMode is { } mode)
        {
            yield return new OptionRow("powermode", "Power mode")
            {
                Glyph = "",
                Value = DeviceControls.Describe(mode),
                Help = "Best power efficiency saves battery; Best performance for demanding games.",
                Adjust = delta => ChangeDevice(() =>
                    DeviceControls.SetPowerMode((PowerMode)Math.Clamp((int)mode + Math.Sign(delta), 0, 2))),
                Activate = () => ChangeDevice(() => DeviceControls.SetPowerMode((PowerMode)(((int)mode + 1) % 3))),
            };
        }
        var (onBattery, pct) = PowerInfo.Battery();
        if (pct is { } p)
        {
            yield return new OptionRow("battery", "Battery")
            {
                Glyph = ((char)((onBattery ? 0xE850 : 0xEBAB) + p / 10)).ToString(),
                Value = onBattery ? $"{p} %" : $"{p} % · Plugged in",
                Detail = PowerInfo.BatterySaver ? "Battery saver is on" : null,
            };
        }
        yield return new OptionRow("settings", "Game Atlas Settings")
        {
            Section = "Game Atlas", Glyph = "", Opens = true,
            Activate = () => { CloseDrawers(); Open(Settings); },
        };
        yield return new OptionRow("sync", _syncing ? "Syncing library…" : "Sync Library")
        {
            Section = "Game Atlas", Glyph = "",
            Activate = _syncing ? null : () => { CloseDrawers(); _ = SyncAsync(announce: true); },
        };
        yield return new OptionRow("updates", "Updates")
        {
            Section = "Game Atlas", Glyph = "", Opens = true,
            Value = UpdateDot.Visibility == Visibility.Visible ? "Available" : null,
            Activate = () => { CloseDrawers(); Open(Updates); },
        };
        yield return new OptionRow("profile", "Profile")
        {
            Section = "Game Atlas", Glyph = "", Opens = true,
            Activate = () => { CloseDrawers(); OpenProfileSettings(); },
        };
        yield return new OptionRow("windows", "Windows Settings")
        {
            Section = "Windows", Glyph = "",
            Help = "Opens the Windows Settings app.",
            Activate = () => { CloseDrawers(); _ = Launcher.LaunchUriAsync(new Uri("ms-settings:")); },
        };
    }

    private static int Step(int delta) => Math.Sign(delta) * (Math.Abs(delta) > 1 ? 20 : 5);

    private OptionRow RadioRow(string key, string label, string glyph, Radio radio)
    {
        var on = radio.State == RadioState.On;
        return new OptionRow(key, label)
        {
            Glyph = glyph,
            Value = on ? "On" : "Off",
            Activate = () => _ = ToggleRadioAsync(radio, !on),
            Adjust = d => _ = ToggleRadioAsync(radio, !on),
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
        if (_drawers.Open == DrawerSide.Left && _drawers.Page == "device") RenderLeft();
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

    private void RenderRight(bool resetFocus = false, bool newlyOpened = false)
    {
        var d = _rightDrawer!;
        if (newlyOpened)
        {
            _drawerGame = DrawerGameNow();
            _drawerExe = null;
            _drawerExeLooked = _drawerGame is null;
            if (_drawerGame is { } g) _ = GuessExeAsync(g);
        }
        var game = _drawerGame;
        var ls = _settings.Lossless;
        var env = DisplayInfo.Environment(_hwnd);
        var rows = new List<OptionRow>();
        if (game is null)
        {
            d.SetHeader("Select a game", "Lossless Scaling defaults for new games");
            rows.AddRange(LosslessRows.Build(null, ls.Defaults, env, null, true, SetDrawerLossless).Select(Sectioned));
        }
        else
        {
            d.SetHeader(game.Title, game.Store.Display(), game.Art.Logo);
            rows.Add(new OptionRow("options", "Game options")
            {
                Section = "Game", Glyph = "", Opens = true,
                Activate = () => { CloseDrawers(); OpenGameOptions(game); },
            });
            rows.Add(new OptionRow("artwork", "Change artwork")
            {
                Section = "Game", Glyph = "", Opens = true,
                Activate = () => { CloseDrawers(); ArtPicker.SetGame(game); OpenForGame(game, ArtPicker); },
            });
            rows.Add(new OptionRow("match", "Wrong game?")
            {
                Section = "Game", Glyph = "", Opens = true, Detail = "Fix the description and details",
                Activate = () => { CloseDrawers(); DetailsMatch.SetGame(game); OpenForGame(game, DetailsMatch); },
            });
            rows.AddRange(LosslessRows.Build(game, ls.For(game.Id), env, _drawerExe, _drawerExeLooked, SetDrawerLossless).Select(Sectioned));
        }
        d.SetHints(("◀▶", "Change"), ("B", "Close"), ("A", "Open"));
        d.List.SetRows(rows, resetFocus);
    }

    /// <summary>Lossless Scaling rows sit under their own heading in the drawer.</summary>
    private static OptionRow Sectioned(OptionRow row) =>
        row.Section is null ? row with { Section = "Lossless Scaling" } : row;

    private async Task GuessExeAsync(Game game)
    {
        string? exe = null;
        try { exe = await Task.Run(() => GameExecutables.Guess(game)); }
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
