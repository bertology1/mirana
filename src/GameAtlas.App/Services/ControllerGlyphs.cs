using Microsoft.UI.Dispatching;
using Windows.Gaming.Input;

namespace GameAtlas.App.Services;

public enum ControllerKind { Xbox, PlayStation }

/// <summary>
/// Which face-button labels the hint bar shows (#19): Xbox letters (also what Windows handhelds use) or PlayStation
/// shapes, from the most recently connected controller's vendor. No polling: updated when a controller connects.
/// </summary>
public static class ControllerGlyphs
{
    private const ushort SonyVendorId = 0x054C;

    public static ControllerKind Kind { get; private set; } = ControllerKind.Xbox;

    public static event Action? Changed;

    /// <summary>
    /// The ROG Xbox Ally's Armoury Crate and Library buttons are set up (#120): hints show them in place of View and
    /// Menu where those open the drawers.
    /// </summary>
    public static bool AllyButtons { get; private set; }

    public static void SetAllyButtons(bool on)
    {
        if (AllyButtons == on) return;
        AllyButtons = on;
        Changed?.Invoke();
    }

    /// <summary>The Armoury Crate and Library buttons' hint tokens.</summary>
    public const string ArmouryCrate = "AC", LibraryButton = "LIB";

    /// <summary>With the Ally's buttons set up, View (Device) and Menu (the game drawer) become those buttons.</summary>
    public static (string Button, string Label) ForDevice((string Button, string Label) hint) =>
        !AllyButtons ? hint : hint switch
        {
            ("⧉", "Device") => (ArmouryCrate, hint.Label),
            ("☰" or "≡", "Menu") => (LibraryButton, hint.Label),
            _ => hint,
        };

    public static void Start(DispatcherQueue dispatcher)
    {
        void Refresh() => dispatcher.TryEnqueue(Detect);
        RawGameController.RawGameControllerAdded += (_, _) => Refresh();
        RawGameController.RawGameControllerRemoved += (_, _) => Refresh();
        Detect();
    }

    private static void Detect()
    {
        var kind = ControllerKind.Xbox;
        try
        {
            var last = RawGameController.RawGameControllers.LastOrDefault();
            if (last?.HardwareVendorId == SonyVendorId) kind = ControllerKind.PlayStation;
        }
        catch (Exception) { }
        if (kind == Kind) return;
        Kind = kind;
        Changed?.Invoke();
    }

    /// <summary>The label for a face button ("A", "B", "X", "Y") on the current controller; other buttons unchanged.</summary>
    public static string Label(string button) => Kind == ControllerKind.PlayStation
        ? button switch { "A" => "✕", "B" => "○", "X" => "□", "Y" => "△", _ => button }
        : button;

    /// <summary>Spoken name, for screen readers.</summary>
    public static string Spoken(string button) => (Kind, button) switch
    {
        (ControllerKind.PlayStation, "A") => "Cross",
        (ControllerKind.PlayStation, "B") => "Circle",
        (ControllerKind.PlayStation, "X") => "Square",
        (ControllerKind.PlayStation, "Y") => "Triangle",
        (_, "⧉") => "View",
        (_, ArmouryCrate) => "Armoury Crate button",
        (_, LibraryButton) => "Library button",
        (_, "☰" or "≡") => "Menu",
        (_, "◀▶") => "Left or right",
        _ => button,
    };
}
