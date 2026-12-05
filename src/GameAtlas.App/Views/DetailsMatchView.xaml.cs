using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Art;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>"Wrong game?": pick the right RAWG entry for a game. The choice is saved per game.</summary>
public sealed partial class DetailsMatchView : UserControl, IInputView
{
    private Game? _game;
    private GameDetails? _current;
    private IReadOnlyList<RawgGame> _results = [];
    private bool _loading;
    private int _request;

    public event Action? BackRequested;
    public event Action<string>? Toast;

    public DetailsMatchView()
    {
        InitializeComponent();
        Hints.SetHints(("B", "Back"), ("A", "This is the game"));
    }

    public void SetGame(Game game)
    {
        _game = game;
        TitleText.Text = "Game details";
        _results = [];
        _ = LoadAsync(game);
    }

    public void OnShown() => Rebuild(resetFocus: true);

    public void OnAction(GameAction action)
    {
        if (List.HandleAction(action)) return;
        if (action is GameAction.B or GameAction.Menu)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }

    private async Task LoadAsync(Game game)
    {
        var request = ++_request;
        _loading = true;
        Rebuild(resetFocus: true);
        var details = App.Services.Details;
        _current = await details.GetCachedAsync(game.Id);
        IReadOnlyList<RawgGame> results = details.Client.IsAvailable ? await details.SearchAsync(GameDetailsService.CleanTitle(game.Title)) : [];
        if (request != _request) return;
        _results = results;
        _loading = false;
        Rebuild(resetFocus: true);
    }

    private IEnumerable<OptionRow> BuildRows()
    {
        if (_game is not { } game) yield break;
        var client = App.Services.Details.Client;
        StatusText.Text = game.Title;
        yield return new OptionRow("current", _current is { Found: true } c ? c.Name : "No match")
        {
            Section = "Shown now",
            Detail = _current is { Found: true } d
                ? string.Join(" · ", new[] { d.ReleaseYear?.ToString(), string.Join(", ", d.Genres.Take(2)) }.Where(s => !string.IsNullOrEmpty(s)))
                : "RAWG.io had no game with this title.",
        };
        if (!client.IsAvailable)
        {
            yield return new OptionRow("nokey", ServiceMessages.Title(SgdbStatus.NoKey, "RAWG"))
            { Section = "Choose the right game", Detail = ServiceMessages.Fix(SgdbStatus.NoKey, "RAWG") };
            yield break;
        }
        if (_loading)
        {
            yield return new OptionRow("loading", "Searching RAWG.io…") { Section = "Choose the right game" };
            yield break;
        }
        if (_results.Count == 0)
        {
            yield return new OptionRow("none", client.LastStatus == SgdbStatus.Ok ? "No other games found" : ServiceMessages.Title(client.LastStatus, "RAWG"))
            {
                Section = "Choose the right game",
                Detail = client.LastStatus == SgdbStatus.Ok ? null : ServiceMessages.Fix(client.LastStatus, "RAWG"),
            };
            yield break;
        }
        foreach (var r in _results.Take(20))
        {
            var chosen = _current is { Found: true } cur && cur.RawgId == r.Id;
            yield return new OptionRow($"r{r.Id}", r.Name)
            {
                Section = "Choose the right game",
                Detail = string.Join(" · ", new[] { r.Released?[..Math.Min(4, r.Released.Length)], r.OnPc ? "PC" : "Not on PC", r.Metacritic is { } m ? $"Metacritic {m}" : null }
                    .Where(s => !string.IsNullOrEmpty(s))),
                Value = chosen ? "Shown now" : null,
                Activate = chosen ? null : () => _ = ChooseAsync(game, r),
            };
        }
        yield return new OptionRow("attribution", "Data from RAWG.io") { Section = "About" };
    }

    private async Task ChooseAsync(Game game, RawgGame choice)
    {
        var details = await App.Services.Details.ChooseAsync(game.Id, choice.Id);
        if (details is null) { Toast?.Invoke("Couldn't get that game's details. Try again later."); return; }
        _current = details;
        Toast?.Invoke($"{game.Title} now shows details for {choice.Name}");
        Rebuild();
    }

    private void Rebuild(bool resetFocus = false) => List.SetRows(BuildRows(), resetFocus);
}
