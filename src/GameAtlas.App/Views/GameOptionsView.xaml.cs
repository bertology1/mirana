using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>A game's options (Y on a tile): artwork, Lossless Scaling, start.</summary>
public sealed partial class GameOptionsView : UserControl, IInputView
{
    private Game? _game;
    private bool _hasOverride;
    private string? _detailsName;

    public event Action? BackRequested;
    public event Action<Game>? LaunchRequested;
    public event Action<Game>? ArtworkRequested;
    public event Action<Game>? ResetArtworkRequested;
    public event Action<Game>? LosslessRequested;
    /// <summary>"Wrong game?": choose which RAWG entry the details come from.</summary>
    public event Action<Game>? DetailsRequested;

    public GameOptionsView()
    {
        InitializeComponent();
        Hints.SetHints(("B", "Back"), ("A", "Select"));
    }

    internal Game? Game => _game;

    private GameAtlas.Core.Details.GameDetails? _details;

    /// <summary>The full description and credits (moved here from Home's Y "More" when Y became Search).</summary>
    private OptionRow? AboutRow()
    {
        if (_details is not { } d || string.IsNullOrWhiteSpace(d.Description)) return null;
        var facts = new List<string>();
        if (d.Genres.Count > 0) facts.Add(string.Join(", ", d.Genres));
        if (d.Released is { } r) facts.Add($"Released {r}");
        if (d.Developers.Count > 0) facts.Add($"Developer: {string.Join(", ", d.Developers)}");
        if (d.Publishers.Count > 0) facts.Add($"Publisher: {string.Join(", ", d.Publishers)}");
        if (d.Metacritic is { } m) facts.Add($"Metacritic {m}");
        if (d.AveragePlaytimeHours is int h and > 0) facts.Add($"Average play time {h} h");
        return new OptionRow("about", "About this game")
        {
            Section = "About",
            Detail = string.Join("  ·  ", facts) + "\n\n" + d.Description.Trim() + "\n\nData from RAWG.io",
        };
    }

    public async void SetGame(Game game)
    {
        _game = game;
        TitleText.Text = game.Title;
        SubtitleLogo.Content = StoreIcons.Logo(game.Store, 28);
        Rebuild(resetFocus: true);
        _hasOverride = await App.Services.Artwork.HasOverrideAsync(game.Id);
        _details = (await App.Services.Details.GetCachedAsync(game.Id)) is { Found: true } d ? d : null;
        _detailsName = _details?.Name;
        if (ReferenceEquals(game, _game)) Rebuild();
    }

    /// <summary>After the library or settings changed.</summary>
    public void Refresh(Game? updated)
    {
        if (updated is not null) _game = updated;
        _ = RefreshOverrideAsync();
    }

    private async Task RefreshOverrideAsync()
    {
        if (_game is null) return;
        _hasOverride = await App.Services.Artwork.HasOverrideAsync(_game.Id);
        _details = (await App.Services.Details.GetCachedAsync(_game.Id)) is { Found: true } d ? d : null;
        _detailsName = _details?.Name;
        Rebuild();
    }

    public void OnShown() => Rebuild();

    public void OnAction(GameAction action)
    {
        if (List.HandleAction(action)) return;
        if (action is GameAction.B or GameAction.Y)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }

    private void Rebuild(bool resetFocus = false)
    {
        if (_game is not { } game) return;
        var services = App.Services;
        var rows = new List<OptionRow>
        {
            new("start", "Play") { Activate = () => LaunchRequested?.Invoke(game) },
            new("art", "Change artwork")
            {
                Section = "Artwork",
                Detail = "Pick a cover, background, logo or icon from SteamGridDB.",
                Activate = () => ArtworkRequested?.Invoke(game),
            },
            new("resetArt", "Reset artwork to default")
            {
                Section = "Artwork",
                Enabled = _hasOverride,
                Detail = _hasOverride ? "Goes back to the store's artwork." : "This game uses its default artwork.",
                Activate = () => ResetArtworkRequested?.Invoke(game),
            },
        };
        rows.Add(new OptionRow("details", "Game details")
        {
            Section = "Details",
            Detail = _detailsName is { } n ? $"Showing details for {n}. Wrong game? Choose the right one." : "Description, genres and scores from RAWG.io.",
            Activate = () => DetailsRequested?.Invoke(game),
        });
        if (AboutRow() is { } about) rows.Add(about);
        if (services.LosslessExe is not null)
        {
            var on = services.IsLosslessEnabled(game.Id);
            rows.Add(new OptionRow("ls", "Lossless Scaling")
            {
                Section = "Lossless Scaling",
                Detail = on ? "Starts with this game and applies its settings." : "Off for this game.",
                Value = on ? "On" : "Off",
                Activate = () => LosslessRequested?.Invoke(game),
            });
        }
        List.SetRows(rows, resetFocus);
    }
}
