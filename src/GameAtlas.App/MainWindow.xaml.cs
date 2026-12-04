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

    private readonly AppServices _services = App.Services;
    private readonly InputRouter _input;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _clock;
    private readonly DispatcherQueueTimer _toastTimer;
    private GameAtlasSettings _settings = new();
    private bool _syncing;
    private bool _launching;
    private IInputView _current;

    public MainWindow()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _current = Home;

        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        AppWindow.Title = "GameAtlas";

        _input = new InputRouter(_dispatcher);
        _input.ActionRaised += OnAction;

        _clock = _dispatcher.CreateTimer();
        _clock.Tick += (_, _) => UpdateClock();
        _toastTimer = _dispatcher.CreateTimer();
        _toastTimer.Interval = TimeSpan.FromSeconds(4);
        _toastTimer.IsRepeating = false;
        _toastTimer.Tick += (_, _) => ToastBorder.Visibility = Visibility.Collapsed;

        Home.LaunchRequested += Launch;
        Home.DockRequested += OnDock;
        Library.LaunchRequested += Launch;
        Library.BackRequested += () => Show(Home);
        Settings.BackRequested += () => Show(Home);
        Settings.SyncRequested += () => _ = SyncAsync(announce: true);
        Settings.ExitRequested += Close;
        Settings.SettingsChanged += async s => { _settings = s; await _services.Settings.SaveAsync(s); RefreshSettings(); };
        Settings.Toast += ShowToast;
        Settings.WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(this);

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
        ApplyLibrary(await _services.Library.LoadAsync());
        _ = SyncAsync(announce: false); // refresh in the background on every start
    }

    /// <summary>
    /// Power: while a game (or anything else) is in the foreground, stop polling the controller
    /// and stop the clock. Nothing in GameAtlas wakes the CPU until it is focused again.
    /// </summary>
    private void OnActivated(object sender, WindowActivatedEventArgs e)
    {
        var active = e.WindowActivationState != WindowActivationState.Deactivated;
        _input.SetWindowActive(active);
        if (active)
        {
            UpdateClock();
            Shell.Focus(FocusState.Programmatic);
            HideLaunchOverlay();
            if (_services.Library.Current.SyncedAt is { } at && DateTimeOffset.UtcNow - at > ResyncAfter)
                _ = SyncAsync(announce: false);
        }
        else
        {
            _clock.Stop();
        }
    }

    private void Shell_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_input.HandleKey(e.Key)) e.Handled = true;
    }

    private void OnAction(GameAction action)
    {
        if (_launching) return;
        _current.OnAction(action);
    }

    private void Show(IInputView view)
    {
        Home.Visibility = ReferenceEquals(view, Home) ? Visibility.Visible : Visibility.Collapsed;
        Library.Visibility = ReferenceEquals(view, Library) ? Visibility.Visible : Visibility.Collapsed;
        Settings.Visibility = ReferenceEquals(view, Settings) ? Visibility.Visible : Visibility.Collapsed;
        _current = view;
        if (ReferenceEquals(view, Settings)) RefreshSettings();
        view.OnShown();
    }

    private void OnDock(DockAction action)
    {
        switch (action)
        {
            case DockAction.Library: Show(Library); break;
            case DockAction.Settings: Show(Settings); break;
            case DockAction.Sync: _ = SyncAsync(announce: true); break;
            case DockAction.Exit: Close(); break;
        }
    }

    private void ApplyLibrary(GameLibrary library)
    {
        Home.SetGames(library.Games);
        Library.SetGames(library.Games);
        RefreshSettings();
    }

    private void RefreshSettings() => Settings.Update(_settings, _services.Library.Current, _syncing);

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
        LaunchText.Text = $"Starting {game.Title}…";
        LaunchRing.IsActive = true;
        LaunchOverlay.Visibility = Visibility.Visible;
        try
        {
            await Task.Run(() => GameLauncher.Launch(game.Launch));
            await _services.Library.MarkPlayedAsync(game.Id);
            // The overlay hides when the game takes focus and GameAtlas is re-activated,
            // or after a few seconds if the store launcher shows its own UI first.
            await Task.Delay(TimeSpan.FromSeconds(6));
        }
        catch (Exception ex)
        {
            ShowToast($"Couldn't start {game.Title}: {ex.Message}");
        }
        HideLaunchOverlay();
    }

    private void HideLaunchOverlay()
    {
        _launching = false;
        LaunchRing.IsActive = false; // a hidden but active ProgressRing still animates
        LaunchOverlay.Visibility = Visibility.Collapsed;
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
