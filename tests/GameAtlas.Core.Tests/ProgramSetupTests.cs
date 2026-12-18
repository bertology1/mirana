using GameAtlas.Core.OtherPlatforms;

namespace GameAtlas.Core.Tests;

/// <summary>#322: Add launcher › Program setup checks a program's system files in its own folders.</summary>
public class ProgramSetupTests
{
    private static ProgramSetup.Places In(TempDir t) => new(
        Path.Combine(t.Path, "Documents"), Path.Combine(t.Path, "Local"), File.Exists, Directory.Exists,
        folder => Directory.EnumerateFiles(folder).Select(f => new FileInfo(f).Length));

    private static void Make(string path, long bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var f = File.Create(path);
        f.SetLength(bytes);
    }

    [Fact]
    public void DuckStationNeverOpenedIsNotSetUp()
    {
        using var t = new TempDir();
        var exe = Path.Combine(t.Path, "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
        Assert.True(ProgramSetup.NeedsSystemFiles(exe));
        Assert.Equal(SetupState.NotOpenedYet, ProgramSetup.Check(exe, In(t)));
    }

    [Fact]
    public void DuckStationOpenedWithoutSystemFilesIsMissing()
    {
        using var t = new TempDir();
        var exe = Path.Combine(t.Path, "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
        Directory.CreateDirectory(Path.Combine(t.Path, "Documents", "DuckStation", "bios"));
        Make(Path.Combine(t.Path, "Documents", "DuckStation", "bios", "readme.txt"), 100); // too small to be a system file
        Assert.Equal(SetupState.Missing, ProgramSetup.Check(exe, In(t)));
    }

    [Fact]
    public void DuckStationWithSystemFilesIsReady()
    {
        using var t = new TempDir();
        var exe = Path.Combine(t.Path, "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
        Make(Path.Combine(t.Path, "Local", "DuckStation", "bios", "system.bin"), 512 * 1024);
        Assert.Equal(SetupState.Ready, ProgramSetup.Check(exe, In(t)));
    }

    [Fact]
    public void APortableCopyKeepsItsFilesBesideTheProgram()
    {
        using var t = new TempDir();
        var folder = Path.Combine(t.Path, "Programs", "PCSX2");
        var exe = Path.Combine(folder, "pcsx2-qt.exe");
        Make(Path.Combine(folder, "portable.ini"), 1);
        Assert.Equal(SetupState.Missing, ProgramSetup.Check(exe, In(t)));
        Make(Path.Combine(folder, "bios", "system.bin"), 4 * 1024 * 1024);
        Assert.Equal(SetupState.Ready, ProgramSetup.Check(exe, In(t)));
    }

    [Fact]
    public void OtherProgramsAreUnknownAndOnlyExplained()
    {
        using var t = new TempDir();
        var exe = Path.Combine(t.Path, "Programs", "PPSSPP", "PPSSPPWindows64.exe");
        Assert.False(ProgramSetup.NeedsSystemFiles(exe));
        Assert.Equal(SetupState.Unknown, ProgramSetup.Check(exe, In(t)));
        Assert.Null(ProgramSetup.FailureHint("PPSSPP", SetupState.Unknown));
        Assert.Equal("Set up PPSSPP first", ProgramSetup.Status("PPSSPP", exe, SetupState.Unknown).Title);
    }

    [Fact]
    public void MessagesNameTheProgramAndItsMenu()
    {
        var exe = @"C:\Programs\DuckStation\duckstation-qt-x64-ReleaseLTCG.exe";
        Assert.Equal(("DuckStation has no system files yet",
                "It can't open games without them. Open DuckStation, go to Settings › BIOS and choose the folder with your PlayStation's system files."),
            ProgramSetup.Status("DuckStation", exe, SetupState.Missing));
        Assert.Equal("DuckStation is set up", ProgramSetup.Status("DuckStation", exe, SetupState.Ready).Title);
        Assert.StartsWith("DuckStation has no system files yet", ProgramSetup.FailureHint("DuckStation", SetupState.Missing));
        Assert.Null(ProgramSetup.FailureHint("DuckStation", SetupState.Ready));
    }
}
