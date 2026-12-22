namespace GameAtlas.Core.Input;

/// <summary>#293: which glyph set the hints show: the controller's, or keyboard and mouse together (one set).</summary>
public enum InputMode { Controller, KeyboardMouse }

/// <summary>The mouse button that also does an action: left click for A, right-click for X (Game options).</summary>
public enum MouseButton { None, Left, Right }

/// <summary>
/// #292/#293: the keyboard and mouse names for each controller button, as the hints show them. A Enter, B Esc,
/// X F, Y Ctrl+F, LB/RB Q/E, LT/RT Z/C, View the backquote key. Mouse buttons only where the action has one.
/// </summary>
public static class KeyboardGlyphs
{
    /// <summary>The keycap's text for a controller button ("A" → "Enter"); anything else unchanged.</summary>
    public static string Key(string button) => button switch
    {
        "A" => "Enter",
        "B" => "Esc",
        "X" => "F",
        "Y" => "Ctrl+F",
        "LB" => "Q",
        "RB" => "E",
        "LT" => "Z",
        "RT" => "C",
        "⧉" => "`",
        "☰" => "Enter", // #372: only the collection name keyboard uses it (Create)
        "◀▶" => "← →",
        "◀" => "←",
        _ => button,
    };

    public static MouseButton Mouse(string button) => button switch
    {
        "A" => MouseButton.Left,
        "X" => MouseButton.Right,
        _ => MouseButton.None,
    };

    /// <summary>What a screen reader says for the key ("Play, Enter").</summary>
    public static string Spoken(string button) => Key(button) switch
    {
        "Esc" => "Escape",
        "Ctrl+F" => "Control F",
        "`" => "Backquote",
        "← →" => "Left or right arrow",
        var key => key,
    } + Mouse(button) switch
    {
        MouseButton.Left => " or left click",
        MouseButton.Right => " or right-click",
        _ => "",
    };
}

/// <summary>
/// #293: follows the input actually in use. Any key, a click, the wheel or the mouse moving more than 6 px picks
/// keyboard and mouse; any controller button or a stick past the dead zone picks the controller. Stick drift inside
/// the dead zone and mouse jitter under 6 px never switch, and touch keeps the last set.
/// </summary>
public sealed class InputModeTracker(InputMode start)
{
    public const double MouseThreshold = 6;

    private (double X, double Y)? _anchor;

    public InputMode Mode { get; private set; } = start;

    /// <summary>Keeps the current set whatever input arrives (store screenshots, driven by keys, show the controller's).</summary>
    public bool Pinned { get; set; }

    /// <summary>Raised when the set changes.</summary>
    public event Action<InputMode>? Changed;

    /// <summary>At start: the controller set if a controller is connected, otherwise keyboard and mouse.</summary>
    public static InputMode AtStart(bool controllerConnected) => controllerConnected ? InputMode.Controller : InputMode.KeyboardMouse;

    public void Key() => Set(InputMode.KeyboardMouse);
    public void Click() => Set(InputMode.KeyboardMouse);
    public void Wheel() => Set(InputMode.KeyboardMouse);
    public void Button() => Set(InputMode.Controller);

    /// <summary>A stick reading: switches only past the dead zone (either axis).</summary>
    public void Stick(double x, double y, double deadzone)
    {
        if (Math.Abs(x) > deadzone || Math.Abs(y) > deadzone) Set(InputMode.Controller);
    }

    /// <summary>
    /// The mouse pointer at a position. True when it moved more than 6 px from where it last counted (the cursor
    /// shows); jitter under that is ignored. The first position seen only sets the starting point.
    /// </summary>
    public bool MouseAt(double x, double y)
    {
        if (_anchor is not { } a) { _anchor = (x, y); return false; }
        var dx = x - a.X;
        var dy = y - a.Y;
        if (dx * dx + dy * dy <= MouseThreshold * MouseThreshold) return false;
        _anchor = (x, y);
        Set(InputMode.KeyboardMouse);
        return true;
    }

    private void Set(InputMode mode)
    {
        if (mode == Mode || Pinned) return;
        Mode = mode;
        Changed?.Invoke(mode);
    }
}
