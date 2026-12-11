using GameAtlas.Core.Input;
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

    /// <summary>Raised when the labels change: another controller, or the other glyph set (#293).</summary>
    public static event Action? Changed;

    /// <summary>#293: raised (after <see cref="Changed"/>) only when the set switches, for the hint bar's cross-fade.</summary>
    public static event Action<InputMode>? ModeChanged;

    /// <summary>#293: the glyph set in use: the controller's, or keyboard and mouse.</summary>
    public static InputModeTracker Tracker { get; private set; } = new(InputMode.Controller);

    public static InputMode Mode => Tracker.Mode;
    public static bool Keyboard => Tracker.Mode == InputMode.KeyboardMouse;

    /// <param name="pinController">--demo-store: the controller's glyphs, though the screenshots are driven by keys.</param>
    public static void Start(DispatcherQueue dispatcher, bool pinController = false)
    {
        void Refresh() => dispatcher.TryEnqueue(Detect);
        RawGameController.RawGameControllerAdded += (_, _) => Refresh();
        RawGameController.RawGameControllerRemoved += (_, _) => Refresh();
        bool connected;
        try { connected = Gamepad.Gamepads.Count > 0 || RawGameController.RawGameControllers.Count > 0; }
        catch (Exception) { connected = true; }
        Tracker = new InputModeTracker(pinController ? InputMode.Controller : InputModeTracker.AtStart(connected)) { Pinned = pinController };
        Tracker.Changed += mode =>
        {
            Changed?.Invoke();
            ModeChanged?.Invoke(mode);
        };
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

    /// <summary>
    /// The label for a face button ("A", "B", "X", "Y") on the current controller; other buttons unchanged. With
    /// keyboard and mouse (#293), the key's name for every button ("Enter", "Esc", "Q").
    /// </summary>
    public static string Label(string button) => Keyboard ? KeyboardGlyphs.Key(button) : Kind == ControllerKind.PlayStation
        ? button switch { "A" => "✕", "B" => "○", "X" => "□", "Y" => "△", _ => button }
        : button;

    /// <summary>Spoken name, for screen readers.</summary>
    public static string Spoken(string button) => Keyboard ? KeyboardGlyphs.Spoken(button) : (Kind, button) switch
    {
        (ControllerKind.PlayStation, "A") => "Cross",
        (ControllerKind.PlayStation, "B") => "Circle",
        (ControllerKind.PlayStation, "X") => "Square",
        (ControllerKind.PlayStation, "Y") => "Triangle",
        (_, "⧉") => "View",
        (_, "◀▶") => "Left or right",
        _ => button,
    };
}
