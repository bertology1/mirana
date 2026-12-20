using GameAtlas.App.Services;
using GameAtlas.Core.Handheld;
using GameAtlas.Core.Models;

namespace GameAtlas.App;

/// <summary>
/// #344/#345: For You › Your handheld › Clean up &amp; get ready to play, and Close before games: when a game starts,
/// the apps picked there that are running are listed, and closed only if the user says so.
/// </summary>
public sealed partial class MainWindow
{
    private void SetupCleanup()
    {
        Analytics.CleanupRequested += () =>
        {
            CleanupPage.Start();
            Open(CleanupPage);
        };
        CleanupPage.BackRequested += GoBack;
        CleanupPage.Toast += t => ShowToast(t);
        CleanupPage.Settings = () => _settings;
        CleanupPage.SettingsChange += change => _ = ChangeCleanupSettingsAsync(change);
    }

    private async Task ChangeCleanupSettingsAsync(Func<GameAtlasSettings, GameAtlasSettings> change)
    {
        await ChangeSettingsAsync(change(_settings));
        CleanupPage.Refresh();
    }

    /// <summary>Before a game starts: the picked apps that are running, closed only after OK.</summary>
    private async Task AskCloseBeforeGameAsync(Game game)
    {
        if (!_settings.CloseBeforeGames || _settings.CloseBeforeGamesApps.Count == 0) return;
        try
        {
            var picked = _settings.CloseBeforeGamesApps;
            var running = await Task.Run(() => ReadyReader.Background());
            var toClose = ReadyToPlay.ToClose(running, picked);
            if (toClose.Count == 0) return;
            var names = string.Join(", ", toClose.Select(a => a.Name));
            if (!await ConfirmAsync("Close apps before playing?",
                    $"{names} {(toClose.Count == 1 ? "is" : "are")} running. Close {(toClose.Count == 1 ? "it" : "them")} before {game.Title} starts? "
                    + "Each app is asked to close the way its own close button does, so it can ask you to save first.",
                    "Close", "Keep open"))
                return;
            var asked = await Task.Run(() => ReadyReader.Close(toClose.Select(a => a.ProcessName)));
            CrashLog.Note("Close before games", $"Asked {asked} window(s) of {toClose.Count} app(s) to close");
        }
        catch (Exception ex) { CrashLog.Write("Close before games", ex); }
    }
}
