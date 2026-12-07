using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// Game options (#62): X on a tile in Home or the Library opens this right-hand drawer over the screen, with Play
/// focused first. Change artwork, Reset artwork, Favourite, Lossless Scaling, Wrong game?, About this game and Hide
/// from Home. B closes it and focus goes back to the same tile; nothing else takes input while it's open.
/// </summary>
public sealed partial class GameOptionsView : UserControl, IInputView
{
    private Game? _game;
    private bool _hasOverride;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(230) };

    public event Action? BackRequested;
    public event Action<Game>? LaunchRequested;
    public event Action<Game>? ArtworkRequested;
    public event Action<Game>? ResetArtworkRequested;
    /// <summary>A on Lossless Scaling: its settings for this game.</summary>
    public event Action<Game>? LosslessRequested;
    /// <summary>◀▶ on Lossless Scaling: on or off for this game.</summary>
    public event Action<Game>? LosslessToggled;
    /// <summary>"Wrong game?": choose which entry the title, details and art come from.</summary>
    public event Action<Game>? DetailsRequested;
    /// <summary>About this game: its own page with the facts and the description.</summary>
    public event Action<Game>? AboutRequested;
    /// <summary>Game Tuning (#97): frame rate by power limit and the profile to use.</summary>
    public event Action<Game>? TuningRequested;
    public event Action<Game>? FavouriteToggled;
    public event Action<Game>? HideRequested;
    /// <summary>Move this to the Apps tab (#73): for a program a store lists as a game.</summary>
    public event Action<Game>? MoveToAppsRequested;
    /// <summary>Now playing (#112): back to the running game.</summary>
    public event Action<Game>? ResumeRequested;
    /// <summary>Now playing (#112): turn Lossless Scaling on or off in the running game, then go back to it.</summary>
    public event Action<Game>? LiveLosslessToggled;
    /// <summary>Now playing (#112): close the running game.</summary>
    public event Action<Game>? CloseGameRequested;

    /// <summary>The game still running when you came back mid-game, how long it's been running, and whether LS is scaling it.</summary>
    public (string GameId, TimeSpan Played, bool LsOn)? NowPlaying { get; set; }

    public GameOptionsView()
    {
        InitializeComponent();
        List.UseCompactLayout(); // plain full-width rows, like the Device drawer (#75)
        Visibility = Visibility.Collapsed;
        Hints.SetHints(("◀▶", "Change"), ("B", "Close"), ("A", "Select"));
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
    }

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
        if (List.HandleAction(action)) return;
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
        if (!game.IsInstalled) parts.Add("Not installed");
        var nowPlaying = NowPlaying is { } now && now.GameId == game.Id;
        _art.SetOverline(nowPlaying ? "Now playing" : "Game options", submenu: false);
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
        if (NowPlaying is { } now && now.GameId == game.Id)
        {
            // Now playing (#112): the running game's own rows first.
            var played = now.Played.TotalHours >= 1 ? $"{(int)now.Played.TotalHours} h {now.Played.Minutes} m" : $"{Math.Max(1, now.Played.Minutes)} m";
            var live = new List<OptionRow>
            {
                new("resume", "Resume game") { Glyph = "\uE768", Detail = $"Now playing · {played}", Activate = () => ResumeRequested?.Invoke(game) },
                new("lsLive", "Lossless Scaling")
                {
                    Glyph = "\uE740", Value = now.LsOn ? "On" : "Off", Detail = (now.LsOn ? "On" : "Off") + " · applies instantly",
                    Activate = () => LiveLosslessToggled?.Invoke(game), Adjust = _ => LiveLosslessToggled?.Invoke(game),
                },
                new("lsSettings", "Lossless Scaling settings")
                {
                    Glyph = "\uE713", Opens = true, Detail = "Changes apply the next time you play", Activate = () => LosslessRequested?.Invoke(game),
                },
                new("closeGame", "Close game") { Glyph = "\uE711", Detail = "Unsaved progress may be lost", Activate = () => CloseGameRequested?.Invoke(game) },
            };
            List.SetRows(live, resetFocus);
            return;
        }
        var rows = new List<OptionRow>
        {
            new("start", game.IsInstalled ? "Play" : "Install") { Glyph = game.IsInstalled ? "" : "", Activate = () => LaunchRequested?.Invoke(game) },
            new("art", "Change artwork")
            {
                Glyph = "", Opens = true, Detail = "Cover, poster, background, logo or icon",
                Activate = () => ArtworkRequested?.Invoke(game),
            },
            new("resetArt", "Reset artwork")
            {
                Glyph = "",
                Detail = _hasOverride ? "Back to the store artwork" : "Already the store artwork",
                Activate = () => ResetArtworkRequested?.Invoke(game),
            },
            new("favourite", "Favourite")
            {
                Glyph = favourite ? "" : "", Detail = "Pin to the start of Home", Value = favourite ? "On" : "Off",
                Activate = () => FavouriteToggled?.Invoke(game), Adjust = _ => FavouriteToggled?.Invoke(game),
            },
        };
        if (services.LosslessExe is not null)
        {
            var on = services.IsLosslessEnabled(game.Id);
            rows.Add(new OptionRow("ls", "Lossless Scaling")
            {
                Glyph = "", Value = on ? "On" : "Off",
                Activate = () => LosslessRequested?.Invoke(game), Adjust = _ => LosslessToggled?.Invoke(game),
            });
        }
        rows.Add(new OptionRow("details", "Wrong game?")
        {
            Glyph = "", Opens = true, Detail = "Fix the title, details and art", Activate = () => DetailsRequested?.Invoke(game),
        });
        rows.Add(new OptionRow("about", "About this game")
        {
            Glyph = "", Opens = true, Detail = "Genres, release, developer, description", Activate = () => AboutRequested?.Invoke(game),
        });
        rows.Add(new OptionRow("tuning", "Tuning")
        {
            Glyph = "\uEC4A", Opens = true, Detail = "Find the sweet spot: power limit and frame cap", Activate = () => TuningRequested?.Invoke(game),
        });
        rows.Add(new OptionRow("hide", hidden ? "Show on Home" : "Hide from Home")
        {
            Glyph = hidden ? "" : "", Detail = hidden ? null : game.IsInstalled ? null : "Only installed games are on Home",
            Activate = () => HideRequested?.Invoke(game),
        });
        rows.Add(new OptionRow("toApps", "Move to Apps")
        {
            Glyph = "\uE71D", Detail = "For programs that aren't games", Activate = () => MoveToAppsRequested?.Invoke(game),
        });
        List.SetRows(rows, resetFocus);
    }
}
