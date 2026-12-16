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
    private const int DispGetDisplays = 4, DispGetGamma = 7, DispGetCustomColor = 16;
    // IADLXDisplayCustomColor: Hue 3–6, Saturation 7–10, Brightness 11–14, Contrast 15–18 (Is…Supported, Get…Range, Get…, Set…).
    private const int IsSaturationSupported = 7, GetSaturationRange = 8, GetSaturation = 9, SetSaturationSlot = 10;
    private const int IsBrightnessSupported = 11, IsContrastSupported = 15; // each followed by its range, get and set
    // IADLXDisplayGamma (#312): ADLX has no single gamma value; a re-gamma coefficient curve stands in for one.
    private const int IsSupportedReGammaSRGB = 3, IsCurrentReGammaSRGB = 8, IsCurrentRegammaCoefficient = 13,
        GetGammaCoefficient = 17, SetReGammaSRGB = 18, SetReGammaCoefficient = 23;
    /// <summary>The sRGB curve as ADLX's coefficients (its own sample's values); only the exponent changes with Gamma.</summary>
    private const int SrgbA0 = 31308, SrgbA1 = 12920, SrgbA2 = 55, SrgbA3 = 55, SrgbGamma = 2400;
    // IADLX3DSettingsServices, and IADLX3DSettingsServices2 (Sharpen Desktop).
    private const int GetImageSharpening = 6, GetImageSharpenDesktop = 18;
    // IADLX3DImageSharpening.
    private const int IsSupported = 3, IsEnabled = 4, GetSharpnessRange = 5, GetSharpness = 6, SetEnabled = 7, SetSharpnessSlot = 8;
    // IADLX3DImageSharpenDesktop: IsSupported 3, IsEnabled 4, SetEnabled 5.
    private const int DesktopSetEnabled = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct IntRange { public int Min, Max, Step; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RegammaCoeff { public int A0, A1, A2, A3, Gamma; }

    /// <summary>
    /// Room for any answer: a call's result is read from a buffer bigger than the value it should write, so a driver
    /// that writes more than expected (an interface laid out differently) can't overwrite anything else (#312 spike).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct Answer { public int A, B, C, D, E; }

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
                    // #312: Brightness and Contrast, from the first screen that supports each (the built-in one first).
                    foreach (var c in colors)
                    {
                        if (ReadColor(c, IsBrightnessSupported) is not { } b) continue;
                        state = state with { BrightnessSupported = true, Brightness = b.Value, BrightnessRange = b.Range };
                        break;
                    }
                    foreach (var c in colors)
                    {
                        if (ReadColor(c, IsContrastSupported) is not { } k) continue;
                        state = state with { ContrastSupported = true, Contrast = k.Value, ContrastRange = k.Range };
                        break;
                    }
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
                WithGammas(gammas =>
                {
                    foreach (var g in gammas)
                    {
                        if (ReadGamma(g) is not { } value) continue;
                        state = state with { GammaSupported = true, Gamma = value };
                        break;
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

    public bool SetBrightness(int value) => SetColor("brightness", IsBrightnessSupported, value);
    public bool SetContrast(int value) => SetColor("contrast", IsContrastSupported, value);

    /// <summary>
    /// #312: Gamma 1.00 puts every screen back on the standard sRGB curve (never a flat custom ramp); any other value is
    /// the sRGB curve with its exponent scaled, so higher lifts dark areas.
    /// </summary>
    public bool SetGamma(int hundredths) => Set("gamma", () =>
    {
        var ok = false;
        WithGammas(gammas =>
        {
            foreach (var g in gammas)
            {
                Answer supported = default;
                if (Call(g, IsSupportedReGammaSRGB, &supported) != Ok || supported.A == 0) continue;
                if (hundredths == ImageTab.DefaultGamma)
                    ok |= Succeeded(((delegate* unmanaged<nint, int>)Slot(g, SetReGammaSRGB))(g));
                else
                {
                    var coeff = new RegammaCoeff { A0 = SrgbA0, A1 = SrgbA1, A2 = SrgbA2, A3 = SrgbA3, Gamma = SrgbGamma * hundredths / 100 };
                    ok |= Succeeded(((delegate* unmanaged<nint, RegammaCoeff, int>)Slot(g, SetReGammaCoefficient))(g, coeff));
                }
            }
        });
        return ok;
    });

    /// <summary>A custom-colour value (Brightness, Contrast): its supported, range, get and set slots follow each other.</summary>
    private static (int Value, ImageRange Range)? ReadColor(nint color, int isSupportedSlot)
    {
        Answer supported = default, range = default, value = default;
        if (Call(color, isSupportedSlot, &supported) != Ok || (supported.A & 0xFF) == 0) return null;
        if (Call(color, isSupportedSlot + 1, &range) != Ok || Call(color, isSupportedSlot + 2, &value) != Ok) return null;
        if (range.B <= range.A || value.A < range.A || value.A > range.B) return null; // not a sensible answer: leave it out
        return (value.A, new ImageRange(range.A, range.B, Math.Max(1, range.C)));
    }

    private bool SetColor(string what, int isSupportedSlot, int value) => Set(what, () =>
    {
        var ok = false;
        WithCustomColors(colors =>
        {
            foreach (var c in colors)
            {
                Answer supported = default;
                if (Call(c, isSupportedSlot, &supported) == Ok && (supported.A & 0xFF) != 0)
                    ok |= Succeeded(CallInt(c, isSupportedSlot + 3, value));
            }
        });
        return ok;
    });

    /// <summary>
    /// #312: the screen's gamma in hundredths, or null when it can't be shown: no sRGB re-gamma (HDR's PQ curve, a
    /// custom ramp from another tool), or a coefficient that doesn't look like one.
    /// </summary>
    private static int? ReadGamma(nint gamma)
    {
        Answer supported = default, srgb = default, coefficient = default;
        if (Call(gamma, IsSupportedReGammaSRGB, &supported) != Ok || (supported.A & 0xFF) == 0) return null;
        if (Call(gamma, IsCurrentReGammaSRGB, &srgb) == Ok && (srgb.A & 0xFF) != 0) return ImageTab.DefaultGamma;
        if (Call(gamma, IsCurrentRegammaCoefficient, &coefficient) != Ok || (coefficient.A & 0xFF) == 0) return null;
        Answer coeff = default;
        if (Call(gamma, GetGammaCoefficient, &coeff) != Ok) return null;
        var exponent = coeff.E;
        if (exponent < 1000 || exponent > 5000) return null;
        var hundredths = (int)Math.Round(exponent * 100.0 / SrgbGamma / ImageTab.GammaStep) * ImageTab.GammaStep;
        return Math.Clamp(hundredths, ImageTab.MinGamma, ImageTab.MaxGamma);
    }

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

    /// <summary>#312: each screen's IADLXDisplayGamma, the built-in one first.</summary>
    private void WithGammas(Action<List<nint>> use)
    {
        nint services = 0, displays = 0;
        var gammas = new List<nint>();
        var items = new List<nint>();
        try
        {
            if (Call(_system, SysGetDisplaysServices, &services) != Ok || services == 0) return;
            if (Call(services, DispGetDisplays, &displays) != Ok || displays == 0) return;
            var count = ((delegate* unmanaged<nint, uint>)Slot(displays, ListSize))(displays);
            for (uint i = 0; i < count; i++)
            {
                nint display = 0, gamma = 0;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Slot(displays, ListAtTyped))(displays, i, &display) != Ok || display == 0) continue;
                items.Add(display);
                if (((delegate* unmanaged<nint, nint, nint*, int>)Slot(services, DispGetGamma))(services, display, &gamma) == Ok && gamma != 0)
                    gammas.Add(gamma);
            }
            use(gammas);
        }
        finally
        {
            foreach (var g in gammas) Unref(g);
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
