using GameAtlas.Core.Platform;

namespace GameAtlas.Core.Updates;

public enum GpuVendor { Unknown, Amd, Intel, Nvidia }

public sealed record GpuInfo(GpuVendor Vendor, string Name, string? DriverVersion, string? DriverDate);

/// <summary>A vendor or OEM app that installs drivers/firmware. Game Atlas opens it; it never installs those drivers itself.</summary>
public sealed record VendorTool(string Name, string Purpose, IReadOnlyList<string> ExeCandidates, string? AppsFolderId, string WebUrl);

public sealed record DeviceInfo(string Manufacturer, string Model, IReadOnlyList<GpuInfo> Gpus)
{
    public string? HandheldName => Handhelds.Name(Manufacturer, Model);
}

/// <summary>Reads the GPU(s) and the device model from the registry (no WMI, no admin).</summary>
public static class DeviceDetector
{
    /// <summary>Display adapters device class.</summary>
    public const string DisplayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    public const string BiosKey = @"HARDWARE\DESCRIPTION\System\BIOS";

    public static DeviceInfo Detect(IRegistry registry)
    {
        string? V(string key, string name) => registry.GetValue(RegistryRoot.LocalMachine, key, name);
        var gpus = new List<GpuInfo>();
        foreach (var sub in registry.GetSubKeyNames(RegistryRoot.LocalMachine, DisplayClassKey))
        {
            if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
            var key = $@"{DisplayClassKey}\{sub}";
            var name = V(key, "DriverDesc");
            if (string.IsNullOrWhiteSpace(name)) continue;
            var vendor = Vendor(V(key, "ProviderName") + " " + name);
            if (vendor == GpuVendor.Unknown && name.Contains("Basic", StringComparison.OrdinalIgnoreCase)) continue; // Microsoft Basic Display Adapter
            gpus.Add(new GpuInfo(vendor, name.Trim(), V(key, "DriverVersion"), V(key, "DriverDate")));
        }
        return new DeviceInfo((V(BiosKey, "SystemManufacturer") ?? "").Trim(), (V(BiosKey, "SystemProductName") ?? "").Trim(),
            gpus.DistinctBy(g => g.Name).ToList());
    }

    public static GpuVendor Vendor(string text) =>
        text.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? GpuVendor.Nvidia
        : text.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) || text.Contains("AMD", StringComparison.Ordinal) || text.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ? GpuVendor.Amd
        : text.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? GpuVendor.Intel
        : GpuVendor.Unknown;

    private static readonly string Pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    public static VendorTool? GpuTool(GpuVendor vendor) => vendor switch
    {
        GpuVendor.Amd => new VendorTool("AMD Software: Adrenalin Edition", "AMD graphics drivers",
            [Path.Combine(Pf, "AMD", "CNext", "CNext", "RadeonSoftware.exe")], null, "https://www.amd.com/en/support/download/drivers.html"),
        GpuVendor.Intel => new VendorTool("Intel Graphics Software", "Intel graphics drivers",
            [Path.Combine(Pf, "Intel", "Intel Graphics Software", "IntelGraphicsSoftware.exe")], null, "https://www.intel.com/content/www/us/en/download-center/home.html"),
        GpuVendor.Nvidia => new VendorTool("NVIDIA App", "NVIDIA graphics drivers",
            [Path.Combine(Pf, "NVIDIA Corporation", "NVIDIA App", "CEF", "NVIDIA App.exe")], null, "https://www.nvidia.com/en-us/software/nvidia-app/"),
        _ => null,
    };

    public static VendorTool? OemTool(DeviceInfo device)
    {
        var m = device.Manufacturer.ToUpperInvariant();
        if (m.Contains("ASUS"))
            return new VendorTool("Armoury Crate SE", "ASUS drivers, BIOS and firmware",
                [Path.Combine(Pf, "ASUS", "ArmouryCrateSE", "ArmouryCrateSE.exe")], null, "https://rog.asus.com/armoury-crate/");
        if (m.Contains("LENOVO"))
            return new VendorTool("Legion Space", "Lenovo drivers, BIOS and firmware",
                [Path.Combine(Pf, "Lenovo", "Legion Space", "LegionSpace.exe")], null, "https://www.lenovo.com/legion-space");
        if (m.Contains("MICRO-STAR") || m.StartsWith("MSI"))
            return new VendorTool("MSI Center M", "MSI drivers, BIOS and firmware",
                [Path.Combine(Pf, "MSI", "MSI Center M", "MSI Center M.exe")], null, "https://www.msi.com/Landing/msi-center-m");
        return null;
    }
}

/// <summary>Known Windows handhelds, by manufacturer and model (SMBIOS product name).</summary>
public static class Handhelds
{
    /// <summary>The ROG Xbox Allys: their Armoury Crate and Library buttons can open the drawers (#120).</summary>
    public static bool IsXboxAlly(string? name) => name is "ROG Xbox Ally" or "ROG Xbox Ally X";

    public static string? Name(string manufacturer, string model)
    {
        var mf = manufacturer.ToUpperInvariant();
        var md = model.ToUpperInvariant();
        // The ROG Xbox Ally (RC73YA) and Ally X (RC73XA) (#120) before the older Allys: their names contain "ALLY" too.
        if (mf.Contains("ASUS") && (md.Contains("RC73XA") || md.Contains("XBOX ALLY X"))) return "ROG Xbox Ally X";
        if (mf.Contains("ASUS") && (md.Contains("RC73") || md.Contains("XBOX ALLY"))) return "ROG Xbox Ally";
        if (mf.Contains("ASUS") && (md.Contains("RC71L") || md.Contains("ROG ALLY") && !md.Contains("X"))) return "ROG Ally";
        if (mf.Contains("ASUS") && (md.Contains("RC72L") || md.Contains("ROG ALLY X"))) return "ROG Ally X";
        if (mf.Contains("LENOVO") && (md.Contains("83E1") || md.Contains("LEGION GO"))) return "Legion Go";
        if ((mf.Contains("MICRO-STAR") || mf.StartsWith("MSI")) && md.Contains("CLAW")) return "MSI Claw";
        return null;
    }
}
