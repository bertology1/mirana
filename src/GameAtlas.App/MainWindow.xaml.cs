using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Profile;
using GameAtlas.Core.Services;
using GameAtlas.Core.Updates;
using Windows.Devices.Power;
using Windows.Networking.Connectivity;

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
    private readonly ForegroundWatcher _foreground;
    private GameAtlasSettings _settings = new();
    private bool _syncing;
    private bool _launching;
    private bool _preparingLaunch;
    private bool _launchedSinceActive;
    private bool _windowActive = true;
    private ProfileInfo? _profile;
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

        // Inter everywhere by inheritance, in the primary text colour (#17).
        Shell.FontFamily = TypeScale.UiFont;
        Shell.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(TypeScale.Primary);
        _input = new InputRouter(_dispatcher);
        ControllerGlyphs.Start(_dispatcher);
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

        Backdrop.BrightnessChanged += Home.SetBackdropBrightness;
        Home.LaunchRequested += Launch;
        Home.DockRequested += OnDock;
        Home.OptionsRequested += OpenGameOptions;
        Home.SelectionChanged += game => { if (ReferenceEquals(_current, Home)) Backdrop.Show(game); };
        Home.LosslessRequested += game =>
        {
            Lossless.Edit(game, _settings.Lossless, DisplayInfo.Environment(_hwnd));
            OpenForGame(game, Lossless);
        };
        Home.ArtworkRequested += game => { ArtPicker.SetGame(game); OpenForGame(game, ArtPicker); };
        Home.ProfileRequested += OpenProfileSettings;
        Home.ProfileFocusChanged += focused => ProfileButton.BorderThickness = new Thickness(focused ? 3 : 0);
        Home.SearchRequested += OpenSearch;
        Search.LaunchRequested += Launch;
        Search.OptionsRequested += OpenGameOptions;
        Search.BackRequested += GoBack;
        Library.LaunchRequested += Launch;
        Library.OptionsRequested += OpenGameOptions;
        Library.BackRequested += GoBack;
        Settings.BackRequested += GoBack;
        Settings.SyncRequested += () => _ = SyncAsync(announce: true);
        Settings.ExitRequested += Close;
        Settings.SettingsChanged += s => _ = ChangeSettingsAsync(s);
        Settings.Toast += ShowToast;
        Settings.ApiKeyRequested += service => _ = AskForApiKeyAsync(service);
        Settings.UpdatesRequested += () => Open(Updates);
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
        GameOptions.DetailsRequested += game => { DetailsMatch.SetGame(game); Open(DetailsMatch); };
        DetailsMatch.BackRequested += GoBack;
        DetailsMatch.Toast += ShowToast;
        Updates.BackRequested += GoBack;
        Updates.Toast += ShowToast;
        Updates.RestartRequested += () => _ = ConfirmRestartAsync();
        Updates.AttentionChanged += attention =>
            UpdateDot.Visibility = attention ? Visibility.Visible : Visibility.Collapsed;
        Updates.WindowHandle = _hwnd;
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
        // #33: follow the real foreground window too, and take the foreground at startup with retries, so the
        // controller works after a restart without tapping the screen or using the Task Switcher.
        _foreground = new ForegroundWatcher(_hwnd, _dispatcher);
        _foreground.Changed += SetActive;
        _foreground.NeedsTap += () => ShowToast("Tap the screen to start using your controller.");
        Closed += (_, _) => _foreground.Dispose();
        Shell.Loaded += async (_, _) =>
        {
            try { await StartAsync(); }
            catch (Exception ex)
            {
                CrashLog.Write("Start", ex);
                ShowToast("Something went wrong while starting. Details are in crash.txt.");
            }
        };

        VersionText.Text = VersionLabel.Format(SystemIntegration.FullVersion, SystemIntegration.BuildKind);
        SetupDrawers();
        SetupTopBar();
        UpdateClock();
        SetupBattery();
        SetupNetwork();
    }

    public void BringToFront()
    {
        AppWindow.Show();
        Activate();
        _foreground.TakeForeground();
    }

    private async Task StartAsync()
    {
        Shell.Focus(FocusState.Programmatic);
        _foreground.TakeForeground(); // #33: at sign-in Windows may not hand over the foreground on the first try
        _settings = await _services.Settings.LoadAsync();
        _services.CurrentSettings = _settings;
        ApplyLook(_settings);
        ShowProfile(_services.Profile.Cached()); // instant, offline
        _ = _services.Sounds.PlayWhenReadyAsync(UiSound.Startup);
        if (IsDemo)
        {
            await StartDemoAsync();
            return;
        }
        ApplyLibrary(await _services.Library.LoadAsync());
        _ = SyncAsync(announce: false); // refresh in the background on every start
        MaybeCheckForUpdates();
    }

    /// <summary>Started with --demo (CI screenshots): a fixed library, no store scan, no update check.</summary>
    private static bool IsDemo =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));

    private async Task StartDemoAsync()
    {
        _demoLibrary = GameAtlas.Core.Demo.DemoLibrary.Create(DateTimeOffset.Now);
        var games = _demoLibrary.Games;
        Home.SetGames(games);
        Library.SetGames(games);
        Search.SetGames(games);
        try
        {
            // Square tiles and descriptions, the same way a real sync fills them in.
            var withArt = await Task.Run(() => _services.Artwork.FetchMissingAsync(games, CancellationToken.None));
            if (withArt is not null) { games = withArt; Home.SetGames(games); Library.SetGames(games); Search.SetGames(games); }
            await Task.Run(() => _services.Details.RefreshAsync(games));
            Home.SetGames(games);
        }
        catch (Exception ex) { CrashLog.Write("Demo", ex); }
    }

    /// <summary>
    /// Power: while a game (or anything else) is in the foreground, stop polling the controller,
    /// stop the clock and release the audio device. Nothing in GameAtlas wakes the CPU until it is
    /// focused again. Losing focus during a launch means the game has taken over, so the splash goes.
    /// </summary>
    private void OnActivated(object sender, WindowActivatedEventArgs e) =>
        SetActive(e.WindowActivationState != WindowActivationState.Deactivated);

    private bool? _activeState;

    /// <summary>From Activated, or from Windows' own foreground changes (#33). Repeats of the same state are ignored.</summary>
    private void SetActive(bool active)
    {
        if (_activeState == active) return;
        _activeState = active;
        _windowActive = active;
        _input.SetWindowActive(active);
        _services.Sounds.SetActive(active);
        Backdrop.SetActive(active && !_launching);
        if (active)
        {
            if (_restoreFullScreen)
            {
                // Back from Desktop Mode: full screen again.
                _restoreFullScreen = false;
                try { AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen); } catch (Exception) { }
            }
            UpdateClock();
            Shell.Focus(FocusState.Programmatic);
            if (_launchedSinceActive && !_launching)
            {
                _launchedSinceActive = false;
                var ls = _settings.Lossless;
                _ = Task.Run(() => _services.Lossless.OnReturnedToGameAtlas(ls));
            }
            if (_installHandedOff || _services.Library.Current.SyncedAt is { } at && DateTimeOffset.UtcNow - at > ResyncAfter)
            {
                _installHandedOff = false; // back from the store's installer: pick up the new game (#27)
                _ = SyncAsync(announce: false);
            }
            MaybeCheckForUpdates();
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
        if (e.Key == Windows.System.VirtualKey.Escape && _drawers.IsOpen)
        {
            // Esc closes the drawer outright; B (and Backspace) go back a level first.
            _services.Sounds.Play(UiSound.Back);
            CloseDrawers();
            e.Handled = true;
            return;
        }
        if (!_drawers.IsOpen && _current is ITextInputView text && text.OnKey(e.Key)) { e.Handled = true; return; }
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
        if (HandleDrawerAction(action)) return;
        if (HandleSectionAction(action)) return;
        _current.OnAction(action);
    }

    private IEnumerable<UIElement> AllViews => [Home, Library, Settings, GameOptions, ArtPicker, Lossless, Updates, DetailsMatch, Search];

    private void Show(IInputView view)
    {
        foreach (var v in AllViews) v.Visibility = ReferenceEquals(v, view) ? Visibility.Visible : Visibility.Collapsed;
        _current = view;
        CloseDrawers();
        LeftEdge.Visibility = RightEdge.Visibility = DrawersAllowed ? Visibility.Visible : Visibility.Collapsed;
        if (ReferenceEquals(view, Settings)) RefreshSettings();
        UpdateTabs();
        // Artwork behind the home screen and a game's own pages (darkened there, so text stays readable);
        // plain background elsewhere.
        Backdrop.Dimmed = view is not HomeView;
        Backdrop.Show(view switch
        {
            HomeView => Home.Selected,
            GameOptionsView => GameOptions.Game,
            ArtPickerView or LosslessView or DetailsMatchView => _gamePageFor,
            _ => null,
        }, immediately: !ReferenceEquals(view, Home));
        view.OnShown();
    }

    private Game? _gamePageFor;

    private void Open(IInputView view)
    {
        if (ReferenceEquals(view, GameOptions)) _gamePageFor = GameOptions.Game;
        else if (view is not (ArtPickerView or LosslessView or DetailsMatchView)) _gamePageFor = null;
        _history.Push(_current);
        Show(view);
    }

    /// <summary>A game's page opened straight from the home screen's action buttons.</summary>
    private void OpenForGame(Game game, IInputView view)
    {
        _history.Push(_current);
        _gamePageFor = game;
        Show(view);
    }

    private void OpenProfileSettings()
    {
        Open(Settings);
        Settings.FocusRow("profile");
    }

    private void ProfileButton_Tapped(object sender, TappedRoutedEventArgs e)
    {
        _services.Sounds.Play(UiSound.Open);
        OpenProfileSettings();
    }

    private void GoBack() => Show(_history.Count > 0 ? _history.Pop() : Home);

    private void OnDock(DockAction action)
    {
        if (action == DockAction.Library) SwitchSection(Library);
    }

    private void OpenGameOptions(Game game)
    {
        GameOptions.SetGame(game);
        Open(GameOptions);
    }

    private void ApplyLibrary(GameLibrary library)
    {
        if (_demoLibrary is not null) return; // --demo: the fixed library stays, whatever a launch writes
        Home.SetGames(library.Games);
        Library.SetGames(library.Games);
        Search.SetGames(library.Games);
        if (GameOptions.Game is { } g) GameOptions.Refresh(_services.Library.Find(g.Id));
        RefreshSettings();
    }

    /// <summary>Backdrop, motion (#25) and text size (#17) settings.</summary>
    private void ApplyLook(GameAtlasSettings s)
    {
        Motion.Reduced = s.ReduceMotion;
        Backdrop.Mode = s.Backdrop;
        Backdrop.MotionEnabled = s.BackdropMotion && !s.ReduceMotion;
        Backdrop.SetVignette(s.Vignette);
        TypeScale.SetFactor(s.TextScale);
    }

    private GameLibrary? _demoLibrary;

    private void RefreshSettings() => Settings.Update(_settings, _demoLibrary ?? _services.Library.Current, _syncing, _profile);

    private async Task ChangeSettingsAsync(GameAtlasSettings next)
    {
        var lsPathChanged = next.Lossless.ExePathOverride != _settings.Lossless.ExePathOverride;
        var profileChanged = next.Profile != _settings.Profile;
        _settings = next;
        _services.CurrentSettings = next;
        if (lsPathChanged) _services.RefreshLossless();
        ApplyLook(next);
        if (profileChanged) _ = RefreshProfileAsync();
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

    private async Task AskForApiKeyAsync(OnlineService service)
    {
        var (vault, name, where) = service == OnlineService.Rawg
            ? (ApiKeyVault.Rawg, "RAWG", "rawg.io › API (free for personal use)")
            : (ApiKeyVault.SteamGridDb, "SteamGridDB", "steamgriddb.com › Preferences › API");
        var box = new PasswordBox { PlaceholderText = $"{name} API key", Width = 420 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = $"Get a free key at {where}. It's stored encrypted on this PC and never shown again.",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 420,
        });
        panel.Children.Add(box);
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = $"Your {name} API key",
            Content = panel,
            PrimaryButtonText = "Save",
            SecondaryButtonText = vault.HasUserKey ? "Remove my key" : "",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        try
        {
            var result = await _dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Password))
            {
                vault.SetUserKey(box.Password);
                ShowToast($"Saved. Game Atlas now uses your {name} key.");
            }
            else if (result == ContentDialogResult.Secondary)
            {
                vault.SetUserKey(null);
                ShowToast($"Your {name} key was removed.");
            }
            // Try again straight away with the new key.
            if (service == OnlineService.Rawg)
            {
                _services.Details.Client.ResetBackoff();
                _ = _services.Details.RefreshAsync(_services.Library.Current.Games);
            }
            else _services.Artwork.Client.ResetBackoff();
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

    private async Task ConfirmRestartAsync()
    {
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = "Restart now?",
            Content = new TextBlock
            {
                Text = "Windows needs to restart to finish installing updates. Save your games first: restarting closes everything that's open.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420,
            },
            PrimaryButtonText = "Restart",
            CloseButtonText = "Not now",
            DefaultButton = ContentDialogButton.Close,
        };
        try
        {
            if (await _dialog.ShowAsync() == ContentDialogResult.Primary)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 5")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
        }
        catch (Exception)
        {
            ShowToast("Couldn't restart. Use Start › Power › Restart.");
        }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>At most once a day, only in the foreground, not on battery saver and never during a game.</summary>
    private async void MaybeCheckForUpdates()
    {
        var now = DateTimeOffset.UtcNow;
        if (!UpdatePolicy.ShouldAutoCheck(_settings.LastUpdateCheck, now, _windowActive, PowerInfo.BatterySaver, _launching)) return;
        await ChangeSettingsAsync(_settings with { LastUpdateCheck = now });
        try { await Updates.CheckAsync(); }
        catch (Exception) { } // quiet: the Updates page shows what happened
    }

    private void ShowProfile(ProfileInfo info)
    {
        _profile = info;
        AvatarInitials.Text = info.Initials;
        AvatarImage.Source = null;
        if (info.ImagePath is { } path)
        {
            ImageLoader.Forget(path, 96);
            _ = LoadAvatarAsync(path);
        }
        ProfileName.Text = info.DisplayName;
        ProfileName.Visibility = _settings.Profile.ShowName ? Visibility.Visible : Visibility.Collapsed;
        ProfileButton.Padding = new Thickness(3);
        RefreshSettings();
    }

    private async Task LoadAvatarAsync(string path)
    {
        var image = await ImageLoader.LoadAsync(path, 96);
        if (_profile?.ImagePath == path) AvatarImage.Source = image;
    }

    private async Task RefreshProfileAsync()
    {
        try
        {
            var settings = _settings.Profile;
            var info = await Task.Run(() => _services.Profile.RefreshAsync(settings));
            if (info.ImagePath is { } p) ImageLoader.Forget(p, 88); // the settings preview
            ShowProfile(info);
        }
        catch (Exception) { } // keep the cached picture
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
            _ = RefreshProfileAsync();
            // Game details from RAWG, in the background; the home screen picks them up as they arrive.
            var games = library.Games;
            _ = Task.Run(async () => { try { await _services.Details.RefreshAsync(games); } catch (Exception) { } });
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

    private bool _installHandedOff;

    /// <summary>
    /// A game you own but haven't installed (#27): hand off to the store's own installer (steam://install, GOG Galaxy's
    /// game page). The library re-syncs when Game Atlas is back in front, so the tile updates without a restart.
    /// </summary>
    private async void Install(Game game)
    {
        _services.Sounds.Play(UiSound.Open);
        ShowToast($"Opening {game.Store.Display()} to install {game.Title}…");
        try
        {
            await Task.Run(() => GameLauncher.Launch(game.Launch));
            _installHandedOff = true;
        }
        catch (Exception ex)
        {
            ShowToast(LaunchErrors.Describe(game, ex));
        }
    }

    private async void Launch(Game game)
    {
        if (_launching) return;
        CloseDrawers();
        if (!game.IsInstalled)
        {
            Install(game);
            return;
        }
        _launching = true;
        _launchedSinceActive = true;
        _lastLaunched = game;
        Backdrop.SetActive(false);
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
        SplashBlur.Source = null;
        SplashCover.Source = null;
        SplashCoverCard.Visibility = Visibility.Collapsed;
        SplashStatus.Text = LaunchErrors.Status(game);
        SplashHint.Text = "B  Back to Game Atlas";
        SplashRing.Visibility = Visibility.Visible;
        SplashRing.IsActive = true;
        Splash.Visibility = Visibility.Visible;
        Backdrop.SetActive(false);

        // Full resolution, clear, no dimming: the art is the point of this screen.
        var width = (int)Math.Clamp(Splash.ActualWidth > 0 ? Splash.ActualWidth : 1920, 1280, 3840);
        var hero = await ImageLoader.LoadAsync(game.Art.Hero, width);
        if (!_launching) return;
        if (hero is not null)
        {
            SplashHero.Source = hero;
            hero.ImageFailed += (_, _) => _ = ShowSplashCoverAsync(game);
        }
        else await ShowSplashCoverAsync(game);

        var logo = await ImageLoader.LoadAsync(game.Art.Logo, 520);
        if (!_launching || logo is null) return;
        SplashLogo.Source = logo;
        SplashTitle.Visibility = Visibility.Collapsed;
        logo.ImageFailed += (_, _) => { SplashLogo.Source = null; SplashTitle.Visibility = Visibility.Visible; };
    }

    /// <summary>No wide art: the cover stays sharp at its own size over a blurred copy that fills the screen.</summary>
    private async Task ShowSplashCoverAsync(Game game)
    {
        SplashHero.Source = null;
        var cover = await ImageLoader.LoadAsync(game.Art.Cover, 620);
        var blur = await ImageLoader.LoadAsync(game.Art.Cover, 40); // tiny decode, stretched: looks blurred
        if (!_launching) return;
        SplashBlur.Source = blur;
        SplashCover.Source = cover;
        SplashCoverCard.Visibility = cover is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EndLaunch()
    {
        _launching = false;
        _splashTimer.Stop();
        SplashRing.IsActive = false; // a hidden but active ProgressRing still animates
        Splash.Visibility = Visibility.Collapsed;
        SplashHero.Source = null; // let the decoded images go
        SplashLogo.Source = null;
        SplashBlur.Source = null;
        SplashCover.Source = null;
        Backdrop.SetActive(_windowActive);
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

    /// <summary>Wi-Fi bars or Ethernet, updated by Windows' network-change event (nothing polls).</summary>
    private void SetupNetwork()
    {
        void Refresh()
        {
            try
            {
                var profile = NetworkInformation.GetInternetConnectionProfile();
                if (profile is null)
                {
                    NetworkIcon.Glyph = "\uF384"; // no internet
                    NetworkIcon.Opacity = 0.6;
                    ToolTipService.SetToolTip(NetworkIcon, "Not connected");
                }
                else if (profile.IsWlanConnectionProfile)
                {
                    var bars = profile.GetSignalBars() ?? 4;
                    // Segoe Fluent Icons: Wifi1..3 = E872..E874, Wifi (full) = E701.
                    NetworkIcon.Glyph = bars switch { <= 1 => "\uE872", 2 => "\uE873", 3 => "\uE874", _ => "\uE701" };
                    NetworkIcon.Opacity = 1;
                    ToolTipService.SetToolTip(NetworkIcon, "Wi-Fi");
                }
                else
                {
                    NetworkIcon.Glyph = "\uE839"; // Ethernet
                    NetworkIcon.Opacity = 1;
                    ToolTipService.SetToolTip(NetworkIcon, "Wired");
                }
                NetworkIcon.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                NetworkIcon.Visibility = Visibility.Collapsed;
            }
        }
        NetworkInformation.NetworkStatusChanged += _ => _dispatcher.TryEnqueue(Refresh);
        Refresh();
    }

    private void SetupBattery()
    {
        var battery = Battery.AggregateBattery;
        void Refresh()
        {
            if (IsDemo)
            {
                // The demo (screenshots on CI runners, which have no battery) shows a typical handheld reading.
                BatteryText.Text = "78%";
                BatteryIcon.Glyph = "\uE857";
                BatteryPanel.Visibility = Visibility.Visible;
                return;
            }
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
            BatteryText.Foreground = BatteryIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(BatteryColor(pct, charging));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(BatteryPanel, charging ? $"Battery {pct}%, charging" : $"Battery {pct}%");
            // Segoe Fluent Icons: Battery0..10 = E850..E85A, BatteryCharging0..10 = EBAB..EBB5.
            BatteryIcon.Glyph = ((char)((charging ? 0xEBAB : 0xE850) + pct / 10)).ToString();
            BatteryPanel.Visibility = Visibility.Visible;
        }
        battery.ReportUpdated += (_, _) => _dispatcher.TryEnqueue(Refresh);
        Refresh();
    }
}
