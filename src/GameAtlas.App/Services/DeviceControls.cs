using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using GameAtlas.Core.Navigation;
using Windows.Devices.Radios;

namespace GameAtlas.App.Services;

/// <summary>Power modes as Windows Settings › System › Power names them (the power-mode overlay).</summary>
public enum PowerMode { Efficiency, Balanced, Performance }

/// <summary>
/// The quick controls in the Device drawer: volume, brightness, Wi-Fi and Bluetooth radios, power mode,
/// and the power actions. Everything is read when the drawer page opens; nothing polls.
/// Every call is guarded: a control the PC doesn't support reports null and is hidden.
/// </summary>
public static class DeviceControls
{
    // ---- Volume (Core Audio, default render endpoint) ----

    /// <summary>Master volume 0–100 and mute, or null when there's no audio output.</summary>
    public static (int Level, bool Muted)? GetVolume()
    {
        try
        {
            var v = Endpoint();
            if (v is null) return null;
            Marshal.ThrowExceptionForHR(v.GetMasterVolumeLevelScalar(out var level));
            Marshal.ThrowExceptionForHR(v.GetMute(out var muted));
            return ((int)Math.Round(level * 100), muted);
        }
        catch (Exception) { return null; }
    }

    public static void SetVolume(int level)
    {
        try
        {
            var v = Endpoint();
            if (v is null) return;
            var ctx = Guid.Empty;
            v.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 100) / 100f, ref ctx);
            if (level > 0) v.SetMute(false, ref ctx);
        }
        catch (Exception) { }
    }

    public static void SetMute(bool mute)
    {
        try
        {
            var ctx = Guid.Empty;
            Endpoint()?.SetMute(mute, ref ctx);
        }
        catch (Exception) { }
    }

    private static IAudioEndpointVolume? Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device) != 0 || device is null) return null;
        var iid = typeof(IAudioEndpointVolume).GUID;
        if (device.Activate(ref iid, 1 /* CLSCTX_INPROC_SERVER */, 0, out var obj) != 0) return null;
        return obj as IAudioEndpointVolume;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? obj);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint notify);
        [PreserveSig] int UnregisterControlChangeNotify(nint notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // ---- Brightness (built-in display, via WMI; external monitors don't support it) ----

    /// <summary>WMI needs built-in COM interop, which a Native AOT build (#316) doesn't have.</summary>
    private static bool WmiWorks => System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported;

    /// <summary>Built-in display brightness 0–100, or null (desktop monitor, or WMI unavailable).</summary>
    public static int? GetBrightness()
    {
        if (!WmiWorks) return null;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (var o in searcher.Get())
                using (o) return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch (Exception) { }
        return null;
    }

    public static void SetBrightness(int level)
    {
        if (!WmiWorks) return;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            foreach (ManagementObject o in searcher.Get())
                using (o) o.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)Math.Clamp(level, 0, 100)]);
        }
        catch (Exception) { }
    }

    // ---- Wi-Fi and Bluetooth radios ----

    /// <summary>The radio of this kind, or null when there's none (or access was refused).</summary>
    public static async Task<Radio?> GetRadioAsync(RadioKind kind)
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null;
            var radios = await Radio.GetRadiosAsync();
            return radios.FirstOrDefault(r => r.Kind == kind);
        }
        catch (Exception) { return null; }
    }

    public static async Task<bool> SetRadioAsync(Radio radio, bool on)
    {
        try { return await radio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
        catch (Exception) { return false; }
    }

    // ---- Power mode (the overlay Windows Settings › Power mode changes) ----

    private static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    private static readonly Guid Performance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    public static PowerMode? GetPowerMode()
    {
        try
        {
            if (PowerGetEffectiveOverlayScheme(out var g) != 0) return null;
            return g == Efficiency ? PowerMode.Efficiency : g == Performance ? PowerMode.Performance : PowerMode.Balanced;
        }
        catch (Exception) { return null; } // older Windows without power modes
    }

    public static bool SetPowerMode(PowerMode mode)
    {
        try
        {
            var g = mode switch { PowerMode.Efficiency => Efficiency, PowerMode.Performance => Performance, _ => Guid.Empty };
            return PowerSetActiveOverlayScheme(g) == 0;
        }
        catch (Exception) { return false; }
    }

    public static string Describe(PowerMode mode) => mode switch
    {
        PowerMode.Efficiency => "Best power efficiency",
        PowerMode.Performance => "Best performance",
        _ => "Balanced",
    };

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetEffectiveOverlayScheme(out Guid overlay);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveOverlayScheme(Guid overlay);

    // ---- Power actions ----

    public static PowerCapabilities Capabilities()
    {
        try
        {
            var buffer = new byte[76]; // SYSTEM_POWER_CAPABILITIES
            if (!GetPwrCapabilities(buffer)) return new(true, false, false, false);
            var caps = PowerCapabilities.FromRaw(buffer);
            return caps;
        }
        catch (Exception) { return new(true, false, false, false); }
    }

    public static void Restart() => Shutdown("/r /t 0");

    /// <summary>Sleep: S3 where the PC has it; on Modern Standby PCs, turning the display off enters standby.</summary>
    public static void Sleep(PowerCapabilities caps, nint hwnd)
    {
        if (caps.SleepS3 && EnableShutdownPrivilege() && SetSuspendState(false, false, false)) return;
        SendMessage(hwnd == 0 ? HwndBroadcast : hwnd, WmSysCommand, ScMonitorPower, 2);
    }

    public static bool Hibernate() => EnableShutdownPrivilege() && SetSuspendState(true, false, false);

    private static void Shutdown(string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception) { }
    }

    private const int WmSysCommand = 0x0112;
    private const int ScMonitorPower = 0xF170;
    private static readonly nint HwndBroadcast = 0xFFFF;

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool GetPwrCapabilities(byte[] capabilities);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int msg, nint wParam, nint lParam);

    // SetSuspendState needs SeShutdownPrivilege enabled on the process token (users hold it, but disabled).
    private static bool EnableShutdownPrivilege()
    {
        try
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x0020 | 0x0008, out var token)) return false;
            try
            {
                if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out var luid)) return false;
                var tp = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 0x2 };
                return AdjustTokenPrivileges(token, false, ref tp, 0, 0, 0) && Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(token); }
        }
        catch (Exception) { return false; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public int Count;
        public long Luid;
        public int Attributes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint process, int access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TokenPrivileges state, int length, nint previous, nint returnLength);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
