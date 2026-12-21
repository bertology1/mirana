namespace GameAtlas.Core.Input;

/// <summary>#361/#362: whose buttons a controller has. Every Windows handheld and Xbox-mode pad is Xbox.</summary>
public enum PadFamily { Xbox, PlayStation, Switch }

/// <summary>A control by its position on an Xbox pad: A is always the bottom face button, so it always confirms.</summary>
public enum PadControl { Up, Down, Left, Right, A, B, X, Y, LB, RB, LT, RT, View, Menu }

/// <summary>One poll of a controller read through its layout. Stick Y is +1 fully up.</summary>
public sealed record PadReading(IReadOnlySet<PadControl> Pressed, double LeftX, double LeftY, double RightX, double RightY)
{
    public static readonly PadReading None = new(new HashSet<PadControl>(), 0, 0, 0, 0);

    /// <summary>Any button or the d-pad (sticks are judged against the dead zone by the caller).</summary>
    public bool AnyButton => Pressed.Count > 0;
}

/// <summary>
/// #361: how a controller that Windows lists only as a raw game controller (not as an Xbox-class Gamepad) reports
/// its buttons, switches and axes. Indices are HID order, as Windows.Gaming.Input's RawGameController gives them:
/// buttons 0.., the d-pad as switch 0, axes 0..1 with 0.5 at rest and 0 at the top.
/// </summary>
public sealed record PadLayout(string Name, PadFamily Family, IReadOnlyDictionary<PadControl, int> Buttons, int DPadSwitch,
    int LeftX, int LeftY, int RightX, int RightY)
{
    /// <summary>The d-pad's eight positions as Windows numbers them (GameControllerSwitchPosition): 0 is centre.</summary>
    public static IEnumerable<PadControl> Hat(int position) => position switch
    {
        1 => [PadControl.Up],
        2 => [PadControl.Up, PadControl.Right],
        3 => [PadControl.Right],
        4 => [PadControl.Down, PadControl.Right],
        5 => [PadControl.Down],
        6 => [PadControl.Down, PadControl.Left],
        7 => [PadControl.Left],
        8 => [PadControl.Up, PadControl.Left],
        _ => [],
    };

    /// <summary>A raw axis (0..1, 0.5 at rest) as -1..+1; <paramref name="flip"/> for Y, where 0 is the top. Missing: 0.</summary>
    public static double Axis(IReadOnlyList<double> axes, int index, bool flip = false)
    {
        if (index < 0 || index >= axes.Count) return 0;
        var v = Math.Clamp(axes[index] * 2 - 1, -1, 1);
        return flip ? -v : v;
    }

    /// <summary>
    /// The reading through this layout. Triggers count by their digital button (pressed a little way), so an axis in
    /// an unexpected slot never reads as a held trigger.
    /// </summary>
    public PadReading Read(IReadOnlyList<bool> buttons, IReadOnlyList<int> switches, IReadOnlyList<double> axes)
    {
        var pressed = new HashSet<PadControl>();
        foreach (var (control, index) in Buttons)
            if (index >= 0 && index < buttons.Count && buttons[index]) pressed.Add(control);
        if (DPadSwitch >= 0 && DPadSwitch < switches.Count)
            foreach (var d in Hat(switches[DPadSwitch])) pressed.Add(d);
        return new PadReading(pressed, Axis(axes, LeftX), Axis(axes, LeftY, flip: true), Axis(axes, RightX), Axis(axes, RightY, flip: true));
    }
}

/// <summary>#361: the controllers Game Atlas knows by vendor and product, and the family of any vendor.</summary>
public static class PadLayouts
{
    public const ushort Sony = 0x054C;
    public const ushort Nintendo = 0x057E;

    /// <summary>DualShock 4 (both models and the wireless adapter), DualSense and DualSense Edge.</summary>
    public static readonly IReadOnlySet<ushort> SonyPads = new HashSet<ushort> { 0x05C4, 0x09CC, 0x0BA0, 0x0CE6, 0x0DF2 };

    /// <summary>
    /// Sony's HID order, the same for DualShock 4 and DualSense over USB and Bluetooth: Square, Cross, Circle,
    /// Triangle, L1, R1, L2, R2, Create/Share, Options, L3, R3, PS, touchpad; axes X, Y, Z, Rx, Ry, Rz = left X, left Y,
    /// right X, L2, R2, right Y. Mapped by position: Cross confirms (A), Circle goes back (B).
    /// </summary>
    public static readonly PadLayout PlayStation = new("PlayStation controller", PadFamily.PlayStation, new Dictionary<PadControl, int>
    {
        [PadControl.X] = 0, [PadControl.A] = 1, [PadControl.B] = 2, [PadControl.Y] = 3,
        [PadControl.LB] = 4, [PadControl.RB] = 5, [PadControl.LT] = 6, [PadControl.RT] = 7,
        [PadControl.View] = 8, [PadControl.Menu] = 9,
    }, DPadSwitch: 0, LeftX: 0, LeftY: 1, RightX: 2, RightY: 5);

    /// <summary>
    /// The Switch Pro Controller's HID order: B, A, Y, X, L, R, ZL, ZR, Minus, Plus, ...; axes left X, left Y, right X,
    /// right Y. By position, so the bottom button (Switch's B) confirms and the right one (Switch's A) goes back.
    /// </summary>
    public static readonly PadLayout SwitchPro = new("Switch Pro Controller", PadFamily.Switch, new Dictionary<PadControl, int>
    {
        [PadControl.A] = 0, [PadControl.B] = 1, [PadControl.X] = 2, [PadControl.Y] = 3,
        [PadControl.LB] = 4, [PadControl.RB] = 5, [PadControl.LT] = 6, [PadControl.RT] = 7,
        [PadControl.View] = 8, [PadControl.Menu] = 9,
    }, DPadSwitch: 0, LeftX: 0, LeftY: 1, RightX: 2, RightY: 3);

    public static PadFamily FamilyOf(ushort vendor) => vendor switch
    {
        Sony => PadFamily.PlayStation,
        Nintendo => PadFamily.Switch,
        _ => PadFamily.Xbox,
    };

    /// <summary>The layout for a raw controller, or null when it isn't one Game Atlas knows (it is then only logged).</summary>
    public static PadLayout? For(ushort vendor, ushort product) => vendor switch
    {
        Sony when SonyPads.Contains(product) => PlayStation,
        Nintendo when product == SwitchProProduct => SwitchPro,
        _ => null,
    };

    /// <summary>Switch Pro Controller.</summary>
    public const ushort SwitchProProduct = 0x2009;

    /// <summary>What the log and Settings › Controller say about a pad: "DualSense (PlayStation)" or the IDs when unknown.</summary>
    public static string Describe(string? name, ushort vendor, ushort product, bool supported)
    {
        var shown = string.IsNullOrWhiteSpace(name) ? "Controller" : name.Trim();
        return supported ? $"{shown} ({FamilyName(FamilyOf(vendor))})"
            : $"{shown} (vendor {vendor:X4}, product {product:X4}): not supported yet";
    }

    public static string FamilyName(PadFamily family) => family switch
    {
        PadFamily.PlayStation => "PlayStation",
        PadFamily.Switch => "Nintendo Switch",
        _ => "Xbox",
    };
}

/// <summary>
/// #362: the label and spoken name of each button in each family, by the Xbox name the screens use ("A", "LB", "⧉").
/// Positions stay the same: the bottom face button is "A" in code and reads ✕ (PlayStation) or B (Switch).
/// </summary>
public static class PadGlyphs
{
    public static bool IsFace(string button) => button is "A" or "B" or "X" or "Y";

    /// <summary>The text on the glyph. PlayStation face buttons are drawn as shapes, so their label is the shape's name.</summary>
    public static string Label(PadFamily family, string button) => (family, button) switch
    {
        (PadFamily.PlayStation, "A") => "Cross",
        (PadFamily.PlayStation, "B") => "Circle",
        (PadFamily.PlayStation, "X") => "Square",
        (PadFamily.PlayStation, "Y") => "Triangle",
        (PadFamily.PlayStation, "LB") => "L1",
        (PadFamily.PlayStation, "RB") => "R1",
        (PadFamily.PlayStation, "LT") => "L2",
        (PadFamily.PlayStation, "RT") => "R2",
        (PadFamily.PlayStation, "⧉") => "Create",
        (PadFamily.PlayStation, "☰") => "Options",
        (PadFamily.Switch, "A") => "B",
        (PadFamily.Switch, "B") => "A",
        (PadFamily.Switch, "X") => "Y",
        (PadFamily.Switch, "Y") => "X",
        (PadFamily.Switch, "LB") => "L",
        (PadFamily.Switch, "RB") => "R",
        (PadFamily.Switch, "LT") => "ZL",
        (PadFamily.Switch, "RT") => "ZR",
        (PadFamily.Switch, "⧉") => "−",
        (PadFamily.Switch, "☰") => "+",
        _ => button,
    };

    /// <summary>What a screen reader says for the button.</summary>
    public static string Spoken(PadFamily family, string button) => (family, button) switch
    {
        (PadFamily.Switch, "⧉") => "Minus",
        (PadFamily.Switch, "☰") => "Plus",
        (PadFamily.Xbox, "⧉") => "View",
        (PadFamily.Xbox, "☰") => "Menu",
        (_, "◀▶") => "Left or right",
        _ => Label(family, button),
    };
}
