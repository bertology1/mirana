namespace GameAtlas.Core.OtherPlatforms;

/// <summary>What Game Atlas could tell about a program's own one-time setup (#322).</summary>
public enum SetupState
{
    /// <summary>Game Atlas doesn't know this program's setup: the step only explains it.</summary>
    Unknown,
    /// <summary>The program has never been opened on this PC (no settings folder yet).</summary>
    NotOpenedYet,
    /// <summary>Opened before, but its system files folder has none.</summary>
    Missing,
    Ready,
}

/// <summary>
/// Add launcher › Program setup (#322): some programs can't open any game until their own first-time setup is done,
/// such as the console's system files the user copies from their own console. DuckStation without them closes straight
/// away, which the test launch reported as "The program closed straight away". Game Atlas only looks for the files in the
/// program's own folders and opens the program for the user to finish the setup there; it never provides, downloads or
/// copies system files.
/// </summary>
public static class ProgramSetup
{
    /// <summary>A recognised program that needs system files: where its settings live and what a system file looks like.</summary>
    private sealed record Needs(string Console, string FolderName, string[] PortableMarkers, string SettingsMenu, long MinimumBytes);

    private static readonly Dictionary<string, Needs> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DuckStation"] = new("PlayStation", "DuckStation", ["portable.txt", "settings.ini"], "Settings › BIOS", 512 * 1024),
        ["PCSX2"] = new("PlayStation 2", "PCSX2", ["portable.ini", "portable.txt"], "Settings › BIOS", 1024 * 1024),
    };

    /// <summary>The places to look, so tests can point them at a temporary folder.</summary>
    public sealed record Places(string Documents, string LocalAppData, Func<string, bool> FileExists, Func<string, bool> FolderExists,
        Func<string, IEnumerable<long>> FileSizes);

    public static Places Real() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        File.Exists, Directory.Exists,
        folder => Directory.EnumerateFiles(folder).Select(f => new FileInfo(f).Length));

    /// <summary>True when Game Atlas knows this program needs its own setup before it opens games.</summary>
    public static bool NeedsSystemFiles(string? programPath) =>
        LaunchPresets.For(programPath) is { } preset && Known.ContainsKey(preset.Name);

    public static SetupState Check(string? programPath, Places places)
    {
        if (LaunchPresets.For(programPath) is not { } preset || !Known.TryGetValue(preset.Name, out var needs)) return SetupState.Unknown;
        var exeFolder = Path.GetDirectoryName(programPath!) ?? "";
        var homes = new List<string>();
        if (needs.PortableMarkers.Any(m => places.FileExists(Path.Combine(exeFolder, m)))) homes.Add(exeFolder);
        homes.Add(Path.Combine(places.Documents, needs.FolderName));
        homes.Add(Path.Combine(places.LocalAppData, needs.FolderName));
        var opened = false;
        foreach (var home in homes.Where(places.FolderExists))
        {
            opened = true;
            var folder = Path.Combine(home, "bios");
            try
            {
                if (places.FolderExists(folder) && places.FileSizes(folder).Any(size => size >= needs.MinimumBytes)) return SetupState.Ready;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return opened ? SetupState.Missing : SetupState.NotOpenedYet;
    }

    /// <summary>The Program setup step's status row: title and detail.</summary>
    public static (string Title, string Detail) Status(string programName, string? programPath, SetupState state)
    {
        var needs = LaunchPresets.For(programPath) is { } p && Known.TryGetValue(p.Name, out var n) ? n : null;
        return state switch
        {
            SetupState.Ready => ($"{programName} is set up", $"Its {needs?.Console} system files are in place."),
            SetupState.NotOpenedYet => ($"{programName} hasn't been set up yet",
                $"Open it and follow its first-time setup. It asks for the system files from your own {needs?.Console}."),
            SetupState.Missing => ($"{programName} has no system files yet",
                $"It can't open games without them. Open {programName}, go to {needs?.SettingsMenu} and choose the folder with your {needs?.Console}'s system files."),
            _ => ($"Set up {programName} first",
                "If it has a first-time setup (some programs need your console's system files), open it and finish that, then come back."),
        };
    }

    /// <summary>
    /// The test launch failed (or a game closed straight away) and the program isn't set up: what to say instead of the
    /// general "closed straight away". Null when the setup looks fine or Game Atlas can't tell.
    /// </summary>
    public static string? FailureHint(string programName, SetupState state, bool fromLibrary = false)
    {
        var where = fromLibrary ? "In Settings › Library › Other platforms, open the launcher and go to Program setup" : "Go back to Program setup";
        return state switch
        {
            SetupState.NotOpenedYet => $"{programName} hasn't been set up yet. {where}, open {programName} and finish its first-time setup.",
            SetupState.Missing => $"{programName} has no system files yet, so it can't open games. {where} and open {programName} to add them.",
            _ => null,
        };
    }
}
