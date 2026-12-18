using System.ComponentModel;

namespace GameAtlas.Core.OtherPlatforms;

public enum AddLauncherStep { Program, Platform, ProgramSetup, GameFolder, FileTypes, LaunchOptions, TestAndAdd }

/// <summary>
/// Settings › Other platforms › Add launcher (#306): seven steps, one question each (Program setup from #322). Y moves on, B steps back; nothing is
/// saved until <see cref="Build"/> on the last step. Also used for Edit, starting from a launcher's values.
/// </summary>
public sealed class AddLauncherFlow
{
    public static readonly IReadOnlyList<AddLauncherStep> Steps = Enum.GetValues<AddLauncherStep>();
    public const string Disclaimer = "Game Atlas doesn't install programs or provide game files. Add programs and games you already own.";

    public AddLauncherStep Step { get; private set; }
    public string? ProgramPath { get; private set; }
    public string? ProgramName { get; private set; }
    public string? Platform { get; private set; }
    public string? Folder { get; set; }
    public List<string> FileTypes { get; private set; } = [];
    public string Arguments { get; set; } = OtherLaunch.DefaultArguments;
    /// <summary>The launcher being edited; null for a new one.</summary>
    public string? EditingId { get; }
    /// <summary>The user changed File types or Launch options themselves: a new program or platform won't overwrite them.</summary>
    private bool _customised;

    public AddLauncherFlow() { }

    public AddLauncherFlow(Launcher existing)
    {
        EditingId = existing.Id;
        ProgramPath = existing.ProgramPath;
        ProgramName = existing.ProgramName;
        Platform = existing.Platform;
        Folder = existing.Folder;
        FileTypes = existing.FileTypes.ToList();
        Arguments = existing.Arguments;
        _customised = true;
    }

    public int Number => (int)Step + 1;
    public string Progress => $"ADD LAUNCHER · {Number} OF {Steps.Count}";
    public bool IsLast => Step == AddLauncherStep.TestAndAdd;

    public static string Title(AddLauncherStep step) => step switch
    {
        AddLauncherStep.Program => "Program",
        AddLauncherStep.Platform => "Platform",
        AddLauncherStep.ProgramSetup => "Program setup",
        AddLauncherStep.GameFolder => "Game folder",
        AddLauncherStep.FileTypes => "File types",
        AddLauncherStep.LaunchOptions => "Launch options",
        _ => "Test and add",
    };

    public static string Question(AddLauncherStep step) => step switch
    {
        AddLauncherStep.Program => "Which program opens these games?",
        AddLauncherStep.Platform => "Which platform are the games for?",
        AddLauncherStep.ProgramSetup => "Is the program set up?",
        AddLauncherStep.GameFolder => "Where are the game files?",
        AddLauncherStep.FileTypes => "Which files are games?",
        AddLauncherStep.LaunchOptions => "How does the program open a game?",
        _ => "Test and add",
    };

    public static string Help(AddLauncherStep step) => step switch
    {
        AddLauncherStep.Program => "Pick the program's .exe. It must already be installed on this PC.",
        AddLauncherStep.Platform => "Shown as a badge on each game.",
        AddLauncherStep.ProgramSetup => "Some programs need a one-time setup of their own before they open games. Finish it in the program, then come back.",
        AddLauncherStep.GameFolder => "Pick the folder that holds this platform's games. Subfolders are included.",
        AddLauncherStep.FileTypes => "Only these file types become games.",
        AddLauncherStep.LaunchOptions => "Most programs need nothing here. {file} is replaced by the game file.",
        _ => "Test before adding anything.",
    };

    /// <summary>The program step: a recognised program fills in File types and Launch options (unless already changed).</summary>
    public void SetProgram(string path, string? productName = null)
    {
        ProgramPath = path;
        ProgramName = LaunchPresets.For(path)?.Name ?? OtherLaunch.ProgramNameFrom(path, productName);
        if (Platform is null && LaunchPresets.SuggestedPlatform(path) is { } suggested) Platform = suggested;
        FillDefaults();
    }

    public void SetPlatform(string platform)
    {
        Platform = platform;
        FillDefaults();
    }

    public void SetFileTypes(IEnumerable<string> types)
    {
        FileTypes = types.Select(GameFiles.Normalize).Where(t => t.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _customised = true;
    }

    public void ToggleFileType(string type)
    {
        type = GameFiles.Normalize(type);
        if (FileTypes.RemoveAll(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)) == 0) FileTypes.Add(type);
        _customised = true;
    }

    public void SetArguments(string arguments)
    {
        Arguments = string.IsNullOrWhiteSpace(arguments) ? OtherLaunch.DefaultArguments : arguments.Trim();
        _customised = true;
    }

    private void FillDefaults()
    {
        if (_customised) return;
        (FileTypes, Arguments) = LaunchPresets.Defaults(ProgramPath, Platform);
    }

    /// <summary>The File types step's choices: the platform's and the program's first, then the ones already ticked.</summary>
    public IReadOnlyList<string> FileTypeChoices()
    {
        var list = new List<string>();
        void Add(IEnumerable<string> types) { foreach (var t in types) if (!list.Contains(t, StringComparer.OrdinalIgnoreCase)) list.Add(t); }
        if (LaunchPresets.For(ProgramPath) is { } p) Add(p.FileTypes);
        if (Platforms.Find(Platform) is { } info) Add(info.FileTypes);
        Add(FileTypes);
        return list;
    }

    /// <summary>Why Y can't move on from the current step, or null when it can.</summary>
    public string? Blocker(Func<string, bool> fileExists, Func<string, bool> folderExists) => Step switch
    {
        AddLauncherStep.Program when ProgramPath is null => "Pick the program's .exe first.",
        AddLauncherStep.Program when !fileExists(ProgramPath!) => "That program isn't there any more. Pick it again.",
        AddLauncherStep.Platform when Platform is null => "Pick a platform first.",
        AddLauncherStep.GameFolder when Folder is null => "Pick the folder with the game files first.",
        AddLauncherStep.GameFolder when !folderExists(Folder!) => "That folder can't be reached. Pick another one.",
        AddLauncherStep.FileTypes when FileTypes.Count == 0 => "Tick at least one file type.",
        AddLauncherStep.LaunchOptions when !Arguments.Contains(OtherLaunch.FilePlaceholder, StringComparison.OrdinalIgnoreCase) =>
            "Add {file} where the game file goes.",
        _ => null,
    };

    /// <summary>Y: the next step, when this one is answered. Returns false (and stays) when it can't move on.</summary>
    public bool Next(Func<string, bool> fileExists, Func<string, bool> folderExists)
    {
        if (IsLast || Blocker(fileExists, folderExists) is not null) return false;
        Step++;
        return true;
    }

    /// <summary>B: the previous step. False on the first step: the caller asks before leaving.</summary>
    public bool Back()
    {
        if (Step == AddLauncherStep.Program) return false;
        Step--;
        return true;
    }

    /// <summary>Jumps to an earlier step (the step tracker), never past the current one.</summary>
    public void GoTo(AddLauncherStep step)
    {
        if (step < Step) Step = step;
    }

    /// <summary>The launcher as it would be saved. Only on the last step.</summary>
    public Launcher Build()
    {
        if (!IsLast) throw new InvalidOperationException("Not on the last step");
        return new Launcher
        {
            Id = EditingId ?? Launcher.NewId(),
            ProgramPath = ProgramPath!,
            ProgramName = ProgramName ?? OtherLaunch.ProgramNameFrom(ProgramPath!),
            Platform = Platform!,
            Folder = Folder!,
            FileTypes = FileTypes.ToList(),
            Arguments = Arguments,
        };
    }

    /// <summary>"Found 42 games · 3 games with several discs, merged into folders · 2 files skipped (not a listed file type)".</summary>
    public static IReadOnlyList<string> Summary(GameFileScan scan)
    {
        if (scan.FolderMissing) return ["The folder can't be reached."];
        var lines = new List<string> { scan.Games.Count == 1 ? "Found 1 game" : $"Found {scan.Games.Count} games" };
        if (scan.SeveralDiscs > 0)
            lines.Add(scan.SeveralDiscs == 1 ? "1 game with several discs, merged into one" : $"{scan.SeveralDiscs} games with several discs, merged into one each");
        if (scan.Skipped > 0)
            lines.Add(scan.Skipped == 1 ? "1 file skipped (not a listed file type)" : $"{scan.Skipped} files skipped (not a listed file type)");
        return lines;
    }

    public static string AddButton(GameFileScan scan) =>
        scan.Games.Count == 1 ? "Scan and add 1 game" : $"Scan and add {scan.Games.Count} games";
}

/// <summary>#311: where the game went when the process Game Atlas started closed straight away.</summary>
public enum TestHandOff
{
    /// <summary>Nowhere seen: the program really closed.</summary>
    None,
    /// <summary>A new process from the program's folder took over and kept running (a launcher stub, a restart).</summary>
    NewProcess,
    /// <summary>A copy of the program was already open and got the game (single-instance programs).</summary>
    AlreadyOpen,
}

/// <summary>The Test and add step's test launch (#306): open one game, then close the program again.</summary>
public static class TestLaunch
{
    /// <summary>
    /// #311: the command as it was run, for the log and the failure's Advanced line:
    /// <c>"D:\Apps\DuckStation\duckstation.exe" -batch -fullscreen "D:\Games\PS1\Xenogears (Disc 1).cue"</c>.
    /// </summary>
    public static string CommandLine(string program, IEnumerable<string> arguments) =>
        string.Join(" ", new[] { program }.Concat(arguments).Select(Quote));

    private static string Quote(string part) =>
        part.Length > 0 && part.IndexOfAny([' ', '\t', '"']) < 0 ? part : "\"" + part.Replace("\"", "\\\"") + "\"";

    /// <summary>#311: after a failed test, Test launch again is the primary, focused row and adding is "Add anyway".</summary>
    public static string AddLabel(bool testFailed, GameFileScan scan, bool editing) =>
        testFailed ? "Add anyway"
        : editing ? $"Save and add {(scan.Games.Count == 1 ? "1 game" : $"{scan.Games.Count} games")}"
        : AddLauncherFlow.AddButton(scan);

    /// <summary>How long the program must keep running for the test to count: a program that closes before this failed.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(4);

    /// <param name="startError">Starting the process threw.</param>
    /// <param name="exitedEarly">The program closed by itself within <see cref="Settle"/>.</param>
    /// <param name="handOff">#311: the process Game Atlas started passed the game on: to a new process of the program
    /// (still running: it opened), or to a copy of the program that was already open.</param>
    public static (bool Ok, string Title, string Detail) Judge(string gameTitle, string programName, Exception? startError, bool exitedEarly, int? exitCode,
        TestHandOff handOff = TestHandOff.None)
    {
        if (startError is null && handOff == TestHandOff.NewProcess)
            return (true, "Test launch worked", $"Opened \"{gameTitle}\" with {programName} and closed it again.");
        if (startError is null && handOff == TestHandOff.AlreadyOpen)
            return (true, $"Sent to the open {programName}", $"{programName} was already open, so \"{gameTitle}\" opened there. Game Atlas left it open.");
        if (startError is Win32Exception { NativeErrorCode: 2 or 3 })
            return (false, "Program not found", "Go back to Program and pick it again.");
        if (startError is Win32Exception { NativeErrorCode: 1223 })
            return (false, "Test launch cancelled", "Windows asked for permission and it was turned down. Try again.");
        if (startError is not null)
            return (false, "The program didn't start", startError.Message);
        if (exitedEarly && exitCode is not 0)
            return (false, "The program closed straight away",
                $"It stopped{(exitCode is { } c ? $" (code {c})" : "")} without opening \"{gameTitle}\". Check Launch options and File types.");
        if (exitedEarly)
            return (false, "The program closed straight away", $"\"{gameTitle}\" may not have opened. Check Launch options, then test again.");
        return (true, "Test launch worked", $"Opened \"{gameTitle}\" with {programName} and closed it again.");
    }
}
