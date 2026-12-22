using GameAtlas.Core.Navigation;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.Core.Models;

namespace GameAtlas.App;

/// <summary>#371/#372: the Library's rail and the player's collections: saved with the settings, on the device.</summary>
public sealed partial class MainWindow
{
    private void InitCollections()
    {
        Collections.Sound += sound => _services.Sounds.Play(sound);
        Library.CreateCollectionRequested += () => _ = CreateCollectionAsync(null);
        Library.EditCollectionRequested += id => _ = EditCollectionAsync(id);
        Library.AddToCollectionRequested += id => _ = AddToCollectionAsync(id);
        GameOptions.CollectionToggled += (game, id) => _ = ToggleCollectionAsync(game, id);
        GameOptions.NewCollectionRequested += game => _ = CreateCollectionAsync(game);
        _input.MenuPressed += () => { if (Collections.IsOpen) Collections.OnMenu(); };
        Shell.CharacterReceived += (_, e) =>
        {
            if (!Collections.IsTyping) return;
            Collections.OnCharacter(e.Character);
            e.Handled = true;
        };
    }

    private GameCollection? CollectionOf(string id) => _settings.Collections.FirstOrDefault(c => c.Id == id);

    private Task SaveCollectionsAsync(GameAtlasSettings next) => ChangeSettingsAsync(next);

    /// <param name="game">Made from Game options: the game goes into it. Null: made from + in the rail.</param>
    private async Task CreateCollectionAsync(Game? game)
    {
        try
        {
            var name = await Collections.AskNameAsync("New collection", "Create", "", n => GameCollections.Problem(n, _settings.Collections));
            if (name is null) return; // B: back to + (the rail is still open), or to the tick list
            var id = GameCollections.NewId();
            await SaveCollectionsAsync(GameCollections.Create(_settings, id, name, game is null ? null : [game.Id]));
            if (game is not null) { GameOptions.Refresh(null); return; }
            Library.OpenCollection(id); // empty: Add games has the focus
        }
        catch (Exception ex) { CrashLog.Write("New collection", ex); }
    }

    private async Task EditCollectionAsync(string id)
    {
        try
        {
            var row = 0;
            while (CollectionOf(id) is { } c)
            {
                var games = GameCollections.In(c, LibraryGames).Count;
                switch (await Collections.EditAsync(c.Name, games, row))
                {
                    case CollectionChoice.Rename:
                        row = 0;
                        if (await Collections.AskNameAsync("Rename collection", "Save", c.Name, n => GameCollections.Problem(n, _settings.Collections, id)) is { } name)
                            await SaveCollectionsAsync(GameCollections.Rename(_settings, id, name));
                        break;
                    case CollectionChoice.Games:
                        row = 1;
                        await PickGamesAsync(id);
                        break;
                    case CollectionChoice.Delete:
                        var above = Library.KeyAbove(id);
                        await SaveCollectionsAsync(GameCollections.Delete(_settings, id));
                        Library.FocusRail(above);
                        ShowToast($"{c.Name} deleted. Your games are still in the Library.");
                        return;
                    default: return;
                }
            }
        }
        catch (Exception ex) { CrashLog.Write("Edit collection", ex); }
    }

    private async Task AddToCollectionAsync(string id)
    {
        try
        {
            await PickGamesAsync(id);
            Library.OpenCollection(id); // its first game, or Add games again
        }
        catch (Exception ex) { CrashLog.Write("Add games", ex); }
    }

    private Task PickGamesAsync(string id) => CollectionOf(id) is not { } c ? Task.CompletedTask
        : Collections.PickAsync(c.Name, LibraryGames, c.Games, gameId => _ = SaveTickAsync(id, gameId));

    private async Task SaveTickAsync(string id, string gameId)
    {
        try { await SaveCollectionsAsync(GameCollections.Toggle(_settings, id, gameId)); }
        catch (Exception ex) { CrashLog.Write("Collection", ex); }
    }

    /// <summary>Game options › Add to collection. A null id is Favourites, the same one as Y and the heart.</summary>
    private async Task ToggleCollectionAsync(Game game, string? id)
    {
        try
        {
            if (id is null) await ToggleFavouriteAsync(game);
            else await SaveCollectionsAsync(GameCollections.Toggle(_settings, id, game.Id));
            GameOptions.Refresh(null);
        }
        catch (Exception ex) { CrashLog.Write("Add to collection", ex); }
    }

    private IReadOnlyList<Game> LibraryGames => AppsCatalog.Games(AllGames, _settings.KindOverrides);

    /// <summary>The chips' Not played, In progress and Beaten: the same progress as For You.</summary>
    private void RefreshLibraryStatuses(AnalyticsInput input) =>
        Library.SetStatuses(AnalyticsCalculator.AllProgress(input).GroupBy(p => p.GameId).ToDictionary(g => g.Key, g => g.First().Status));
}
