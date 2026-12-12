using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#122: finding Lossless Scaling through Steam's own files, never by launching anything.</summary>
public class LsLocatorTests
{
    private static (TempDir T, FakeRegistry Reg, string Steam) Steam(params (string Key, string Path, string[] Apps)[] libraries)
    {
        var t = new TempDir();
        var steam = Path.Combine(t.Path, "Steam");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        var body = string.Join(" ", libraries.Select(l => $"\"{l.Key}\" {{ \"path\" \"{l.Path}\" \"apps\" {{ {string.Join(" ", l.Apps.Select(a => $"\"{a}\" \"1000\""))} }} }}"));
        t.Write("Steam/steamapps/libraryfolders.vdf", $"\"libraryfolders\" {{ {body} }}");
        var reg = new FakeRegistry();
        reg.Keys[@"Software\Valve\Steam"] = new() { ["SteamPath"] = steam.Replace('\\', '/') };
        return (t, reg, steam);
    }

    private static void InstallLs(TempDir t, string library, string build = "17890123", bool exe = true)
    {
        t.Write(Path.Combine(library, "steamapps", "appmanifest_993090.acf"),
            $"\"AppState\" {{ \"appid\" \"993090\" \"name\" \"Lossless Scaling\" \"installdir\" \"Lossless Scaling\" \"buildid\" \"{build}\" }}");
        if (exe) t.Touch(Path.Combine(library, "steamapps", "common", "Lossless Scaling", "LosslessScaling.exe"));
    }

    private static LsLocator Locator(FakeRegistry reg, string localAppData) => new(reg, _ => new Version(3, 2, 2, 0), localAppData);

    [Fact]
    public void Finds_it_in_the_main_library()
    {
        var (t, reg, steam) = Steam(("0", "", ["228980", "993090"]));
        using (t)
        {
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{steam}\" \"apps\" {{ \"228980\" \"1\" \"993090\" \"2\" }} }} }}");
            InstallLs(t, "Steam");
            var install = Locator(reg, Path.Combine(t.Path, "AppData")).Locate();
            Assert.NotNull(install);
            Assert.Equal(Path.Combine(steam, "steamapps", "common", "Lossless Scaling", "LosslessScaling.exe"), install.ExePath);
            Assert.Equal(new Version(3, 2, 2, 0), install.FileVersion);
            Assert.Equal("17890123", install.SteamBuildId);
            Assert.False(install.SettingsExists);
        }
    }

    [Fact]
    public void Finds_it_in_a_second_library_on_another_drive_among_three()
    {
        var t0 = new TempDir();
        var dLib = Path.Combine(t0.Path, "D", "SteamLibrary");
        var eLib = Path.Combine(t0.Path, "E", "Games");
        var (t, reg, steam) = Steam(("0", "MAIN", ["228980", "620"]), ("1", dLib, ["993090", "1145360"]), ("2", eLib, ["292030"]));
        using (t) using (t0)
        {
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf")).Replace("MAIN", steam));
            InstallLs(t0, Path.Combine("D", "SteamLibrary"));
            t.Write("AppData/Lossless Scaling/Settings.xml", "<Settings />");
            var install = Locator(reg, Path.Combine(t.Path, "AppData")).Locate();
            Assert.NotNull(install);
            Assert.StartsWith(dLib, install.ExePath);
            Assert.True(install.SettingsExists);
        }
    }

    [Fact]
    public void Not_installed_without_steam_without_993090_or_without_the_exe()
    {
        using var empty = new TempDir();
        Assert.Null(Locator(new FakeRegistry(), empty.Path).Locate()); // no Steam

        var (t, reg, steam) = Steam(("0", "", ["620"]));
        using (t)
        {
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{steam}\" \"apps\" {{ \"620\" \"1\" }} }} }}");
            Assert.Null(Locator(reg, t.Path).Locate()); // 993090 in no library

            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{steam}\" \"apps\" {{ \"993090\" \"1\" }} }} }}");
            InstallLs(t, "Steam", exe: false);
            Assert.Null(Locator(reg, t.Path).Locate()); // manifest but no exe
        }
    }

    [Fact]
    public void Parses_libraries_and_their_apps()
    {
        var libs = LsLocator.ParseLibraries("""
            "libraryfolders"
            {
                "0" { "path" "C:\\Program Files (x86)\\Steam" "apps" { "228980" "1" "620" "2" } }
                "1" { "path" "D:\\SteamLibrary" "label" "" "apps" { "993090" "3" } }
                "2" { "path" "E:\\Games" "apps" { } }
            }
            """);
        Assert.Equal(3, libs.Count);
        Assert.Equal(@"D:\SteamLibrary", libs[1].Path);
        Assert.Contains("993090", libs[1].Apps);
        Assert.Empty(libs[2].Apps);
    }
}
