using GameAtlas.Core.Input;
using Microsoft.UI.Dispatching;
using Windows.Gaming.Input;

namespace GameAtlas.App.Services;

/// <summary>
/// Which button labels the hints show (#19, #362): Xbox letters (also every Windows handheld and Xbox-mode pad),
/// PlayStation shapes or Switch letters. #362: the set follows the controller pressed last (the input router reports
/// each press); a controller that connects takes over until another is pressed. No polling of its own.
/// </summary>
public static class ControllerGlyphs
{
    public static PadFamily Kind { get; private set; } = PadFamily.Xbox;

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
        RawGameController.RawGameControllerAdded += (_, pad) =>
        {
            ushort vendor = 0;
            try { vendor = pad.HardwareVendorId; } catch (Exception) { }
            dispatcher.TryEnqueue(() => Use(PadLayouts.FamilyOf(vendor)));
        };
        RawGameController.RawGameControllerRemoved += (_, _) => dispatcher.TryEnqueue(Detect);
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

    /// <summary>#362: a button on this family's controller was pressed (or it was just connected): its labels from now on.</summary>
    public static void Use(PadFamily family)
    {
        if (family == Kind) return;
        Kind = family;
        Changed?.Invoke();
    }

    /// <summary>At start and when a controller goes: keep the set while a controller of its family is still there.</summary>
    private static void Detect()
    {
        var families = new List<PadFamily>();
        try
        {
            foreach (var raw in RawGameController.RawGameControllers) families.Add(PadLayouts.FamilyOf(raw.HardwareVendorId));
        }
        catch (Exception) { }
        if (families.Contains(Kind)) return;
        Use(families.Count == 1 ? families[0] : PadFamily.Xbox);
    }

    /// <summary>
    /// The text for a button on the controller in use, for sentences and pills ("A", "Cross", "L1", "ZL"). With
    /// keyboard and mouse (#293), the key's name for every button ("Enter", "Esc", "Q").
    /// </summary>
    public static string Label(string button) => Keyboard ? KeyboardGlyphs.Key(button) : PadGlyphs.Label(Kind, button);

    /// <summary>Spoken name, for screen readers.</summary>
    public static string Spoken(string button) => Keyboard ? KeyboardGlyphs.Spoken(button) : PadGlyphs.Spoken(Kind, button);
}
