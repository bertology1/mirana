using System.Runtime.InteropServices;

namespace GameAtlas.App.Services;

/// <summary>
/// #381: Windows' own mute for the speakers or headphones in use (Core Audio's IAudioEndpointVolume). Called through the
/// interfaces' tables, so it also works in a Native AOT build. Nothing is kept open between presses.
/// </summary>
public static unsafe class SystemSound
{
    /// <summary>Mutes, or unmutes when it's muted. Returns whether it's muted now; null when there is no sound device.</summary>
    public static bool? ToggleMute()
    {
        nint devices = 0, device = 0, volume = 0;
        // S_FALSE (already set up on this thread) needs its CoUninitialize too; another apartment (an error) doesn't.
        var started = CoInitializeEx(0, 0) >= 0;
        try
        {
            if (CoCreateInstance(in DeviceEnumerator, 0, ClsCtxAll, in IDeviceEnumerator, out devices) < 0) return null;
            // IMMDeviceEnumerator::GetDefaultAudioEndpoint(eRender, eMultimedia)
            if (((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(devices, 4))(devices, 0, 1, &device) < 0) return null;
            var id = IEndpointVolume;
            // IMMDevice::Activate
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Slot(device, 3))(device, &id, ClsCtxAll, 0, &volume) < 0) return null;
            int muted;
            // IAudioEndpointVolume::GetMute, SetMute
            if (((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(volume, 15))(volume, &muted) < 0) return null;
            return ((delegate* unmanaged[Stdcall]<nint, int, nint, int>)Slot(volume, 14))(volume, muted == 0 ? 1 : 0, 0) < 0 ? null : muted == 0;
        }
        finally
        {
            foreach (var it in new[] { volume, device, devices })
                if (it != 0) Marshal.Release(it);
            if (started) CoUninitialize();
        }
    }

    private static void* Slot(nint it, int index) => (*(void***)it)[index];

    private const uint ClsCtxAll = 23;
    private static readonly Guid DeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid IEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, uint model);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out nint result);
}
