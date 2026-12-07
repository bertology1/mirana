using System.Globalization;
using System.Xml.Linq;

namespace GameAtlas.Core.LosslessScaling;

/// <summary>
/// Reads and writes Lossless Scaling's <c>%LocalAppData%\Lossless Scaling\Settings.xml</c>.
/// Profiles live in <c>Settings/GameProfiles/Profile</c>; the first one (no <c>Filter</c>) is LS's
/// default and every other one matches games by process name through <c>Filter</c> (semicolon-separated).
/// GameAtlas only ever changes or removes profiles whose <c>Title</c> starts with <see cref="OwnedPrefix"/>.
/// New profiles start as a copy of LS's default profile, so settings GameAtlas doesn't expose
/// (queue target, cursor options, preferred GPU, …) keep the user's own values.
/// </summary>
public sealed class LsSettingsFile
{
    public const string OwnedPrefix = "GameAtlas: ";
    public const string BackupSuffix = ".gameatlas-backup";

    // Element names and values as written by Lossless Scaling 3.2 (checked against a real Settings.xml).
    // Enum spellings marked "assumed" weren't present in that file and follow LS's naming pattern.
    private static readonly Dictionary<LsScalingType, string> ScalingTypeValues = new()
    {
        [LsScalingType.Off] = "Off",
        [LsScalingType.LS1] = "LS1",           // assumed
        [LsScalingType.SGSR] = "SGSR",         // assumed
        [LsScalingType.BCAS] = "BicubicCAS",   // assumed
        [LsScalingType.FSR] = "FSR",           // assumed
        [LsScalingType.NIS] = "NIS",           // assumed
        [LsScalingType.Integer] = "Integer",   // assumed
        [LsScalingType.XBR] = "XBR",           // assumed
        [LsScalingType.Anime4K] = "Anime4k",   // assumed (matches the Anime4kType element)
    };

    private static readonly Dictionary<LsAnime4KModel, string> Anime4KValues = new()
    {
        [LsAnime4KModel.Small] = "S",
        [LsAnime4KModel.Medium] = "M",       // assumed
        [LsAnime4KModel.Large] = "L",        // assumed
        [LsAnime4KModel.VeryLarge] = "VL",   // assumed
        [LsAnime4KModel.UltraLarge] = "UL",  // assumed
    };

    private static readonly Dictionary<LsSyncMode, string> SyncModeValues = new()
    {
        [LsSyncMode.Default] = "DEFAULT",
        [LsSyncMode.Off] = "OFF",               // assumed
        [LsSyncMode.VSyncFull] = "VSYNC_FULL",  // assumed
        [LsSyncMode.VSyncHalf] = "VSYNC_HALF",  // assumed
        [LsSyncMode.VSyncThird] = "VSYNC_THIRD", // assumed
    };

    private readonly XDocument _doc;

    private LsSettingsFile(string path, XDocument doc)
    {
        Path = path;
        _doc = doc;
    }

    public string Path { get; }

    public static LsSettingsFile Load(string path)
    {
        var doc = File.Exists(path) ? XDocument.Load(path, LoadOptions.PreserveWhitespace) : new XDocument(new XElement("Settings"));
        if (doc.Root is null) doc.Add(new XElement("Settings"));
        return new LsSettingsFile(path, doc);
    }

    public static LsSettingsFile Parse(string xml, string path = "Settings.xml") =>
        new(path, XDocument.Parse(xml, LoadOptions.PreserveWhitespace));

    private XElement Profiles
    {
        get
        {
            var root = _doc.Root!;
            var profiles = root.Element("GameProfiles");
            if (profiles is null) root.Add(profiles = new XElement("GameProfiles"));
            return profiles;
        }
    }

    public IReadOnlyList<string> ProfileTitles => Profiles.Elements("Profile").Select(p => (string?)p.Element("Title") ?? "").ToList();

    public static string TitleFor(string gameTitle) => OwnedPrefix + gameTitle;

    private XElement? DefaultProfile => Profiles.Elements("Profile").FirstOrDefault(p => string.IsNullOrEmpty((string?)p.Element("Filter")));

    private XElement? FindOwned(string gameTitle)
    {
        var title = TitleFor(gameTitle);
        return Profiles.Elements("Profile").FirstOrDefault(p => (string?)p.Element("Title") == title);
    }

    public LsOptions? ReadProfile(string gameTitle) => FindOwned(gameTitle) is { } p ? Read(p) : null;

    public string? ReadFilter(string gameTitle) => (string?)FindOwned(gameTitle)?.Element("Filter");

    /// <summary>Creates or updates the game's profile. Returns true when the file content changed.</summary>
    public bool Upsert(string gameTitle, string processFilter, LsOptions options, bool hdr, int autoScaleDelay, int refreshRate)
    {
        var profile = FindOwned(gameTitle);
        var before = profile?.ToString(SaveOptions.DisableFormatting);
        if (profile is null)
        {
            profile = DefaultProfile is { } d ? new XElement(d) : new XElement("Profile");
            profile.SetElementValue("Title", TitleFor(gameTitle));
            Profiles.Add(profile);
        }
        Set(profile, "Filter", processFilter);
        Write(profile, LsForm.Normalize(options), hdr, autoScaleDelay, refreshRate);
        return before != profile.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Removes the game's profile, if GameAtlas made it. Returns true when one was removed.</summary>
    public bool Remove(string gameTitle)
    {
        var profile = FindOwned(gameTitle);
        if (profile is null) return false;
        // Keep the indentation tidy: drop the whitespace before the element too.
        if (profile.PreviousNode is XText ws && string.IsNullOrWhiteSpace(ws.Value)) ws.Remove();
        profile.Remove();
        return true;
    }

    /// <summary>
    /// LS minimises and closes to the tray instead of showing its window (#111). Only call this while LS isn't running:
    /// it keeps its settings in memory and writes them back when it exits. True when the file changed.
    /// </summary>
    public bool EnsureRunsInBackground()
    {
        var changed = false;
        foreach (var name in new[] { "MinimizeToTray", "CloseToTray" })
        {
            var e = _doc.Root!.Element(name);
            if (e is null) { _doc.Root.Add(e = new XElement(name)); changed = true; }
            if (!string.Equals(e.Value, "true", StringComparison.OrdinalIgnoreCase)) { e.Value = "true"; changed = true; }
        }
        return changed;
    }

    /// <summary>LS's Scale shortcut (#112): <c>Hotkey</c> and <c>HotkeyModifierKeys</c>, Ctrl+Alt+S when the file has none.</summary>
    public LsHotkey Hotkey => LsHotkey.Parse((string?)_doc.Root!.Element("Hotkey"), (string?)_doc.Root.Element("HotkeyModifierKeys"));

    /// <summary>Backs up the original file once, then writes atomically.</summary>
    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        var backup = Path + BackupSuffix;
        if (File.Exists(Path) && !File.Exists(backup)) File.Copy(Path, backup);
        var tmp = Path + ".tmp";
        _doc.Save(tmp, SaveOptions.DisableFormatting);
        File.Move(tmp, Path, overwrite: true);
    }

    public override string ToString() => _doc.ToString(SaveOptions.DisableFormatting);

    private static void Write(XElement p, LsOptions o, bool hdr, int autoScaleDelay, int refreshRate)
    {
        // Scale automatically once the game's window is in the foreground: no hotkey needed.
        var scaling = o.ScalingType != LsScalingType.Off || o.FrameGeneration != LsFrameGeneration.Off;
        Set(p, "AutoScale", Bool(scaling));
        Set(p, "AutoScaleDelay", Math.Max(0, autoScaleDelay).ToString(CultureInfo.InvariantCulture));

        Set(p, "ScalingType", ScalingTypeValues[o.ScalingType]);
        Set(p, "LS1Type", o.Ls1Type == LsLs1Type.Performance ? "PERFORMANCE" : "BALANCED");
        Set(p, "FSRType", o.FsrOptimized ? "OPTIMIZED" : "ORIGINAL");
        Set(p, "Anime4kType", Anime4KValues[o.Anime4KModel]);
        // LS keeps LS1's sharpness separately from the other scalers'.
        Set(p, o.ScalingType == LsScalingType.LS1 ? "LS1Sharpness" : "Sharpness", Int(o.Sharpness));
        Set(p, "ScalingMode", o.ScalingMode == LsScalingMode.Custom ? "Custom" : "Auto");
        Set(p, "ScalingFitMode", o.FitMode == LsFitMode.Fullscreen ? "Fullscreen" : "AspectRatio");
        Set(p, "ScaleFactor", o.Factor.ToString("0.##", CultureInfo.InvariantCulture));
        Set(p, "ResizeBeforeScaling", Bool(o.ResizeBeforeScaling));

        Set(p, "FrameGeneration", o.FrameGeneration switch
        {
            LsFrameGeneration.LSFG3 => "LSFG3",
            LsFrameGeneration.LSFG2 => "LSFG2",
            _ => "Off",
        });
        Set(p, "LSFG3Mode1", o.FrameGenMode == LsFrameGenMode.Adaptive ? "ADAPTIVE" : "FIXED");
        Set(p, "LSFG3Multiplier", o.Multiplier.ToString("0.##", CultureInfo.InvariantCulture));
        Set(p, "LSFG3Target", Int(o.TargetFps ?? refreshRate));
        Set(p, "LSFG2Mode", o.Multiplier >= 3 ? "X3" : "X2");
        Set(p, "LSFGFlowScale", Int(o.FlowScale));
        Set(p, "LSFGSize", o.FrameGenPerformance ? "PERFORMANCE" : "BALANCED");

        Set(p, "CaptureApi", o.CaptureApi == LsCaptureApi.WGC ? "WGC" : "DXGI");
        Set(p, "SyncMode", SyncModeValues[o.SyncMode]);
        Set(p, "VRS", Bool(o.VariableRateShading));
        Set(p, "HdrSupport", Bool(hdr));
        Set(p, "DrawFps", Bool(o.DrawFps));
    }

    private static LsOptions Read(XElement p)
    {
        string? V(string name) => (string?)p.Element(name);
        bool B(string name) => string.Equals(V(name), "true", StringComparison.OrdinalIgnoreCase);
        double D(string name, double fallback) =>
            double.TryParse(V(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
        T Lookup<T>(Dictionary<T, string> map, string? value, T fallback) where T : notnull =>
            map.FirstOrDefault(kv => string.Equals(kv.Value, value, StringComparison.OrdinalIgnoreCase)) is { Value: not null } kv ? kv.Key : fallback;

        var type = Lookup(ScalingTypeValues, V("ScalingType"), LsScalingType.Off);
        var target = (int)D("LSFG3Target", 0);
        return LsForm.Normalize(new LsOptions
        {
            Enabled = true,
            ScalingType = type,
            Ls1Type = V("LS1Type") == "PERFORMANCE" ? LsLs1Type.Performance : LsLs1Type.Balanced,
            FsrOptimized = V("FSRType") == "OPTIMIZED",
            Anime4KModel = Lookup(Anime4KValues, V("Anime4kType"), LsAnime4KModel.Small),
            Sharpness = (int)D(type == LsScalingType.LS1 ? "LS1Sharpness" : "Sharpness", 1),
            ScalingMode = V("ScalingMode") == "Custom" ? LsScalingMode.Custom : LsScalingMode.Auto,
            Factor = D("ScaleFactor", 1.2),
            FitMode = V("ScalingFitMode") == "Fullscreen" ? LsFitMode.Fullscreen : LsFitMode.AspectRatio,
            ResizeBeforeScaling = B("ResizeBeforeScaling"),
            FrameGeneration = V("FrameGeneration") switch
            {
                "LSFG3" => LsFrameGeneration.LSFG3,
                "LSFG2" => LsFrameGeneration.LSFG2,
                _ => LsFrameGeneration.Off,
            },
            FrameGenMode = V("LSFG3Mode1") == "ADAPTIVE" ? LsFrameGenMode.Adaptive : LsFrameGenMode.Fixed,
            Multiplier = D("LSFG3Multiplier", 2),
            TargetFps = target > 0 ? target : null,
            FlowScale = (int)D("LSFGFlowScale", 100),
            FrameGenPerformance = V("LSFGSize") == "PERFORMANCE",
            CaptureApi = V("CaptureApi") == "WGC" ? LsCaptureApi.WGC : LsCaptureApi.DXGI,
            SyncMode = Lookup(SyncModeValues, V("SyncMode"), LsSyncMode.Default),
            VariableRateShading = B("VRS"),
            DrawFps = B("DrawFps"),
        });
    }

    private static void Set(XElement profile, string name, string value)
    {
        var e = profile.Element(name);
        if (e is null) profile.Add(new XElement(name, value));
        else e.Value = value;
    }

    private static string Bool(bool b) => b ? "true" : "false";
    private static string Int(int i) => i.ToString(CultureInfo.InvariantCulture);
}
