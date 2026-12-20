using System.Text;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#343: Steam's non-Steam game shortcuts as games.</summary>
public class SteamShortcutsTests
{
    private sealed class Vdf
    {
        private readonly List<byte> _b = [];
        public Vdf Map(string key) { _b.Add(0x00); Key(key); return this; }
        public Vdf Str(string key, string value) { _b.Add(0x01); Key(key); Key(value); return this; }
        public Vdf Int(string key, int value) { _b.Add(0x02); Key(key); _b.AddRange(BitConverter.GetBytes(value)); return this; }
        public Vdf End() { _b.Add(0x08); return this; }
        private void Key(string s) { _b.AddRange(Encoding.UTF8.GetBytes(s)); _b.Add(0); }
        public byte[] Bytes => [.. _b];
    }

    private static byte[] File(params Action<Vdf>[] entries)
    {
        var v = new Vdf().Map("shortcuts");
        for (var i = 0; i < entries.Length; i++)
        {
            v.Map(i.ToString());
            entries[i](v);
            v.Map("tags").Str("0", "favorite").End();
            v.End();
        }
        return v.End().End().Bytes;
    }

    [Fact]
    public void Reads_name_program_start_in_options_and_last_played()
    {
        var data = File(v => v.Int("appid", unchecked((int)0xC1A2B3C4)).Str("AppName", "Ship of Harkinian")
            .Str("Exe", "\"D:\\Ports\\soh\\soh.exe\"").Str("StartDir", "\"D:\\Ports\\soh\\\"").Str("icon", "")
            .Str("LaunchOptions", "--fullscreen").Int("IsHidden", 0).Int("LastPlayTime", 1_765_000_000));
        var e = Assert.Single(SteamShortcuts.Parse(data));
        Assert.Equal(0xC1A2B3C4u, e.AppId);
        Assert.Equal("Ship of Harkinian", e.Name);
        Assert.Equal(@"D:\Ports\soh\soh.exe", e.Program);
        Assert.Equal(@"D:\Ports\soh\", e.StartIn);
        Assert.Equal("--fullscreen", e.LaunchOptions);
        Assert.False(e.Hidden);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_765_000_000), e.LastPlayed);
    }

    [Fact]
    public void Field_names_match_in_any_case_and_old_shortcuts_get_steams_crc_id()
    {
        var data = File(v => v.Str("appname", "Old Port").Str("exe", "\"C:\\Old\\old.exe\""));
        var e = Assert.Single(SteamShortcuts.Parse(data));
        Assert.Equal("Old Port", e.Name);
        Assert.Equal(@"C:\Old\old.exe", e.Program);
        Assert.Equal(SteamShortcuts.LegacyAppId("\"C:\\Old\\old.exe\"", "Old Port"), e.AppId);
        Assert.True((e.AppId & 0x80000000) != 0);
    }

    [Fact]
    public void A_damaged_file_is_refused_not_misread()
    {
        var data = File(v => v.Str("AppName", "X"))[..10];
        Assert.ThrowsAny<Exception>(() => SteamShortcuts.Parse(data));
    }

    private static SteamShortcut S(string program = @"D:\Ports\soh\soh.exe", string name = "Ship of Harkinian", string options = "--fullscreen") =>
        new() { AppId = 0xC1A2B3C4, Name = name, Program = program, LaunchOptions = options };

    [Fact]
    public void Becomes_a_steam_game_that_steam_starts()
    {
        var game = SteamShortcuts.ToGame(S(), new GameArt(), null);
        Assert.Equal("steam:shortcut:3248665540", game.Id);
        Assert.Equal(StoreId.Steam, game.Store);
        Assert.Equal(GameKind.Game, game.Kind);
        Assert.True(game.IsInstalled);
        var uri = Assert.IsType<UriLaunch>(game.Launch);
        Assert.Equal($"steam://rungameid/{((ulong)0xC1A2B3C4 << 32) | 0x02000000}", uri.Uri);
        Assert.False(GameManage.UpdatesInBackground(game));
    }

    [Fact]
    public void Launch_directly_starts_the_program_with_its_options()
    {
        var s = S();
        Assert.IsType<UriLaunch>(SteamShortcuts.LaunchFor(s, []));
        var direct = Assert.IsType<ExeLaunch>(SteamShortcuts.LaunchFor(s, [SteamShortcuts.GameIdOf(s)]));
        Assert.Equal(@"D:\Ports\soh\soh.exe", direct.Path);
        Assert.Equal(["--fullscreen"], direct.Arguments);
        Assert.Equal(@"D:\Ports\soh", direct.WorkingDirectory);
    }

    [Fact]
    public void Browsers_and_launchers_go_to_apps()
    {
        Assert.Equal(GameKind.App, SteamShortcuts.ToGame(S(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google Chrome", ""), new(), null).Kind);
        Assert.Equal(GameKind.App, SteamShortcuts.ToGame(S(@"C:\Discord\Update.exe", "Discord", "--processStart Discord.exe"), new(), null).Kind);
        Assert.Equal(GameKind.Game, SteamShortcuts.ToGame(S(), new(), null).Kind);
    }

    [Fact]
    public void Art_set_in_steam_is_used()
    {
        var grid = Path.Combine("steam", "userdata", "1", "config", "grid");
        var have = new HashSet<string> { Path.Combine(grid, "3248665540p.png"), Path.Combine(grid, "3248665540_hero.jpg"), Path.Combine(grid, "3248665540_logo.png") };
        var art = SteamShortcuts.GridArt(grid, 0xC1A2B3C4, have.Contains);
        Assert.Equal(Path.Combine(grid, "3248665540p.png"), art.Cover);
        Assert.Equal(Path.Combine(grid, "3248665540_hero.jpg"), art.Hero);
        Assert.Equal(Path.Combine(grid, "3248665540_logo.png"), art.Logo);
        Assert.Null(art.Icon);
    }

    [Fact]
    public void A_game_already_in_the_library_shows_once()
    {
        var store = new Game
        {
            Id = "steam:620", Store = StoreId.Steam, StoreGameId = "620", Title = "Portal 2",
            InstallDir = @"D:\Steam\steamapps\common\Portal 2", Launch = new UriLaunch("steam://rungameid/620"),
        };
        var xbox = new Game { Id = "xbox:x", Store = StoreId.Xbox, StoreGameId = "x", Title = "Forza", Launch = new AppxLaunch("Forza_8wekyb3d8bbwe!App") };
        var dupe = SteamShortcuts.ToGame(S(@"D:\Steam\steamapps\common\Portal 2\portal2.exe", "Portal 2 (mods)", ""), new(), null);
        var xboxDupe = SteamShortcuts.ToGame(S(@"C:\Windows\explorer.exe", "Forza", @"shell:AppsFolder\Forza_8wekyb3d8bbwe!App") with { }, new(), null);
        var port = SteamShortcuts.ToGame(S(), new(), null);
        var kept = SteamShortcuts.DropDuplicates([store, xbox, dupe, xboxDupe, port]);
        Assert.Equal(["steam:620", "xbox:x", port.Id], kept.Select(g => g.Id));
    }

    [Fact]
    public void A_missing_program_is_marked_not_dropped()
    {
        var e = Assert.Single(SteamShortcuts.Parse(File(v => v.Int("appid", 5).Str("AppName", "Gone").Str("Exe", "\"D:\\Gone\\gone.exe\""))));
        Assert.True(e.ToShortcut(_ => false).ProgramMissing);
        Assert.False(e.ToShortcut(_ => true).ProgramMissing);
    }
}
