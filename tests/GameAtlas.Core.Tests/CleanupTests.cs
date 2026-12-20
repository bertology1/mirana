using GameAtlas.Core.Handheld;

namespace GameAtlas.Core.Tests;

/// <summary>#344: Free up space finds only its five categories, measures them, and never deletes anything outside them.</summary>
public class CleanupTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\" : "/c";

    /// <summary>A disk in memory: folders, and files with size and age.</summary>
    private sealed class Disk : ICleanupDisk
    {
        public readonly HashSet<string> Dirs = [];
        public readonly Dictionary<string, (long Bytes, DateTime At, string? Text)> FileMap = [];
        public readonly HashSet<string> Links = [];

        public Disk Dir(string path) { for (var d = path; !string.IsNullOrEmpty(d) && d != Root.TrimEnd('\\', '/'); d = Path.GetDirectoryName(d)!) Dirs.Add(d); return this; }
        public Disk File(string path, long bytes, DateTime? at = null, string? text = null) { Dir(Path.GetDirectoryName(path)!); FileMap[path] = (bytes, at ?? Now, text); return this; }

        public bool DirectoryExists(string path) => Dirs.Contains(path.TrimEnd('\\', '/'));
        public bool FileExists(string path) => FileMap.ContainsKey(path);
        public bool IsLink(string path) => Links.Contains(path);
        public IEnumerable<string> Directories(string folder) => Dirs.Where(d => Path.GetDirectoryName(d) == folder);
        public IEnumerable<(string Path, long Bytes, DateTime LastWriteUtc)> Files(string folder) =>
            FileMap.Where(f => Path.GetDirectoryName(f.Key) == folder).Select(f => (f.Key, f.Value.Bytes, f.Value.At));
        public string? ReadText(string file) => FileMap.TryGetValue(file, out var f) ? f.Text : null;
    }

    private static readonly string SteamApps = P("Steam", "steamapps");
    private static readonly CleanupRoots Roots = new([SteamApps], P("Users", "p", "AppData", "Local", "Temp"), P("Users", "p", "AppData", "Local", "CrashDumps"), P("GA", "art"));

    private static Disk Sample() => new Disk()
        .File(Path.Combine(SteamApps, "appmanifest_1.acf"), 1, text: "\"AppState\" { \"installdir\"\t\t\"Hades\" }")
        .File(Path.Combine(SteamApps, "common", "Hades", "Hades.exe"), 5000)
        .File(Path.Combine(SteamApps, "common", "OldGame", "data.pak"), 7000)
        .File(Path.Combine(SteamApps, "common", "OldGame", "bin", "old.exe"), 3000)
        .File(Path.Combine(SteamApps, "shadercache", "1145360", "cache.bin"), 400)
        .File(Path.Combine(Roots.Temp!, "old.tmp"), 100, Now.AddDays(-10))
        .File(Path.Combine(Roots.Temp!, "new.tmp"), 100, Now.AddDays(-1))
        .File(Path.Combine(Roots.Temp!, "sub", "older.log"), 50, Now.AddDays(-30))
        .File(Path.Combine(Roots.CrashDumps!, "app.dmp"), 900)
        .File(Path.Combine(Roots.ArtCache!, "cover.jpg"), 60);

    [Fact]
    public void Finds_and_measures_each_category()
    {
        var cats = Cleanup.Scan(Roots, Sample(), Now).ToDictionary(c => c.Kind);
        var leftovers = Assert.Single(cats[CleanupKind.Leftovers].Items);
        Assert.EndsWith("OldGame", leftovers.Path); // Hades is named by its appmanifest: in use
        Assert.Equal(10000, leftovers.Bytes);
        Assert.Equal(150, cats[CleanupKind.Temp].Bytes); // the 1-day-old file stays
        Assert.Equal(900, cats[CleanupKind.CrashDumps].Bytes);
        Assert.Equal(400, cats[CleanupKind.ShaderCache].Bytes);
        Assert.Equal(60, cats[CleanupKind.ArtCache].Bytes);
        Assert.True(cats[CleanupKind.Leftovers].TickedAtFirst && cats[CleanupKind.Temp].TickedAtFirst && cats[CleanupKind.CrashDumps].TickedAtFirst);
        Assert.False(cats[CleanupKind.ShaderCache].TickedAtFirst || cats[CleanupKind.ArtCache].TickedAtFirst);
        Assert.Equal("Games may stutter while they rebuild them", cats[CleanupKind.ShaderCache].Note);
    }

    [Fact]
    public void A_linked_folder_is_neither_measured_nor_offered()
    {
        var disk = Sample();
        disk.Links.Add(Path.Combine(SteamApps, "common", "OldGame"));
        Assert.Empty(Cleanup.Scan(Roots, disk, Now).Single(c => c.Kind == CleanupKind.Leftovers).Items);
    }

    [Theory]
    [InlineData("drive root")]
    [InlineData("user folder")]
    [InlineData("library itself")]
    [InlineData("outside")]
    [InlineData("documents")]
    [InlineData("wrong category")]
    public void Refused_paths_are_never_deleted(string what)
    {
        var disk = Sample().Dir(P("Users", "p", "Documents", "My Games"));
        var user = P("Users", "p");
        var item = what switch
        {
            "drive root" => new CleanupItem(Root, 1, true),
            "user folder" => new CleanupItem(user, 1, true),
            "library itself" => new CleanupItem(Path.Combine(SteamApps, "common"), 1, true),
            "documents" => new CleanupItem(P("Users", "p", "Documents", "My Games"), 1, true),
            "wrong category" => new CleanupItem(Path.Combine(SteamApps, "common", "Hades"), 1, true),
            _ => new CleanupItem(P("Windows", "System32"), 1, true),
        };
        // "wrong category": a game folder offered as a shader cache is outside the shader cache folder.
        var kind = what == "wrong category" ? CleanupKind.ShaderCache : CleanupKind.Leftovers;
        var category = new CleanupCategory(kind, "", "", null, true, [item]);
        var deleted = new List<string>();
        var result = Cleanup.Run([category], Roots, [user], disk, (v, _) => { deleted.Add(v.Path!); return new(1, 1, 0, []); });
        Assert.Empty(deleted);
        Assert.Equal(1, result.Skipped);
    }

    [Fact]
    public void Ticked_items_are_deleted_and_a_link_on_the_way_is_refused()
    {
        var disk = Sample();
        var cats = Cleanup.Scan(Roots, disk, Now);
        var deleted = new List<string>();
        var result = Cleanup.Run(cats.Where(c => c.TickedAtFirst), Roots, [P("Users", "p")], disk,
            (v, folder) => { deleted.Add(v.Path!); return new(1, 10, 0, []); });
        Assert.Equal(4, deleted.Count); // OldGame, two temp files, one dump
        Assert.DoesNotContain(deleted, d => d.Contains("shadercache") || d.Contains("art"));
        Assert.Equal(40, result.Bytes);

        disk.Links.Add(Roots.Temp!);
        deleted.Clear();
        Cleanup.Run(cats.Where(c => c.Kind == CleanupKind.Temp), Roots, [], disk, (v, _) => { deleted.Add(v.Path!); return new(1, 1, 0, []); });
        Assert.Empty(deleted);
    }

    [Fact]
    public void A_file_in_use_is_skipped_without_an_error()
    {
        var disk = Sample();
        var temp = Cleanup.Scan(Roots, disk, Now).Where(c => c.Kind == CleanupKind.Temp);
        var result = Cleanup.Run(temp, Roots, [], disk, (_, _) => throw new IOException("in use"));
        Assert.Equal(0, result.Removed);
        Assert.Equal(2, result.Skipped);
    }

    [Theory]
    [InlineData(512, "512 bytes")]
    [InlineData(2048, "2 KB")]
    [InlineData(5L << 20, "5 MB")]
    [InlineData(3L << 29, "1.5 GB")]
    public void Sizes_read_like_Windows(long bytes, string text) => Assert.Equal(text, Cleanup.Size(bytes));
}

/// <summary>#345: Get ready to play's rows and the apps it may offer to close.</summary>
public class ReadyToPlayTests
{
    [Fact]
    public void Power_mode_names_and_statuses()
    {
        Assert.Equal("Best performance", ReadyToPlay.PowerModeName("{DED574B5-45A0-4F42-8737-46345C09C238}"));
        Assert.Equal("Balanced", ReadyToPlay.PowerModeName("00000000-0000-0000-0000-000000000000"));
        var rows = ReadyToPlay.Rows(new ReadyFacts { PowerModePluggedIn = ReadyToPlay.BestPerformance, PowerModeOnBattery = ReadyToPlay.BestEfficiency, GameMode = false, StartupApps = 12, StorageSense = true }, false, []);
        var power = rows.Single(r => r.Key == ReadyToPlay.PowerKey);
        Assert.Equal("Plugged in: Best performance · On battery: Best power efficiency", power.Value);
        Assert.Equal("ms-settings:powersleep", power.SettingsUri);
        Assert.Equal(ReadyStatus.Look, rows.Single(r => r.Key == ReadyToPlay.GameModeKey).Status);
        Assert.Equal(ReadyStatus.Look, rows.Single(r => r.Key == ReadyToPlay.StartupKey).Status);
        Assert.Equal("ms-settings:startupapps", rows.Single(r => r.Key == ReadyToPlay.StartupKey).SettingsUri);
        Assert.Equal(ReadyStatus.Good, rows.Single(r => r.Key == ReadyToPlay.StorageSenseKey).Status);
    }

    [Fact]
    public void Protected_processes_are_never_listed_or_closed()
    {
        var apps = ReadyToPlay.Group([("explorer", 900, null), ("GameAtlas", 800, null), ("LosslessScaling", 700, null), ("ArmouryCrate", 600, null),
            ("Discord", 300, null), ("Discord", 200, null), ("OneDrive", 100, null), ("svchost", 50, null)]);
        Assert.Equal(["Discord", "OneDrive"], apps.Select(a => a.Name));
        Assert.Equal(500, apps[0].Bytes);
        var close = ReadyToPlay.ToClose([.. apps, new BackgroundApp("explorer", "Explorer", 1)], ["discord", "explorer"]);
        Assert.Equal("Discord", Assert.Single(close).Name);
    }

    [Fact]
    public void Background_row_names_the_biggest_apps_and_the_toggle()
    {
        var facts = new ReadyFacts { Background = [new("discord", "Discord", 600L << 20), new("onedrive", "OneDrive", 300L << 20), new("msedge", "Microsoft Edge", 200L << 20), new("spotify", "Spotify", 100L << 20)] };
        var row = ReadyToPlay.Rows(facts, true, ["discord"]).Single(r => r.Key == ReadyToPlay.BackgroundKey);
        Assert.Equal("Discord, OneDrive, Microsoft Edge and 1 more · 1.2 GB", row.Value);
        Assert.Equal("Close before games: On (1)", row.Action);
        Assert.Equal(ReadyStatus.Look, row.Status);
        Assert.Equal("Armoury Crate", ReadyToPlay.MakerApp("ASUSTeK COMPUTER INC."));
        Assert.Null(ReadyToPlay.MakerApp("Valve"));
    }
}
