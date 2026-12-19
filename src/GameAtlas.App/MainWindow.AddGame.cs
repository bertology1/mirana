using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;

namespace GameAtlas.App;

/// <summary>
/// #339: games added from their program (.exe): Library › Installed › Add a game, Game options › Edit details and
/// Remove from Game Atlas, and Find it for a program that moved. Saved with the settings (and kept-lists.json).
/// </summary>
public sealed partial class MainWindow
{
    private void SetupAddGame()
    {
        Library.AddGameRequested += () =>
        {
            AddGamePage.Start(null, _settings.AddGameFolders);
            Open(AddGamePage);
        };
        AddGamePage.BackRequested += GoBack;
        AddGamePage.Confirm = (title, text, primary) => ConfirmAsync(title, text, primary);
        AddGamePage.EditText = PromptTextAsync;
        AddGamePage.Games = () => AllGames;
        AddGamePage.HasSteamGridDb = () => _services.Artwork.Client.IsAvailable;
        AddGamePage.Saved += (game, cover) => _ = SaveAddedGameAsync(game, cover);
        AddGamePage.ShowExisting += game => { GoBack(); OpenGameOptions(game); };
        GameOptions.EditAddedRequested += game => EditAddedGame(game, findProgram: false);
        GameOptions.RemoveAddedRequested += game => _ = RemoveAddedGameAsync(game);
    }

    private AddedGame? AddedFor(Game game) =>
        AddedGames.AddedIdOf(game.Id) is { } id ? _settings.AddedGames.FirstOrDefault(a => a.Id == id) : null;

    private void EditAddedGame(Game game, bool findProgram)
    {
        if (AddedFor(game) is not { } added) return;
        if (GameOptions.IsOpen) CloseGameOptions();
        AddGamePage.Start(added, _settings.AddGameFolders, findProgram);
        Open(AddGamePage);
    }

    /// <summary>"Add" or "Save": saved now (only now), then the Library picks it up; a SteamGridDB cover is picked next.</summary>
    private async Task SaveAddedGameAsync(AddedGame game, bool chooseCover)
    {
        var editing = _settings.AddedGames.Any(a => a.Id == game.Id);
        var folder = AddedGames.DirectoryOf(game.ProgramPath);
        await ChangeSettingsAsync(_settings with
        {
            AddedGames = AddedGames.Save(_settings.AddedGames, game),
            AddGameFolders = folder is null ? _settings.AddGameFolders : AddedGames.RememberFolder(_settings.AddGameFolders, folder),
        });
        CrashLog.Note("Add a game", editing ? "Edited an added game" : "Added a game");
        GoBack();
        for (var i = 0; _syncing && i < 240; i++) await Task.Delay(500);
        await SyncAsync(announce: false);
        ShowToast(editing ? $"Saved {game.Name}" : $"Added {game.Name}");
        if (chooseCover && AllGames.FirstOrDefault(g => g.Id == AddedGames.GameId(game)) is { } added)
        {
            ArtPicker.SetGame(added);
            OpenForGame(added, ArtPicker);
        }
    }

    /// <summary>Remove from Game Atlas: asks first; only the entry goes, never the program or its files.</summary>
    private async Task RemoveAddedGameAsync(Game game)
    {
        if (AddedFor(game) is not { } added) return;
        if (!await ConfirmAsync($"Remove {game.Title} from Game Atlas?", "The program and its files stay where they are.", "Remove")) return;
        if (GameOptions.IsOpen) CloseGameOptions();
        await ChangeSettingsAsync(_settings with { AddedGames = AddedGames.Remove(_settings.AddedGames, added.Id) });
        CrashLog.Note("Add a game", "Removed an added game");
        for (var i = 0; _syncing && i < 240; i++) await Task.Delay(500);
        await SyncAsync(announce: false);
        ShowToast($"Removed {game.Title} from Game Atlas");
    }
}
