using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Windows.Gaming.Input;
using VirtualKey = Windows.System.VirtualKey;

namespace GameAtlas.App.Services;

public enum GameAction { Up, Down, Left, Right, A, B, X, Y, LB, RB, Menu, View, LT, RT }

/// <summary>
/// Turns gamepad and keyboard input into <see cref="GameAction"/>s.
/// Power: the gamepad is only polled while GameAtlas is the foreground window and a controller
/// is connected, at 40 Hz. While a game is running the timer is stopped entirely.
/// </summary>
public sealed class InputRouter
{
    private const int PollMs = 25;
    private const int RepeatDelayMs = 380;
    private const int RepeatRateMs = 90;
    private const double Deadzone = 0.55;

    private static readonly (GamepadButtons Button, GameAction Action)[] ButtonMap =
    [
        (GamepadButtons.A, GameAction.A), (GamepadButtons.B, GameAction.B),
        (GamepadButtons.X, GameAction.X), (GamepadButtons.Y, GameAction.Y),
        (GamepadButtons.LeftShoulder, GameAction.LB), (GamepadButtons.RightShoulder, GameAction.RB),
        (GamepadButtons.Menu, GameAction.Menu), (GamepadButtons.View, GameAction.View),
        (GamepadButtons.DPadUp, GameAction.Up), (GamepadButtons.DPadDown, GameAction.Down),
        (GamepadButtons.DPadLeft, GameAction.Left), (GamepadButtons.DPadRight, GameAction.Right),
    ];

    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private readonly Dictionary<GameAction, long> _held = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _windowActive;

    public event Action<GameAction>? ActionRaised;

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
        static bool Key(VirtualKey k) =>
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        return Key(VirtualKey.Enter) || Key(VirtualKey.Space) || Key(VirtualKey.GamepadA);
    }

    public InputRouter(DispatcherQueue dispatcher)
    {
        Current = this;
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(PollMs);
        _timer.Tick += (_, _) => Poll();
        // Subscribing also "wakes up" Gamepad.Gamepads, which can be empty until the first event.
        Gamepad.GamepadAdded += (_, _) => _dispatcher.TryEnqueue(UpdateTimer);
        Gamepad.GamepadRemoved += (_, _) => _dispatcher.TryEnqueue(UpdateTimer);
    }

    public void SetWindowActive(bool active)
    {
        _windowActive = active;
        _held.Clear();
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        var shouldRun = _windowActive && Gamepad.Gamepads.Count > 0;
        if (shouldRun && !_timer.IsRunning) _timer.Start();
        else if (!shouldRun && _timer.IsRunning) _timer.Stop();
    }

    private void Poll()
    {
        var pressed = new HashSet<GameAction>();
        foreach (var pad in Gamepad.Gamepads)
        {
            var r = pad.GetCurrentReading();
            foreach (var (button, action) in ButtonMap)
                if ((r.Buttons & button) != 0) pressed.Add(action);
            if (r.LeftThumbstickX < -Deadzone) pressed.Add(GameAction.Left);
            if (r.LeftThumbstickX > Deadzone) pressed.Add(GameAction.Right);
            if (r.LeftThumbstickY > Deadzone) pressed.Add(GameAction.Up);
            if (r.LeftThumbstickY < -Deadzone) pressed.Add(GameAction.Down);
            if (r.LeftTrigger > 0.5) pressed.Add(GameAction.LT);
            if (r.RightTrigger > 0.5) pressed.Add(GameAction.RT);
        }

        var now = _clock.ElapsedMilliseconds;
        foreach (var action in pressed)
        {
            if (!_held.TryGetValue(action, out var next))
            {
                _held[action] = now + RepeatDelayMs;
                _pressedAt[action] = now;
                Raise(action);
            }
            else if (!IsDirection(action) && !_holdRaised.Contains(action) && _pressedAt.TryGetValue(action, out var at) && now - at >= HoldMs)
            {
                _holdRaised.Add(action);
                Held?.Invoke(action);
            }
            else if (IsDirection(action) && now >= next)
            {
                _held[action] = now + RepeatRateMs;
                Raise(action);
            }
        }
        foreach (var action in _held.Keys.Where(a => !pressed.Contains(a)).ToList())
        {
            _held.Remove(action);
            _pressedAt.Remove(action);
            _holdRaised.Remove(action);
        }
    }

    /// <summary>Keyboard fallback. Returns true when the key was handled.</summary>
    public bool HandleKey(VirtualKey key)
    {
        // XAML may also translate controller buttons into Gamepad* keys; those are already polled.
        if (key is >= VirtualKey.GamepadA and <= VirtualKey.GamepadRightThumbstickLeft) return true;
        GameAction? action = key switch
        {
            VirtualKey.Up or VirtualKey.W => GameAction.Up,
            VirtualKey.Down or VirtualKey.S => GameAction.Down,
            VirtualKey.Left or VirtualKey.A => GameAction.Left,
            VirtualKey.Right or VirtualKey.D => GameAction.Right,
            VirtualKey.Enter or VirtualKey.Space => GameAction.A,
            VirtualKey.Escape => GameAction.B,
            // ` and Backspace open the Device drawer, like View on a controller.
            VirtualKey.Back or (VirtualKey)192 => GameAction.View,
            VirtualKey.X => GameAction.X,
            VirtualKey.Y => GameAction.Y,
            VirtualKey.Q => GameAction.LB,
            VirtualKey.E => GameAction.RB,
            VirtualKey.Tab => GameAction.Menu,
            VirtualKey.PageUp => GameAction.LT,
            VirtualKey.PageDown => GameAction.RT,
            _ => null,
        };
        if (action is null) return false;
        Raise(action.Value);
        return true;
    }

    private void Raise(GameAction action) => ActionRaised?.Invoke(action);

    private static bool IsDirection(GameAction a) => a is GameAction.Up or GameAction.Down or GameAction.Left or GameAction.Right;
}
