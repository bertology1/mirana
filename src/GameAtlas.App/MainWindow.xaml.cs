using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Windows.Devices.Power;

namespace GameAtlas.App;

public sealed partial class MainWindow : Window
{
    private static readonly TimeSpan ResyncAfter = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SplashTimeout = TimeSpan.FromSeconds(60);

    private readonly AppServices _services = App.Services;
    private readonly InputRouter _input;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _clock;
    private readonly DispatcherQueueTimer _toastTimer;
    private readonly DispatcherQueueTimer _splashTimer;
    private readonly Stack<IInputView> _history = new();
    private readonly nint _hwnd;
    private GameAtlasSettings _settings = new();
    private bool _syncing;
    private bool _launching;
    private bool _preparingLaunch;
    private bool _launchedSinceActive;
    private ContentDialog? _dialog;
    private IInputView _current;

    public MainWindow()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _current = Home;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        AppWindow.Title = "Game Atlas";

        _input = new InputRouter(_dispatcher);
        _input.ActionRaised += OnAction;

        _clock = _dispatcher.CreateTimer();
        _clock.Tick += (_, _) => UpdateClock();
        _toastTimer = _dispatcher.CreateTimer();
        _toastTimer.Interval = TimeSpan.FromSeconds(4);
        _toastTimer.IsRepeating = false;
        _toastTimer.Tick += (_, _) => ToastBorder.Visibility = Visibility.Collapsed;
        _splashTimer = _dispatcher.CreateTimer();
        _splashTimer.Interval = SplashTimeout;
        _splashTimer.IsRepeating = false;
        _splashTimer.Tick += (_, _) =>
        {
            SplashStatus.Text = "Still starting…";
            SplashHint.Text = "Press B to return";
            SplashRing.IsActive = false; // stop animating; the game may be waiting on its launcher
            SplashRing.Visibility = Visibility.Collapsed;
        };

        Home.LaunchRequested += Launch;
        Home.DockRequested += OnDock;
        Home.OptionsRequested += OpenGameOptions;
        Home.SelectionChanged += game => { if (ReferenceEquals(_current, Home)) Backdrop.Show(game); };
        Library.LaunchRequested += Launch;
        Library.OptionsRequested += OpenGameOptions;
        Library.BackRequested += GoBack;
        Settings.BackRequested += GoBack;
        Settings.SyncRequested += () => _ = SyncAsync(announce: true);
        Settings.ExitRequested += Close;
        Settings.SettingsChanged += s => _ = ChangeSettingsAsync(s);
        Settings.Toast += ShowToast;
        Settings.ApiKeyRequested += () => _ = AskForApiKeyAsync();
        Settings.LosslessDefaultsRequested += () =>
        {
            Lossless.Edit(null, _settings.Lossless, DisplayInfo.Environment(_hwnd));
            Open(Lossless);
        };
        Settings.WindowHandle = _hwnd;

        GameOptions.BackRequested += GoBack;
        GameOptions.LaunchRequested += Launch;
        GameOptions.ArtworkRequested += game => { ArtPicker.SetGame(game); Open(ArtPicker); };
        GameOptions.ResetArtworkRequested += game => _ = ResetArtworkAsync(game);
        GameOptions.LosslessRequested += game =>
        {
            Lossless.Edit(game, _settings.Lossless, DisplayInfo.Environment(_hwnd));
            Open(Lossless);
        };
        ArtPicker.BackRequested += GoBack;
        ArtPicker.Toast += ShowToast;
        ArtPicker.GameUpdated += game => _ = OnArtworkChangedAsync(game);
        Lossless.BackRequested += GoBack;
        Lossless.OptionsChanged += (gameId, options) =>
        {
            var ls = _settings.Lossless;
            _ = ChangeSettingsAsync(_settings with
            {
                Lossless = gameId is null ? ls with { Defaults = options with { Enabled = false } } : ls.WithGame(gameId, options),
            });
        };

        _services.Library.Changed += (_, lib) => _dispatcher.TryEnqueue(() => ApplyLibrary(lib));
        Activated += OnActivated;
        Shell.Loaded += async (_, _) => await StartAsync();

        UpdateClock();
        SetupBattery();
    }

    public void BringToFront()
    {
        AppWindow.Show();
        Activate();
    }

    private async Task StartAsync()
    {
        Shell.Focus(FocusState.Programmatic);
        _settings = await _services.Settings.LoadAsync();
        _services.CurrentSettings = _settings;
        Backdrop.Mode = _settings.Backdrop;
        _ = _services.Sounds.PlayWhenReadyAsync(UiSound.Startup);
        ApplyLibrary(await _services.Library.LoadAsync());
        _ = SyncAsync(announce: false); // refresh in the background on every start
    }

    /// <summary>
    /// Power: while a game (or anything else) is in the foreground, stop polling the controller,
    /// stop the clock and release the audio device. Nothing in GameAtlas wakes the CPU until it is
    /// focused again. Losing focus during a launch means the game has taken over, so the splash goes.
    /// </summary>
    private void OnActivated(object sender, WindowActivatedEventArgs e)
    {
        var active = e.WindowActivationState != WindowActivationState.Deactivated;
        _input.SetWindowActive(active);
        _services.Sounds.SetActive(active);
        if (active)
        {
            UpdateClock();
            Shell.Focus(FocusState.Programmatic);
            if (_launchedSinceActive && !_launching)
            {
                _launchedSinceActive = false;
                var ls = _settings.Lossless;
                _ = Task.Run(() => _services.Lossless.OnReturnedToGameAtlas(ls));
            }
            if (_services.Library.Current.SyncedAt is { } at && DateTimeOffset.UtcNow - at > ResyncAfter)
                _ = SyncAsync(announce: false);
        }
        else
        {
            _clock.Stop();
            if (_launching && !_preparingLaunch) EndLaunch();
        }
    }

    private void Shell_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_dialog is not null) return; // let the dialog's text box have the keys
        if (_input.HandleKey(e.Key)) e.Handled = true;
    }

    private void OnAction(GameAction action)
    {
        if (_dialog is not null)
        {
            if (action == GameAction.B) _dialog.Hide();
            return;
        }
        if (_launching)
        {
            // B leaves the splash; it doesn't stop the game.
            if (action == GameAction.B && Splash.Visibility == Visibility.Visible)
            {
                _services.Sounds.Play(UiSound.Back);
                EndLaunch();
            }
            return;
        }
        _current.OnAction(action);
    }

    private IEnumerable<UIElement> AllViews => [Home, Library, Settings, GameOptions, ArtPicker, Lossless];

    private void Show(IInputView view)
    {
        foreach (var v in AllViews) v.Visibility = ReferenceEquals(v, view) ? Visibility.Visible : Visibility.Collapsed;
        _current = view;
        if (ReferenceEquals(view, Settings)) RefreshSettings();
        // Artwork behind the home screen and a game's own pages; plain background elsewhere.
        Backdrop.Show(view switch
        {
            HomeView => Home.Selected,
            GameOptionsView => GameOptions.Game,
            ArtPickerView or LosslessView => _history.Contains(GameOptions) ? GameOptions.Game : null,
            _ => null,
        }, immediately: !ReferenceEquals(view, Home));
        view.OnShown();
    }

    private void Open(IInputView view)
    {
        _history.Push(_current);
        Show(view);
    }

    private void GoBack() => Show(_history.Count > 0 ? _history.Pop() : Home);

    private void OnDock(DockAction action)
    {
        switch (action)
        {
            case DockAction.Library: Open(Library); break;
            case DockAction.Settings: Open(Settings); break;
            case DockAction.Sync: _ = SyncAsync(announce: true); break;
            case DockAction.Exit: Close(); break;
        }
    }

    private void OpenGameOptions(Game game)
    {
        GameOptions.SetGame(game);
        Open(GameOptions);
    }

    private void ApplyLibrary(GameLibrary library)
    {
        Home.SetGames(library.Games);
        Library.SetGames(library.Games);
        if (GameOptions.Game is { } g) GameOptions.Refresh(_services.Library.Find(g.Id));
        RefreshSettings();
    }

    private void RefreshSettings() => Settings.Update(_settings, _services.Library.Current, _syncing);

    private async Task ChangeSettingsAsync(GameAtlasSettings next)
    {
        var lsPathChanged = next.Lossless.ExePathOverride != _settings.Lossless.ExePathOverride;
        _settings = next;
        _services.CurrentSettings = next;
        if (lsPathChanged) _services.RefreshLossless();
        Backdrop.Mode = next.Backdrop;
        Home.RefreshTiles();
        Library.RefreshTiles();
        RefreshSettings();
        if (ReferenceEquals(_current, GameOptions) || _history.Contains(GameOptions)) GameOptions.Refresh(null);
        await _services.Settings.SaveAsync(next);
    }

    private async Task OnArtworkChangedAsync(Game game)
    {
        await _services.Library.UpdateGameAsync(game);
        GameOptions.Refresh(_services.Library.Find(game.Id) ?? game);
        Backdrop.Show(game, immediately: true);
    }

    private async Task ResetArtworkAsync(Game game)
    {
        var updated = await _services.Artwork.ResetAsync(game);
        await OnArtworkChangedAsync(updated);
        ShowToast($"Artwork reset for {game.Title}");
    }

    private async Task AskForApiKeyAsync()
    {
        var box = new PasswordBox { PlaceholderText = "SteamGridDB API key", Width = 420 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = "Get a free key at steamgriddb.com › Preferences › API. It's stored encrypted on this PC and never shown again.",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 420,
        });
        panel.Children.Add(box);
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = "Your SteamGridDB API key",
            Content = panel,
            PrimaryButtonText = "Save",
            SecondaryButtonText = ApiKeyVault.HasUserKey ? "Remove my key" : "",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        try
        {
            var result = await _dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Password))
            {
                ApiKeyVault.SetUserKey(box.Password);
                ShowToast("Saved. Game Atlas now uses your SteamGridDB key.");
            }
            else if (result == ContentDialogResult.Secondary)
            {
                ApiKeyVault.SetUserKey(null);
                ShowToast("Your SteamGridDB key was removed.");
            }
        }
        catch (Exception)
        {
            ShowToast("Couldn't save the key.");
        }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
            RefreshSettings();
        }
    }

    private async Task SyncAsync(bool announce)
    {
        if (_syncing) return;
        _syncing = true;
        Home.SetSyncing(true);
        RefreshSettings();
        try
        {
            var library = await _services.Library.SyncAsync(_settings);
            if (announce)
            {
                var failed = library.Results.Count(r => !r.Ok && !r.Error!.Contains("not installed", StringComparison.OrdinalIgnoreCase));
                ShowToast(failed > 0
                    ? $"Synced {library.Games.Count} games · {failed} store(s) had errors"
                    : $"Synced {library.Games.Count} games");
            }
        }
        catch (Exception ex)
        {
            if (announce) ShowToast($"Sync failed: {ex.Message}");
        }
        finally
        {
            _syncing = false;
            Home.SetSyncing(false);
            RefreshSettings();
        }
    }

    private async void Launch(Game game)
    {
        if (_launching) return;
        _launching = true;
        _launchedSinceActive = true;
        _services.Sounds.Play(UiSound.Launch);
        if (_settings.LaunchSplash) await ShowSplashAsync(game);
        else ShowToast($"Starting {game.Title}…");

        try
        {
            if (_settings.Lossless.Games.ContainsKey(game.Id) && _services.LosslessExe is not null)
            {
                SplashStatus.Text = "Setting up Lossless Scaling…";
                var env = DisplayInfo.Environment(_hwnd);
                var settings = _settings.Lossless;
                _preparingLaunch = true; // LS starting may take focus for a moment
                string? problem;
                try { problem = await Task.Run(() => _services.Lossless.PrepareLaunch(game, settings, env)); }
                catch (Exception ex) { problem = $"Lossless Scaling couldn't be set up: {ex.Message}"; }
                finally { _preparingLaunch = false; }
                if (problem is not null) ShowToast(problem);
                SplashStatus.Text = LaunchErrors.Status(game);
            }
            await Task.Run(() => GameLauncher.Launch(game.Launch));
            await _services.Library.MarkPlayedAsync(game.Id);
        }
        catch (Exception ex)
        {
            EndLaunch();
            ShowToast(LaunchErrors.Describe(game, ex));
            return;
        }

        if (!_launching) return; // the game already took focus, or B was pressed
        if (Splash.Visibility == Visibility.Visible) _splashTimer.Start();
        else EndLaunch();
    }

    private async Task ShowSplashAsync(Game game)
    {
        SplashTitle.Text = game.Title;
        SplashTitle.Visibility = Visibility.Visible;
        SplashLogo.Source = null;
        SplashHero.Source = null;
        SplashStatus.Text = LaunchErrors.Status(game);
        SplashHint.Text = "Press B to return to Game Atlas";
        SplashRing.Visibility = Visibility.Visible;
        SplashRing.IsActive = true;
        Splash.Visibility = Visibility.Visible;

        var width = (int)Math.Clamp(Splash.ActualWidth > 0 ? Splash.ActualWidth : 1280, 640, 2560);
        var hero = await ImageLoader.LoadAsync(game.Art.Hero, width)
                   ?? await ImageLoader.LoadAsync(game.Art.Cover, 40); // tiny decode, stretched: looks blurred
        if (!_launching) return;
        SplashHero.Source = hero;
        SplashHero.Opacity = game.Art.Hero is not null && hero is not null ? 1 : 0.6;
        var logo = await ImageLoader.LoadAsync(game.Art.Logo, 640);
        if (!_launching || logo is null) return;
        SplashLogo.Source = logo;
        SplashTitle.Visibility = Visibility.Collapsed;
        logo.ImageFailed += (_, _) => { SplashLogo.Source = null; SplashTitle.Visibility = Visibility.Visible; };
    }

    private void EndLaunch()
    {
        _launching = false;
        _splashTimer.Stop();
        SplashRing.IsActive = false; // a hidden but active ProgressRing still animates
        Splash.Visibility = Visibility.Collapsed;
        SplashHero.Source = null; // let the decoded image go
        SplashLogo.Source = null;
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBorder.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>Ticks once per minute, aligned to the minute, and only while GameAtlas is focused.</summary>
    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToShortTimeString();
        _clock.Stop();
        _clock.Interval = TimeSpan.FromSeconds(60 - now.Second) + TimeSpan.FromMilliseconds(50);
        _clock.Start();
    }

    private void SetupBattery()
    {
        var battery = Battery.AggregateBattery;
        void Refresh()
        {
            var report = battery.GetReport();
            if (report.FullChargeCapacityInMilliwattHours is not > 0 || report.RemainingCapacityInMilliwattHours is null)
            {
                BatteryPanel.Visibility = Visibility.Collapsed; // desktop without a battery
                return;
            }
            var pct = (int)Math.Round(100.0 * report.RemainingCapacityInMilliwattHours.Value / report.FullChargeCapacityInMilliwattHours.Value);
            pct = Math.Clamp(pct, 0, 100);
            var charging = report.Status == Windows.System.Power.BatteryStatus.Charging;
            BatteryText.Text = $"{pct}%";
            // Segoe Fluent Icons: Battery0..10 = E850..E85A, BatteryCharging0..10 = EBAB..EBB5.
            BatteryIcon.Glyph = ((char)((charging ? 0xEBAB : 0xE850) + pct / 10)).ToString();
            BatteryPanel.Visibility = Visibility.Visible;
        }
        battery.ReportUpdated += (_, _) => _dispatcher.TryEnqueue(Refresh);
        Refresh();
    }
}
