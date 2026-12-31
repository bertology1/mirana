using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Tests;

public class SteamInstallerTests
{
    private const long GB = 1L << 30;

    private static string TempLibrary()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ga-steam-" + Guid.NewGuid().ToString("N"), "steamapps");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Steam_is_asked_with_its_own_command_and_the_librarys_number()
    {
        Assert.Equal(["-silent", "+app_install", "570", "1"], SteamInstaller.Command("570", 1));
        Assert.Equal(["-silent", "+app_install", "570"], SteamInstaller.Command("570", null));
        Assert.Null(SteamInstaller.Command("570 +quit", 0)); // never anything but a number
        Assert.Null(SteamInstaller.Command("", 0));
    }

    [Fact]
    public void A_librarys_number_is_its_key_in_steams_list()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "C:\\Program Files (x86)\\Steam" }
                "2" { "path" "D:\\SteamLibrary" }
            }
            """;
        Assert.Equal(0, SteamInstaller.LibraryNumber(vdf, "c:/program files (x86)/steam", true));
        Assert.Equal(2, SteamInstaller.LibraryNumber(vdf, @"D:\SteamLibrary\", false));
        Assert.Null(SteamInstaller.LibraryNumber(vdf, @"E:\Gone", false)); // never another drive than the one chosen
        Assert.Equal(0, SteamInstaller.LibraryNumber(null, @"C:\Steam", true));
        Assert.Null(SteamInstaller.LibraryNumber(null, @"D:\SteamLibrary", false));
    }

    [Fact]
    public void Only_a_request_steam_never_read_is_removed()
    {
        const string ours = "\"AppState\"\n{\n\t\"appid\"\t\t\"570\"\n\t\"Universe\"\t\t\"1\"\n\t\"name\"\t\t\"Dota 2\"\n\t\"StateFlags\"\t\t\"1026\"\n\t\"installdir\"\t\t\"dota 2 beta\"\n}\n";
        var apps = TempLibrary();
        var path = SteamInstaller.ManifestPath(apps, "570");
        File.WriteAllText(path, ours.Replace("}\n", "\t\"BytesToDownload\"\t\t\"1000\"\n}\n")); // Steam's own
        Assert.False(SteamInstaller.RemoveLeftovers([apps], "570"));
        Assert.Equal(path, SteamInstaller.ExistingManifest([apps], "570"));
        File.WriteAllText(path, ours.Replace("1026", "4"));
        Assert.False(SteamInstaller.RemoveLeftovers([apps], "570"));
        File.WriteAllText(path, ours);
        Assert.True(SteamInstaller.RemoveLeftovers([apps], "570"));
        Assert.Null(SteamInstaller.ExistingManifest([apps], "570"));
        File.WriteAllText(path, ours);
        Assert.True(SteamInstaller.RemoveLeftovers([apps, Path.Combine(apps, "gone")])); // at start: every app
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Steams_refusal_is_read_from_its_log_and_said_in_plain_words()
    {
        var log = new GameAtlas.Core.Activity.SteamContentLog();
        log.Feed("[2026-10-26 20:41:28] Failed installing AppID 570 (No subscription)\n");
        var refused = log.Get("570", new DateTime(2026, 10, 26, 20, 41, 30))!.Refused!;
        Assert.Equal(("The Steam account signed in doesn’t have this game.", false), SteamInstaller.Refusal(refused));
        Assert.True(SteamInstaller.Refusal("Missing configuration").TryAgain);
        Assert.Contains("Something else", SteamInstaller.Refusal("Something else").Reason);
        log.Feed("[2026-10-26 20:42:00] AppID 570 App update changed : Running Update,Preallocating,\n"); // it went through after all
        Assert.Null(log.Get("570", new DateTime(2026, 10, 26, 20, 42, 1))!.Refused);
    }

    [Fact]
    public void Taken_is_not_moving_until_bytes_arrive()
    {
        const string queued = "\"AppState\"\n{\n\t\"appid\"\t\t\"570\"\n\t\"StateFlags\"\t\t\"1026\"\n\t\"BytesToDownload\"\t\t\"1000\"\n\t\"BytesDownloaded\"\t\t\"0\"\n}\n";
        Assert.False(SteamInstaller.Moving(queued, null));
        Assert.False(SteamInstaller.Moving(queued, 0));
        Assert.True(SteamInstaller.Moving(queued, 4096));
        Assert.True(SteamInstaller.Moving(queued.Replace("\"BytesDownloaded\"\t\t\"0\"", "\"BytesDownloaded\"\t\t\"12\""), null));
        Assert.False(SteamInstaller.Moving(null, null));
        Assert.Equal("StateFlags 1026 · downloaded 0 of 1000 · staged - of - · 4 fields", SteamInstaller.Describe(queued));
        Assert.Equal("no manifest", SteamInstaller.Describe(null));
    }

    [Fact]
    public void Waiting_for_steam_replaces_an_endless_preparing()
    {
        var d = new GameAtlas.Core.Activity.SteamDownload("98765", "Game", GameAtlas.Core.Models.InstallState.Installing, false, 0, 0);
        Assert.Equal("Preparing…", GameAtlas.Core.Activity.SteamDownloads.Describe(d, null, 0, null).Detail);
        GameAtlas.Core.Activity.SteamDownloads.Waiting["98765"] = true;
        try { Assert.StartsWith("Waiting for Steam", GameAtlas.Core.Activity.SteamDownloads.Describe(d, null, 0, null).Detail); }
        finally { GameAtlas.Core.Activity.SteamDownloads.Waiting.TryRemove("98765", out _); }
    }

    [Fact]
    public void Libraries_say_the_space_after_and_a_full_drive_cant_be_chosen()
    {
        var libs = SteamInstaller.Libraries(@"C:\Program Files (x86)\Steam", [@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary", @"E:\Gone"],
            root => root[0] switch
            {
                'C' => ("Internal SSD (C:)", 512 * GB, 212 * GB),
                'D' => ("microSD (D:)", 256 * GB, 40 * GB),
                _ => null,
            });
        Assert.Equal(2, libs.Count); // the default once, the missing drive left out
        Assert.True(libs[0].IsDefault);
        Assert.Equal("212 GB free → 138 GB after", SteamInstaller.Fit(libs[0], 74 * GB).Line);
        var sd = SteamInstaller.Fit(libs[1], 74 * GB);
        Assert.False(sd.Fits);
        Assert.Equal("Not enough space: needs 74 GB", sd.Problem);
        Assert.Equal("40 GB free", SteamInstaller.Fit(libs[1], null).Line);

        var model = new SteamInstallModel("Hades II", "1145350", 74 * GB, null, libs);
        Assert.Equal(0, model.Focus);
        Assert.Equal("74 GB download", model.SizeChip);
        Assert.True(model.Move(1));
        Assert.False(model.Move(1)); // focus stays on the screen
        Assert.Null(model.PressA()); // no room on the microSD
        model.Move(-1);
        Assert.Same(libs[0], model.PressA());
        Assert.True(model.Starting);
        Assert.Null(model.PressA());

        // #291: Steam didn't take it: the message with Try again, the same library, nothing else chosen.
        Assert.False(model.Retry());
        model.Fail("Why");
        Assert.Equal("Why", model.Reason);
        Assert.True(model.Failed);
        Assert.False(model.Starting);
        Assert.False(model.Move(1));
        Assert.Null(model.PressA());
        Assert.True(model.Retry());
        Assert.True(model.Starting);
        Assert.False(model.Failed);

        // The default without room: the first that fits is focused.
        var full = new[] { libs[1] with { IsDefault = true }, libs[0] with { IsDefault = false } };
        Assert.Equal(1, SteamInstaller.FirstFocus(full, 74 * GB));
    }

    [Fact]
    public void Depot_sizes_count_the_games_own_windows_depots()
    {
        Dictionary<string, object> Depot(string? os, string download, string size, bool dlc = false)
        {
            var d = new Dictionary<string, object>
            {
                ["manifests"] = new Dictionary<string, object> { ["public"] = new Dictionary<string, object> { ["gid"] = "1", ["download"] = download, ["size"] = size } },
            };
            if (os is not null) d["config"] = new Dictionary<string, object> { ["oslist"] = os };
            if (dlc) d["dlcappid"] = "9";
            return d;
        }
        var depots = new Dictionary<string, object>
        {
            ["1001"] = Depot("windows", "100", "300"),
            ["1002"] = Depot(null, "50", "60"),
            ["1003"] = Depot("macos", "999", "999"),
            ["1004"] = Depot("windows", "999", "999", dlc: true),
            ["branches"] = new Dictionary<string, object>(),
        };
        Assert.Equal((150L, 360L), SteamAppInfo.Sizes(depots));
        Assert.Equal(((long?)null, (long?)null), SteamAppInfo.Sizes(new Dictionary<string, object>()));
    }
}
