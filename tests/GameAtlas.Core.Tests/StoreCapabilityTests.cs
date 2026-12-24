using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#373-#377: Game Atlas works without the capabilities the Microsoft Store denied.</summary>
public class StoreCapabilityTests
{
    private static string Src()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "src");
    }

    [Fact]
    public void The_manifest_asks_for_full_trust_and_none_of_the_denied_capabilities()
    {
        var manifest = File.ReadAllText(Path.Combine(Src(), "GameAtlas.App", "Package.appxmanifest"));
        Assert.Contains("runFullTrust", manifest);
        foreach (var denied in new[] { "packageQuery", "packageManagement", "unvirtualizedResources", "virtualization" })
            Assert.DoesNotContain(denied, manifest);
    }

    [Fact]
    public void Only_the_test_builds_updater_uses_the_package_manager()
    {
        var users = Directory.EnumerateFiles(Src(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && File.ReadAllText(f).Contains("new PackageManager("))
            .Select(Path.GetFileName);
        Assert.Equal(["TestUpdater.cs"], users); // compiled only with TEST_UPDATES, never into the Store package
    }

    [Fact]
    public void The_makers_app_is_found_in_windows_app_list()
    {
        var crate = new AppsFolderItem("Armoury Crate SE", "B9ECED6F.ArmouryCrateSE_qmba6cd70vzyy!App");
        var space = new AppsFolderItem("Legion Space", @"{6D809377-6AF0-444B-8957-A3773F02200E}\Lenovo\LegionSpace\LegionSpace.exe");
        var help = new AppsFolderItem("Legion Space Help", "http://x");
        Assert.True(crate.IsPackaged);
        Assert.False(space.IsPackaged);
        Assert.Equal(crate, StartMenuItems.MakerApp([space, crate]));
        Assert.Equal(space, StartMenuItems.MakerApp([help, space]));
        Assert.Null(StartMenuItems.MakerApp([help, new("Notepad", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App")]));
    }
}
