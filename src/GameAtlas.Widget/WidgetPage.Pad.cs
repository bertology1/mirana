using System.Diagnostics;
using GameAtlas.Core.Input;
using Windows.Gaming.Input;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Input;

namespace GameAtlas.Widget;

/// <summary>
/// #365: PlayStation controllers in the widget. Windows turns only Xbox-class (XInput) controllers into the
/// Gamepad* key events the rows handle, so a DualSense reached nothing. While Game Bar is in front with the widget
/// showing, raw controllers Game Atlas knows (<see cref="PadLayouts"/>, shared with the app, #361) are polled at 40 Hz
/// and their presses go through the same row and page handlers as the keys. Only when focus is on one of the widget's
/// rows, so another widget never gets two inputs. A raw controller that is also a Gamepad (Steam Input, DS4Windows)
/// is skipped: Game Bar already sends its keys. Game Bar's own navigation (B, LB/RB, moving between widgets) stays
/// Game Bar's: it reads Xbox-class controllers only.
/// </summary>
public sealed partial class WidgetPage
{
    private const double PadDeadzone = 0.55;
    private const int RepeatDelayMs = 380, RepeatRateMs = 90;
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly Stopwatch _padClock = Stopwatch.StartNew();
    private readonly Dictionary<VirtualKey, long> _padHeld = [];
    private List<(RawGameController Raw, PadLayout Layout)> _rawPads = [];

    private void StartPads()
    {
        if (_padTimer.IsEnabled || _padsStarted) return;
        _padsStarted = true;
        _padTimer.Tick += (_, _) => PollPads();
        try
        {
            RawGameController.RawGameControllerAdded += (_, _) => _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, RefreshPads);
            RawGameController.RawGameControllerRemoved += (_, _) => _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, RefreshPads);
        }
        catch (Exception ex) { WidgetLog.Write($"Controllers: {ex.Message}"); }
        RefreshPads();
    }

    private bool _padsStarted;

    private void RefreshPads()
    {
        var pads = new List<(RawGameController, PadLayout)>();
        try
        {
            foreach (var raw in RawGameController.RawGameControllers)
            {
                if (Gamepad.FromGameController(raw) is not null) continue; // Game Bar already sends its keys
                if (PadLayouts.For(raw.HardwareVendorId, raw.HardwareProductId) is not { } layout) continue;
                pads.Add((raw, layout));
                WidgetLog.Write($"Controller: {PadLayouts.Describe(raw.DisplayName, raw.HardwareVendorId, raw.HardwareProductId, true)}");
            }
        }
        catch (Exception ex) { WidgetLog.Write($"Controllers: {ex.Message}"); }
        _rawPads = pads;
        UpdatePadTimer();
    }

    /// <summary>Polls only while Game Bar is in front with the widget and a PlayStation controller is there.</summary>
    private void UpdatePadTimer()
    {
        var run = _gameBarOpen && _rawPads.Count > 0;
        if (run && !_padTimer.IsEnabled) _padTimer.Start();
        else if (!run && _padTimer.IsEnabled)
        {
            _padTimer.Stop();
            ReleaseAll();
        }
    }

    private void PollPads()
    {
        var focused = FocusManager.GetFocusedElement();
        var target = _targets.FirstOrDefault(t => ReferenceEquals(t.Button, focused));
        if (target is null) { ReleaseAll(); return; } // focus is elsewhere in Game Bar: not ours

        var down = new HashSet<VirtualKey>();
        foreach (var (raw, layout) in _rawPads)
        {
            PadReading r;
            try
            {
                var buttons = new bool[raw.ButtonCount];
                var switches = new GameControllerSwitchPosition[raw.SwitchCount];
                var axes = new double[raw.AxisCount];
                raw.GetCurrentReading(buttons, switches, axes);
                r = layout.Read(buttons, switches.Select(s => (int)s).ToArray(), axes);
            }
            catch (Exception) { continue; } // unplugged mid-read
            foreach (var control in r.Pressed)
                if (Key(control) is { } k) down.Add(k);
            if (r.LeftY > PadDeadzone) down.Add(VirtualKey.GamepadDPadUp);
            if (r.LeftY < -PadDeadzone) down.Add(VirtualKey.GamepadDPadDown);
            if (r.LeftX < -PadDeadzone) down.Add(VirtualKey.GamepadDPadLeft);
            if (r.LeftX > PadDeadzone) down.Add(VirtualKey.GamepadDPadRight);
        }

        var now = _padClock.ElapsedMilliseconds;
        foreach (var key in down)
        {
            if (!_padHeld.TryGetValue(key, out var next))
            {
                _padHeld[key] = now + RepeatDelayMs;
                WidgetLog.Write($"Pad {key} on {target.Id}");
                PadKey(target, key, first: true);
            }
            else if (IsDirection(key) && now >= next)
            {
                _padHeld[key] = now + RepeatRateMs;
                PadKey(target, key, first: false);
            }
        }
        foreach (var key in _padHeld.Keys.Where(k => !down.Contains(k)).ToList())
        {
            _padHeld.Remove(key);
            RowKeyUp(target.Row, key);
        }
    }

    /// <summary>A press, as the rows and page handle the keys; A on any other row presses it, as its Click would.</summary>
    private void PadKey(Target target, VirtualKey key, bool first)
    {
        if (RowKey(target.Id, target.Row, key, first)) return;
        if (!first) return;
        if (PageKey(key)) return;
        if (key == VirtualKey.GamepadA && target.Row is not { HoldToTurnOn: true })
        {
            WidgetLog.Write($"A on {target.Id}");
            target.Press();
        }
    }

    private void ReleaseAll()
    {
        if (_padHeld.Count == 0) return;
        _padHeld.Clear();
        if (_holdKeyed) { CancelHold(); _holdKeyed = false; }
    }

    private static bool IsDirection(VirtualKey k) => IsUp(k) || IsDown(k) || IsLeft(k) || IsRight(k);

    /// <summary>The Xbox key a position stands for (Cross = A, Square = X, L2 = LT…). Circle, L1/R1 and Create: Game Bar's.</summary>
    private static VirtualKey? Key(PadControl control) => control switch
    {
        PadControl.Up => VirtualKey.GamepadDPadUp,
        PadControl.Down => VirtualKey.GamepadDPadDown,
        PadControl.Left => VirtualKey.GamepadDPadLeft,
        PadControl.Right => VirtualKey.GamepadDPadRight,
        PadControl.A => VirtualKey.GamepadA,
        PadControl.X => VirtualKey.GamepadX,
        PadControl.Y => VirtualKey.GamepadY,
        PadControl.LT => VirtualKey.GamepadLeftTrigger,
        PadControl.RT => VirtualKey.GamepadRightTrigger,
        _ => null,
    };
}
