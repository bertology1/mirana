using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>What the player chose in the uninstall dialog (#267, #265).</summary>
public enum UninstallChoice { Cancel, Uninstall, CloseStoreAndUninstall, UseStoreDialog }

/// <summary>A button in the dialog. <see cref="Hold"/>: A must be held until the fill completes.</summary>
public sealed record UninstallButton(UninstallChoice Choice, string Label, bool Hold);

/// <summary>
/// #267: the uninstall dialog. Focus starts on Cancel; B cancels; the uninstall buttons need A held for
/// <see cref="HoldFor"/> (a press alone does nothing), with the fill shown by <see cref="HoldProgress"/>. When Steam is
/// open (#265), Uninstall closes it, removes the game and starts it again (Steam is left running, as reported on 0.20);
/// the store's own dialog is offered too. The store is shown by its logo,
/// so no text here names it.
/// </summary>
public sealed class UninstallConfirmModel
{
    public static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1.2);

    public string Title { get; }
    public string? FreesLine { get; }
    public string Body { get; }
    public StoreId Store { get; }
    public IReadOnlyList<UninstallButton> Buttons { get; }
    public int Focus { get; private set; }
    /// <summary>0 to 1 while A is held on an uninstall button; null otherwise.</summary>
    public double? HoldProgress { get; private set; }
    public UninstallButton Focused => Buttons[Focus];

    private UninstallConfirmModel(string title, string? frees, string body, StoreId store, IReadOnlyList<UninstallButton> buttons)
    {
        Title = title;
        FreesLine = frees;
        Body = body;
        Store = store;
        Buttons = buttons;
    }

    /// <param name="inApp">Game Atlas removes it itself (#264-#266); false hands it to the store (Epic, or a fallback).</param>
    /// <param name="storeRunning">Steam is open: Uninstall restarts it around the removal, or its own dialog (#265).</param>
    public static UninstallConfirmModel For(Game game, long? bytes, bool inApp, bool storeRunning = false)
    {
        var body = GameManage.SavesNote + (inApp ? "" : " The store finishes the uninstall.")
            + (storeRunning ? " The store restarts while the game is removed, and stays open after." : "");
        List<UninstallButton> buttons = [new(UninstallChoice.Cancel, "Cancel", false)];
        if (storeRunning)
        {
            buttons.Add(new(UninstallChoice.CloseStoreAndUninstall, "Uninstall", true));
            buttons.Add(new(UninstallChoice.UseStoreDialog, "Use the store's dialog", false));
        }
        else buttons.Add(new(UninstallChoice.Uninstall, "Uninstall", true));
        return new($"Uninstall {game.Title}?", GameManage.FreesLine(bytes), body, game.Store, buttons);
    }

    public string HintFor(UninstallButton b) => b.Hold ? (HoldProgress is null ? "Hold A to uninstall" : "Keep holding A…") : "";

    /// <summary>Left/Right move between buttons (a move cancels a hold).</summary>
    public bool Move(int delta)
    {
        var next = Math.Clamp(Focus + delta, 0, Buttons.Count - 1);
        if (next == Focus) return false;
        Focus = next;
        HoldProgress = null;
        return true;
    }

    /// <summary>A pressed: a plain button answers at once; an uninstall button starts the hold and answers nothing.</summary>
    public UninstallChoice? PressA()
    {
        if (!Focused.Hold) return Focused.Choice;
        HoldProgress = 0;
        return null;
    }

    /// <summary>Called while the hold runs: released early resets it; held long enough answers the button.</summary>
    public UninstallChoice? Tick(TimeSpan held, bool aDown)
    {
        if (HoldProgress is null) return null;
        if (!aDown)
        {
            HoldProgress = null;
            return null;
        }
        HoldProgress = Math.Clamp(held / HoldFor, 0, 1);
        if (HoldProgress < 1) return null;
        HoldProgress = null;
        return Focused.Choice;
    }

    public UninstallChoice PressB()
    {
        HoldProgress = null;
        return UninstallChoice.Cancel;
    }
}
