using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#127: the exe a game really runs as.</summary>
public class GameExeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static bool Exists(string _) => true;

    [Theory]
    [InlineData("steam.exe")]
    [InlineData("EpicGamesLauncher.exe")]
    [InlineData("UnityCrashHandler64.exe")]
    [InlineData("RockstarLauncher.exe")]
    [InlineData("PlayGTAV.exe", false)]
    [InlineData("Cyberpunk2077.exe", false)]
    [InlineData("upc.exe")]
    [InlineData("ArmouryCrateSE.exe")]
    [InlineData("LosslessScaling.exe")]
    [InlineData("GameBar.exe")]
    [InlineData("REDprelauncher.exe")]
    public void Launchers_and_overlays_are_skipped(string exe, bool skipped = true) =>
        Assert.Equal(skipped, GameExeLookup.IsSkipped(exe));

    [Fact]
    public void Extra_skip_entries_from_settings_count() =>
        Assert.True(GameExeLookup.IsSkipped("MyLauncherThing.exe") && GameExeLookup.IsSkipped("Stub.exe", ["stub*.exe"]));

    [Fact]
    public void The_picker_waits_three_seconds_and_ignores_launchers_tools_small_and_old_windows()
    {
        var p = new GameWindowPicker(T0);
        GameWindowPicker.Seen W(int pid, string exe, bool isNew = true, bool tool = false, int w = 1920, int h = 1080) =>
            new(pid, exe, $@"C:\Games\{exe}", "Title", isNew, true, tool, w, h);
        Assert.Null(p.Observe(W(1, "RockstarLauncher.exe"), T0.AddSeconds(1)));
        Assert.Null(p.Observe(W(1, "RockstarLauncher.exe"), T0.AddSeconds(6)));
        Assert.Null(p.Observe(W(2, "Game.exe", w: 400, h: 300), T0.AddSeconds(7))); // splash
        Assert.Null(p.Observe(W(3, "Game.exe", tool: true), T0.AddSeconds(8)));
        Assert.Null(p.Observe(W(4, "Discord.exe", isNew: false), T0.AddSeconds(9))); // was running before the launch
        Assert.Null(p.Observe(W(5, "GTA5.exe"), T0.AddSeconds(10)));
        Assert.Null(p.Observe(W(5, "GTA5.exe"), T0.AddSeconds(12)));
        Assert.Equal("GTA5.exe", p.Observe(W(5, "GTA5.exe"), T0.AddSeconds(13))!.ExeName);
        Assert.False(p.Expired(T0.AddSeconds(119)));
        Assert.True(p.Expired(T0.AddSeconds(121)));
    }

    [Fact]
    public void Losing_the_foreground_restarts_the_three_seconds()
    {
        var p = new GameWindowPicker(T0);
        var game = new GameWindowPicker.Seen(5, "Game.exe", null, null, true, true, false, 1280, 800);
        Assert.Null(p.Observe(game, T0));
        Assert.Null(p.Observe(null, T0.AddSeconds(2)));
        Assert.Null(p.Observe(game, T0.AddSeconds(3)));
        Assert.Null(p.Observe(game, T0.AddSeconds(5)));
        Assert.NotNull(p.Observe(game, T0.AddSeconds(6)));
    }

    [Fact]
    public void Learning_replaces_guesses_at_once_and_confirmed_exes_only_after_two_launches()
    {
        var guess = new ResolvedExe("Launcher.exe", @"C:\G\Launcher.exe", null, T0, ExeSource.Guessed);
        var learned = GameExeLookup.Learn(guess, "Game.exe", @"C:\G\Game.exe", "Game", T0, Exists);
        Assert.Equal(("Game.exe", ExeSource.Launched), (learned.Name, learned.Source));
        Assert.False(GameExeLookup.NeedsWatching(learned, Exists)); // reused next time without watching

        var once = GameExeLookup.Learn(learned, "Other.exe", @"C:\G\Other.exe", null, T0, Exists);
        Assert.Equal("Game.exe", once.Name);
        Assert.Equal("Other.exe", once.PendingName);
        Assert.True(GameExeLookup.NeedsWatching(once, Exists));
        var twice = GameExeLookup.Learn(once, "Other.exe", @"C:\G\Other.exe", null, T0, Exists);
        Assert.Equal("Other.exe", twice.Name);
        Assert.Null(twice.PendingName);

        var back = GameExeLookup.Learn(once, "Game.exe", @"C:\G\Game.exe", null, T0, Exists);
        Assert.Equal("Game.exe", back.Name);
        Assert.Null(back.PendingName);
    }

    [Fact]
    public void A_missing_exe_is_replaced_and_a_chosen_one_never()
    {
        var gone = new ResolvedExe("Old.exe", @"C:\G\Old.exe", null, T0, ExeSource.Launched);
        Assert.True(GameExeLookup.NeedsWatching(gone, _ => false));
        Assert.Equal("New.exe", GameExeLookup.Learn(gone, "New.exe", null, null, T0, _ => false).Name);
        var chosen = gone with { Source = ExeSource.Chosen };
        Assert.Equal("Old.exe", GameExeLookup.Learn(chosen, "New.exe", null, null, T0, Exists).Name);
    }

    private static Game G(StoreId store, string id, string? dir) => new()
    {
        Id = $"{store}:{id}", Store = store, StoreGameId = id, Title = "T", InstallDir = dir, Launch = new UriLaunch("x:"),
    };

    [Fact]
    public void Steam_guesses_the_only_big_exe_and_skips_redistributables()
    {
        using var t = new TempDir();
        void Big(string rel) { var f = t.Touch(rel); using var s = File.OpenWrite(f); s.SetLength(GameExeLookup.GuessMinBytes + 1); }
        Big("Game/bin/x64/Game.exe");
        Big("Game/_CommonRedist/vcredist_x64.exe");
        Big("Game/UnityCrashHandler64.exe");
        t.Touch("Game/small.exe");
        Assert.Equal(Path.Combine(t.Path, "Game", "bin", "x64", "Game.exe"), GameExeLookup.Prefill(G(StoreId.Steam, "1", Path.Combine(t.Path, "Game")), T0)!.Path);
        Big("Game/Editor.exe");
        Assert.Null(GameExeLookup.Prefill(G(StoreId.Steam, "1", Path.Combine(t.Path, "Game")), T0)); // two big exes: no guess
    }

    [Fact]
    public void Xbox_epic_and_gog_read_their_own_files()
    {
        using var t = new TempDir();
        t.Write("Xbox/Content/MicrosoftGame.config", """
            <?xml version="1.0" encoding="utf-8"?>
            <Game configVersion="1"><ExecutableList><Executable Name="Binaries/Win64/Halo.exe" TargetDeviceFamily="PC" /></ExecutableList></Game>
            """);
        var xbox = GameExeLookup.Prefill(G(StoreId.Xbox, "x", Path.Combine(t.Path, "Xbox", "Content")), T0)!;
        Assert.Equal("Halo.exe", xbox.Name);
        Assert.Equal(ExeSource.Guessed, xbox.Source);

        t.Write("Epic/Manifests/abc.item", $$"""{ "AppName": "Fortnite", "InstallLocation": "{{Path.Combine(t.Path, "EG").Replace("\\", "\\\\")}}", "LaunchExecutable": "FortniteGame/Binaries/Win64/FortniteLauncher.exe" }""");
        Assert.Equal("FortniteLauncher.exe", GameExeLookup.Prefill(G(StoreId.Epic, "Fortnite", null), T0, Path.Combine(t.Path, "Epic", "Manifests"))!.Name);

        t.Write("Gog/goggame-1207658924.info", """{ "playTasks": [ { "category": "document", "path": "manual.pdf" }, { "isPrimary": true, "category": "game", "path": "bin/witcher3.exe" } ] }""");
        Assert.Equal("witcher3.exe", GameExeLookup.Prefill(G(StoreId.Gog, "1207658924", Path.Combine(t.Path, "Gog")), T0)!.Name);
    }
}
