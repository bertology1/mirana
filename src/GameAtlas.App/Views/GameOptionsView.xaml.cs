using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.App.Views;

/// <summary>
/// The game page (#62, #448): X on a tile in Home or the Library opens this right-hand drawer over the screen, with Play
/// focused first. #279: Play, then three groups (Game improvements, Library, Manage); Favourite and artwork are icon
/// buttons on the art (▲ from Play), and Y toggles Favourite anywhere. B closes it and focus goes back to the same
/// tile; nothing else takes input while it's open.
/// </summary>
public sealed partial class GameOptionsView : UserControl, IInputView
{
    private Game? _game;
    private bool _hasOverride;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(230) };

    public event Action? BackRequested;
    public event Action<Game>? LaunchRequested;
    public event Action<Game>? ResetArtworkRequested;
    /// <summary>#332: Description: the player's own words for the game, or (X) the found ones again.</summary>
    public event Action<Game>? DescriptionRequested;
    public event Action<Game>? FoundDescriptionRequested;
    /// <summary>#358: About this game: the whole description, genre · year · developer, and its source.</summary>
    public event Action<Game>? AboutRequested;
    /// <summary>Game Tuning (#97): frame rate by power limit and the profile to use.</summary>
    public event Action<Game>? TuningRequested;
    public event Action<Game>? FavouriteToggled;
    public event Action<Game>? HideRequested;
    /// <summary>#372: Add to collection: a tick changed; a null id is Favourites.</summary>
    public event Action<Game, string?>? CollectionToggled;
    /// <summary>#372: Add to collection › New collection, with this game in it.</summary>
    public event Action<Game>? NewCollectionRequested;
    /// <summary>Move this to the Apps tab (#73): for a program a store lists as a game.</summary>
    public event Action<Game>? MoveToAppsRequested;
    /// <summary>#343: Launch directly, for a Steam non-Steam shortcut.</summary>
    public event Action<Game>? LaunchDirectlyToggled;
    /// <summary>Now playing (#112): back to the running game.</summary>
    public event Action<Game>? ResumeRequested;
    /// <summary>Now playing (#112): close the running game.</summary>
    public event Action<Game>? CloseGameRequested;
    /// <summary>#238: Manage › Uninstall and Check for updates, handed to the game's store.</summary>
    public event Action<Game>? UninstallRequested;
    public event Action<Game>? StoreUpdatesRequested;
    /// <summary>#310: Update now: Game Atlas starts the update with the store in the background.</summary>
    public event Action<Game>? UpdateRequested;
    /// <summary>#310: the update being started (spinner), or why it didn't start ("Steam didn't start the update").</summary>
    public Func<Game, (bool Starting, string? Problem)>? UpdateStateOf { get; set; }
    /// <summary>#308: Choose disc, for a game with several discs.</summary>
    public event Action<Game>? ChooseDiscRequested;
    /// <summary>#339: Edit details and Remove from Game Atlas, for a game added from its program.</summary>
    public event Action<Game>? EditAddedRequested;
    public event Action<Game>? RemoveAddedRequested;
    /// <summary>#450: Status: the next one the player can set.</summary>
    public event Action<Game>? StatusRequested;
    /// <summary>#81, #450: a picture of the progress in this game.</summary>
    public event Action<Game>? ShareRequested;
    internal Func<Game, GameAtlas.Core.Analytics.GameProgress?>? ProgressOf { get; set; }
    /// <summary>#238: the size of an installed game's folder, once measured (null until then).</summary>
    public Func<Game, long?>? InstallSizeOf { get; set; }

    /// <summary>The game still running when you came back mid-game, and how long it's been running.</summary>
    public (string GameId, TimeSpan Played)? NowPlaying { get; set; }

    public GameOptionsView()
    {
        InitializeComponent();
        List.UseCompactLayout(); // plain full-width rows (#75)
        Visibility = Visibility.Collapsed;
        Hints.SetHints(MainHints);
        Panel.TranslationTransition = new Vector3Transition { Duration = Motion.Drawer };
        Panel.OpacityTransition = new ScalarTransition { Duration = Motion.Drawer };
        Scrim.OpacityTransition = new ScalarTransition { Duration = Motion.Drawer };
        _hide.Tick += (_, _) => { _hide.Stop(); if (!IsOpen) Visibility = Visibility.Collapsed; };
        SizeChanged += (_, e) =>
        {
            // #118: a third of the screen, 640 px at 1080p, like the X Game options drawer.
            Panel.Width = Math.Round(Math.Clamp(e.NewSize.Width / 3, 420, 640));
        };
        HeaderHost.Children.Add(_art);
        SetupHeaderIcons(); // #279
    }

    /// <summary>#279: the drawer's prompts, with ▲ for the icons on the art and Y for Favourite.</summary>
    private static readonly (string, string)[] MainHints = [("▲", "Art & favourite"), ("Y", "Favourite"), ("B", "Close"), ("A", "Select")];

    internal Game? Game => _game;

    public bool IsOpen { get; private set; }

    /// <summary>Slides in 32 px and fades in over 200 ms; with Reduce motion it only fades.</summary>
    public void Open(Game game)
    {
        SetGame(game);
        _hide.Stop();
        // Reduce motion: no slide, but the fade stays (it isn't motion).
        if (Panel.TranslationTransition is { } t) t.Duration = Motion.Allowed ? Motion.Drawer : TimeSpan.FromMilliseconds(1);
        if (!IsOpen)
        {
            Panel.Translation = new Vector3(Motion.Allowed ? 32 : 0, 0, 0);
            Panel.Opacity = 0;
            Scrim.Opacity = 0;
        }
        IsOpen = true;
        Visibility = Visibility.Visible;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsOpen) return;
            Panel.Translation = Vector3.Zero;
            Panel.Opacity = 1;
            Scrim.Opacity = 1;
        });
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _iconFocus = null;
        if (_page != Page.Main)
        {
            _page = Page.Main;
            Hints.SetHints(MainHints);
        }
        Panel.Translation = new Vector3(Motion.Allowed ? 32 : 0, 0, 0);
        Panel.Opacity = 0;
        Scrim.Opacity = 0;
        _hide.Start();
    }

    private void Scrim_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        App.Services.Sounds.Play(UiSound.Back);
        BackRequested?.Invoke();
    }

    private async void SetGame(Game game)
    {
        var fresh = !ReferenceEquals(game, _game) && game.Id != _game?.Id;
        if (fresh && _page != Page.Main) _page = Page.Main;
        _game = game;
        ShowHeader(game);
        Rebuild(resetFocus: fresh || !IsOpen);
        _hasOverride = await App.Services.Artwork.HasOverrideAsync(game.Id);
        if (ReferenceEquals(game, _game)) Rebuild();
    }

    /// <summary>After the library or settings changed.</summary>
    public void Refresh(Game? updated)
    {
        if (updated is not null) { _game = updated; ShowHeader(updated); }
        _ = RefreshOverrideAsync();
    }

    private async Task RefreshOverrideAsync()
    {
        if (_game is null) return;
        _hasOverride = await App.Services.Artwork.HasOverrideAsync(_game.Id);
        Rebuild();
    }

    public void OnShown() => Rebuild();

    public void OnAction(GameAction action)
    {
        if (HandleIconAction(action)) return; // #279: the icons on the art
        if (action == GameAction.Y && _game is { } g)
        {
            // #279: Y toggles Favourite from anywhere in the drawer (a toast says which way).
            if (_page == Page.Main)
            {
                App.Services.Sounds.Play(UiSound.Confirm);
                FavouriteToggled?.Invoke(g);
                return;
            }
        }
        if (List.HandleAction(action)) return;
        if (action == GameAction.B && BackFromPage()) return;
        if (_page != Page.Main) return; // X does nothing in a sub-page; B went back above
        if (action is GameAction.B or GameAction.X)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }

    private readonly GameArtHeader _art = new(Windows.UI.Color.FromArgb(0xFF, 0x14, 0x17, 0x1E));

    /// <summary>
    /// #118: the game's art header, shared with the X Game options drawer: hero, else Steam's header capsule, else the
    /// poster blurred, else the title on colour; logo or title; store logo with hours played and when last played.
    /// </summary>
    private void ShowHeader(Game game)
    {
        var parts = new List<string>();
        if (GameArtHeader.Played(game) is { } played) parts.Add(played);
        if (game.LastPlayed is { } when) parts.Add(HomeView.LastPlayedText(when));
        if (GameAtlas.Core.Navigation.GameMenu.State(GameTile.WithLiveProgress(game)) is { } state) parts.Add(state); // #464
        var nowPlaying = NowPlaying is { } now && now.GameId == game.Id;
        _art.SetOverline(_page != Page.Main ? Overline() : nowPlaying ? "Now playing" : "Game page", submenu: _page != Page.Main);
        _art.SetMeta(string.Join(" · ", parts));
        _art.Show(game);
    }

    private void Rebuild(bool resetFocus = false)
    {
        if (_game is not { } game) return;
        var services = App.Services;
        var settings = services.CurrentSettings;
        var favourite = settings.Favourites.Contains(game.Id);
        var hidden = settings.HiddenFromHome.Contains(game.Id);
        if (_page != Page.Main) HideHeaderIcons(); // #279: the icons are for the main list only
        if (_page == Page.Collections) { List.SetRows(CollectionRows(game, settings), resetFocus); return; } // #372
        var nowPlaying = NowPlaying is { } now && now.GameId == game.Id;
        var rows = new List<OptionRow>();
        if (nowPlaying)
        {
            // Now playing (#112): Resume and Close first, then Game improvements so they can change mid-game (#279).
            var played = NowPlaying!.Value.Played;
            var playedText = played.TotalHours >= 1 ? $"{(int)played.TotalHours} h {played.Minutes} m" : $"{Math.Max(1, played.Minutes)} m";
            rows.Add(new("resume", "Resume game") { Primary = true, Glyph = "\uE768", Detail = $"Now playing · {playedText}", Activate = () => ResumeRequested?.Invoke(game) });
            rows.Add(new("closeGame", "Quit game") { Glyph = "\uE711", Detail = "Asks the game to close. Also closes its program.", Activate = () => CloseGameRequested?.Invoke(game) });
            rows.AddRange(Improvements(game));
            HideHeaderIcons();
            List.SetRows(rows, resetFocus);
            return;
        }
        BuildHeaderIcons(game, favourite);
        if (!game.IsInstalled)
        {
            // Not installed: Install, then Library (About, Description, Move to Apps). Nothing to improve or manage yet.
            rows.Add(new("start", "Install") { Primary = true, Glyph = "\uE896", Detail = "The store installs it", Activate = () => LaunchRequested?.Invoke(game) });
            rows.Add(AddToCollection(game, settings));
            rows.AddRange(Progress(game));
            rows.AddRange([AboutGame(game), Description(game)]);
            rows.Add(MoveToApps(game));
            List.SetRows(rows, resetFocus);
            return;
        }
        rows.Add(new("start", "Play")
        {
            Primary = true, Glyph = "\uE768",
            Detail = PlayDetail(game, settings),
            Activate = () => LaunchRequested?.Invoke(game),
        });
        if (UpdateRow(game) is { } update) rows.Add(update); // #310: right under Play; Play keeps the focus
        if (game.Other is { HasSeveralDiscs: true } several)
            rows.Add(new("chooseDisc", "Choose disc")
            {
                Glyph = "\uE958", Opens = true,
                Detail = $"{several.Discs.Count} discs · A on the tile plays the last one used",
                Activate = () => ChooseDiscRequested?.Invoke(game),
            });
        rows.AddRange(Improvements(game));
        rows.Add(AddToCollection(game, settings)); // #372
        rows.AddRange(Progress(game)); // #450
        rows.Add(new("hide", "Hide from Home")
        {
            Section = "Library", Glyph = hidden ? "\uE7B3" : "\uED1A", Value = hidden ? "On" : "Off",
            Detail = hidden ? "Still in the Library" : null,
            Activate = () => HideRequested?.Invoke(game), Adjust = _ => HideRequested?.Invoke(game),
        });
        if (game.Shortcut is { } shortcut)
        {
            // #343: added to Steam as a non-Steam game: Steam starts it (its Steam Input layout and overlay), or the program
            // itself. Nothing to update or uninstall here: it's kept in Steam.
            var direct = settings.ShortcutsLaunchDirectly.Contains(game.Id);
            if (shortcut.Aumid is null)
                rows.Add(new OptionRow("launchDirect", "Launch directly")
                {
                    Section = "Library", Glyph = "\uE7FC", Value = direct ? "On" : "Off",
                    Detail = direct ? "Starts the program itself, without Steam Input or the Steam overlay" : "Off: Steam starts it, with your Steam Input layout and overlay",
                    Activate = () => LaunchDirectlyToggled?.Invoke(game), Adjust = _ => LaunchDirectlyToggled?.Invoke(game),
                });
            rows.AddRange([AboutGame(game), Description(game)]);
            rows.Add(MoveToApps(game));
            List.SetRows(rows, resetFocus);
            return;
        }
        if (game.Other is { IsAdded: true })
        {
            // #339: added by the user: Edit details, Move to Apps, Remove (the entry only).
            rows.Add(new OptionRow("editAdded", "Edit details")
            {
                Section = "Library", Glyph = "\uE70F", Opens = true,
                Detail = "Name, program, start in and launch options",
                Activate = () => EditAddedRequested?.Invoke(game),
            });
            rows.AddRange([AboutGame(game), Description(game)]);
            rows.Add(MoveToApps(game));
            rows.Add(new OptionRow("removeAdded", "Remove from Game Atlas")
            {
                Section = "Manage", Glyph = "\uE74D",
                Detail = "Takes it out of Game Atlas. The program and its files stay where they are.",
                Activate = () => RemoveAddedRequested?.Invoke(game),
            });
            List.SetRows(rows, resetFocus);
            return;
        }
        if (game.Other is not null)
        {
            // #307: no store to update or uninstall through; the game files stay the user's own.
            rows.AddRange([AboutGame(game), Description(game)]);
            List.SetRows(rows, resetFocus);
            return;
        }
        rows.Add(MoveToApps(game));
        rows.AddRange([AboutGame(game), Description(game)]);
        // #238: the store uninstalls when Game Atlas can't; the store is shown by its logo. #310: Check for updates is
        // gone: Update now (under Play) shows when an update is waiting.
        rows.Add(new OptionRow("uninstall", "Uninstall")
        {
            Section = "Manage", Store = game.Store, Detail = GameManage.RowDetail(game, InstallSizeOf?.Invoke(game)),
            Activate = () => UninstallRequested?.Invoke(game),
        });
        List.SetRows(rows, resetFocus);
    }

    private static readonly Windows.UI.Color UpdateYellow = Windows.UI.Color.FromArgb(255, 0xE8, 0xB9, 0x31);

    /// <summary>
    /// #310: Update now, only while an update is waiting. Steam games update in the background (no Steam window); a
    /// store that can't reads "Updates in [logo]" and opens its downloads page only when A is pressed.
    /// </summary>
    private OptionRow? UpdateRow(Game game)
    {
        if (game.Install != InstallState.UpdateAvailable || game.Other is not null) return null;
        if (!GameManage.UpdatesInBackground(game))
            return new OptionRow("update", "Updates in")
            {
                Glyph = "\uE895", GlyphColor = UpdateYellow, TrailingStore = game.Store,
                Detail = "Opens its downloads", Activate = () => StoreUpdatesRequested?.Invoke(game),
            };
        var (starting, problem) = UpdateStateOf?.Invoke(game) ?? (false, null);
        return new OptionRow("update", "Update now")
        {
            Glyph = problem is null ? "\uE895" : "\uE7BA", GlyphColor = problem is null ? UpdateYellow : Windows.UI.Color.FromArgb(255, 0xC9, 0x8A, 0x1B),
            Detail = starting ? "Starting the update…" : problem is { } p ? $"{p} · Ⓐ Try again" : GameManage.UpdateRowDetail(game),
            Busy = starting,
            Enabled = !starting,
            Activate = () => UpdateRequested?.Invoke(game),
        };
    }

    /// <summary>The Play row's second line; for Other platforms the program, the disc A plays, or what's missing (#307, #308).</summary>
    private static string PlayDetail(Game game, GameAtlasSettings settings)
    {
        var played = game.LastPlayed is { } when ? HomeView.LastPlayedText(when) : "Not played yet";
        if (GameManage.PlayUpdateLine(game) is { } update) return update; // #310
        if (game.Shortcut is { ProgramMissing: true }) return "Program not found"; // #343
        if (game.Shortcut is not null) return $"Added in Steam · {played}"; // #343
        if (game.Other is not { } o) return played;
        if (o.ProgramMissing) return "Program not found";
        if (o.IsAdded) return $"Added by you · {played}"; // #339
        if (o.FileMissing) return "Game files not found";
        var disc = o.HasSeveralDiscs
            ? " · " + GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.DiscLabel(GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.DiscToPlay(game, settings.LastDisc))
            : "";
        return $"{GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.OpensWith(o)}{disc} · {played}";
    }

    /// <summary>#279: Game improvements: Tuning (#97) and Auto SR.</summary>
    private IEnumerable<OptionRow> Improvements(Game game)
    {
        yield return new OptionRow("tuning", "Tuning")
        {
            Section = "Game improvements", Glyph = "\uEC4A", Opens = true, Detail = "Find the sweet spot: power limit and frame cap",
            Activate = () => TuningRequested?.Invoke(game),
        };
        // #337: Windows' Auto SR, set per game in Windows' Graphics settings (no app can change it); only where supported.
        if (GameAtlas.Core.Ai.AutoSr.Supported(App.Services.Device.Value.HandheldName))
            yield return new OptionRow("autoSr", GameAtlas.Core.Ai.AutoSr.Title)
            {
                Section = "Game improvements", Glyph = "\uE8A7", Opens = true, Detail = GameAtlas.Core.Ai.AutoSr.Detail,
                Activate = () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri(GameAtlas.Core.Ai.AutoSr.SettingsUri)),
            };
    }

    /// <summary>#450: the game's status with what it comes from (was For You › Your games, #77), and Share.</summary>
    private IEnumerable<OptionRow> Progress(Game game)
    {
        if (ProgressOf?.Invoke(game) is not { } p) yield break;
        yield return new OptionRow("status", "Status")
        {
            Section = "Library", Glyph = "\uE7C1", Value = p.Status.Display(), Detail = GameAtlas.Core.Analytics.ProgressText.For(p),
            Activate = () => { App.Services.Sounds.Play(UiSound.Confirm); StatusRequested?.Invoke(game); },
        };
        if (p.Minutes > 0 || p.AchievementsUnlocked > 0)
            yield return new OptionRow("share", "Share your progress")
            {
                Section = "Library", Glyph = "\uE72D", Opens = true, Detail = "A picture to save or send. Nothing is posted for you.",
                Activate = () => ShareRequested?.Invoke(game),
            };
    }

    /// <summary>#372: opens the tick list; says which collections the game is in.</summary>
    private OptionRow AddToCollection(Game game, GameAtlasSettings settings) => new("collections", "Add to collection")
    {
        Section = "Library", Glyph = "\uE8F4", Opens = true,
        Detail = GameAtlas.Core.Library.GameCollections.Names(settings, game.Id) is { } names ? $"In {names}" : "Not in a collection yet",
        Activate = () => ShowPage(Page.Collections, resetFocus: true),
    };

    /// <summary>#372: Favourites, the player's collections and New collection. Each tick is saved at once.</summary>
    private List<OptionRow> CollectionRows(Game game, GameAtlasSettings settings)
    {
        OptionRow Tick(string key, string name, bool on, string? id) => new(key, name)
        {
            Glyph = on ? "\uE73E" : "\uEA3A", GlyphColor = on ? Accent.Line : null, Value = on ? "Added" : null,
            Activate = () => { App.Services.Sounds.Play(UiSound.Confirm); CollectionToggled?.Invoke(game, id); },
        };
        var rows = new List<OptionRow> { Tick("collection:favourites", "Favourites", settings.Favourites.Contains(game.Id), null) };
        rows.AddRange(settings.Collections.Select(c => Tick("collection:" + c.Id, c.Name, c.Games.Contains(game.Id), c.Id)));
        rows.Add(new("newCollection", "New collection") { Glyph = "\uE710", Activate = () => NewCollectionRequested?.Invoke(game) });
        return rows;
    }

    private OptionRow MoveToApps(Game game) => new("toApps", "Move to Apps")
    {
        Section = "Library", Glyph = "\uE71D", Detail = "For programs that aren't games", Activate = () => MoveToAppsRequested?.Invoke(game),
    };

    private OptionRow AboutGame(Game game) => new("about", "About this game")
    {
        Section = "Library", Glyph = "\uE946", Opens = true,
        Detail = App.Services.Synopses.Details(game).Facts is { Length: > 0 } facts ? facts : "Description, genre, release year and developer",
        Activate = () => AboutRequested?.Invoke(game),
    };

    private OptionRow Description(Game game)
    {
        var own = App.Services.Synopses.Own(game);
        return new("description", "Description")
        {
            Section = "Library", Glyph = "\uE70F", Opens = true,
            Detail = string.IsNullOrWhiteSpace(own) ? "Write your own for Home" : own, Activate = () => DescriptionRequested?.Invoke(game),
            Secondary = string.IsNullOrWhiteSpace(own) ? null : () => FoundDescriptionRequested?.Invoke(game),
            SecondaryHint = "Use the found one",
        };
    }
}
