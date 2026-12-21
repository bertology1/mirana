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
    public void The_manifest_has_the_fields_Steam_needs_and_state_1026()
    {
        var text = SteamInstaller.Manifest("1145350", "Hades II", "Hades II");
        var state = GameAtlas.Core.Parsing.VdfNode.Parse(text)["AppState"]!;
        Assert.Equal("1145350", state.GetString("appid"));
        Assert.Equal("1", state.GetString("Universe"));
        Assert.Equal("Hades II", state.GetString("name"));
        Assert.Equal("1026", state.GetString("StateFlags"));
        Assert.Equal("Hades II", state.GetString("installdir"));
    }

    [Fact]
    public void The_install_folder_is_Steams_own_or_a_safe_name()
    {
        Assert.Equal("dota 2 beta", SteamInstaller.InstallDir("Dota 2", "dota 2 beta"));
        Assert.Equal("STAR WARS Jedi Survivor", SteamInstaller.InstallDir("STAR WARS Jedi: Survivor™?", null).Replace("™", ""));
        Assert.Equal("Evil", SteamInstaller.InstallDir("Evil", @"..\..\Windows")); // never a path
        Assert.Equal("Game", SteamInstaller.InstallDir("???", null));
    }

    [Fact]
    public void Writing_never_overwrites_and_only_an_untouched_manifest_is_removed()
    {
        var apps = TempLibrary();
        var written = SteamInstaller.Write(apps, "570", "Dota 2", "dota 2 beta");
        Assert.NotNull(written);
        Assert.Null(SteamInstaller.Write(apps, "570", "Dota 2", "dota 2 beta")); // one exists: never overwritten
        Assert.Null(SteamInstaller.Write(apps, "../570", "x", "x"));
        Assert.Equal(SteamInstaller.ManifestPath(apps, "570"), SteamInstaller.ExistingManifest([apps], "570"));
        Assert.Equal(InstallPickup.Waiting, SteamInstaller.Pickup(apps, "570", written!));

        // Steam rewrote it with its counts: picked up, and never removed.
        var steam = written!.Replace("}\n", "\t\"BytesToDownload\"\t\t\"1000\"\n}\n");
        File.WriteAllText(SteamInstaller.ManifestPath(apps, "570"), steam);
        Assert.Equal(InstallPickup.Started, SteamInstaller.Pickup(apps, "570", written));
        Assert.False(SteamInstaller.RemoveIfUntouched(apps, "570", written));
        Assert.True(File.Exists(SteamInstaller.ManifestPath(apps, "570")));

        // Untouched: removed.
        File.WriteAllText(SteamInstaller.ManifestPath(apps, "570"), written);
        Assert.True(SteamInstaller.RemoveIfUntouched(apps, "570", written));
        Assert.False(File.Exists(SteamInstaller.ManifestPath(apps, "570")));

        // The download folder appearing counts as started too.
        Directory.CreateDirectory(Path.Combine(apps, "downloading", "570"));
        Assert.Equal(InstallPickup.Started, SteamInstaller.Pickup(apps, "570", written));
    }

    [Fact]
    public void An_old_download_folder_is_not_steam_starting()
    {
        // #296: a folder left from an earlier try made the dialog close at once, and Preparing never moved.
        using var dir = new TempDir();
        var apps = Path.Combine(dir.Path, "steamapps");
        Directory.CreateDirectory(SteamInstaller.DownloadFolder(apps, "570"));
        var written = SteamInstaller.Write(apps, "570", "Dota 2", "dota 2 beta")!;
        Assert.Equal(InstallPickup.Waiting, SteamInstaller.Pickup(apps, "570", written, folderWasThere: true));
        Assert.Equal(InstallPickup.Started, SteamInstaller.Pickup(apps, "570", written, folderWasThere: false));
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
        model.Fail();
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

    [Fact]
    public void HugeGamesGetLongerToBeTakenUp()
    {
        const long Gb = 1024L * 1024 * 1024;
        Assert.Equal(SteamInstaller.PickupWait, SteamInstaller.PickupWaitFor(null));
        Assert.Equal(SteamInstaller.PickupWait, SteamInstaller.PickupWaitFor(5 * Gb));
        Assert.Equal(TimeSpan.FromSeconds(105), SteamInstaller.PickupWaitFor(100 * Gb));
        Assert.Equal(TimeSpan.FromSeconds(180), SteamInstaller.PickupWaitFor(500 * Gb));
    }
}
