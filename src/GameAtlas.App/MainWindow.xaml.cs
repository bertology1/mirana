using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using GameAtlas.App.Services;
using HintsBar = GameAtlas.App.Controls.HintsBar;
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
    private readonly DispatcherQueueTimer _splashTimer;
    private readonly Stack<IInputView> _history = new();
    private readonly nint _hwnd;
    private readonly ForegroundWatcher _foreground;
    private GameAtlasSettings _settings = new();
    /// <summary>
    /// Set once StartAsync has read the settings file. Before that, the window can already be active (the foreground
    /// watcher), and <see cref="_settings"/> holds only the defaults.
    /// </summary>
    private bool _settingsLoaded;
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
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "GameAtlas.ico"));
        // Touch and mouse count as input for the backdrop's idle stop too (#42); the timer starts now.
        if (Content is UIElement root)
            root.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Backdrop.NoteInput()), true);
        Backdrop.NoteInput();

        // The style's text font everywhere by inheritance, in the primary text colour (#17). #226: kept in step with the
        // font style: every open page, drawer and popup is moved to the new fonts when it changes.
        Shell.FontFamily = TypeScale.UiFont;
        TypeScale.Changed += RestyleFonts;
        Shell.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(TypeScale.Primary);
        _input = new InputRouter(_dispatcher);
        InitNowPlaying();
        ControllerGlyphs.Start(_dispatcher, IsDemoStore || IsPlayStationDemo);
        if (IsPlayStationDemo) ControllerGlyphs.Use(GameAtlas.Core.Input.PadFamily.PlayStation); // #470: the shapes in a CI screenshot
        _input.ControllersChanged += () => { if (_current == Settings) RefreshSettings(); }; // #361: hot-plug
        _input.ActionRaised += OnAction;
        InitPointer(); // #292, #293

        _clock = _dispatcher.CreateTimer();
        _clock.Tick += (_, _) => UpdateClock();
        _input.Held += action =>
        {
            // Hold View opens the toast on screen when it has an action (#110). View does nothing else.
            if (_paused is not null || action != GameAction.View || Toasts.ShowingAction is not { } open) return;
            open();
        };
        Toasts.BigMoment += () => { if (_settings.NotificationChime) _services.Sounds.Play(UiSound.Confirm); };
        _splashTimer = _dispatcher.CreateTimer();
        _splashTimer.Interval = SplashTimeout;
        _splashTimer.IsRepeating = false;
        _splashTimer.Tick += (_, _) =>
        {
            SetSplashStatus("Still starting…");
            SplashHint.Text = "Press B to return";
            SplashRing.IsActive = false; // stop animating; the game may be waiting on its launcher
            SplashRing.Visibility = Visibility.Collapsed;
        };

        Backdrop.BrightnessChanged += Home.SetBackdropBrightness;
        Home.LaunchRequested += Launch;
        Home.DockRequested += OnDock;
        Home.OptionsRequested += OpenGameOptions;
        HintsBar.FindGame = id => AllGames.FirstOrDefault(g => g.Id == id); // #276: the activity's picture
        StartTicker(); // #334
        Home.SelectionChanged += game => { if (ReferenceEquals(_current, Home)) Backdrop.Show(game); };
        Home.SearchRequested += OpenSearch;
        Search.LaunchRequested += Launch;
        Search.OptionsRequested += OpenGameOptions;
        Search.BackRequested += GoBack;
        Library.LaunchRequested += Launch;
        Library.OptionsRequested += OpenGameOptions;
        Library.BackRequested += GoBack;
        InitCollections(); // #372
        InitGameMenu(); // #448
        InitListWindows(); // #457, #462
        Library.GenresOf = _services.Synopses.Genres; // #383
        Home.InstallPicks = PickToInstall; // #460
        Library.SearchRequested += OpenSearch;
        Apps.SearchRequested += OpenSearch;
        Apps.LaunchRequested += LaunchApp;
        Apps.BackRequested += GoBack;
        Apps.SettingsChange += (change, toast) => _ = ChangeAppsAsync(change, toast);
        Apps.DataDir = _services.DataDir;
        Apps.BrowseForProgram = BrowseForProgramAsync;
        InitForYou(); // #450
        Settings.BackRequested += GoBack;
        Settings.SyncRequested += () => _ = SyncAsync(announce: true);
        Settings.PerformanceRequested += () => _ = ShowPerformanceAsync(); // #315
        Settings.PerformanceDetail = PerformanceRowDetail;
        Settings.ClearArtworkRequested += () => _ = ClearArtworkAsync();
        Settings.ExitRequested += Close;
        Settings.SettingsChanged += s => _ = ChangeSettingsAsync(s);
        Settings.Toast += ShowToast;
        Settings.UpdatesSource = Updates; // #324: Updates is a Settings category
        Settings.SheetRequested += (title, sections) => { _services.Sounds.Play(UiSound.Open); TextSheet.Show(title, sections); }; // #325
        Settings.FontLicenceRequested += ShowFontLicences;
        Settings.ActivityLogRequested += ShowActivityLog;
        TextSheet.Sound += sound => _services.Sounds.Play(sound);
        Updates.NotesRequested += () => Settings.ShowWhatsNew();
        Updates.Changed += () => HintsBar.SetActivity("ga-update", Updates.TestActivity); // #324: the download in the bottom bar
        SetupStoreData(); // #468
        SetupOtherPlatforms(); // #306
        SetupAddGame(); // #339
        SetupCleanup(); // #344/#345
        Settings.FontStyleRequested += () => { FontStylePage.SetApplied(_settings.FontStyle); Open(FontStylePage); };
        FontStylePage.BackRequested += GoBack;
        FontStylePage.StyleChosen += id =>
        {
            _ = ChangeSettingsAsync(_settings with { FontStyle = id });
            FontStylePage.SetApplied(id);
            ShowToast(_settings.EasyReadText
                ? $"Font style: {FontStyles.Get(id).Name}. Easy-read text is on, so you'll see it when that's off."
                : $"Font style: {FontStyles.Get(id).Name}");
        };
        Settings.TestNotificationsRequested += ShowTestToasts;
        Settings.WindowHandle = _hwnd;

        // Game options (#62): the drawer closes before anything it opens, and B puts focus back on the same tile.
        GameOptions.BackRequested += CloseGameOptions;
        InitManage(); // #238
        InitUpdates(); // #310
        InitSteamInstall(); // #281
        GameOptions.LaunchRequested += game => { CloseGameOptions(); Launch(game); };
        GameOptions.ResetArtworkRequested += game => _ = ResetArtworkAsync(game);

        GameOptions.AboutRequested += game => _ = ShowAboutGameAsync(game); // #358: over Game options; B goes back to it
        GameOptions.FavouriteToggled += game => _ = ToggleFavouriteAsync(game);
        GameOptions.HideRequested += game => _ = ToggleHiddenAsync(game);
        GameOptions.LaunchDirectlyToggled += game => _ = ToggleLaunchDirectlyAsync(game); // #343
        GameOptions.MoveToAppsRequested += game =>
        {
            CloseGameOptions();
            _ = ChangeAppsAsync(s => AppsCatalog.Move(s, game.Id, GameKind.App), $"{game.Title} moved to Apps");
        };
        GameOptions.TuningRequested += game =>
        {
            CloseGameOptions();
            var env = DisplayInfo.Environment(_hwnd);
            TuningPage.SetGame(game, env.RefreshRate, env.ScreenHeight);
            OpenForGame(game, TuningPage);
        };
        TuningPage.BackRequested += GoBack;
        TuningPage.Toast += ShowToast;
        TuningPage.CurrentProfile = (id, battery) => _settings.Tuning.GetValueOrDefault(AnalyticsService.ProfileKey(id, battery));
        TuningPage.ProfileApplied += (game, battery, profile) =>
        {
            var tuning = new Dictionary<string, GameAtlas.Core.Tuning.TuningProfile>(_settings.Tuning) { [AnalyticsService.ProfileKey(game.Id, battery)] = profile };
            _ = ChangeSettingsAsync(_settings with { Tuning = tuning });
        };
        TuningPage.AutoTestRequested += game =>
        {
            // X (#97): the next session is a 10-minute auto-test; the game starts now.
            _services.Analytics.AutoTestGame = game.Id;
            ShowToast("Auto-test: play normally for 10 minutes. Frame rate is logged while the game is in front.");
            Launch(game);
        };
        Updates.BackRequested += GoBack;
        Updates.Toast += ShowToast;
        Updates.RestartRequested += () => _ = ConfirmRestartAsync();
        Updates.AttentionChanged += attention =>
        {
            var was = _updatesWaiting;
            _updatesWaiting = attention;
            _notices.SetWaiting(attention ? Math.Max(1, Updates.WaitingCount) : 0); // #355: the count on the avatar
            RenderNoticeBadge();
            if (attention && !was)
                ShowToast(new GameAtlas.Core.Notifications.Toast("Updates need your attention", GameAtlas.Core.Notifications.ToastKind.Attention, HasAction: true),
                    OpenUpdates);
        };
        Updates.WindowHandle = _hwnd;

        _services.Library.Changed += (_, lib) => _dispatcher.TryEnqueue(() => ApplyLibrary(lib));
        Activated += OnActivated;
        // #33: follow the real foreground window too, and take the foreground at startup with retries, so the
        // controller works after a restart without tapping the screen or using the Task Switcher.
        _foreground = new ForegroundWatcher(_hwnd, _dispatcher);
        _foreground.Changed += SetActive;
        _foreground.NeedsTap += () => ShowToast("Tap the screen to start using your controller.");
        InitGameExe();
        _foreground.ForegroundWindowChanged += OnForegroundForFront; // #194
        Settings.LsTaskRemoveRequested += () => _ = RemoveLsTaskAsync(); // #465
        InitInGameDrawer(); // #366-#370
        InitTerms(); // #261
        Closed += (_, _) =>
        {
            _foreground.Dispose();
            CrashReporter.EndSession();
        };
        CrashReport.Decided += choice => _ = FinishCrashReportAsync(choice);
        Shell.Loaded += async (_, _) =>
        {
            try { await StartAsync(); }
            catch (Exception ex) { StartProblem("Start", ex); }
        };

        InitSidebar(); // #382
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
        _settingsLoaded = true;
        Step("Beta Terms", RestoreTermsConsent); // #289
        if (!_settings.AppsSeeded || _services.Settings.Restored is not null)
        {
            // Apps starts with the Microsoft Store in it, marked "Added for you" (#74). Once: removing it sticks.
            // #313: apps or launchers the settings file had lost, put back from kept-lists.json, are saved again too.
            if (_services.Settings.Restored is { } back) CrashLog.Note("Settings", $"Put back {back} the settings file had lost");
            _settings = AppsCatalog.Seed(_settings);
            _ = _services.Settings.SaveAsync(_settings).ContinueWith(t => CrashLog.Write("Saving settings", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }
        _services.CurrentSettings = _settings;
        Controls.TileGrid.Size = _settings.TileSizeFor(DockState.Docked); // #447: before any grid lays out
        DockState.Changed += () => ApplyTileSize(_settings);
        Step("Home layout", () =>
        {
            Home.SetLayout(_settings.HomeLayout, animate: false); // #331
            if (ReferenceEquals(_current, Home)) DimForHome(_settings.HomeLayout);
        });
        Toasts.Position = _settings.NotificationPosition;
        Step("Look", () => ApplyLook(_settings));
        CrashLog.Note("Settings", $"Loaded: font style {_settings.FontStyle}{(_settings.EasyReadText ? ", easy-read text" : "")}"); // #235
        Step("Profile", () => ShowProfile(_services.Profile.Cached())); // instant, offline
        _ = _services.Sounds.PlayWhenReadyAsync(UiSound.Startup);
        if (IsDemo)
        {
            // CI screenshots of the first-run screen (#261); agreeing there saves nothing.
            if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-terms", StringComparison.OrdinalIgnoreCase)))
                _ = AskForTermsAsync(demo: true);
            await StartDemoAsync();
            return;
        }
        // #261: first run: the Beta Terms come first. The library loads behind them; nothing that changes anything
        // (crash reports, sync) starts before the player agrees.
        var terms = AskForTermsAsync();
        // #314: each step on its own, so one that fails at sign-in doesn't skip the rest (the Apps tab, the sync).
        try { ApplyLibrary(await _services.Library.LoadAsync()); }
        catch (Exception ex) { StartProblem("Library", ex); ShowGames([]); }
        Step("Look", RestyleAfterStart);
        Step("Performance", InitPerformance); // #315: start-up time at the first frame of Home
        await terms;
        Step("Activity", () => _ = InitActivityAsync()); // #237
        Step("Lossless Scaling start task", () => _ = LookForLsTaskAsync()); // #465
        Step("Old artwork key", RemoveOldArtKey); // #466
        Step("Crash report", MaybeOfferCrashReport);
        Step("Widget leftovers", () => _ = CleanUpWidgetAsync()); // #378
        Step("Sync", () => _ = SyncAsync(announce: false)); // refresh in the background on every start
        Step("Updates", MaybeCheckForUpdates);
        Step("Reminders", () => _ = DueRemindersAsync());
    }

    /// <summary>#314: one start-up step. A failure is logged and noted once; the steps after it still run.</summary>
    private void Step(string what, Action step)
    {
        try { step(); }
        catch (Exception ex) { StartProblem(what, ex); }
    }

    /// <summary>
    /// #314: a start-up step failed. Logged every time; the toast names the part and shows once per problem, so the
    /// same one isn't shown again at every start.
    /// </summary>
    private void StartProblem(string what, Exception ex)
    {
        CrashLog.Write($"Start: {what}", ex);
        var signature = $"{what}|{ex.GetType().FullName}|{ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"; // no reflection (#316)
        var file = Path.Combine(_services.DataDir, "once", "start-problem");
        try
        {
            if (File.Exists(file) && File.ReadAllText(file) == signature) return;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, signature);
        }
        catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
        ShowToast($"Part of Game Atlas ({what}) didn't start. Everything else works; details are in crash.txt.");
    }

    /// <summary>Release-day reminders (For You, #76): a toast on the day, then the reminder is done.</summary>
    private async Task DueRemindersAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var due = _settings.ForYou.Reminders.Where(r => !r.Tba && DateOnly.TryParse(r.Released, System.Globalization.CultureInfo.InvariantCulture, out var d) && d <= today).ToList();
        if (due.Count == 0) return;
        foreach (var r in due)
            ShowToast(new GameAtlas.Core.Notifications.Toast($"{r.Title} is out now", GameAtlas.Core.Notifications.ToastKind.Big, "Your reminder", HasAction: true),
                () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri($"https://store.steampowered.com/search/?term={Uri.EscapeDataString(r.Title)}")));
        var forYou = _settings.ForYou.Copy();
        forYou.Reminders = [.. forYou.Reminders.Except(due)];
        await ChangeSettingsAsync(_settings with { ForYou = forYou });
    }

    /// <summary>Started with --demo (CI screenshots): a fixed library, no store scan, no update check.</summary>
    private static bool IsDemo =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// --demo-store: the demo for the Microsoft Store listing's screenshots: no test tiles, and the controller's glyphs.
    /// </summary>
    private static bool IsDemoStore =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-store", StringComparison.OrdinalIgnoreCase));

    private async Task StartDemoAsync()
    {
        _demoLibrary = GameAtlas.Core.Demo.DemoLibrary.Create(DateTimeOffset.Now, testTiles: !IsDemoStore);
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-few", StringComparison.OrdinalIgnoreCase)))
        {
            // #460: few games installed, so Stage Left has free spots.
            _demoLibrary = _demoLibrary with { Games = GameAtlas.Core.Demo.DemoLibrary.Few(_demoLibrary.Games) };
            _settings = _settings with { HomeLayout = HomeLayout.StageLeft };
            Home.SetLayout(HomeLayout.StageLeft, animate: false);
        }
        foreach (var (arg, size) in new[] { ("--demo-large", GameAtlas.Core.Navigation.TileSize.Large), ("--demo-medium", GameAtlas.Core.Navigation.TileSize.Medium), ("--demo-small", GameAtlas.Core.Navigation.TileSize.Small) })
            if (Environment.GetCommandLineArgs().Any(a => a.Equals(arg, StringComparison.OrdinalIgnoreCase)))
            {
                // Stage Left's covers fill the height at every size.
                _settings = _settings with { HomeLayout = HomeLayout.StageLeft, TileSize = size, ExternalTileSize = size };
                ApplyTileSize(_settings);
                Home.SetLayout(HomeLayout.StageLeft, animate: false);
            }
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-big-text", StringComparison.OrdinalIgnoreCase)))
        {
            _settings = _settings with { TextScale = 1.5 }; // #469, #475: the largest text
            TypeScale.SetFactor(1.5);
        }
        _services.News.Seed("1145360", new GameAtlas.Core.Details.GameUpdateNews("Patch 1.38 and a new kind of boon for the last chamber", DateTimeOffset.Now.AddDays(-12)));
        _services.Shop.Demo = GameAtlas.Core.Demo.DemoShop.Create(DateTimeOffset.Now); // #451, #452
        var newPlayer = Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-new-player", StringComparison.OrdinalIgnoreCase)); // #453: nothing played yet
        _services.Analytics.Demo = list =>
        {
            var input = GameAtlas.Core.Demo.DemoAnalytics.Create(list, DateTimeOffset.Now); // #76-#81 screenshots
            return !newPlayer ? input : input with { Games = [.. list.Select(g => g with { PlaytimeMinutes = null, LastPlayed = null })], Sessions = [], Achievements = new Dictionary<string, GameAtlas.Core.Analytics.GameAchievements>() };
        };
        var games = _demoLibrary.Games;
        var demoSessions = GameAtlas.Core.Demo.DemoAnalytics.Create(games, DateTimeOffset.Now).Sessions;
        Home.SessionSource = () => demoSessions; // #284: Home's Your sessions in the screenshots
        // #342: Home's Wikipedia description in the screenshots (made up; nothing is looked up in the demo).
        foreach (var g in games.Take(6))
            _services.Synopses.Seed(g, $"{g.Title} is an action role-playing game set in a drowned kingdom. A lone cartographer maps the ruins as the tide returns each night.", "Action role-playing"); // #349: the genre chip
        ShowGames(games);
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-crash-report", StringComparison.OrdinalIgnoreCase)))
            ShowDemoCrashReport(); // CI screenshots of the prompt (#36); nothing is sent
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-uninstall", StringComparison.OrdinalIgnoreCase))
            && games.FirstOrDefault(g => g.IsInstalled && g.Store == StoreId.Steam) is { } demoGame)
        {
            // CI screenshots of the hold-to-confirm dialog (#267); whatever is chosen, nothing is removed in the demo.
            _ = UninstallConfirm.AskAsync(GameAtlas.Core.Stores.UninstallConfirmModel.For(demoGame, 41_231_686_042L, inApp: true, storeRunning: true));
        }
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-install", StringComparison.OrdinalIgnoreCase))
            && games.FirstOrDefault(g => g.Store == StoreId.Steam) is { } installGame)
        {
            // CI screenshots of the install screen (#281): an internal SSD with room and a microSD without. Nothing is written.
            const long gb = 1L << 30;
            var libraries = new[]
            {
                new GameAtlas.Core.Stores.SteamLibrary(@"C:\Program Files (x86)\Steam", "Internal SSD (C:)", true, 476 * gb, 212 * gb),
                new GameAtlas.Core.Stores.SteamLibrary(@"D:\SteamLibrary", "microSD (D:)", false, 238 * gb, 41 * gb),
            };
            _ = SteamInstall.AskAsync(installGame, new GameAtlas.Core.Stores.SteamInstallModel(installGame.Title, "0", 74 * gb, null, libraries));
        }
        RestyleAfterStart();
        if (Environment.GetCommandLineArgs().Any(a => a.StartsWith("--demo-ingame", StringComparison.OrdinalIgnoreCase)) && games.FirstOrDefault(g => IsDarkLogoDemo ? g.Title == "Half-Life 2" : g.IsInstalled) is { } running)
            _ = DemoInGameAsync(running); // #367-#370: CI screenshots
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-sync", StringComparison.OrdinalIgnoreCase)))
        {
            // CI screenshots of the library sync progress (#64): a sync frozen part-way, so the bar can be captured.
            HintsBar.SetSyncing(true);
            Home.SetSyncing(true);
        }
        if (IsFontCheck) await RunFontCheckAsync(); // #227
    }

    /// <summary>--demo-ingame-dark: the pause screen of a game with a black logo (#458), for a CI screenshot.</summary>
    private static bool IsPlayStationDemo => Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-playstation", StringComparison.OrdinalIgnoreCase));
    private static bool IsDarkLogoDemo => Environment.GetCommandLineArgs().Any(a => a.Equals("--demo-ingame-dark", StringComparison.OrdinalIgnoreCase));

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
        if (active && DrawerKeepsFront()) return; // #367: a game that minimised itself, not the player coming back
        _activeState = active;
        _windowActive = active;
        _input.SetWindowActive(active);
        _services.Sounds.SetActive(active);
        // While a game is in front, toasts wait and play when you're back (#110).
        if (!active && _launchedSinceActive) Toasts.GameRunning = true;
        else if (active) Toasts.GameRunning = false;
        _fillPaused = !active; // #468: nothing is looked up while a game is in front
        AiArtwork.GameRunning = Toasts.GameRunning; // #336: no AI work while a game is in front
        Backdrop.SetActive(active && !_launching && _paused is null); // hidden behind the pause screen
        if (active && _paused is null) PauseScreen.LiftCurtain();
        HintsBar.TickerAwake(active); // #334: the ticker stands still while a game is in front
        if (active)
        {
            if (_paused is null) _holds?.Stop(); // #367: only while the game is in front, or paused (#379: the same hold goes back)
            RefreshTicker();
            UpdateClock();
            Shell.Focus(FocusState.Programmatic);
            LookInStoreIn(5); // #454: after a game
            StartActivityPolling(); // #237: catch up on what the stores did meanwhile
            if (_launchedSinceActive && !_launching)
            {
                // #194: back before the game settled in front is Windows' doing, not the player's.
                if (!_front.Settled(DateTimeOffset.Now)) OnEarlyReturn();
                else BackInFront();
            }
            if (_installHandedOff || _services.Library.Current.SyncedAt is { } at && DateTimeOffset.UtcNow - at > ResyncAfter)
            {
                _installHandedOff = false; // back from the store's installer: pick up the new game (#27)
                _ = SyncAsync(announce: false);
            }
            MaybeCheckForUpdates();
            MaybeCheckTestBuild();
        }
        else
        {
            _clock.Stop();
            _shopTimer?.Stop();
            if (_launchedSinceActive) WatchForDrawer();
            if (_paused is not null) OnLeftPauseScreen();
            if (_launching && !_preparingLaunch) FadeOutSplash(); // the game has focus: fade to black, then stop

        }
    }

    /// <summary>The player is back after Play: Game options on Now playing if the game still runs, else the session ends.</summary>
    private void BackInFront()
    {
        if (OnBackFromGame()) return;
        // The game has ended (if it's still running, Game options opened on Now playing, #112).
        _launchedSinceActive = false;
        _services.Analytics.SessionEnded();
    }

    private void Shell_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        InputRouter.NoteKey(e.Key); // #293: keycaps in the hints, the cursor hidden
        if (_dialog is not null) return; // let the dialog's text box have the keys
        if (Collections.IsOpen)
        {
            // #372: while a name is typed, letters arrive as characters (Shell.CharacterReceived).
            if (Collections.IsTyping ? Collections.OnKey(e.Key) : _input.HandleKey(e.Key, e.KeyStatus.WasKeyDown)) e.Handled = true;
            return;
        }
        if (TermsOpen || UninstallConfirm.IsOpen || SteamInstall.IsOpen || ChooseDisc.IsOpen || QuitAsk.IsOpen || TextSheet.IsOpen || GameMenuPanel.IsOpen || ListWindow.IsOpen || ShareOpen || _paused is not null) { if (_input.HandleKey(e.Key, e.KeyStatus.WasKeyDown)) e.Handled = true; return; } // #261, #267, #308
        if (_current is ITextInputView text && text.OnKey(e.Key)) { e.Handled = true; return; }
        if (_input.HandleKey(e.Key, e.KeyStatus.WasKeyDown)) e.Handled = true;
    }

    private void OnAction(GameAction action)
    {
        CrashReporter.Add("action", action.ToString());
        Backdrop.NoteInput();
        Motion.SkipAll(); // a press mid-entrance jumps it to the end, then acts as normal (#99)
        if (_dialog is not null)
        {
            if (action == GameAction.B) _dialog.Hide();
            return;
        }
        if (TermsOpen)
        {
            Terms.OnAction(action); // #261: nothing else takes input until the player agrees or quits
            return;
        }
        if (SteamInstall.IsOpen)
        {
            SteamInstall.OnAction(action); // #281: focus never leaves the install screen; B always closes it
            return;
        }
        if (UninstallConfirm.IsOpen)
        {
            UninstallConfirm.OnAction(action); // #267: nothing else takes input while it asks
            return;
        }
        if (Collections.IsOpen)
        {
            Collections.OnAction(action); // #372: the collection dialogs keep the input until they close
            return;
        }
        if (QuitAsk.IsOpen)
        {
            QuitAsk.OnAction(action); // #369: nothing else takes input while it asks
            return;
        }
        if (ChooseDisc.IsOpen)
        {
            ChooseDisc.OnAction(action); // #308: Choose disc keeps the input until A or B
            return;
        }
        if (ListWindow.IsOpen)
        {
            ListWindow.OnAction(action); // #457, #462
            return;
        }
        if (ShareOpen)
        {
            Share.OnAction(action); // #81
            return;
        }
        if (TextSheet.IsOpen)
        {
            TextSheet.OnAction(action); // #325: the sheet keeps the input until B
            return;
        }
        if (_paused is not null)
        {
            PauseScreen.OnAction(action); // #379: until the game is back or has closed
            return;
        }
        if (_launching)
        {
            // B leaves the splash (the cover flies back to its tile); it doesn't stop the game. After an error, A too.
            if (Splash.Visibility == Visibility.Visible && (action == GameAction.B || (action == GameAction.A && _launchFailed)))
            {
                _services.Sounds.Play(UiSound.Back);
                LeaveSplash();
            }
            return;
        }
        if (GameOptions.IsOpen)
        {
            GameOptions.OnAction(action); // nothing else takes input while it's open (#62)
            return;
        }
        if (GameMenuPanel.IsOpen) { GameMenuPanel.OnAction(action); return; } // #448
        if (HandleSidebarAction(action)) return; // #382
        if (HandleSectionAction(action)) return;
        _current.OnAction(action);
    }

    private IEnumerable<UIElement> AllViews => [Home, Library, Apps, ForYou, Settings, Updates, Search, CrashReport, FontStylePage, TuningPage, AddLauncherPage, AddGamePage, CleanupPage, BatteryPage, RecapPage];

    /// <summary>#277: Home's prompts sit on the backdrop's bottom fade; other pages (or no backdrop) keep their bar's scrim.</summary>
    private void UpdateHintsScrim() => Home.BackdropShades = _settings.Backdrop != BackdropMode.Off;

    private void Show(IInputView view)
    {
        CloseSidebar(); // #382: a new page starts with its own focus
        foreach (var v in AllViews)
            v.Visibility = ReferenceEquals(v, view) ? Visibility.Visible : Visibility.Collapsed;
        _current = view;
        if (GameOptions.IsOpen) CloseGameOptions();
        GameMenuPanel.Close();
        CrashReporter.Add("view", view.GetType().Name.Replace("View", ""));
        if (ReferenceEquals(view, ForYou))
        {
            RefreshAnalytics();
            _ = _services.Analytics.RefreshAsync(AppsCatalog.Games(AllGames, _settings.KindOverrides), _settings);
        }
        RightEdge.Visibility = view is HomeView or LibraryView ? Visibility.Visible : Visibility.Collapsed;
        if (ReferenceEquals(view, Settings)) RefreshSettings();
        UpdateSidebar();
        PlaceTopBar();
        // Artwork behind the home screen; plain background elsewhere.
        if (view is HomeView) DimForHome(_settings.HomeLayout); // #331: dimmed so the wall reads
        else { Backdrop.DimLevel = 0.72; Backdrop.Dimmed = true; }
        UpdateHintsScrim();
        Backdrop.Show(view switch
        {
            HomeView => Home.Selected,
            _ => null,
        }, immediately: !ReferenceEquals(view, Home));
        view.OnShown();
        // #226: text built since the last style change. #235: always walked, as a page rebuilds its content (Settings
        // rows, Home tiles) after it was last restyled.
        if (view is DependencyObject page) TypeScale.Sync(page, force: true);
    }

    /// <summary>
    /// #235: the saved font style is applied as soon as settings load, but Home, Library and Apps are filled after that,
    /// and their pages counted as restyled already. Once they've been laid out, every page is walked again.
    /// </summary>
    private void RestyleAfterStart() =>
        _dispatcher.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            try { RestyleFonts(force: true); }
            catch (Exception ex) { CrashLog.Write("Restyle", ex); }
        });

    /// <summary>#226: the font style changed (or was loaded at start): restyle the window, its popups and pages.</summary>
    private void RestyleFonts() => RestyleFonts(force: false);

    /// <summary>#235: after start-up, once the library has filled the pages, everything is walked again (force).</summary>
    private void RestyleFonts(bool force)
    {
        Shell.FontFamily = TypeScale.UiFont;
        TypeScale.Sync(Shell, force);
        foreach (var view in AllViews) TypeScale.Sync(view, force);
        if (Shell.XamlRoot is { } root)
            foreach (var popup in Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root)) TypeScale.Sync(popup.Child, force: true);
    }

    private void Open(IInputView view)
    {
        if (!ReferenceEquals(view, _current)) _history.Push(_current); // #382: the profile picture opens Settings from Settings too
        Show(view);
    }

    /// <summary>A game's page opened straight from the home screen's action buttons.</summary>
    private void OpenForGame(Game game, IInputView view)
    {
        _history.Push(_current);
        Show(view);
    }

    /// <summary>#324: Settings › Updates (the start-up toast).</summary>
    private void OpenUpdates()
    {
        _notices.MarkSeen(); // #355: opened, so the number on the avatar goes
        RenderNoticeBadge();
        Open(Settings);
        Settings.ShowUpdates();
    }

    /// <summary>#325: About › Fonts: each font's licence file, installed beside it, in the sheet.</summary>
    private void ShowFontLicences()
    {
        var files = new List<(string, string)>();
        foreach (var (name, file) in FontStyles.Licensed)
        {
            try { files.Add((name, System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", file)))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CrashLog.Note("About", $"No licence file {file}"); }
        }
        if (files.Count == 0) { ShowToast("Couldn't open the licence files."); return; }
        _services.Sounds.Play(UiSound.Open);
        TextSheet.Show("Fonts", GameAtlas.Core.Terms.AboutTexts.FontLicences(files));
    }

    private void OpenProfileSettings()
    {
        Open(Settings);
        Settings.FocusRow("profile");
    }

    /// <summary>#355: updates or a restart waiting, unread; a number on the sidebar's picture.</summary>
    private readonly GameAtlas.Core.Notifications.NoticeBadge _notices = new();
    private bool _updatesWaiting;

    /// <summary>
    /// #331: Wall of Fame dims the whole backdrop so the wall reads. #351: Stage Left dims it too, a little less, over the
    /// whole screen (under the top bar as well), so there's no edge anywhere between the bar and the page.
    /// </summary>
    private void DimForHome(HomeLayout layout)
    {
        Backdrop.DimLevel = layout == HomeLayout.StageLeft ? 0.55 : 0.72;
        Backdrop.Dimmed = layout is HomeLayout.WallOfFame or HomeLayout.StageLeft;
    }

    private void OpenAvatar()
    {
        OpenProfileMenu(); // #450
    }

    /// <summary>#355: the unread count on the avatar (accent, dark ring, top-right); none at zero. Narrator hears it with the name.</summary>
    private void RenderNoticeBadge()
    {
        var unread = _notices.Unread;
        Sidebar.SetUnread(unread);
    }

    private void GoBack() => Show(_history.Count > 0 ? _history.Pop() : Home);

    private void OnDock(DockAction action)
    {
        if (action == DockAction.Library) SwitchSection(Library);
    }

    /// <summary>X on a tile (#62, #448): the game's page slides in over the screen, Play focused; the tile keeps a faint outline.</summary>
    private void OpenGameOptions(Game game)
    {
        MeasureInstallSize(game); // #238: "Frees 38.4 GB"
        GameOptions.Open(game);
        Home.SetCovered(true);
        Library.SetCovered(true);
        ForYou.SetCovered(true);
        HintsBar.SetCovered(true); // #149
    }

    private void CloseGameOptions()
    {
        GameOptions.Close();
        Home.SetCovered(false);
        Library.SetCovered(false);
        ForYou.SetCovered(false);
        HintsBar.SetCovered(false); // #149
    }

    private async Task ToggleFavouriteAsync(Game game)
    {
        var list = new List<string>(_settings.Favourites);
        var on = !list.Remove(game.Id);
        if (on) list.Add(game.Id);
        await ChangeSettingsAsync(_settings with { Favourites = list });
        RefreshHomeRow();
        ShowToast(on ? $"{game.Title} is pinned to the start of Home" : $"{game.Title} is no longer pinned");
    }

    private async Task ToggleHiddenAsync(Game game)
    {
        var list = new List<string>(_settings.HiddenFromHome);
        var hide = !list.Remove(game.Id);
        if (hide) list.Add(game.Id);
        await ChangeSettingsAsync(_settings with { HiddenFromHome = list });
        RefreshHomeRow();
        RefreshAnalytics(); // #462: and off For You
        ShowToast(hide ? $"{game.Title} is hidden from Home and For You. It's still in the Library." : $"{game.Title} is back on Home");
    }

    /// <summary>#343: Game options › Launch directly for a Steam non-Steam shortcut: the program itself instead of through Steam.</summary>
    private async Task ToggleLaunchDirectlyAsync(Game game)
    {
        var list = new List<string>(_settings.ShortcutsLaunchDirectly);
        var direct = !list.Remove(game.Id);
        if (direct) list.Add(game.Id);
        await ChangeSettingsAsync(_settings with { ShortcutsLaunchDirectly = list });
        GameOptions.Refresh(null);
        ShowToast(direct ? $"{game.Title} starts directly, without Steam" : $"Steam starts {game.Title}", StoreId.Steam);
    }

    /// <summary>Home's row after Favourite or Hide from Home changed (#62).</summary>
    private void RefreshHomeRow() => Home.SetGames(AppsCatalog.Games(AllGames, _settings.KindOverrides));

    private IReadOnlyList<Game> AllGames => _demoLibrary?.Games ?? _services.Library.Current.Games;

    /// <summary>
    /// Everything the stores found, split (#73): games go to Home, the Library and Search; apps (Steam's
    /// "application" type, anything moved to Apps) and the apps you added go to the Apps tab.
    /// </summary>
    private void ShowGames(IReadOnlyList<Game> all)
    {
        // #313: Apps first, and each view on its own: one that fails must not leave the others (the Apps tab) empty.
        Guard("Apps", () => Apps.SetApps(AppsCatalog.Apps(all, _settings.KindOverrides, _settings.UserApps)));
        var games = AppsCatalog.Games(all, _settings.KindOverrides);
        Guard("Home", () => Home.SetGames(games));
        Guard("Library", () => Library.SetGames(games));
        Guard("Search", () => Search.SetGames(games));
        RefreshAnalytics();
        RefreshTicker(); // #334

        static void Guard(string view, Action show)
        {
            try { show(); }
            catch (Exception ex) { CrashLog.Write($"Showing games: {view}", ex); }
        }
    }

    /// <summary>#460: owned games for Stage Left's free spots.</summary>
    private IReadOnlyList<Game> PickToInstall(int count)
    {
        try
        {
            var games = AppsCatalog.Games(AllGames, _settings.KindOverrides);
            var statuses = GameAtlas.Core.Analytics.AnalyticsCalculator.AllProgress(_services.Analytics.Input(games, _settings)).GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First().Status);
            return GameAtlas.Core.ForYou.InstallPicks.For(games, statuses, _services.Synopses.Genres, _settings.Favourites, _settings.HiddenFromHome,
                _settings.ForYou.NotForMe.Select(n => n.Title), count, DateTimeOffset.Now);
        }
        catch (Exception ex) { CrashLog.Write("Games to install", ex); return []; }
    }

    /// <summary>Add, remove or move an app (#73, #74), then show the lists again.</summary>
    private async Task ChangeAppsAsync(Func<GameAtlasSettings, GameAtlasSettings> change, string toast)
    {
        await ChangeSettingsAsync(change(_settings));
        ShowGames(AllGames);
        ShowToast(toast);
    }

    /// <summary>Opens an app from the Apps tab. A store's app launches like a game; your own apps open directly.</summary>
    private async void LaunchApp(AppEntry app)
    {
        if (app.Game is { } game) { Launch(game); return; }
        _services.Sounds.Play(UiSound.Launch);
        ShowToast($"Opening {app.Name}…");
        try { await Task.Run(() => GameLauncher.Launch(app.Launch)); }
        catch (Exception ex)
        {
            CrashLog.Write("Open app", ex);
            ShowToast($"Couldn't open {app.Name}. It may have been uninstalled.");
        }
    }

    private async Task<string?> BrowseForProgramAsync()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker { SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add(".exe");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
            return (await picker.PickSingleFileAsync())?.Path;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Browse for program", ex);
            return null;
        }
    }

    private void ApplyLibrary(GameLibrary library)
    {
        if (_demoLibrary is not null) return; // --demo: the fixed library stays, whatever a launch writes
        ShowGames(library.Games);
        if (GameOptions.Game is { } g) GameOptions.Refresh(_services.Library.Find(g.Id));
        RefreshSettings();
    }

    /// <summary>Backdrop, motion (#25) and text size (#17) settings.</summary>
    private void ApplyLook(GameAtlasSettings s)
    {
        Motion.Reduced = s.ReduceMotion;
        ApplyAccent(s); // #456
        Sidebar.SetItems(AppSidebar.Items(s.SidebarOrder, s.SidebarHidden)); // #457
        // #336: the on-device artwork switches.
        AiArtwork.SmartCrops = s.Artwork.SmartCrops;
        AiArtwork.LogoCutouts = s.Artwork.LogoCutouts;
        AiArtwork.SharpenCovers = s.Artwork.SharpenCovers;
        Backdrop.Mode = s.Backdrop;
        UpdateHintsScrim();
        Backdrop.Style = s.BackdropStyle;
        Backdrop.GrainEnabled = s.BackdropGrain; // #205
        Backdrop.SoftFocus = s.BackdropSoftFocus || s.HomeLayout is HomeLayout.WallOfFame or HomeLayout.StageLeft; // #225; #331: the wall's art is always blurred
        Backdrop.BottomShadow = s.BottomShadow; // #278
        Backdrop.MotionEnabled = s.BackdropMotion && !s.ReduceMotion;
        Backdrop.SetVignette(s.Vignette);
        TypeScale.SetFactor(s.TextScale);
        TypeScale.SetStyle(s.FontStyle, s.EasyReadText);
    }

    private GameLibrary? _demoLibrary;

    private void RefreshSettings() => Settings.Update(_settings, _demoLibrary ?? _services.Library.Current, _syncing, _profile);

    private async Task ChangeSettingsAsync(GameAtlasSettings next)
    {
        var profileChanged = next.Profile != _settings.Profile;
        var categoriesChanged = next.Favourites != _settings.Favourites || next.Collections != _settings.Collections;
        _settings = next;
        _services.CurrentSettings = next;
        if (categoriesChanged) Library.RefreshCategories(); // #371, #372
        Toasts.Position = next.NotificationPosition;
        ApplyLook(next);
        if (profileChanged) _ = RefreshProfileAsync();
        Home.SetStoreIcons(next.StoreIconsOnHome); // #309: at once, no restart
        ApplyTileSize(next);
        // #331: at once, cross-faded. #333: a failure here must never stop the change being saved.
        try { Home.SetLayout(next.HomeLayout, animate: true); }
        catch (Exception ex) { CrashLog.Write("Home layout", ex); }
        if (ReferenceEquals(_current, Home)) DimForHome(next.HomeLayout);
        Home.RefreshTiles();
        RefreshTicker(); // #334: its switches apply at once
        RefreshSettings();
        if (GameOptions.IsOpen) GameOptions.Refresh(null);
        GameMenuPanel.Refresh(null);
        // #313: never before settings.json was read: the defaults saved over it would lose every app and choice.
        if (!_settingsLoaded) { CrashLog.Note("Settings", "Not saved: the settings hadn't loaded yet"); return; }
        // A save that fails (the file held by another program) must never close Game Atlas: the change stays in use
        // and goes to disk with the next save.
        try { await _services.Settings.SaveAsync(next); }
        catch (Exception ex) { CrashLog.Write("Saving settings", ex); }
    }

    private async Task OnArtworkChangedAsync(Game game)
    {
        await _services.Library.UpdateGameAsync(game);
        GameOptions.Refresh(_services.Library.Find(game.Id) ?? game);
        Backdrop.Show(game, immediately: true);
    }

    /// <summary>
    /// #358: About this game, over Game options (B goes back to them). Opens at once with what's known; a game not
    /// looked up yet is looked up now and its text fades in.
    /// </summary>
    private async Task ShowAboutGameAsync(Game game)
    {
        var synopses = _services.Synopses;
        var needs = synopses.Needs(game, DateTimeOffset.UtcNow);
        _services.Sounds.Play(UiSound.Open);
        TextSheet.ShowGame(game.Id, game.Title, synopses.Details(game), loading: needs);
        if (!needs) return;
        try { await synopses.LookupAsync(game); }
        catch (Exception ex) { CrashLog.Write("Synopsis", ex); }
        TextSheet.UpdateGame(game.Id, synopses.Details(game));
    }

    private async Task ResetArtworkAsync(Game game)
    {
        var updated = await _services.Artwork.ResetAsync(game);
        await OnArtworkChangedAsync(updated);
        ShowToast($"Artwork reset for {game.Title}");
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
            if (await Fitted(_dialog).ShowAsync() == ContentDialogResult.Primary)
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

    private DateTimeOffset _testBuildCheckedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Test builds: every 30 minutes at most, when Game Atlas comes to the front and no game is starting, look for a newer
    /// test build on GitHub. A newer one shows the Updates dot and a toast. Does nothing in Store installs.
    /// </summary>
    private async void MaybeCheckTestBuild()
    {
        var now = DateTimeOffset.UtcNow;
        if (_launching || now - _testBuildCheckedAt < TimeSpan.FromMinutes(30)) return;
        _testBuildCheckedAt = now;
        try { await Updates.CheckTestBuildAsync(); }
        catch (Exception ex) { CrashLog.Write("Test build check", ex); }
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
        Sidebar.SetProfile(info.DisplayName, null);
        if (info.ImagePath is { } path)
        {
            ImageLoader.Forget(path, AvatarPixels);
            _ = LoadAvatarAsync(path);
        }
        RenderNoticeBadge(); // #355: the unread count when there is one
        RefreshSettings();
    }

    /// <summary>#382: the picture is 64 px in the sidebar, sharp up to 200 % display scale.</summary>
    private const int AvatarPixels = 128;

    private async Task LoadAvatarAsync(string path)
    {
        var image = await ImageLoader.LoadAsync(path, AvatarPixels);
        if (_profile?.ImagePath == path) Sidebar.SetProfile(_profile.DisplayName, image);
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
        HintsBar.SetSyncing(true);
        RefreshSettings();
        try
        {
            // The details and the stores' own art, saved on this PC (#64): Home and the Library only ever read what's saved.
            PerfSyncStarted(); // #315
            var library = await _services.Library.SyncAsync(_settings);
            PerfSyncFinished(library.Games.Count, ok: true);
            _ = RefreshProfileAsync();
            var games = library.Games;
            _ = PrefillGameExesAsync(games); // #127
            // #329: a store that missed installed games (Xbox just after the device starts) kept them; look again in a minute.
            if (library.Results.Where(r => r.Kept > 0).ToList() is { Count: > 0 } kept)
            {
                foreach (var r in kept) CrashLog.Note("Library", $"{r.Store}: kept {r.Kept} installed game(s) the scan didn't return{(r.Error is { } e ? $" ({e})" : "")}");
                if (!_syncRetried) { _syncRetried = true; _ = RetrySyncAsync(); }
            }
            var failed = library.Results.Count(r => !r.Ok && !r.Error!.Contains("not installed", StringComparison.OrdinalIgnoreCase));
            _ = FillStoreDetailsAsync(); // #468: what the store says about each game, quietly afterwards
            _ = ShowStoresOutAsync(); // #467
            if (announce)
            {
                var summary = $"Library synced · {Count(library.Games.Count, "game")}";
                ShowToast(failed > 0 ? $"{summary} · {failed} store(s) had errors" : summary);
            }
        }
        catch (Exception ex)
        {
            if (announce) ShowToast($"Sync failed: {ex.Message}");
        }
        finally
        {
            PerfSyncFinished(0, ok: false); // stops the peak watch if the sync failed (a finished one is already recorded)
            _syncing = false;
            HintsBar.SetSyncing(false);
            Home.SetSyncing(false);
            RefreshSettings();
        }
    }

    private bool _syncRetried;

    /// <summary>#329: one more quiet sync a minute later, when the drives and the Xbox app's folders are ready.</summary>
    private async Task RetrySyncAsync()
    {
        await Task.Delay(TimeSpan.FromMinutes(1));
        await SyncAsync(announce: false);
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    /// <summary>Settings › Library › Clear saved artwork (#64): the player's own picks and what can't be fetched again stay; the next sync saves the rest again.</summary>
    private async Task ClearArtworkAsync()
    {
        if (_syncing) { ShowToast("Wait for the sync to finish, then clear the artwork."); return; }
        try
        {
            var deleted = await Task.Run(_services.Artwork.ClearSavedAsync);
            ImageLoader.ForgetAll();
            ShowToast(deleted == 1 ? "Cleared 1 saved image" : $"Cleared {deleted} saved images");
        }
        catch (Exception ex) { CrashLog.Write("Clear artwork", ex); ShowToast("Couldn't clear the saved artwork."); return; }
        _ = SyncAsync(announce: true);
    }

    private bool _installHandedOff;

    /// <summary>
    /// A game you own but haven't installed (#27): hand off to the store's own installer (steam://install). The library re-syncs when Game Atlas is back in front, so the tile updates without a restart.
    /// </summary>
    private async void Install(Game game)
    {
        _services.Sounds.Play(UiSound.Open);
        if (game.Store == StoreId.Steam && !IsDemo)
        {
            await InstallSteamAsync(game); // #281: Game Atlas's own install screen; Steam stays hidden
            return;
        }
        ShowToast($"Opening the store to install {game.Title}…", game.Store);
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
        if (!game.IsInstalled)
        {
            Install(game);
            return;
        }
        // #310: nothing launches mid-update; a toast says how far it is, and holding View opens Game options.
        if (GameAtlas.App.Controls.GameTile.WithLiveProgress(_services.Library.Find(game.Id) ?? game) is { Install: InstallState.Updating } updating)
        {
            _services.Sounds.Play(UiSound.Bump);
            ShowToast(new GameAtlas.Core.Notifications.Toast(GameAtlas.Core.Stores.GameManage.UpdatingToast(updating), Store: game.Store, HasAction: true),
                () => OpenGameOptions(updating));
            return;
        }
        // #307/#308: Other platforms: the disc last played; a missing file or program explains itself instead.
        if (PrepareOtherLaunch(game) is not { } ready) return;
        game = ready;
        // #343: a Steam shortcut whose program is gone says so; one set to Launch directly starts its program, not Steam.
        if (game.Shortcut is { } shortcut)
        {
            if (shortcut.ProgramMissing && shortcut.Aumid is null)
            {
                _services.Sounds.Play(UiSound.Bump);
                ShowToast(new GameAtlas.Core.Notifications.Toast("Program not found", GameAtlas.Core.Notifications.ToastKind.Attention,
                    Detail: $"{game.Title}: fix its shortcut in Steam, then sync", Store: StoreId.Steam));
                return;
            }
            game = game with { Launch = GameAtlas.Core.Stores.SteamShortcuts.LaunchFor(shortcut, _settings.ShortcutsLaunchDirectly) };
        }
        await AskCloseBeforeGameAsync(game); // #345
        if (_launching) return;
        _launching = true;
        _services.Analytics.SessionStarted(game); // play session for Analytics (#79, #80)
        CrashReporter.Add("launch", "via " + game.Store.Display());
        _launchedSinceActive = true;
        _lastLaunched = game;
        TrackLaunch(game);
        Backdrop.SetActive(false);
        _services.Sounds.Play(UiSound.Launch);
        // #32: the splash animates alongside the launch, never before it.
        if (_settings.LaunchSplash) StartSplash(game, LaunchSource(game));
        else ShowToast($"Starting {game.Title}…");

        try
        {
            if (game.Other is not null && game.Launch is ExeLaunch other) await StartOtherAsync(game, other); // #319
            else if (game.Shortcut is not null && game.Launch is ExeLaunch direct) await Task.Run(() => { using var started = GameLauncher.StartDirect(direct); if (started is not null) _launch?.AddStarted(started.Id); }); // #343, #369
            else await Task.Run(() => GameLauncher.Launch(game.Launch));
            await _services.Library.MarkPlayedAsync(game.Id);
        }
        catch (Exception ex)
        {
            // #32: the cover stays; the status line becomes the error, and A or B goes back.
            if (Splash.Visibility == Visibility.Visible) ShowLaunchError(LaunchErrors.Describe(game, ex));
            else { EndLaunch(); ShowToast(LaunchErrors.Describe(game, ex)); }
            return;
        }

        if (!_launching) return; // the game already took focus, or B was pressed
        if (Splash.Visibility == Visibility.Visible) _splashTimer.Start();
        else EndLaunch();
    }

    private void ShowToast(string message) => ShowToast(message, null);

    /// <summary>A toast with the store's logo before the message (stores are shown by logo, never by name).</summary>
    private void ShowToast(string message, StoreId? store) =>
        Toasts.Show(new GameAtlas.Core.Notifications.Toast(message, GameAtlas.Core.Notifications.ToastQueue.Classify(message), Store: store));

    /// <summary>Settings › Notifications › Show test notifications: one of each kind, queued one at a time (#110).</summary>
    private void ShowTestToasts()
    {
        ShowToast("Library synced", StoreId.Steam);
        ShowToast("Wait for the sync to finish, then try again");
        ShowToast("Couldn't reach the store. Check your connection and try again");
        ShowToast(new GameAtlas.Core.Notifications.Toast("Test notification: a game you're waiting for is out now", GameAtlas.Core.Notifications.ToastKind.Big,
            "For You", HasAction: true), () => { CloseGameOptions(); SwitchSection(ForYou); });
    }

    /// <summary>A toast with an action (#110): "Hold View to open", 6 s.</summary>
    private void ShowToast(GameAtlas.Core.Notifications.Toast toast, Action? open = null) => Toasts.Show(toast, open);

    /// <summary>Ticks once per minute, aligned to the minute, and only while GameAtlas is focused.</summary>
    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToShortTimeString();
        ShowSidebarStatus();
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
            ShowSidebarStatus();
        }
        NetworkInformation.NetworkStatusChanged += _ => _dispatcher.TryEnqueue(() =>
        {
            Refresh();
            LookInStoreIn(5); // #454
            _ = FillStoreDetailsAsync(); // #468: back online: what's still missing
        });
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
                ShowSidebarStatus();
                return;
            }
            var report = battery.GetReport();
            if (report.FullChargeCapacityInMilliwattHours is not > 0 || report.RemainingCapacityInMilliwattHours is null)
            {
                BatteryPanel.Visibility = Visibility.Collapsed; // desktop without a battery
                ShowSidebarStatus();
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
            ShowSidebarStatus();
        }
        battery.ReportUpdated += (_, _) => _dispatcher.TryEnqueue(Refresh);
        Refresh();
    }
}
