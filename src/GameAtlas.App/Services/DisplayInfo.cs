using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI;

namespace GameAtlas.App.Services;

/// <summary>The display Game Atlas is on: Windows build, HDR, refresh rate and height (Game Tuning).</summary>
public sealed record DisplayEnvironment(int WindowsBuild, bool Hdr, int RefreshRate, int ScreenHeight);

/// <summary>Facts about the display Game Atlas is on.</summary>
public static class DisplayInfo
{
    public static DisplayEnvironment Environment(nint hwnd)
    {
        var (refresh, height) = Mode(hwnd);
        return new DisplayEnvironment(System.Environment.OSVersion.Version.Build, IsHdrOn(hwnd), refresh, height);
    }

    private static bool IsHdrOn(nint hwnd)
    {
        try
        {
            var id = Win32Interop.GetWindowIdFromWindow(hwnd);
            var display = DisplayArea.GetFromWindowId(id, DisplayAreaFallback.Primary);
            var info = Microsoft.Graphics.Display.DisplayInformation.CreateForDisplayId(display.DisplayId);
            return info.GetAdvancedColorInfo().CurrentAdvancedColorKind == Microsoft.Graphics.Display.DisplayAdvancedColorKind.HighDynamicRange;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static (int Refresh, int Height) Mode(nint hwnd)
    {
        try
        {
            var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfoW(monitor, ref info)) return (60, 1080);
            var mode = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
            if (!EnumDisplaySettingsW(info.Device, -1 /* ENUM_CURRENT_SETTINGS */, ref mode)) return (60, 1080);
            return (mode.DisplayFrequency > 1 ? mode.DisplayFrequency : 60, mode.PelsHeight > 0 ? mode.PelsHeight : 1080);
        }
        catch (Exception)
        {
            return (60, 1080);
        }
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoEx info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields;
        public int PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
}
