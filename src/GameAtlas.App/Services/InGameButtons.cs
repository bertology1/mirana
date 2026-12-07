using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace GameAtlas.App.Services;

/// <summary>
/// Watches for one button combination (Hold View+RB by default) while a game is in front (#112). Uses XInput, which
/// keeps reporting while Game Atlas is in the background, and only reads the buttons of the combination, every 50 ms:
/// nothing else is acted on, so the game keeps every button. Stopped whenever Game Atlas is in front or no game runs.
/// </summary>
public sealed class InGameButtons
{
    private const int PollMs = 50, HoldMs = 500;

    private static readonly Dictionary<string, ushort> Masks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["View"] = 0x0020, ["Menu"] = 0x0010, ["LB"] = 0x0100, ["RB"] = 0x0200,
        ["A"] = 0x1000, ["B"] = 0x2000, ["X"] = 0x4000, ["Y"] = 0x8000,
    };

    private readonly DispatcherQueueTimer _timer;
    private ushort _combo;
    private long _downSince = -1;
    private bool _raised;
    private int _slot = -1;
    private long _slotCheckedAt = -10_000;

    /// <summary>The combination was held for half a second (raised once per hold).</summary>
    public event Action? Held;

    public InGameButtons(DispatcherQueue dispatcher)
    {
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(PollMs);
        _timer.Tick += (_, _) => Poll();
    }

    /// <summary>"View+RB" and the like; empty or unknown turns watching off.</summary>
    public static ushort Mask(string combo)
    {
        ushort mask = 0;
        foreach (var part in combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Masks.TryGetValue(part, out var m)) return 0;
            mask |= m;
        }
        return mask;
    }

    /// <summary>Watch while a game is in front; stop otherwise.</summary>
    public void Watch(bool gameInFront, string combo)
    {
        _combo = Mask(combo);
        _downSince = -1;
        _raised = false;
        if (gameInFront && _combo != 0) { if (!_timer.IsRunning) _timer.Start(); }
        else if (_timer.IsRunning) _timer.Stop();
    }

    private void Poll()
    {
        var now = Environment.TickCount64;
        // Reading an empty slot is slow, so find the controller once every 3 s and then read only that one.
        if (_slot < 0 && now - _slotCheckedAt < 3000) return;
        if (_slot < 0)
        {
            _slotCheckedAt = now;
            for (var i = 0; i < 4 && _slot < 0; i++)
                if (XInputGetState((uint)i, out _) == 0) _slot = i;
            if (_slot < 0) return;
        }
        if (XInputGetState((uint)_slot, out var state) != 0) { _slot = -1; return; }

        var down = (state.Buttons & _combo) == _combo;
        if (!down) { _downSince = -1; _raised = false; return; }
        if (_downSince < 0) _downSince = now;
        if (!_raised && now - _downSince >= HoldMs)
        {
            _raised = true;
            Held?.Invoke();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint index, out XInputState state);
}
