using System.Runtime.InteropServices;
using GameAtlas.Core.Display;

namespace GameAtlas.Broker;

/// <summary>
/// #305: AMD's driver settings for the widget's Image tab, through ADLX (amdadlx64.dll, installed with AMD's driver).
/// ADLX's C interfaces are tables of function pointers; the slot numbers below are the order of the methods in the
/// ADLX SDK headers (ISystem.h, IDisplays.h, IDisplaySettings.h, I3DSettings.h, I3DSettings2.h). Nothing is bundled:
/// without the DLL (Intel, ARM, no AMD driver) every read reports nothing supported and the Image tab isn't shown.
/// Runs in the broker (full trust), never in the sandboxed widget.
/// </summary>
internal sealed unsafe class AdlxDisplay : IImageDriver, IDisposable
{
    private const int Ok = 0, AlreadyEnabled = 1, AlreadyInitialized = 2;

    // IADLXSystem (no Acquire/Release: it lives as long as ADLX).
    private const int SysGetGPUs = 1, SysGetDisplaysServices = 3, SysGet3DSettingsServices = 7;
    // Every other interface starts Acquire, Release, QueryInterface.
    private const int Release = 1, QueryInterface = 2;
    // IADLXGPUList / IADLXDisplayList.
    private const int ListSize = 3, ListAtTyped = 11;
    // IADLXDisplayServices.
    private const int DispGetDisplays = 4, DispGetCustomColor = 16;
    // IADLXDisplayCustomColor.
    private const int IsSaturationSupported = 7, GetSaturationRange = 8, GetSaturation = 9, SetSaturationSlot = 10;
    // IADLX3DSettingsServices, and IADLX3DSettingsServices2 (Sharpen Desktop).
    private const int GetImageSharpening = 6, GetImageSharpenDesktop = 18;
    // IADLX3DImageSharpening.
    private const int IsSupported = 3, IsEnabled = 4, GetSharpnessRange = 5, GetSharpness = 6, SetEnabled = 7, SetSharpnessSlot = 8;
    // IADLX3DImageSharpenDesktop: IsSupported 3, IsEnabled 4, SetEnabled 5.
    private const int DesktopSetEnabled = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct IntRange { public int Min, Max, Step; }

    private readonly object _gate = new();
    private nint _dll;
    private nint _system;
    private bool _tried;

    public bool Available { get { lock (_gate) return Init(); } }

    private bool Init()
    {
        if (_tried) return _system != 0;
        _tried = true;
        try
        {
            if (!NativeLibrary.TryLoad("amdadlx64.dll", out _dll)) { Log.Write("ADLX: no AMD driver (amdadlx64.dll not found): no Image tab"); return false; }
            ulong version = (1ul << 48); // ADLX 1.0: every interface used here is from 1.0–1.2, each asked for by name
            if (NativeLibrary.TryGetExport(_dll, "ADLXQueryFullVersion", out var query))
            {
                ulong full;
                if (((delegate* unmanaged[Cdecl]<ulong*, int>)query)(&full) == Ok && full != 0) version = full;
            }
            if (!NativeLibrary.TryGetExport(_dll, "ADLXInitialize", out var init)) { Log.Write("ADLX: no ADLXInitialize"); return false; }
            nint system;
            var result = ((delegate* unmanaged[Cdecl]<ulong, nint*, int>)init)(version, &system);
            if (!Succeeded(result) || system == 0) { Log.Write($"ADLX: initialize failed ({result})"); return false; }
            _system = system;
            Log.Write($"ADLX: ready (version {version >> 48}.{(version >> 32) & 0xFFFF}.{(version >> 16) & 0xFFFF}.{version & 0xFFFF})");
            return true;
        }
        catch (Exception ex) { Log.Write($"ADLX: {ex.GetType().Name}: {ex.Message}"); return false; }
    }

    public ImageState? Read()
    {
        lock (_gate)
        {
            if (!Init()) return null;
            try
            {
                var state = new ImageState();
                WithCustomColors(colors =>
                {
                    foreach (var c in colors)
                    {
                        byte supported = 0;
                        if (Call(c, IsSaturationSupported, &supported) != Ok || supported == 0) continue;
                        IntRange range;
                        int value;
                        if (Call(c, GetSaturationRange, &range) != Ok || Call(c, GetSaturation, &value) != Ok) continue;
                        state = state with
                        {
                            SaturationSupported = true, Saturation = value,
                            SaturationRange = new ImageRange(range.Min, range.Max, Math.Max(1, range.Step)),
                        };
                        return; // the built-in screen first: what the player sees
                    }
                });
                WithSharpening((sharpening, desktop) =>
                {
                    byte supported = 0, enabled = 0;
                    IntRange range;
                    int value;
                    if (sharpening != 0 && Call(sharpening, IsSupported, &supported) == Ok && supported != 0
                        && Call(sharpening, IsEnabled, &enabled) == Ok
                        && Call(sharpening, GetSharpnessRange, &range) == Ok && Call(sharpening, GetSharpness, &value) == Ok)
                        state = state with
                        {
                            SharpeningSupported = true, SharpeningOn = enabled != 0, Sharpness = value,
                            SharpnessRange = new ImageRange(range.Min, range.Max, Math.Max(1, range.Step)),
                        };
                    byte dSupported = 0, dEnabled = 0;
                    if (desktop != 0 && Call(desktop, IsSupported, &dSupported) == Ok && dSupported != 0 && Call(desktop, IsEnabled, &dEnabled) == Ok)
                        state = state with { SharpenDesktopSupported = true, SharpenDesktopOn = dEnabled != 0 };
                });
                return state;
            }
            catch (Exception ex) { Log.Write($"ADLX read: {ex.GetType().Name}: {ex.Message}"); return null; }
        }
    }

    public bool SetSaturation(int value) => Set("saturation", () =>
    {
        var ok = false;
        WithCustomColors(colors =>
        {
            // Every screen that supports it (the built-in one and a docked display), so the picture matches.
            foreach (var c in colors)
            {
                byte supported = 0;
                if (Call(c, IsSaturationSupported, &supported) == Ok && supported != 0)
                    ok |= Succeeded(CallInt(c, SetSaturationSlot, value));
            }
        });
        return ok;
    });

    public bool SetSharpening(bool on) => Set("sharpening", () =>
    {
        var ok = false;
        WithSharpening((s, _) => { if (s != 0) ok = Succeeded(CallByte(s, SetEnabled, (byte)(on ? 1 : 0))); });
        return ok;
    });

    public bool SetSharpness(int value) => Set("sharpness", () =>
    {
        var ok = false;
        WithSharpening((s, _) => { if (s != 0) ok = Succeeded(CallInt(s, SetSharpnessSlot, value)); });
        return ok;
    });

    public bool SetSharpenDesktop(bool on) => Set("sharpen desktop", () =>
    {
        var ok = false;
        WithSharpening((_, d) => { if (d != 0) ok = Succeeded(CallByte(d, DesktopSetEnabled, (byte)(on ? 1 : 0))); });
        return ok;
    });

    private bool Set(string what, Func<bool> set)
    {
        lock (_gate)
        {
            if (!Init()) return false;
            try
            {
                var ok = set();
                if (!ok) Log.Write($"ADLX: the driver didn't take the {what} change");
                return ok;
            }
            catch (Exception ex) { Log.Write($"ADLX {what}: {ex.GetType().Name}: {ex.Message}"); return false; }
        }
    }

    // ---- Walking ADLX's objects: everything acquired here is released before returning. ----

    private void WithCustomColors(Action<List<nint>> use)
    {
        nint services = 0, displays = 0;
        var colors = new List<nint>();
        var items = new List<nint>();
        try
        {
            if (Call(_system, SysGetDisplaysServices, &services) != Ok || services == 0) return;
            if (Call(services, DispGetDisplays, &displays) != Ok || displays == 0) return;
            var count = ((delegate* unmanaged<nint, uint>)Slot(displays, ListSize))(displays);
            for (uint i = 0; i < count; i++)
            {
                nint display = 0, color = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(displays, ListAtTyped))(displays, i, &display) != Ok || display == 0) continue;
                items.Add(display);
                if (((delegate* unmanaged<nint, nint, nint*, int>)Slot(services, DispGetCustomColor))(services, display, &color) == Ok && color != 0)
                    colors.Add(color);
            }
            use(colors);
        }
        finally
        {
            foreach (var c in colors) Unref(c);
            foreach (var d in items) Unref(d);
            Unref(displays);
            Unref(services);
        }
    }

    private void WithSharpening(Action<nint, nint> use)
    {
        nint services = 0, services2 = 0, gpus = 0, gpu = 0, sharpening = 0, desktop = 0;
        try
        {
            if (Call(_system, SysGet3DSettingsServices, &services) != Ok || services == 0) return;
            if (Call(_system, SysGetGPUs, &gpus) != Ok || gpus == 0) return;
            if (((delegate* unmanaged<nint, uint>)Slot(gpus, ListSize))(gpus) == 0) return;
            if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(gpus, ListAtTyped))(gpus, 0, &gpu) != Ok || gpu == 0) return;
            ((delegate* unmanaged<nint, nint, nint*, int>)Slot(services, GetImageSharpening))(services, gpu, &sharpening);
            // Sharpen Desktop came with ADLX 1.2: asked for by name, so an older driver just leaves it out.
            fixed (char* iid = "IADLX3DSettingsServices2")
            {
                if (((delegate* unmanaged<nint, char*, nint*, int>)Slot(services, QueryInterface))(services, iid, &services2) == Ok && services2 != 0)
                    ((delegate* unmanaged<nint, nint, nint*, int>)Slot(services2, GetImageSharpenDesktop))(services2, gpu, &desktop);
            }
            use(sharpening, desktop);
        }
        finally
        {
            Unref(desktop);
            Unref(sharpening);
            Unref(gpu);
            Unref(gpus);
            Unref(services2);
            Unref(services);
        }
    }

    private static nint Slot(nint obj, int index) => (*(nint**)obj)[index];

    private static int Call<T>(nint obj, int index, T* result) where T : unmanaged =>
        ((delegate* unmanaged<nint, T*, int>)Slot(obj, index))(obj, result);

    private static int CallInt(nint obj, int index, int value) => ((delegate* unmanaged<nint, int, int>)Slot(obj, index))(obj, value);
    private static int CallByte(nint obj, int index, byte value) => ((delegate* unmanaged<nint, byte, int>)Slot(obj, index))(obj, value);

    private static void Unref(nint obj)
    {
        if (obj != 0) ((delegate* unmanaged<nint, int>)Slot(obj, Release))(obj); // adlx_long: 32 bits on Windows
    }

    private static bool Succeeded(int result) => result is Ok or AlreadyEnabled or AlreadyInitialized;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_system == 0) return;
            _system = 0;
            try
            {
                if (NativeLibrary.TryGetExport(_dll, "ADLXTerminate", out var terminate)) ((delegate* unmanaged[Cdecl]<int>)terminate)();
            }
            catch (Exception) { }
        }
    }
}
