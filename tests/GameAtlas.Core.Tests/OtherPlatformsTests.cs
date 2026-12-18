using System.ComponentModel;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.OtherPlatforms;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#306–#308: Other platforms: launchers, scanning game files, discs, launching.</summary>
public class OtherPlatformsTests
{
    private static Launcher Ps1(string folder, string id = "l1") => new()
    {
        Id = id, ProgramPath = @"C:\Programs\Retroloft\retroloft.exe", ProgramName = "Retroloft", Platform = "PS1",
        Folder = folder, FileTypes = [".cue", ".chd", ".m3u"], Arguments = "-fullscreen \"{file}\"",
    };

    [Fact]
    public void Discs_are_merged_into_one_game_in_disc_order()
    {
        using var dir = new TempDir();
        dir.Touch("Hollow Path (USA) (Disc 2).cue");
        dir.Touch("Hollow Path (USA) (Disc 1).cue");
        dir.Touch("Star Drifter (USA).chd");
        dir.Touch("readme.txt");
        var scan = GameFiles.Scan(dir.Path, [".cue", ".chd"]);
        Assert.Equal(2, scan.Games.Count);
        var hollow = scan.Games.Single(g => g.Title == "Hollow Path");
        Assert.Equal(2, hollow.Discs.Count);
        Assert.EndsWith("(Disc 1).cue", hollow.Discs[0]);
        Assert.EndsWith("(Disc 2).cue", hollow.Discs[1]);
        Assert.Equal(1, scan.SeveralDiscs);
        Assert.Equal(1, scan.Skipped);
        Assert.Equal(3, scan.Matching);
    }

    [Theory]
    [InlineData("Game [Disk 1].chd", "Game [disk 2].chd")]
    [InlineData("Game (CD1).chd", "Game (CD2).chd")]
    [InlineData("Game (Disc 1 of 2).chd", "Game (Disc 2 of 2).chd")]
    [InlineData("Game - Disc 1.chd", "Game - Disc 2.chd")]
    [InlineData("Game_CD1.chd", "Game_CD2.chd")]
    [InlineData("Game Disc1.chd", "Game Disc2.chd")]
    public void Disc_tags_in_other_spellings_group_too(string first, string second)
    {
        using var dir = new TempDir();
        dir.Touch(second);
        dir.Touch(first);
        var scan = GameFiles.Scan(dir.Path, [".chd"]);
        var game = Assert.Single(scan.Games);
        Assert.Equal("Game", game.Title);
        Assert.EndsWith(first, game.Discs[0]);
    }

    [Fact]
    public void Cue_tracks_belong_to_their_cue_and_are_not_skipped()
    {
        using var dir = new TempDir();
        dir.Write("Racer (Europe).cue", "FILE \"Racer (Europe) (Track 1).bin\" BINARY\nFILE \"Racer (Europe) (Track 2).bin\" BINARY\n");
        dir.Touch("Racer (Europe) (Track 1).bin");
        dir.Touch("Racer (Europe) (Track 2).bin");
        var scan = GameFiles.Scan(dir.Path, [".cue", ".bin"]);
        var game = Assert.Single(scan.Games);
        Assert.Single(game.Discs);
        Assert.EndsWith(".cue", game.Discs[0]);
        Assert.Equal(0, scan.Skipped);
    }

    [Fact]
    public void A_playlist_makes_one_game_of_the_discs_it_lists()
    {
        using var dir = new TempDir();
        dir.Write("Saga.m3u", "Saga A.chd\n# comment\nSaga B.chd\n");
        dir.Touch("Saga A.chd");
        dir.Touch("Saga B.chd");
        var scan = GameFiles.Scan(dir.Path, [".chd", ".m3u"]);
        var game = Assert.Single(scan.Games);
        Assert.Equal("Saga", game.Title);
        Assert.Equal(2, game.Discs.Count);
        Assert.EndsWith("Saga A.chd", game.Discs[0]);
    }

    [Fact]
    public void Subfolders_are_included_and_a_missing_folder_says_so()
    {
        using var dir = new TempDir();
        dir.Touch(Path.Combine("RPG", "Quest.chd"));
        Assert.Single(GameFiles.Scan(dir.Path, ["chd"]).Games);
        Assert.True(GameFiles.Scan(Path.Combine(dir.Path, "gone"), [".chd"]).FolderMissing);
    }

    [Theory]
    [InlineData("Hollow Path (USA) (Disc 1).cue", "Hollow Path")]
    [InlineData("star_drifter [!].sfc", "star drifter")]
    [InlineData("(Prototype).chd", "(Prototype)")]
    public void Titles_lose_tags(string file, string title) => Assert.Equal(title, GameFiles.TitleFrom(file));

    [Fact]
    public void Arguments_replace_file_and_keep_quoted_words_together()
    {
        var args = OtherLaunch.Arguments("-batch -fullscreen \"{file}\"", @"D:\Games\PS1\Hollow Path (Disc 1).cue");
        Assert.Equal(["-batch", "-fullscreen", @"D:\Games\PS1\Hollow Path (Disc 1).cue"], args);
        Assert.Equal(["-f", "x.gba"], OtherLaunch.Arguments("-f", "x.gba")); // no {file}: the file goes last
        Assert.Equal(["x.gba"], OtherLaunch.Arguments("  ", "x.gba"));
    }

    [Fact]
    public void Recognised_programs_fill_in_file_types_and_launch_options()
    {
        var (types, args) = LaunchPresets.Defaults(@"C:\Emu\duckstation-qt-x64-ReleaseLTCG.exe", "PS1");
        Assert.Contains(".chd", types);
        Assert.Contains("{file}", args);
        Assert.Equal("PS1", LaunchPresets.SuggestedPlatform(@"C:\x\duckstation-qt.exe"));
        Assert.Null(LaunchPresets.For(@"C:\x\notes.exe"));
        // Not recognised: the platform's file types and just the file.
        var (snes, plain) = LaunchPresets.Defaults(@"C:\x\retroloft.exe", "SNES");
        Assert.Equal([".sfc", ".smc"], snes);
        Assert.Equal(OtherLaunch.DefaultArguments, plain);
    }

    [Fact]
    public void Add_launcher_moves_one_step_at_a_time_and_saves_only_at_the_end()
    {
        using var dir = new TempDir();
        var flow = new AddLauncherFlow();
        bool Yes(string _) => true;
        Assert.False(flow.Back()); // step 1: the caller asks before leaving
        Assert.False(flow.Next(Yes, Yes)); // no program yet
        Assert.NotNull(flow.Blocker(Yes, Yes));
        flow.SetProgram(@"C:\Emu\duckstation-qt-x64.exe");
        Assert.Equal("DuckStation", flow.ProgramName);
        Assert.Equal("PS1", flow.Platform);
        Assert.True(flow.Next(Yes, Yes));
        Assert.True(flow.Next(Yes, Yes)); // platform already suggested
        Assert.Equal(AddLauncherStep.ProgramSetup, flow.Step);
        Assert.Null(flow.Blocker(Yes, Yes)); // #322: Program setup never blocks; it explains
        Assert.True(flow.Next(Yes, Yes));
        Assert.Equal(AddLauncherStep.GameFolder, flow.Step);
        Assert.Equal("ADD LAUNCHER · 4 OF 7", flow.Progress);
        Assert.False(flow.Next(Yes, Yes));
        flow.Folder = dir.Path;
        Assert.False(flow.Next(Yes, _ => false)); // can't be reached
        Assert.True(flow.Next(Yes, Yes));
        Assert.Throws<InvalidOperationException>(flow.Build); // nothing is built before the last step
        flow.SetFileTypes([]);
        Assert.False(flow.Next(Yes, Yes));
        flow.ToggleFileType("CHD");
        Assert.True(flow.Next(Yes, Yes));
        flow.SetArguments("-fullscreen");
        Assert.False(flow.Next(Yes, Yes)); // needs {file}
        flow.SetArguments("-fullscreen \"{file}\"");
        Assert.True(flow.Next(Yes, Yes));
        Assert.True(flow.IsLast);
        var launcher = flow.Build();
        Assert.Equal([".chd"], launcher.FileTypes);
        Assert.Equal(dir.Path, launcher.Folder);
        Assert.True(flow.Back());
        Assert.Equal(AddLauncherStep.LaunchOptions, flow.Step);
    }

    [Fact]
    public void Changing_the_platform_after_editing_file_types_keeps_the_edit()
    {
        var flow = new AddLauncherFlow();
        flow.SetPlatform("SNES");
        Assert.Equal([".sfc", ".smc"], flow.FileTypes);
        flow.ToggleFileType(".smc");
        flow.SetPlatform("NES");
        Assert.Equal([".sfc"], flow.FileTypes);
    }

    [Fact]
    public void Summary_counts_games_discs_and_skipped_files()
    {
        var scan = new GameFileScan([new("a", "A", ["a"]), new("b", "B", ["b1", "b2"])], 3, 1, 2);
        Assert.Equal(["Found 2 games", "1 game with several discs, merged into one", "2 files skipped (not a listed file type)"], AddLauncherFlow.Summary(scan));
        Assert.Equal("Scan and add 2 games", AddLauncherFlow.AddButton(scan));
    }

    [Fact]
    public void Test_launch_judges_what_happened()
    {
        Assert.True(TestLaunch.Judge("Hollow Path", "Retroloft", null, false, null).Ok);
        Assert.Equal("Program not found", TestLaunch.Judge("x", "y", new Win32Exception(2), false, null).Title);
        var closed = TestLaunch.Judge("Hollow Path", "Retroloft", null, true, 1);
        Assert.False(closed.Ok);
        Assert.Contains("code 1", closed.Detail);
        Assert.False(TestLaunch.Judge("x", "y", null, true, 0).Ok);
    }

    [Fact]
    public void Missing_files_keep_their_tile_and_come_back_after_a_rescan()
    {
        using var dir = new TempDir();
        var file = dir.Touch("Quest.chd");
        var launcher = Ps1(dir.Path);
        IReadOnlyList<Game> Build(IEnumerable<Game> before, bool program = true) =>
            OtherPlatformsLibrary.Build([launcher], before, l => GameFiles.Scan(l.Folder, l.FileTypes), _ => program);

        var first = Build([]);
        var game = Assert.Single(first);
        Assert.Equal(StoreId.Other, game.Store);
        Assert.Equal("PS1", game.Other!.Platform);
        Assert.True(game.IsInstalled);
        var launch = Assert.IsType<ExeLaunch>(game.Launch);
        Assert.Equal(launcher.ProgramPath, launch.Path);
        Assert.Equal(file, launch.Arguments[^1]);

        File.Delete(file);
        var missing = Assert.Single(Build(first));
        Assert.True(missing.Other!.FileMissing);
        Assert.Equal(game.Id, missing.Id);
        Assert.Contains("Quest.chd", OtherPlatformsLibrary.MissingMessage(missing));

        dir.Touch("Quest.chd");
        Assert.False(Assert.Single(Build([missing])).Other!.FileMissing);
        Assert.True(Assert.Single(Build(first, program: false)).Other!.ProgramMissing);
        // A removed launcher's games go.
        Assert.Empty(OtherPlatformsLibrary.Build([], first, _ => GameFileScan.Missing, _ => true));
        Assert.Equal("l1", OtherPlatformsLibrary.LauncherIdOf(game.Id));
    }

    [Fact]
    public void A_plays_the_last_disc_used_and_Disc_1_the_first_time()
    {
        var other = new OtherGame { LauncherId = "l1", Platform = "PS1", ProgramName = "R", ProgramPath = @"C:\r.exe", Discs = ["d1.cue", "d2.cue"] };
        var game = new Game { Id = "other:l1:x", Store = StoreId.Other, StoreGameId = "x", Title = "X", Launch = OtherLaunch.For(other), Other = other };
        Assert.Equal(0, OtherPlatformsLibrary.DiscToPlay(game, new Dictionary<string, int>()));
        Assert.Equal(1, OtherPlatformsLibrary.DiscToPlay(game, new Dictionary<string, int> { ["other:l1:x"] = 1 }));
        Assert.Equal(0, OtherPlatformsLibrary.DiscToPlay(game, new Dictionary<string, int> { ["other:l1:x"] = 5 }));
        var second = OtherPlatformsLibrary.WithDisc(game, 1);
        Assert.Equal("d2.cue", ((ExeLaunch)second.Launch).Arguments[^1]);
        Assert.Equal("Disc 2", OtherPlatformsLibrary.DiscLabel(1));
    }

    [Fact]
    public void Library_shows_an_Other_platforms_pill_and_filters_by_platform()
    {
        Game Make(string id, string platform) => new()
        {
            Id = id, Store = StoreId.Other, StoreGameId = id, Title = id, Launch = new UriLaunch("x"),
            Other = new OtherGame { LauncherId = "l", Platform = platform, ProgramName = "R", ProgramPath = "r.exe", Discs = ["f"] },
        };
        var games = new[] { Make("a", "SNES"), Make("b", "PS1"), Make("c", "PS1"), new Game { Id = "steam:1", Store = StoreId.Steam, StoreGameId = "1", Title = "S", Launch = new UriLaunch("s") } };
        var filters = LibraryGrid.Filters(games);
        var other = filters.Last();
        Assert.Equal("Other platforms", other.Filter.Label);
        Assert.Equal(3, other.Count);
        Assert.Equal(2, LibraryGrid.Apply(games, other.Filter, LibrarySort.Title, "PS1").Count);
        var row = OtherPlatformsLibrary.PlatformFilters(games);
        Assert.Equal([("All", 3), ("PS1", 2), ("SNES", 1)], row.Select(r => (r.Label, r.Count)));
    }

    [Fact]
    public void Settings_and_library_round_trip_launchers_and_games()
    {
        using var dir = new TempDir();
        var settings = new GameAtlasSettings { Launchers = [Ps1(dir.Path)], LastDisc = new() { ["g"] = 1 } };
        var json = System.Text.Json.JsonSerializer.Serialize(settings, Services.GameAtlasJson.Default.GameAtlasSettings);
        var back = System.Text.Json.JsonSerializer.Deserialize(json, Services.GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.Equal("PS1", Assert.Single(back.Launchers).Platform);
        Assert.Equal(1, back.LastDisc["g"]);

        dir.Touch("Quest.chd");
        var library = new GameLibrary { Games = OtherPlatformsLibrary.Build(back.Launchers, [], l => GameFiles.Scan(l.Folder, l.FileTypes), _ => true) };
        var text = System.Text.Json.JsonSerializer.Serialize(library, Services.GameAtlasJson.Default.GameLibrary);
        var game = Assert.Single(System.Text.Json.JsonSerializer.Deserialize(text, Services.GameAtlasJson.Default.GameLibrary)!.Games);
        Assert.Equal(StoreId.Other, game.Store);
        Assert.Single(game.Other!.Discs);
    }

    [Fact]
    public void The_game_exe_of_an_Other_platforms_game_is_its_program()
    {
        var other = new OtherGame { LauncherId = "l", Platform = "PS1", ProgramName = "R", ProgramPath = @"C:\R\r.exe", Discs = ["f"] };
        var game = new Game { Id = "other:l:f", Store = StoreId.Other, StoreGameId = "f", Title = "F", Launch = OtherLaunch.For(other), Other = other };
        var exe = FrameGen.GameExeLookup.Prefill(game, DateTimeOffset.UnixEpoch);
        Assert.Equal("r.exe", exe!.Name);
        Assert.Equal(FrameGen.ExeSource.Chosen, exe.Source);
    }

    /// <summary>#306's wording rule: none of the feature's own text uses other words for it.</summary>
    [Fact]
    public void The_features_text_uses_only_its_own_words()
    {
        var banned = new[] { "emulat", "rom ", "roms", "bios", "iso file", "core " };
        var texts = new List<string> { AddLauncherFlow.Disclaimer, OtherPlatformsLibrary.MissingMessage(new Game { Id = "x", Store = StoreId.Other, StoreGameId = "x", Title = "x", Launch = new UriLaunch("x") }) };
        foreach (var step in AddLauncherFlow.Steps) texts.AddRange([AddLauncherFlow.Title(step), AddLauncherFlow.Question(step), AddLauncherFlow.Help(step)]);
        foreach (var t in texts)
            foreach (var b in banned)
                Assert.DoesNotContain(b, t, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>#311: a program that hands the game on isn't "closed straight away"; the command is shown as run.</summary>
    [Fact]
    public void TestLaunchHandOffCommandAndAddAnyway()
    {
        Assert.True(TestLaunch.Judge("Xenogears", "DuckStation", null, true, 0, TestHandOff.NewProcess).Ok);
        var open = TestLaunch.Judge("Xenogears", "DuckStation", null, true, 0, TestHandOff.AlreadyOpen);
        Assert.True(open.Ok);
        Assert.Equal("Sent to the open DuckStation", open.Title);
        Assert.False(TestLaunch.Judge("Xenogears", "DuckStation", null, true, 0).Ok);
        Assert.Equal("Program not found", TestLaunch.Judge("x", "y", new System.ComponentModel.Win32Exception(2), false, null, TestHandOff.NewProcess).Title);

        var launch = OtherLaunch.For(@"D:\Apps\DuckStation\duckstation-qt.exe", "-batch -fullscreen \"{file}\"", @"D:\Games\PS1\Xenogears (Disc 1).cue");
        Assert.Equal("D:\\Apps\\DuckStation\\duckstation-qt.exe -batch -fullscreen \"D:\\Games\\PS1\\Xenogears (Disc 1).cue\"",
            TestLaunch.CommandLine(launch.Path, launch.Arguments));

        var scan = new GameFileScan([new FoundGame("x", "Xenogears", ["a.cue", "b.cue"]), new FoundGame("y", "Vagrant Story", ["c.cue"])], 3, 1, 0);
        Assert.Equal("Add anyway", TestLaunch.AddLabel(true, scan, false));
        Assert.Equal("Scan and add 2 games", TestLaunch.AddLabel(false, scan, false));
        Assert.Equal("Save and add 2 games", TestLaunch.AddLabel(false, scan, true));
    }

    [Fact]
    public void LaunchFromTheLibraryStartsTheProgramLikeTheTestLaunch()
    {
        // #319: the Library and Home start the program directly, arguments passed one by one, as Test launch does.
        var game = OtherPlatformsLibrary.ToGame(Ps1(@"D:\Games\PS1"), new FoundGame("x", "Xenogears", [@"D:\Games\PS1\Xenogears (Disc 1).cue"]));
        var launch = Assert.IsType<ExeLaunch>(OtherPlatformsLibrary.WithDisc(game, 0).Launch);
        var info = GameAtlas.Core.Services.GameLauncher.CreateExe(launch, shell: false);
        Assert.False(info.UseShellExecute);
        Assert.Equal(@"C:\Programs\Retroloft\retroloft.exe", info.FileName);
        Assert.Equal(["-fullscreen", @"D:\Games\PS1\Xenogears (Disc 1).cue"], info.ArgumentList);
        Assert.Equal("", info.Arguments);
        Assert.Equal("C:\\Programs\\Retroloft\\retroloft.exe -fullscreen \"D:\\Games\\PS1\\Xenogears (Disc 1).cue\"",
            TestLaunch.CommandLine(launch.Path, launch.Arguments));
    }

    [Fact]
    public void ProgramThatClosesStraightAwaySaysSo()
    {
        var game = OtherPlatformsLibrary.ToGame(Ps1(@"D:\Games\PS1"), new FoundGame("x", "Xenogears", [@"D:\Games\PS1\Xenogears.cue"]));
        Assert.Equal("Retroloft closed straight away (code 1) without opening Xenogears. Open its launcher in Settings › Other platforms and test it",
            OtherPlatformsLibrary.ClosedStraightAway(game, exitedEarly: true, exitCode: 1));
        Assert.Null(OtherPlatformsLibrary.ClosedStraightAway(game, exitedEarly: false, exitCode: null));
        Assert.Null(OtherPlatformsLibrary.ClosedStraightAway(game, exitedEarly: true, exitCode: 0)); // may have handed over
        Assert.Null(OtherPlatformsLibrary.ClosedStraightAway(game with { Other = null }, true, 1));
    }

    [Fact]
    public void Discs_kept_in_folders_of_their_own_are_one_game()
    {
        // #323: the screenshot showed Xenogears twice: each disc extracted into its own folder.
        using var dir = new TempDir();
        dir.Write("Xenogears (USA) (Disc 1)/Xenogears (USA) (Disc 1).cue", "FILE \"Xenogears (USA) (Disc 1).bin\" BINARY\n");
        dir.Touch("Xenogears (USA) (Disc 1)/Xenogears (USA) (Disc 1).bin");
        dir.Write("Xenogears (USA) (Disc 2)/Xenogears (USA) (Disc 2).cue", "FILE \"Xenogears (USA) (Disc 2).bin\" BINARY\n");
        dir.Touch("Xenogears (USA) (Disc 2)/Xenogears (USA) (Disc 2).bin");
        var scan = GameFiles.Scan(dir.Path, [".cue", ".bin"]);
        var game = Assert.Single(scan.Games);
        Assert.Equal("Xenogears", game.Title);
        Assert.Equal(2, game.Discs.Count);
        Assert.EndsWith("(Disc 1).cue", game.Discs[0]);
        Assert.Equal(1, scan.SeveralDiscs);
    }

    [Fact]
    public void Words_that_end_in_cd_are_not_disc_tags()
    {
        using var dir = new TempDir();
        dir.Touch("ABCD 2.chd");
        dir.Touch("ABCD 3.chd");
        Assert.Equal(2, GameFiles.Scan(dir.Path, [".chd"]).Games.Count);
    }
}
