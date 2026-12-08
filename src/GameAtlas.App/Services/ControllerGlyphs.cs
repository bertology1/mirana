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
        (_, "☰" or "≡") => "Menu",
        (_, "◀▶") => "Left or right",
        _ => button,
    };
}
