using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Tests;

/// <summary>#371 (rail, chips, sizes) and #372 (collections).</summary>
public class LibraryRailTests
{
    private static Game G(string id, StoreId store = StoreId.Steam, InstallState install = InstallState.Installed, int? minutes = null) => new()
    {
        Id = id, Store = store, StoreGameId = id, Title = id, Launch = new UriLaunch("x:"), Install = install, PlaytimeMinutes = minutes,
    };

    private static readonly Game[] Games =
        [G("a"), G("b"), G("c", StoreId.Xbox), G("d", StoreId.Epic, InstallState.NotInstalled), G("e", StoreId.Other)];

    private static GameCollection C(string id, string name, params string[] games) => new() { Id = id, Name = name, Games = [.. games] };

    [Fact]
    public void Categories_come_in_the_agreed_order()
    {
        var items = LibraryRail.Items(Games, ["a"], [C("1", "Couch", "a", "b", "c", "d"), C("2", "Later")]);
        Assert.Equal([RailKind.All, RailKind.Installed, RailKind.Favourites, RailKind.Store, RailKind.Store, RailKind.Store,
            RailKind.OtherPlatforms, RailKind.Collection, RailKind.Collection], items.Select(i => i.Kind));
        Assert.Equal([5, 4, 1, 2, 1, 1, 1, 4, 0], items.Select(i => i.Count));
        Assert.Equal("All games", items[0].Name);
    }

    [Fact]
    public void Updates_shows_only_while_one_waits()
    {
        Assert.DoesNotContain(LibraryRail.Items(Games, [], []), i => i.Kind == RailKind.Updates);
        var items = LibraryRail.Items([.. Games, G("u", install: InstallState.UpdateAvailable)], [], []);
        Assert.Equal(RailKind.Updates, items[2].Kind);
        Assert.Equal("1 game", items[2].CountText);
    }

    [Fact]
    public void Only_collections_can_be_edited_and_four_games_make_posters()
    {
        var items = LibraryRail.Items(Games, [], [C("1", "Four", "a", "b", "c", "d", "e"), C("2", "Three", "a", "b", "c")]);
        Assert.Equal(2, items.Count(i => i.CanEdit));
        Assert.Equal("1", items[^2].CollectionId);
        Assert.Equal(4, items[^2].Covers.Count);
        Assert.Empty(items[^1].Covers);
        Assert.Null(items[0].CollectionId);
    }

    [Fact]
    public void Stepping_stops_at_the_ends_and_a_lost_category_is_All_games()
    {
        var items = LibraryRail.Items(Games, [], []);
        Assert.Null(LibraryRail.Step(items, items[0].Key, -1));
        Assert.Equal(1, LibraryRail.Step(items, items[0].Key, +1));
        Assert.Null(LibraryRail.Step(items, items[^1].Key, +1));
        Assert.Equal(0, LibraryRail.IndexOf(items, "updates"));
    }

    [Fact]
    public void Deleting_a_collection_focuses_the_tile_above()
    {
        var items = LibraryRail.Items(Games, [], [C("1", "One"), C("2", "Two")]);
        Assert.Equal("collection:1", LibraryRail.KeyAbove(items, "collection:2"));
        Assert.Equal("other", LibraryRail.KeyAbove(items, "collection:1"));
    }

    [Theory]
    [InlineData(PlayStatus.NotStarted, null, LibraryChip.NotPlayed)]
    [InlineData(PlayStatus.NotStarted, 20, LibraryChip.InProgress)]
    [InlineData(PlayStatus.Playing, 20, LibraryChip.InProgress)]
    [InlineData(PlayStatus.Beaten, 20, LibraryChip.Beaten)]
    [InlineData(PlayStatus.Completed, 20, LibraryChip.Beaten)]
    [InlineData(PlayStatus.Abandoned, 20, null)]
    [InlineData(PlayStatus.NotTracked, 20, null)]
    [InlineData(PlayStatus.NotTracked, null, LibraryChip.NotPlayed)]
    [InlineData(null, 20, LibraryChip.InProgress)]
    public void Chips_follow_the_play_status(PlayStatus? status, int? minutes, LibraryChip? chip) =>
        Assert.Equal(chip, LibraryRail.ChipOf(G("x", minutes: minutes), status));

    [Fact]
    public void A_chip_narrows_and_All_keeps_everything()
    {
        var statuses = new Dictionary<string, PlayStatus> { ["a"] = PlayStatus.Beaten };
        Assert.Equal(["a"], LibraryRail.Narrow(Games, LibraryChip.Beaten, statuses).Select(g => g.Id));
        Assert.Equal(5, LibraryRail.Narrow(Games, LibraryChip.All, statuses).Count);
    }

    [Theory]
    [InlineData(1920, 40, 238, 6)]
    [InlineData(1920, 8, 265, 6)]
    public void Grid_is_six_columns_that_fit(double width, double spacing, double column, int columns)
    {
        var l = LibraryLayout.Handheld;
        Assert.Equal(224, l.Left);
        Assert.Equal(56, l.RailLeft);
        var (c, gap) = l.Grid(width, 1, spacing);
        Assert.Equal((column, spacing, columns), (c, gap, l.Columns));
        Assert.True(l.Left + columns * c + (columns - 1) * gap <= width - l.Margin);
    }

    [Fact]
    public void Docked_is_five_columns_of_280()
    {
        Assert.Equal(264, LibraryLayout.Docked.Left);
        Assert.Equal((280, 40), LibraryLayout.Docked.Grid(1920, 1, 40));
    }

    [Fact]
    public void Large_text_widens_the_open_rail()
    {
        Assert.Equal(480, LibraryLayout.RailOpenWidth(1));
        Assert.Equal(560, LibraryLayout.RailOpenWidth(1.5));
    }

    // ---- Collections ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("", "Type a name first")]
    [InlineData("   ", "Type a name first")]
    [InlineData("couch CO-OP", "You already have a collection with this name")]
    [InlineData(" Couch  co-op ", "You already have a collection with this name")]
    [InlineData("Party", null)]
    public void Names_are_required_and_unique(string name, string? problem) =>
        Assert.Equal(problem, GameCollections.Problem(name, [C("1", "Couch co-op")]));

    [Fact]
    public void Name_length_and_renaming_to_itself()
    {
        Assert.Null(GameCollections.Problem(new string('x', 40), []));
        Assert.NotNull(GameCollections.Problem(new string('x', 41), []));
        Assert.Null(GameCollections.Problem("COUCH", [C("1", "Couch")], exceptId: "1"));
    }

    [Fact]
    public void Create_toggle_rename_delete()
    {
        var s = GameCollections.Create(new GameAtlasSettings(), "1", "  Couch   co-op ", ["a"]);
        Assert.Equal("Couch co-op", s.Collections.Single().Name);
        s = GameCollections.Toggle(s, "1", "b");
        s = GameCollections.Toggle(s, "1", "a");
        Assert.Equal(["b"], s.Collections[0].Games);
        s = GameCollections.Create(s, "2", "Later", ["b"]);
        Assert.Same(s, GameCollections.Rename(s, "2", "couch co-op"));
        s = GameCollections.Rename(s, "2", "Someday");
        Assert.Equal("Favourites, Couch co-op, Someday", GameCollections.Names(s with { Favourites = ["b"] }, "b"));
        Assert.Null(GameCollections.Names(s, "zzz"));
        Assert.Equal(["2"], GameCollections.Delete(s, "1").Collections.Select(c => c.Id));
    }

    [Fact]
    public async Task Collections_survive_a_restart_and_a_lost_settings_file()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        await new SettingsStore(file).SaveAsync(GameCollections.Create(new GameAtlasSettings(), "1", "Couch", ["gone", "a"]));
        var again = await new SettingsStore(file).LoadAsync();
        Assert.Equal(["gone", "a"], again.Collections.Single().Games);
        Assert.Single(GameCollections.In(again.Collections[0], Games)); // a game the sync didn't find keeps its place
        foreach (var f in Directory.GetFiles(dir.Path, "settings.json*")) File.Delete(f);
        Assert.Equal("Couch", (await new SettingsStore(file).LoadAsync()).Collections.Single().Name);
    }

    // ---- The name keyboard --------------------------------------------------------------------------------------------

    [Fact]
    public void Keyboard_types_words_with_capitals()
    {
        var k = new NameKeyboard();
        Assert.False(k.Type(' '));
        Assert.True(k.Press()); // Q
        Assert.True(k.Move(1, 0));
        k.Press(); // w
        Assert.True(k.Type(' '));
        Assert.False(k.Type(' '));
        k.Press(); // W
        Assert.Equal("Qw W", k.Text);
        k.Delete();
        Assert.Equal("3 of 40 characters", k.Count);
    }

    [Fact]
    public void Keyboard_stops_at_the_edges_and_at_forty()
    {
        var k = new NameKeyboard(new string('x', 40));
        Assert.False(k.Type('y'));
        Assert.False(k.Move(-1, 0));
        Assert.True(k.Move(0, -1));
        Assert.False(k.Move(0, -1));
        k.Focus(1, 9);
        k.Move(0, 1); k.Move(0, 1);
        Assert.Equal((3, 6), (k.Row, k.Column));
        Assert.False(k.Move(0, 1));
        Assert.Equal([10, 10, 9, 7], NameKeyboard.Rows.Select(r => r.Length));
    }
}
