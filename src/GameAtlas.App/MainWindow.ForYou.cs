using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App;

/// <summary>
/// #450: For You's wiring, when Steam's store is asked (#454), and where the old tabs' features went: the status of a game is on its game page,
/// battery details open from Device health, and the recap from the menu on the profile picture.
/// </summary>
public sealed partial class MainWindow
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _shopTimer;

    private void InitForYou()
    {
        ForYou.LaunchRequested += Launch;
        ForYou.OptionsRequested += OpenGameOptions;
        ForYou.MenuRequested += OpenGameMenu;
        ForYou.BackRequested += GoBack;
        ForYou.LibraryRequested += () => SwitchSection(Library);
        ForYou.BatteryRequested += () => Open(BatteryPage);
        ForYou.StoreRequested += (inSteam, onWeb) => _ = OpenStorePageAsync(inSteam, onWeb);
        ForYou.NotForMeRequested += game => _ = NotForMeAsync(game);
        _services.Shop.Chosen = () => ForYou.LikesArt;
        ForYou.Drives = Drives;
        BatteryPage.BackRequested += GoBack;
        BatteryPage.Toast += t => ShowToast(t);
        RecapPage.BackRequested += GoBack;
        RecapPage.ShareRequested += Share.Show;
        Share.Toast += t => ShowToast(t);
        Share.WindowHandle = _hwnd;
        Share.DataDir = _services.DataDir;
        _services.Analytics.Updated += () => DispatcherQueue.TryEnqueue(RefreshAnalytics);
        GameOptions.ProgressOf = game => _progress.GetValueOrDefault(game.Id);
        GameOptions.StatusRequested += game => _ = StepStatusAsync(game);
        GameOptions.ShareRequested += game => { if (_progress.GetValueOrDefault(game.Id) is { } p) Share.Show(ShareCard.ForGame(game, p)); };

        var shop = _services.Shop;
        shop.GameRuns = () => !_windowActive || Toasts.GameRunning || GameOptions.NowPlaying is not null || _paused is not null || _launching;
        shop.Log = m => CrashLog.Note("Store", m);
        _shopTimer = _dispatcher.CreateTimer();
        _shopTimer.Interval = TimeSpan.FromMinutes(10);
        _shopTimer.Tick += (_, _) => { _shopTimer.Interval = TimeSpan.FromMinutes(10); LookInStore(); };
        LookInStoreIn(20); // Home comes first
    }

    private void LookInStore() => _ = Task.Run(async () =>
    {
        if (!_services.Shop.GameRuns()) _services.Analytics.ReadSteamPlay(); // #453: once a day at least, for the last two weeks
        try { await _services.Shop.LookAsync(); }
        catch (Exception ex) { CrashLog.Write("Store", ex); }
    });

    /// <summary>#454: soon after the start, a game, or being offline; then every ten minutes it sees whether anything is old. Nothing runs while a game is in front.</summary>
    private void LookInStoreIn(int seconds)
    {
        if (_shopTimer is null || IsDemo) return;
        _shopTimer.Stop();
        _shopTimer.Interval = TimeSpan.FromSeconds(seconds);
        _shopTimer.Start();
    }

    /// <summary>The page in Steam's own app; on the web without one, or when Windows has nothing that opens it.</summary>
    private async Task OpenStorePageAsync(string inSteam, string onWeb)
    {
        try
        {
            if (GameUninstaller.SteamRoot() is not null && await Windows.System.Launcher.LaunchUriAsync(new Uri(inSteam))) return;
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri(onWeb))) return;
        }
        catch (Exception ex) { CrashLog.Write("Store page", ex); }
        ShowToast("Couldn't open the store page.");
    }

    // ------------------------------------------------------------------ The player's games

    private IReadOnlyDictionary<string, GameProgress> _progress = new Dictionary<string, GameProgress>();
    private AnalyticsInput? _analyticsInput;

    /// <summary>For You (#453), the Library's categories and the game page, from the games (not apps), achievements, sessions and the battery report.</summary>
    private void RefreshAnalytics()
    {
        try
        {
            var games = AppsCatalog.Games(AllGames, _settings.KindOverrides);
            // #462: a game hidden from Home isn't on For You either.
            var input = _services.Analytics.Input(games, _settings);
            var shown = _settings.HiddenFromHome.Count == 0 ? input : _services.Analytics.Input([.. games.Where(g => !_settings.HiddenFromHome.Contains(g.Id))], _settings);
            // #453: never suggest a game the player has, hidden or not.
            shown = shown with { Owned = games.Select(g => g.Id).Concat(games.Select(g => InstallPicks.Key(g.Title))).Concat(input.Owned ?? new HashSet<string>()).ToHashSet() };
            _analyticsInput = shown;
            _progress = AnalyticsCalculator.AllProgress(input).GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First());
            ForYou.SetData(shown);
            BatteryPage.SetData(shown);
            RefreshLibraryStatuses(input); // #371: the Library's categories, hidden games too
        }
        catch (Exception ex) { CrashLog.Write("Analytics", ex); }
    }

    private async Task ChangeAnalyticsAsync(Func<GameAtlasSettings, GameAtlasSettings> change, string toast)
    {
        await ChangeSettingsAsync(change(_settings));
        RefreshAnalytics();
        if (GameOptions.IsOpen) GameOptions.Refresh(null);
        ShowToast(toast);
    }

    private Task NotForMeAsync(NotForMe game) => ChangeAnalyticsAsync(s =>
    {
        var forYou = s.ForYou.Copy();
        var key = InstallPicks.Key(game.Title);
        forYou.NotForMe = [.. forYou.NotForMe.Where(n => InstallPicks.Key(n.Title) != key), game];
        return s with { ForYou = forYou };
    }, $"{game.Title} won't show here again");

    /// <summary>
    /// Game page › Status: Track anyway for a multiplayer-only game; otherwise the status the player sets themselves: Abandoned, Playing,
    /// Not started, then back to automatic. Beaten and Completed come from achievements.
    /// </summary>
    private Task StepStatusAsync(Game game)
    {
        if (_progress.GetValueOrDefault(game.Id) is not { } p) return Task.CompletedTask;
        if (p.Status == PlayStatus.NotTracked)
            return ChangeAnalyticsAsync(s => s with { TrackAnyway = [.. s.TrackAnyway.Append(game.Id).Distinct()] }, $"{p.Title} is tracked now");
        PlayStatus? next = !_settings.StatusOverrides.TryGetValue(game.Id, out var current) ? PlayStatus.Abandoned : current switch
        {
            PlayStatus.Abandoned => PlayStatus.Playing,
            PlayStatus.Playing => PlayStatus.NotStarted,
            _ => null,
        };
        return ChangeAnalyticsAsync(s =>
        {
            var map = new Dictionary<string, PlayStatus>(s.StatusOverrides);
            if (next is { } n) map[game.Id] = n; else map.Remove(game.Id);
            var track = p.MultiplayerOnly && next is null ? s.TrackAnyway.Where(x => x != game.Id).ToList() : s.TrackAnyway;
            return s with { StatusOverrides = map, TrackAnyway = track };
        }, next is { } st ? $"{p.Title}: {st.Display()}" : $"{p.Title}: status set automatically again");
    }

    // ------------------------------------------------------------------ The profile picture's menu

    /// <summary>#450: A on the picture in the sidebar: updates that wait (#355), the recap, and the profile.</summary>
    private void OpenProfileMenu()
    {
        const string updates = "updates", recap = "recap", profile = "profile";
        var rows = new List<ListWindowRow>();
        if (_notices.Unread is > 0 and var n) rows.Add(new(updates, "Updates", $"{n} waiting", "\uE72C"));
        rows.Add(new(recap, $"Expedition {DateTime.Now.Year}", "Your year in games", "\uE909"));
        rows.Add(new(profile, "Your profile", "Name and picture", "\uE77B"));
        ListWindow.Open(new ListWindowContent(_profile?.DisplayName ?? "Your profile", "Play time and progress stay on this device.", () => rows, _ => [("B", "Close"), ("A", "Open")], (action, row) =>
        {
            if (action != GameAction.A || row is null) return false;
            _services.Sounds.Play(UiSound.Open);
            ListWindow.Close();
            switch (row.Key)
            {
                case updates: OpenUpdates(); break;
                case recap: OpenRecap(); break;
                default: OpenProfileSettings(); break;
            }
            return true;
        }));
    }

    private void OpenRecap()
    {
        RefreshAnalytics();
        if (_analyticsInput is not { } input) return;
        RecapPage.Start(input);
        Open(RecapPage);
    }
}
