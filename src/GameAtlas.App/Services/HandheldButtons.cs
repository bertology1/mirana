using System.Runtime.InteropServices;

namespace GameAtlas.App.Services;

/// <summary>
/// The ROG Xbox Ally's Armoury Crate and Library buttons (#120). They aren't XInput buttons, so Game Atlas can't read
/// them; instead Armoury Crate SE maps them to spare shortcuts (Armoury Crate → Ctrl+Alt+F13, Library →
/// Ctrl+Alt+F14), and Game Atlas registers those with RegisterHotKey, only while it's in front and no game is
/// running, so outside Game Atlas the buttons keep doing what they did. WM_HOTKEY arrives through a window subclass.
/// </summary>
public sealed class HandheldButtons
{
    private const int LeftId = 0xA113, RightId = 0xA114;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000, VkF13 = 0x7C, VkF14 = 0x7D;
    private const uint WmHotkey = 0x0312;

    private readonly IntPtr _hwnd;
    private readonly SubclassProc _proc; // kept alive for as long as the window
    private bool _registered;

    /// <summary>True: the Armoury Crate button (left drawer); false: the Library button (right drawer).</summary>
    public event Action<bool>? Pressed;

    public HandheldButtons(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _proc = WndProc;
        try { SetWindowSubclass(hwnd, _proc, 0xA11, IntPtr.Zero); }
        catch (Exception ex) { CrashLog.Write("Handheld buttons (subclass)", ex); }
    }

    /// <summary>Registered while Game Atlas is in front and no game runs; released otherwise.</summary>
    public void SetActive(bool active)
    {
        if (active == _registered) return;
        try
        {
            if (active)
            {
                // Either may already belong to another app; then that button simply isn't ours.
                var left = RegisterHotKey(_hwnd, LeftId, ModControl | ModAlt | ModNoRepeat, VkF13);
                var right = RegisterHotKey(_hwnd, RightId, ModControl | ModAlt | ModNoRepeat, VkF14);
                _registered = left || right;
                if (!_registered) return;
            }
            else
            {
                UnregisterHotKey(_hwnd, LeftId);
                UnregisterHotKey(_hwnd, RightId);
                _registered = false;
            }
        }
        catch (Exception ex) { CrashLog.Write("Handheld buttons", ex); }
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data)
    {
        if (msg == WmHotkey && (wParam.ToInt32() == LeftId || wParam.ToInt32() == RightId))
        {
            Pressed?.Invoke(wParam.ToInt32() == LeftId);
            return IntPtr.Zero;
        }
        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}
