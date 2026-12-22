using System.Runtime.InteropServices;

namespace GameAtlas.App.Services;

/// <summary>Power modes as Windows Settings › System › Power names them (the power-mode overlay).</summary>
public enum PowerMode { Efficiency, Balanced, Performance }

/// <summary>
/// Windows' power mode, for Tuning and the play sessions. Every call is guarded: a PC without power modes reports null.
/// </summary>
public static class DeviceControls
{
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

}
