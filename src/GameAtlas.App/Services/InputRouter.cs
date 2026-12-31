using System.Diagnostics;
using GameAtlas.Core.Input;
using Microsoft.UI.Dispatching;
using Windows.Gaming.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace GameAtlas.App.Services;

public enum GameAction { Up, Down, Left, Right, A, B, X, Y, LB, RB, View, LT, RT } // ☰ is MenuPressed

/// <summary>
/// Turns gamepad and keyboard input into <see cref="GameAction"/>s.
/// Power: controllers are only polled while GameAtlas is the foreground window and a controller
/// is connected, at 40 Hz. While a game is running the timer is stopped entirely.
/// #361: Xbox-class pads come from Gamepad; PlayStation (and Switch Pro) controllers, which Windows lists only as raw
/// game controllers, are read through their <see cref="PadLayout"/>. A raw controller that is also a Gamepad (Steam
/// Input, DS4Windows, 8BitDo in Xbox mode) is read once, as the Gamepad.
/// </summary>
public sealed class InputRouter
{
    private const int PollMs = 25;
    private const int RepeatDelayMs = 380;
    private const int RepeatRateMs = 90;
    private const double Deadzone = 0.55;

    private static readonly (GamepadButtons Button, PadControl Control)[] ButtonMap =
    [
        (GamepadButtons.A, PadControl.A), (GamepadButtons.B, PadControl.B),
        (GamepadButtons.X, PadControl.X), (GamepadButtons.Y, PadControl.Y),
        (GamepadButtons.LeftShoulder, PadControl.LB), (GamepadButtons.RightShoulder, PadControl.RB),
        (GamepadButtons.View, PadControl.View), (GamepadButtons.Menu, PadControl.Menu),
        (GamepadButtons.DPadUp, PadControl.Up), (GamepadButtons.DPadDown, PadControl.Down),
        (GamepadButtons.DPadLeft, PadControl.Left), (GamepadButtons.DPadRight, PadControl.Right),
    ];

    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private readonly Dictionary<GameAction, long> _held = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _windowActive;

    public event Action<GameAction>? ActionRaised;

    /// <summary>
    /// #371: true while <see cref="ActionRaised"/> runs for a direction that's being held (a controller's or a key's
    /// repeat), so a held press can stop at an edge where a new one goes further.
    /// </summary>
    public static bool IsRepeat { get; private set; }

    /// <summary>#448: ☰ (Options, Plus) or M pressed: the game menu on the focused game; in the collection name keyboard it creates.</summary>
    public event Action? MenuPressed;
    private bool _menuDown;

    /// <summary>
    /// #367: while the in-game drawer (or its message) is in front every press goes to it and nothing else, and the
    /// controllers are polled although the Game Atlas window isn't in front. Null gives input back.
    /// </summary>
    public void SetCapture(Action<GameAction>? to)
    {
        if (to is null && _capture is null) return;
        _capture = to;
        _held.Clear();
        _pressedAt.Clear();
        _holdRaised.Clear();
        // What's still down from the game (View and Menu at least) only counts once it's been let go.
        _ignoreUntil = _clock.ElapsedMilliseconds + 250;
        UpdateTimer();
    }

    private Action<GameAction>? _capture;
    private long _ignoreUntil;

    /// <summary>#292: Ctrl+, opens Settings (in the sidebar).</summary>
    public event Action? SettingsRequested;

    /// <summary>#292: Page Up (-1) and Page Down (+1) scroll the page.</summary>
    public event Action<int>? ScrollRequested;

    /// <summary>#358: the right stick's up/down past the dead zone, every poll (about 40 a second): +1 is fully up.</summary>
    public event Action<double>? RightStick;

    /// <summary>A button (not a direction) held for 600 ms, raised once per press: Hold View opens a toast (#110).</summary>
    public event Action<GameAction>? Held;
    private const int HoldMs = 600;
    private readonly Dictionary<GameAction, long> _pressedAt = [];
    private readonly HashSet<GameAction> _holdRaised = [];

    /// <summary>The app's router, for views that need to know whether a button is still held (#128's hold-A).</summary>
    public static InputRouter? Current { get; private set; }

    /// <summary>True while the button (or its keyboard key: Enter or Space for A) is held down.</summary>
    public bool IsDown(GameAction action)
    {
        if (_held.ContainsKey(action)) return true;
        if (action != GameAction.A) return false;
        if (_onScreen?.Invoke() == true) return true;
        static bool Key(VirtualKey k) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        return Key(VirtualKey.Enter) || Key(VirtualKey.Space) || Key(VirtualKey.GamepadA);
    }

    // ----- Prompts pressed on the screen (#472) -----

    private Func<bool>? _onScreen;

    /// <summary>A prompt was tapped or clicked: the same as its button.</summary>
    public void Tap(string button)
    {
        if (button == "☰") { if (_capture is null) MenuPressed?.Invoke(); return; }
        GameAction? action = button switch
        {
            "◀" => GameAction.Left, "▶" or "◀▶" => GameAction.Right, "⧉" => GameAction.View,
            _ => Enum.TryParse<GameAction>(button, out var named) ? named : null,
        };
        if (action is { } a) Raise(a);
    }

    /// <summary>A prompt that asks to hold A is pressed; <see cref="LetGo"/> ends it.</summary>
    public void HoldOnScreen(bool mouse)
    {
        _onScreen = mouse
            ? () => Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.LeftButton).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)
            : () => true;
        Raise(GameAction.A);
    }

    public void LetGo() => _onScreen = null;

    public InputRouter(DispatcherQueue dispatcher)
    {
        Current = this;
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(PollMs);
        _timer.Tick += (_, _) => Poll();
        // Subscribing also "wakes up" Gamepad.Gamepads, which can be empty until the first event.
        Gamepad.GamepadAdded += (_, _) => _dispatcher.TryEnqueue(Refresh);
        Gamepad.GamepadRemoved += (_, _) => _dispatcher.TryEnqueue(Refresh);
        RawGameController.RawGameControllerAdded += (_, _) => _dispatcher.TryEnqueue(Refresh);
        RawGameController.RawGameControllerRemoved += (_, _) => _dispatcher.TryEnqueue(Refresh);
        Refresh();
    }

    /// <summary>A connected controller: an Xbox-class Gamepad, or a raw one with the layout it's read through.</summary>
    private sealed record Pad(Gamepad? Gamepad, RawGameController? Raw, PadLayout? Layout, PadFamily Family, string Name);

    private List<Pad> _pads = [];
    private readonly HashSet<string> _logged = [];

    /// <summary>#361: the controllers there now, for Settings › Controller ("DualSense Wireless Controller (PlayStation)").</summary>
    public IReadOnlyList<string> Connected => _pads.Select(p => p.Name).ToList();

    /// <summary>Raised when a controller connects or goes (hot-plug: no restart).</summary>
    public event Action? ControllersChanged;

    private void Refresh()
    {
        var pads = new List<Pad>();
        try
        {
            foreach (var pad in Gamepad.Gamepads)
            {
                RawGameController? raw = null;
                try { raw = RawGameController.FromGameController(pad); } catch (Exception) { }
                var vendor = raw?.HardwareVendorId ?? 0;
                var name = PadLayouts.Describe(raw?.DisplayName, vendor, raw?.HardwareProductId ?? 0, supported: true);
                pads.Add(new Pad(pad, null, null, PadLayouts.FamilyOf(vendor), name));
            }
            foreach (var raw in RawGameController.RawGameControllers)
            {
                if (Gamepad.FromGameController(raw) is not null) continue; // already read as a Gamepad: never twice
                var layout = PadLayouts.For(raw.HardwareVendorId, raw.HardwareProductId);
                var name = PadLayouts.Describe(raw.DisplayName, raw.HardwareVendorId, raw.HardwareProductId, layout is not null);
                // #361: an unknown pad shows nothing broken; its IDs go to the local log so it can be added.
                if (_logged.Add($"{raw.HardwareVendorId:X4}:{raw.HardwareProductId}:{layout is not null}"))
                    CrashLog.Note("Controller", $"{name}; {raw.ButtonCount} buttons, {raw.SwitchCount} switches, {raw.AxisCount} axes");
                pads.Add(new Pad(null, raw, layout, layout?.Family ?? PadFamily.Xbox, name));
            }
        }
        catch (Exception ex) { CrashLog.Write("Controllers", ex); }
        _pads = pads;
        _held.Clear();
        UpdateTimer();
        ControllersChanged?.Invoke();
    }

    public void SetWindowActive(bool active)
    {
        _windowActive = active;
        _held.Clear();
        _menuDown = active; // still held from View + Menu in a game: it counts only once it has been let go
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        var shouldRun = (_windowActive || _capture is not null) && _pads.Count > 0;
        if (shouldRun && !_timer.IsRunning) _timer.Start();
        else if (!shouldRun && _timer.IsRunning) _timer.Stop();
    }

    private void Poll()
    {
        var pressed = new HashSet<GameAction>();
        var menu = false;
        foreach (var pad in _pads)
        {
            if (Read(pad) is not { } r) continue;
            foreach (var control in r.Pressed)
                if (control != PadControl.Menu) pressed.Add(Map(control)); // ☰ has its own event
                else menu = true;
            if (r.LeftX < -Deadzone) pressed.Add(GameAction.Left);
            if (r.LeftX > Deadzone) pressed.Add(GameAction.Right);
            if (r.LeftY > Deadzone) pressed.Add(GameAction.Up);
            if (r.LeftY < -Deadzone) pressed.Add(GameAction.Down);
            var moved = Math.Abs(r.LeftX) > Deadzone || Math.Abs(r.LeftY) > Deadzone || Math.Abs(r.RightX) > Deadzone || Math.Abs(r.RightY) > Deadzone;
            // #293: the controller's glyphs on any button or a stick past the dead zone (drift inside it never switches).
            if (r.AnyButton)
            {
                ControllerGlyphs.Tracker.Button();
                PointerCursor.KeyOrButton();
            }
            // #362: the labels follow the controller pressed last.
            if (r.AnyButton || moved) ControllerGlyphs.Use(pad.Family);
            if (Math.Abs(r.RightY) > Deadzone && _capture is null) RightStick?.Invoke(r.RightY);
            var stickBefore = ControllerGlyphs.Mode;
            ControllerGlyphs.Tracker.Stick(r.LeftX, r.LeftY, Deadzone);
            ControllerGlyphs.Tracker.Stick(r.RightX, r.RightY, Deadzone);
            if (stickBefore != ControllerGlyphs.Mode) PointerCursor.KeyOrButton();
        }

        if (menu && !_menuDown && _capture is null && _clock.ElapsedMilliseconds >= _ignoreUntil) MenuPressed?.Invoke();
        _menuDown = menu;

        var now = _clock.ElapsedMilliseconds;
        foreach (var action in pressed)
        {
            if (!_held.TryGetValue(action, out var next))
            {
                if (now < _ignoreUntil)
                {
                    _held[action] = long.MaxValue;
                    _holdRaised.Add(action);
                    continue;
                }
                _held[action] = now + RepeatDelayMs;
                _pressedAt[action] = now;
                Raise(action);
            }
            else if (!IsDirection(action) && !_holdRaised.Contains(action) && _pressedAt.TryGetValue(action, out var at) && now - at >= HoldMs)
            {
                _holdRaised.Add(action);
                if (_capture is null) Held?.Invoke(action);
            }
            else if (IsDirection(action) && now >= next)
            {
                _held[action] = now + RepeatRateMs;
                Raise(action, repeat: true);
            }
        }
        foreach (var action in _held.Keys.Where(a => !pressed.Contains(a)).ToList())
        {
            _held.Remove(action);
            _pressedAt.Remove(action);
            _holdRaised.Remove(action);
        }
    }

    /// <summary>
    /// #292: the keyboard. Arrows or WASD move; Enter or Space = A; Esc or Backspace = B; F = X (the game page); M = ☰ (the game menu);
    /// Ctrl+F or / = Y (Search); Q/E = LB/RB; Z/C = LT/RT; the backquote key = View; Ctrl+, = Settings; Page Up and
    /// Page Down scroll. The X and Y letter keys and Tab do nothing. Returns true when the key was handled.
    /// </summary>
    /// <param name="repeat">The key is being held down and repeats.</param>
    public bool HandleKey(VirtualKey key, bool repeat = false)
    {
        // XAML may also translate controller buttons into Gamepad* keys; those are already polled.
        if (key is >= VirtualKey.GamepadA and <= VirtualKey.GamepadRightThumbstickLeft) return true;
        NoteKey(key);
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (_capture is not null && (ctrl || Action(key) is null)) return false;
        if (ctrl)
        {
            if (key == VirtualKey.F) { Raise(GameAction.Y); return true; }
            if (key == (VirtualKey)188) { SettingsRequested?.Invoke(); return true; } // ,
            return false;
        }
        if (key is VirtualKey.PageUp or VirtualKey.PageDown) { ScrollRequested?.Invoke(key == VirtualKey.PageUp ? -1 : 1); return true; }
        if (key is VirtualKey.M or VirtualKey.Application && _capture is null) { if (!repeat) MenuPressed?.Invoke(); return true; }
        if (Action(key) is not { } action) return false;
        Raise(action, repeat);
        return true;
    }

    /// <summary>#293: any key (not a controller's) picks the keyboard and mouse glyphs and hides the cursor.</summary>
    public static void NoteKey(VirtualKey key)
    {
        if (key is >= VirtualKey.GamepadA and <= VirtualKey.GamepadRightThumbstickLeft) return;
        ControllerGlyphs.Tracker.Key();
        PointerCursor.KeyOrButton();
    }

    /// <summary>The action a key does without Ctrl (#292), or null.</summary>
    public static GameAction? Action(VirtualKey key) => key switch
    {
        VirtualKey.Up or VirtualKey.W => GameAction.Up,
        VirtualKey.Down or VirtualKey.S => GameAction.Down,
        VirtualKey.Left or VirtualKey.A => GameAction.Left,
        VirtualKey.Right or VirtualKey.D => GameAction.Right,
        VirtualKey.Enter or VirtualKey.Space => GameAction.A,
        VirtualKey.Escape or VirtualKey.Back => GameAction.B,
        VirtualKey.F => GameAction.X,
        (VirtualKey)191 => GameAction.Y, // /
        VirtualKey.Q => GameAction.LB,
        VirtualKey.E => GameAction.RB,
        VirtualKey.Z => GameAction.LT,
        VirtualKey.C => GameAction.RT,
        (VirtualKey)192 => GameAction.View, // `
        _ => null,
    };

    /// <summary>One controller's reading, as positions on an Xbox pad; null for a pad Game Atlas can't read.</summary>
    private PadReading? Read(Pad pad)
    {
        try
        {
            if (pad.Gamepad is { } g)
            {
                var r = g.GetCurrentReading();
                var down = new HashSet<PadControl>();
                foreach (var (button, control) in ButtonMap)
                    if ((r.Buttons & button) != 0) down.Add(control);
                if (r.LeftTrigger > 0.5) down.Add(PadControl.LT);
                if (r.RightTrigger > 0.5) down.Add(PadControl.RT);
                return new PadReading(down, r.LeftThumbstickX, r.LeftThumbstickY, r.RightThumbstickX, r.RightThumbstickY);
            }
            if (pad.Raw is not { } raw || pad.Layout is not { } layout) return null;
            var buttons = new bool[raw.ButtonCount];
            var switches = new GameControllerSwitchPosition[raw.SwitchCount];
            var axes = new double[raw.AxisCount];
            raw.GetCurrentReading(buttons, switches, axes);
            return layout.Read(buttons, switches.Select(s => (int)s).ToArray(), axes);
        }
        catch (Exception) { return null; } // unplugged mid-read: gone at the next Refresh
    }

    private static GameAction Map(PadControl control) => control switch
    {
        PadControl.Up => GameAction.Up,
        PadControl.Down => GameAction.Down,
        PadControl.Left => GameAction.Left,
        PadControl.Right => GameAction.Right,
        PadControl.A => GameAction.A,
        PadControl.B => GameAction.B,
        PadControl.X => GameAction.X,
        PadControl.Y => GameAction.Y,
        PadControl.LB => GameAction.LB,
        PadControl.RB => GameAction.RB,
        PadControl.LT => GameAction.LT,
        PadControl.RT => GameAction.RT,
        _ => GameAction.View,
    };

    private void Raise(GameAction action, bool repeat = false)
    {
        IsRepeat = repeat;
        try { if (_capture is { } capture) capture(action); else ActionRaised?.Invoke(action); }
        finally { IsRepeat = false; }
    }

    private static bool IsDirection(GameAction a) => a is GameAction.Up or GameAction.Down or GameAction.Left or GameAction.Right;
}
