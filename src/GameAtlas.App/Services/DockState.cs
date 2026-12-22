using System.Runtime.InteropServices;

namespace GameAtlas.App.Services;

/// <summary>
/// #371: whether Game Atlas is on a TV or monitor plugged into a handheld (a PC with a battery, and its window on a
/// screen that isn't built in). The Library then uses bigger margins and posters.
/// </summary>
public static partial class DockState
{
    public static bool Docked { get; private set; }

    /// <summary>Raised when it changes. UI thread.</summary>
    public static event Action? Changed;

    /// <summary>Checked when the window's size changes: docking and undocking changes the resolution.</summary>
    public static void Update(nint hwnd)
    {
        var docked = false;
        try { docked = ReadyReader.HasBattery() && OnBuiltInScreen(hwnd) == false; }
        catch (Exception ex) { CrashLog.Write("Dock state", ex); }
        if (docked == Docked) return;
        Docked = docked;
        CrashLog.Note("Display", docked ? "Docked: a TV or monitor" : "On its own screen");
        Changed?.Invoke();
    }

    /// <summary>Null when Windows doesn't say.</summary>
    private static bool? OnBuiltInScreen(nint hwnd)
    {
        var info = new byte[104]; // MONITORINFOEXW: 40 bytes, then the device name
        BitConverter.GetBytes(info.Length).CopyTo(info, 0);
        if (!GetMonitorInfoW(MonitorFromWindow(hwnd, 2), info)) return null;
        var screen = Name(info, 40);
        if (GetDisplayConfigBufferSizes(OnlyActive, out var paths, out var modes) != 0) return null;
        var pathData = new byte[paths * PathSize];
        var modeData = new byte[modes * ModeSize];
        if (QueryDisplayConfig(OnlyActive, ref paths, pathData, ref modes, modeData, 0) != 0) return null;
        for (var i = 0; i < paths; i++)
        {
            var at = i * PathSize;
            var source = new byte[84]; // DISPLAYCONFIG_SOURCE_DEVICE_NAME: a 20-byte header, then the name
            BitConverter.GetBytes(1).CopyTo(source, 0);
            BitConverter.GetBytes(source.Length).CopyTo(source, 4);
            Array.Copy(pathData, at, source, 8, 12); // the source's adapter and id
            if (DisplayConfigGetDeviceInfo(source) != 0 || Name(source, 20) != screen) continue;
            var technology = BitConverter.ToUInt32(pathData, at + 36);
            return technology is 0x80000000 or 6 or 11 or 13; // internal, LVDS, embedded DisplayPort, embedded UDI
        }
        return null;
    }

    private static string Name(byte[] data, int at) => System.Text.Encoding.Unicode.GetString(data, at, 64).Split('\0')[0];

    private const uint OnlyActive = 2;
    private const int PathSize = 72, ModeSize = 64;

    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint monitor, byte[] info);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathData, ref uint modes, byte[] modeData, nint topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(byte[] request);
}
