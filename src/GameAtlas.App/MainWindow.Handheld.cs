using GameAtlas.App.Services;

namespace GameAtlas.App;

/// <summary>
/// ROG Xbox Ally (#120): the Armoury Crate button opens the Device drawer and the Library button the game drawer, once
/// Armoury Crate SE sends Ctrl+Alt+F13 / Ctrl+Alt+F14 for them. View and Menu keep working everywhere.
/// </summary>
public sealed partial class MainWindow
{
    private HandheldButtons? _handheld;

    private void InitHandheldButtons()
    {
        try
        {
            _handheld = new HandheldButtons(_hwnd);
            _handheld.Pressed += OnHandheldButton;
            _handheld.SetActive(_windowActive && !_launching);
        }
        catch (Exception ex) { CrashLog.Write("Handheld buttons", ex); }
    }

    private void OnHandheldButton(bool armouryCrate)
    {
        // The first press proves the set-up: from now on the hints show these buttons.
        if (!_settings.HandheldButtonsSetUp) _ = ChangeSettingsAsync(_settings with { HandheldButtonsSetUp = true });
        Settings.NoteHandheldButton(armouryCrate);
        HandleDrawerAction(armouryCrate ? GameAction.View : GameAction.Menu);
    }
}
