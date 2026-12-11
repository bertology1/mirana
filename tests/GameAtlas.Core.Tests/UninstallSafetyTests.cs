using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#267: a delete happens only strictly inside a store library, never through a link, never a protected folder.</summary>
public sealed class UninstallSafetyTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("atlas-uninstall-");
    private string Lib => Path.Combine(_root.FullName, "steamapps", "common");
    private string Game => Path.Combine(Lib, "Dota 2");
    private readonly List<string> _protected;

    public UninstallSafetyTests()
    {
        Directory.CreateDirectory(Path.Combine(Game, "bin"));
        File.WriteAllText(Path.Combine(Game, "bin", "game.exe"), "x");
        File.WriteAllText(Path.Combine(Game, "save.dat"), "save");
        Directory.CreateDirectory(Path.Combine(_root.FullName, "user"));
        _protected = [Path.Combine(_root.FullName, "user")];
    }

    public void Dispose()
    {
        try { _root.Delete(true); } catch (IOException) { }
    }

    private SafetyVerdict Check(string? target, params string?[] libs) =>
        UninstallSafety.CheckFolder(target, libs.Length == 0 ? [Lib] : libs, _protected, DiskProbe.Instance);

    [Fact]
    public void A_game_folder_inside_the_library_is_allowed()
    {
        var v = Check(Game);
        Assert.True(v.Allowed, v.Reason);
        Assert.Equal(Game, v.Path);
    }

    [Fact]
    public void A_relative_or_blank_path_is_refused()
    {
        Assert.Equal(SafetyRefusal.NotAFullPath, Check("Dota 2").Refusal);
        Assert.Equal(SafetyRefusal.NotAFullPath, Check("").Refusal);
        Assert.Equal(SafetyRefusal.NotAFullPath, Check(null).Refusal);
    }

    [Fact]
    public void The_drive_root_is_refused() =>
        Assert.Equal(SafetyRefusal.DriveRoot, Check(Path.GetPathRoot(Game)!, Path.GetPathRoot(Game)!).Refusal);

    [Fact]
    public void A_library_at_a_drive_root_is_too_wide() =>
        Assert.Equal(SafetyRefusal.DriveRoot, Check(Game, Path.GetPathRoot(Game)!).Refusal);

    [Fact]
    public void The_library_itself_is_refused() => Assert.Equal(SafetyRefusal.IsLibrary, Check(Lib).Refusal);

    [Fact]
    public void A_folder_outside_the_library_is_refused()
    {
        Assert.Equal(SafetyRefusal.OutsideLibrary, Check(Path.Combine(_root.FullName, "user")).Refusal);
        Assert.Equal(SafetyRefusal.OutsideLibrary, Check(_root.FullName).Refusal);
        // A sibling whose name starts like the library isn't inside it.
        Directory.CreateDirectory(Lib + "-other");
        Assert.Equal(SafetyRefusal.OutsideLibrary, Check(Lib + "-other").Refusal);
    }

    [Fact]
    public void Dot_dot_can_not_climb_out_of_the_library() =>
        Assert.Equal(SafetyRefusal.OutsideLibrary, Check(Path.Combine(Lib, "..", "..", "user")).Refusal);

    [Fact]
    public void No_library_is_refused() => Assert.Equal(SafetyRefusal.NoLibrary, Check(Game, [null]).Refusal);

    [Fact]
    public void A_missing_folder_is_refused() => Assert.Equal(SafetyRefusal.Missing, Check(Path.Combine(Lib, "Gone")).Refusal);

    [Fact]
    public void A_protected_folder_and_one_holding_it_are_refused()
    {
        var user = Path.Combine(_root.FullName, "user");
        Assert.Equal(SafetyRefusal.Protected, UninstallSafety.CheckFolder(user, [_root.FullName], _protected, DiskProbe.Instance).Refusal);
        var holder = Path.Combine(Lib, "Holder");
        Directory.CreateDirectory(Path.Combine(holder, "x"));
        Assert.Equal(SafetyRefusal.HoldsProtected,
            UninstallSafety.CheckFolder(holder, [Lib], [Path.Combine(holder, "x")], DiskProbe.Instance).Refusal);
    }

    [Fact]
    public void Game_atlas_and_the_users_folders_are_always_protected()
    {
        var list = UninstallSafety.ProtectedFolders([]);
        Assert.Contains(UninstallSafety.Normalize(AppContext.BaseDirectory), list);
        Assert.Contains(UninstallSafety.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), list);
    }

    [Fact]
    public void A_link_on_the_way_is_refused()
    {
        // The game's folder is a link to the user folder: deleting "it" would delete the user's files.
        var link = Path.Combine(Lib, "Linked");
        Directory.CreateSymbolicLink(link, Path.Combine(_root.FullName, "user"));
        Assert.Equal(SafetyRefusal.LinkInPath, Check(link).Refusal);
        // A link above the game (the library reached through a link) is refused too.
        var other = Path.Combine(_root.FullName, "libs");
        Directory.CreateSymbolicLink(other, Path.Combine(_root.FullName, "steamapps"));
        Assert.Equal(SafetyRefusal.LinkInPath, Check(Path.Combine(other, "common", "Dota 2"), Path.Combine(other, "common")).Refusal);
    }

    [Fact]
    public void A_forged_probe_link_is_refused_even_when_paths_look_right()
    {
        var probe = new FakeProbe(linkAt: Lib);
        Assert.Equal(SafetyRefusal.LinkInPath, UninstallSafety.CheckFolder(Game, [Lib], _protected, probe).Refusal);
    }

    [Fact]
    public void Delete_removes_the_folder_and_counts_it()
    {
        var result = SafeDelete.Folder(Check(Game));
        Assert.True(result.Complete);
        Assert.Equal(2, result.Files);
        Assert.Equal(5, result.Bytes);
        Assert.False(Directory.Exists(Game));
        Assert.True(Directory.Exists(Lib));
    }

    [Fact]
    public void Delete_removes_a_link_inside_but_not_what_it_points_to()
    {
        var keep = Path.Combine(_root.FullName, "user", "keep.txt");
        File.WriteAllText(keep, "precious");
        Directory.CreateSymbolicLink(Path.Combine(Game, "escape"), Path.Combine(_root.FullName, "user"));
        var result = SafeDelete.Folder(Check(Game));
        Assert.Equal(1, result.Links);
        Assert.False(Directory.Exists(Game));
        Assert.Equal("precious", File.ReadAllText(keep));
    }

    [Fact]
    public void Delete_refuses_a_refused_verdict() =>
        Assert.Throws<InvalidOperationException>(() => SafeDelete.Folder(Check(Lib)));

    [Fact]
    public void A_file_must_sit_inside_the_library_too()
    {
        var apps = Path.Combine(_root.FullName, "steamapps");
        var manifest = Path.Combine(apps, "appmanifest_570.acf");
        File.WriteAllText(manifest, "x");
        Assert.True(UninstallSafety.CheckFile(manifest, [apps], _protected, DiskProbe.Instance).Allowed);
        Assert.Equal(SafetyRefusal.OutsideLibrary, UninstallSafety.CheckFile(manifest, [Lib], _protected, DiskProbe.Instance).Refusal);
        SafeDelete.File(UninstallSafety.CheckFile(manifest, [apps], _protected, DiskProbe.Instance));
        Assert.False(File.Exists(manifest));
    }

    // ---- #265: Steam's records say what goes ----

    private string WriteManifest(string installDir, string appId = "570")
    {
        var apps = Path.Combine(_root.FullName, "steamapps");
        var path = Path.Combine(apps, $"appmanifest_{appId}.acf");
        File.WriteAllText(path, $$"""
            "AppState"
            {
                "appid"		"{{appId}}"
                "name"		"Dota 2"
                "StateFlags"		"4"
                "installdir"		"{{installDir}}"
            }
            """);
        return path;
    }

    [Fact]
    public void Steam_removal_comes_from_the_manifest()
    {
        var manifest = WriteManifest("Dota 2");
        Directory.CreateDirectory(Path.Combine(_root.FullName, "steamapps", "workshop", "content", "570"));
        var r = SteamUninstall.Resolve(_root.FullName, "570");
        Assert.NotNull(r);
        Assert.Equal(manifest, r!.Manifest);
        Assert.Equal(Game, r.GameDir);
        Assert.Equal(Path.Combine(_root.FullName, "steamapps", "workshop", "content", "570"), r.WorkshopDir);
        Assert.True(UninstallSafety.CheckFolder(r.GameDir, [r.Common], _protected, DiskProbe.Instance).Allowed);
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("")]
    [InlineData("..\\..\\Windows")]
    [InlineData("../../home")]
    [InlineData("C:\\Windows")]
    public void A_forged_installdir_is_never_resolved(string installDir)
    {
        WriteManifest(installDir);
        Assert.Null(SteamUninstall.Resolve(_root.FullName, "570"));
    }

    [Fact]
    public void An_app_id_that_isnt_a_number_is_refused() => Assert.Null(SteamUninstall.Resolve(_root.FullName, "..\\570"));

    [Fact]
    public void Steam_finds_the_game_in_another_library()
    {
        var other = Path.Combine(_root.FullName, "D");
        Directory.CreateDirectory(Path.Combine(other, "steamapps", "common", "Hades"));
        File.WriteAllText(Path.Combine(other, "steamapps", "appmanifest_1145360.acf"),
            "\"AppState\" { \"appid\" \"1145360\" \"name\" \"Hades\" \"StateFlags\" \"4\" \"installdir\" \"Hades\" }");
        File.WriteAllText(Path.Combine(_root.FullName, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\" { \"0\" { \"path\" \"" + _root.FullName.Replace("\\", "\\\\") + "\" } \"1\" { \"path\" \"" + other.Replace("\\", "\\\\") + "\" } }");
        var r = SteamUninstall.Resolve(_root.FullName, "1145360");
        Assert.Equal(Path.Combine(other, "steamapps", "common", "Hades"), r?.GameDir);
        Assert.Null(r!.WorkshopDir);
    }

    // ---- #266: GOG's own uninstaller ----

    [Fact]
    public void Gog_uses_the_uninstaller_in_the_games_folder()
    {
        var dir = Path.Combine(_root.FullName, "GOG Games", "Witcher");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "unins001.exe"), "");
        File.WriteAllText(Path.Combine(dir, "unins000.exe"), "");
        Assert.Null(GogUninstall.FindUninstaller(dir, "1207658924")); // not the game's folder yet: no info file
        File.WriteAllText(Path.Combine(dir, "goggame-1207658924.info"), "{}");
        Assert.Equal(Path.Combine(dir, "unins000.exe"), GogUninstall.FindUninstaller(dir, "1207658924"));
        Assert.Null(GogUninstall.FindUninstaller(dir, "..\\1"));
        Assert.False(GogUninstall.IsGone(dir, "1207658924"));
        File.Delete(Path.Combine(dir, "goggame-1207658924.info")); // the uninstaller ran; only saves are left
        Assert.True(GogUninstall.IsGone(dir, "1207658924"));
        Assert.Contains("/VERYSILENT", GogUninstall.SilentArgs);
    }

    [Fact]
    public void Gog_without_an_uninstaller_falls_back()
    {
        var dir = Path.Combine(_root.FullName, "GOG Games", "NoUninstaller");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "goggame-1.info"), "{}");
        Assert.Null(GogUninstall.FindUninstaller(dir, "1"));
        Assert.Null(GogUninstall.FindUninstaller(null, "1"));
    }

    // ---- #267: hold A to uninstall ----

    private static Game Dota => new() { Id = "steam:570", Store = StoreId.Steam, StoreGameId = "570", Title = "Dota 2", Launch = new UriLaunch("x://") };

    [Fact]
    public void Focus_starts_on_cancel_and_b_cancels()
    {
        var m = UninstallConfirmModel.For(Dota, null, inApp: true);
        Assert.Equal(UninstallChoice.Cancel, m.Focused.Choice);
        Assert.Equal(UninstallChoice.Cancel, m.PressA());
        Assert.Equal(UninstallChoice.Cancel, m.PressB());
    }

    [Fact]
    public void Pressing_a_once_does_nothing_holding_it_uninstalls()
    {
        var m = UninstallConfirmModel.For(Dota, null, inApp: true);
        Assert.True(m.Move(1));
        Assert.False(m.Move(1));
        Assert.Null(m.PressA());
        Assert.Equal(0, m.HoldProgress);
        Assert.Null(m.Tick(TimeSpan.FromSeconds(0.3), aDown: false)); // let go early
        Assert.Null(m.HoldProgress);
        Assert.Null(m.Tick(TimeSpan.FromSeconds(5), aDown: true)); // no hold running: nothing
        Assert.Null(m.PressA());
        Assert.Null(m.Tick(TimeSpan.FromSeconds(0.6), aDown: true));
        Assert.Equal(0.5, m.HoldProgress!.Value, 2);
        Assert.Equal(UninstallChoice.Uninstall, m.Tick(UninstallConfirmModel.HoldFor, aDown: true));
        Assert.Null(m.HoldProgress);
    }

    [Fact]
    public void Steam_open_is_never_closed_and_its_own_dialog_is_offered()
    {
        var m = UninstallConfirmModel.For(Dota, null, inApp: true, storeRunning: true);
        Assert.Equal("Uninstall", m.Buttons[1].Label);
        Assert.DoesNotContain("restart", m.Body, StringComparison.OrdinalIgnoreCase); // #298: the store stays as it is
        Assert.DoesNotContain("clos", m.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([UninstallChoice.Cancel, UninstallChoice.Uninstall, UninstallChoice.UseStoreDialog], m.Buttons.Select(b => b.Choice));
        m.Move(2);
        Assert.Equal(UninstallChoice.UseStoreDialog, m.PressA()); // the store's dialog asks again itself
        m.Move(-1);
        Assert.Null(m.PressA());
        m.Move(-1); // moving away cancels the hold
        Assert.Null(m.HoldProgress);
    }

    [Fact]
    public void A_repeating_key_keeps_the_hold_filling()
    {
        // #299: a held Enter repeats; each repeat is another A press, which must not restart the fill.
        var m = UninstallConfirmModel.For(Dota, null, inApp: true);
        m.Move(1);
        Assert.Null(m.PressA());
        Assert.Null(m.Tick(TimeSpan.FromSeconds(0.6), aDown: true));
        Assert.Null(m.PressA()); // the key repeats
        Assert.Equal(0.5, m.HoldProgress!.Value, 2);
        Assert.Equal(UninstallChoice.Uninstall, m.Tick(UninstallConfirmModel.HoldFor, aDown: true));
        Assert.Equal("Hold Enter to uninstall", m.HintFor(m.Focused, "Enter"));
    }

    private sealed class FakeProbe(string linkAt) : IPathProbe
    {
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public bool IsLink(string path) => string.Equals(Path.TrimEndingDirectorySeparator(path), linkAt, StringComparison.Ordinal);
    }
}
