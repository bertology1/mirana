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

    public async void SetGame(Game game)
    {
        _game = game;
        TitleText.Text = game.Title;
        SubtitleText.Text = game.Store.Display();
        Rebuild(resetFocus: true);
        _hasOverride = await App.Services.Artwork.HasOverrideAsync(game.Id);
        _detailsName = (await App.Services.Details.GetCachedAsync(game.Id)) is { Found: true } d ? d.Name : null;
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
        _detailsName = (await App.Services.Details.GetCachedAsync(_game.Id)) is { Found: true } d ? d.Name : null;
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
            new("start", "Start") { Activate = () => LaunchRequested?.Invoke(game) },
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
