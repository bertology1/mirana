using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>What Game Atlas may do with Lossless Scaling's Settings.xml (#124).</summary>
public enum LsWriteGate
{
    /// <summary>A tested LS version and every element Game Atlas relies on is there.</summary>
    Writable,
    /// <summary>An untested LS version (shown read-only), or a file that is missing an element Game Atlas relies on.</summary>
    ReadOnly,
    /// <summary>Empty, truncated or not XML: LS itself resets every setting when it meets such a file.</summary>
    Corrupt,
    /// <summary>No Settings.xml yet: LS writes it the first time it runs.</summary>
    Missing,
}

/// <summary>One LS game profile as read (#124). Values are LS's own spellings; an unknown value stays a plain string.</summary>
public sealed record LsProfile(
    int Index,
    string Title,
    string? Filter,
    bool AutoScale,
    int AutoScaleDelay,
    string FrameGeneration,
    string Mode,
    double Multiplier,
    int TargetFps,
    int FlowScale,
    string Size,
    string? AtlasId,
    LsScalingValues? Scaling = null)
{
    /// <summary>The first profile is LS's default; its title is stored localised (seen as 預設), so never match it by title.</summary>
    public bool IsDefault => Index == 0;
    public bool FrameGenOn => !FrameGeneration.Equals("Off", StringComparison.OrdinalIgnoreCase) && FrameGeneration.Length > 0;
    public bool Adaptive => Mode.Equals("ADAPTIVE", StringComparison.OrdinalIgnoreCase);
    public bool PerformanceMode => Size.Equals("PERFORMANCE", StringComparison.OrdinalIgnoreCase);
    /// <summary>The exe names the app filter lists (LS separates them with ';' and also accepts paths and window titles).</summary>
    public IEnumerable<string> FilterParts =>
        (Filter ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>The global keys and profiles Game Atlas reads from Settings.xml.</summary>
public sealed record LsSettingsSnapshot(
    string? Hotkey,
    string? HotkeyModifierKeys,
    bool StartAsAdmin,
    bool StartAtWindowsStartup,
    bool MinimizeToTray,
    bool CloseToTray,
    IReadOnlyList<LsProfile> Profiles);

/// <summary>A read of Settings.xml: the gate, what was read, and why it isn't writable.</summary>
public sealed record LsReadResult(LsWriteGate Gate, LsSettingsSnapshot? Settings, IReadOnlyList<string> Missing, string? Problem)
{
    public bool CanWrite => Gate == LsWriteGate.Writable;
}

/// <summary>
/// The element paths Game Atlas relies on, per tested LS version (#124). LS has no API and its settings format can change
/// with any Steam update (keys already carry version suffixes such as LSFG3Mode1), so Game Atlas only writes on versions
/// it has tested and whose file has every one of these. Checked against a real LS 3.2 file: docs/ls-schema-3.2.2.0.md.
/// </summary>
public static class LsSchema
{
    /// <summary>LS versions Game Atlas has been tested with. Update per LS release after checking the schema doc.</summary>
    public static readonly IReadOnlySet<string> TestedVersions = new HashSet<string> { "3.2.2.0" };

    public static readonly IReadOnlyList<string> GlobalElements =
        ["Hotkey", "HotkeyModifierKeys", "StartAsAdmin", "StartAtWindowsStartup", "MinimizeToTray", "CloseToTray", "GameProfiles"];

    /// <summary>Every profile has these (the default profile has no Filter, so Filter isn't required).</summary>
    public static readonly IReadOnlyList<string> ProfileElements =
        ["Title", "AutoScale", "AutoScaleDelay", "FrameGeneration", "LSFG3Mode1", "LSFG3Multiplier", "LSFG3Target", "LSFGFlowScale", "LSFGSize"];

    public static bool IsTested(Version version) => TestedVersions.Contains(version.ToString());

    /// <summary>The element paths that are missing, e.g. "Settings/GameProfiles/Profile[2]/LSFG3Mode1". Empty when valid.</summary>
    public static IReadOnlyList<string> Validate(XDocument doc)
    {
        var missing = new List<string>();
        var root = doc.Root;
        if (root is null || root.Name.LocalName != "Settings") return ["Settings"];
        foreach (var name in GlobalElements)
            if (root.Element(name) is null) missing.Add($"Settings/{name}");
        var profiles = root.Element("GameProfiles")?.Elements("Profile").ToList() ?? [];
        if (root.Element("GameProfiles") is not null && profiles.Count == 0) missing.Add("Settings/GameProfiles/Profile");
        for (var i = 0; i < profiles.Count; i++)
            foreach (var name in ProfileElements)
                if (profiles[i].Element(name) is null) missing.Add($"Settings/GameProfiles/Profile[{i + 1}]/{name}");
        return missing;
    }
}

/// <summary>
/// Reads Settings.xml with <see cref="XDocument"/> (never XmlSerializer, so elements Game Atlas doesn't know survive a
/// write untouched) and decides whether Game Atlas may write it (#124).
/// </summary>
public static class LsSettingsReader
{
    /// <summary>The attribute that marks a profile Game Atlas owns, when LS keeps unknown attributes (#126, #130).</summary>
    public static readonly XName AtlasIdAttribute = XName.Get("id", "urn:gameatlas");

    public static LsReadResult Read(string path, Version lsVersion, bool allowUntested = false)
    {
        if (!File.Exists(path)) return new LsReadResult(LsWriteGate.Missing, null, [], "Lossless Scaling hasn't written its settings yet");
        string text;
        try { text = LsXmlFile.ReadText(path).Text; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new LsReadResult(LsWriteGate.ReadOnly, null, [], e.Message); }
        return Parse(text, lsVersion, allowUntested);
    }

    public static LsReadResult Parse(string text, Version lsVersion, bool allowUntested = false)
    {
        if (!TryLoad(text, out var doc, out var problem)) return new LsReadResult(LsWriteGate.Corrupt, null, [], problem);
        var missing = LsSchema.Validate(doc!);
        var snapshot = Snapshot(doc!);
        if (missing.Count > 0) return new LsReadResult(LsWriteGate.ReadOnly, snapshot, missing, "The settings file is missing parts Game Atlas needs");
        if (!LsSchema.IsTested(lsVersion) && !allowUntested)
            return new LsReadResult(LsWriteGate.ReadOnly, snapshot, [], $"Lossless Scaling {lsVersion} hasn't been tested with Game Atlas");
        return new LsReadResult(LsWriteGate.Writable, snapshot, [], null);
    }

    /// <summary>Loads the text, keeping whitespace. False for an empty file, a parse error or a missing root.</summary>
    public static bool TryLoad(string text, out XDocument? doc, out string? problem)
    {
        doc = null;
        problem = null;
        if (string.IsNullOrWhiteSpace(text)) { problem = "The settings file is empty"; return false; }
        try { doc = XDocument.Parse(text, LoadOptions.PreserveWhitespace); }
        catch (XmlException e) { problem = $"The settings file can't be read: {e.Message}"; return false; }
        if (doc.Root is null) { problem = "Root element is missing"; return false; }
        return true;
    }

    public static LsSettingsSnapshot Snapshot(XDocument doc)
    {
        var root = doc.Root!;
        var profiles = root.Element("GameProfiles")?.Elements("Profile").Select((p, i) => Profile(p, i)).ToList() ?? [];
        return new LsSettingsSnapshot(
            (string?)root.Element("Hotkey"), (string?)root.Element("HotkeyModifierKeys"),
            Bool(root.Element("StartAsAdmin")), Bool(root.Element("StartAtWindowsStartup")),
            Bool(root.Element("MinimizeToTray")), Bool(root.Element("CloseToTray")), profiles);
    }

    public static LsProfile Profile(XElement p, int index) => new(
        index,
        (string?)p.Element("Title") ?? "",
        (string?)p.Element("Filter") is { Length: > 0 } f ? f : null,
        Bool(p.Element("AutoScale")),
        Int(p.Element("AutoScaleDelay")),
        (string?)p.Element("FrameGeneration") ?? "",
        (string?)p.Element("LSFG3Mode1") ?? "",
        Double(p.Element("LSFG3Multiplier")),
        Int(p.Element("LSFG3Target")),
        Int(p.Element("LSFGFlowScale")),
        (string?)p.Element("LSFGSize") ?? "",
        (string?)p.Attribute(AtlasIdAttribute),
        new LsScalingValues(
            (string?)p.Element("ScalingType"), (string?)p.Element("LS1Type"),
            p.Element("LS1Sharpness") is { } ls1 ? Int(ls1) : null, p.Element("Sharpness") is { } sh ? Int(sh) : null,
            (string?)p.Element("ScalingMode"), (string?)p.Element("ScalingFitMode")));

    private static bool Bool(XElement? e) => bool.TryParse((string?)e, out var b) && b;
    private static int Int(XElement? e) => int.TryParse((string?)e, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    private static double Double(XElement? e) => double.TryParse((string?)e, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
}

/// <summary>
/// Settings.xml as text, so a write keeps everything Game Atlas didn't change byte for byte (#125): the same encoding
/// (with or without a BOM), the same declaration and whatever sits before and after the root element.
/// </summary>
public sealed record LsXmlFile(string Text, bool Bom)
{
    public static LsXmlFile ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        return new LsXmlFile(new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)), bom);
    }

    /// <summary>The document as text: the original prolog and epilogue around the root, the root without reformatting.</summary>
    public string Render(XDocument doc)
    {
        var name = doc.Root!.Name.LocalName;
        var start = Text.IndexOf("<" + name, StringComparison.Ordinal);
        var prolog = start > 0 ? Text[..start] : "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n";
        var close = "</" + name + ">";
        var end = Text.LastIndexOf(close, StringComparison.Ordinal);
        var epilogue = end >= 0 ? Text[(end + close.Length)..] : "";
        return prolog + doc.Root.ToString(SaveOptions.DisableFormatting) + epilogue;
    }

    public byte[] Encode(string text)
    {
        var body = new UTF8Encoding(false).GetBytes(text);
        return Bom ? [0xEF, 0xBB, 0xBF, .. body] : body;
    }
}
