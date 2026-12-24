using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

public enum RailKind { All, Installed, Updates, Favourites, Store, OtherPlatforms, Collection }

/// <summary>One category in the Library's rail (#371).</summary>
/// <param name="Name">What it's called. For a store it's the accessible name only: the rail shows its logo.</param>
/// <param name="Covers">A collection's four posters; empty with fewer than four games.</param>
public sealed record RailItem(string Key, RailKind Kind, string Name, int Count, LibraryFilter Filter, IReadOnlyList<Game> Covers)
{
    public string CountText => Count == 1 ? "1 game" : $"{Count:N0} games";
    /// <summary>Only the player's own collections can be renamed, changed or deleted.</summary>
    public bool CanEdit => Kind == RailKind.Collection;
    /// <summary>The collection's id, for <see cref="RailKind.Collection"/>.</summary>
    public string? CollectionId => Kind == RailKind.Collection ? Key[LibraryRail.CollectionPrefix.Length..] : null;
}

/// <summary>#371: what a category is narrowed to by the chips above the grid.</summary>
public enum LibraryChip { All, NotPlayed, InProgress, Beaten }

/// <summary>The Library's rail (#371): the categories in order, stepping through them, and the chips inside one.</summary>
public static class LibraryRail
{
    public const string CollectionPrefix = "collection:";
    public const string FavouritesKey = "favourites";

    public static IReadOnlyList<LibraryChip> Chips { get; } = [LibraryChip.All, LibraryChip.NotPlayed, LibraryChip.InProgress, LibraryChip.Beaten];

    /// <summary>
    /// All games, Installed, Updates (only with one waiting), Favourites, each store with games, Other platforms, then
    /// the player's collections in the order they were made.
    /// </summary>
    public static IReadOnlyList<RailItem> Items(IReadOnlyCollection<Game> games, IReadOnlyCollection<string> favourites, IReadOnlyCollection<GameCollection> collections)
    {
        var items = new List<RailItem>();
        var filters = LibraryGrid.Filters(games);
        void Add(LibraryFilter f, int count, RailKind kind, string? name = null) => items.Add(new(f.Key, kind, name ?? f.Label, count, f, []));

        foreach (var (f, count) in filters.Where(f => f.Filter.Store is null))
            Add(f, count, f.UpdatesOnly ? RailKind.Updates : f.InstalledOnly ? RailKind.Installed : RailKind.All, f.Key == LibraryFilter.All.Key ? "All games" : null);
        var pinned = new LibraryFilter(FavouritesKey, "Favourites") { Ids = favourites.ToHashSet() };
        Add(pinned, games.Count(pinned.Matches), RailKind.Favourites);
        foreach (var (f, count) in filters.Where(f => f.Filter.Store is not null))
            Add(f, count, f.Store == StoreId.Other ? RailKind.OtherPlatforms : RailKind.Store);
        foreach (var c in collections)
        {
            var filter = new LibraryFilter(CollectionPrefix + c.Id, c.Name) { Ids = c.Games.ToHashSet() };
            var inside = LibraryGrid.Apply(games, filter, LibrarySort.RecentlyPlayed);
            items.Add(new(filter.Key, RailKind.Collection, c.Name, inside.Count, filter,
                inside.Count >= GameCollections.Posters ? inside.Take(GameCollections.Posters).ToList() : []));
        }
        return items;
    }

    /// <summary>LT/RT: the category before or after; null at either end.</summary>
    public static int? Step(IReadOnlyList<RailItem> items, string key, int by)
    {
        var next = IndexOf(items, key) + by;
        return next < 0 || next >= items.Count ? null : next;
    }

    /// <summary>Where a category is; one that's gone (its last update finished) falls back to All games.</summary>
    public static int IndexOf(IReadOnlyList<RailItem> items, string key)
    {
        for (var i = 0; i < items.Count; i++) if (items[i].Key == key) return i;
        return 0;
    }

    /// <summary>#372: after a collection is deleted, the focus goes to the tile above it.</summary>
    public static string KeyAbove(IReadOnlyList<RailItem> items, string key) => items[Math.Max(0, IndexOf(items, key) - 1)].Key;

    public static string Label(LibraryChip chip) => chip switch
    {
        LibraryChip.NotPlayed => "Not played",
        LibraryChip.InProgress => "In progress",
        LibraryChip.Beaten => "Beaten",
        _ => "All",
    };

    /// <summary>
    /// The chip a game belongs to besides All. Beaten includes Completed. An abandoned game, or an online one whose
    /// progress isn't tracked, is in none of them once it has been played.
    /// </summary>
    public static LibraryChip? ChipOf(Game game, PlayStatus? status)
    {
        var played = game.PlaytimeMinutes is > 0 || game.LastPlayed is not null;
        return status switch
        {
            PlayStatus.Beaten or PlayStatus.Completed => LibraryChip.Beaten,
            PlayStatus.Playing => LibraryChip.InProgress,
            PlayStatus.NotStarted => played ? LibraryChip.InProgress : LibraryChip.NotPlayed,
            PlayStatus.Abandoned => null,
            PlayStatus.NotTracked => played ? null : LibraryChip.NotPlayed,
            _ => played ? LibraryChip.InProgress : LibraryChip.NotPlayed,
        };
    }

    public static IReadOnlyList<Game> Narrow(IReadOnlyList<Game> games, LibraryChip chip, IReadOnlyDictionary<string, PlayStatus> statuses) =>
        chip == LibraryChip.All ? games
            : games.Where(g => ChipOf(g, statuses.TryGetValue(g.Id, out var s) ? s : null) == chip).ToList();
}

/// <summary>#371: the Library's sizes at 1080p; everything scales with the window's height except the text.</summary>
public sealed record LibraryLayout(double Margin, double Bottom, int Columns)
{
    public const double RailWidth = 128, RailInset = 8, OpenWidth = 480, OpenWidthLarge = 560;
    /// <summary>From text size 1.4 up the open rail is wider, names take two lines and counts a line of their own.</summary>
    public const double LargeText = 1.4;

    /// <summary>The handheld's own screen, and any PC: 64 px margins, six columns.</summary>
    public static readonly LibraryLayout Handheld = new(64, 0, 6);
    /// <summary>A handheld on a TV or monitor: 96 × 54 px margins, five bigger columns.</summary>
    public static readonly LibraryLayout Docked = new(96, 54, 5);

    /// <summary>The sidebar's left edge (#382), and the category panel's: 8 px outside the page margin, so its tiles line up with it better (56 px).</summary>
    public double RailLeft => Columns == 5 ? Margin : Margin - RailInset;
    /// <summary>Where the heading and the grid start: 224 px, 264 docked.</summary>
    public double Left => RailLeft + RailWidth + 40;

    public static double RailOpenWidth(double textScale) => textScale >= LargeText ? OpenWidthLarge : OpenWidth;

    /// <summary>
    /// The posters' width and gap. <paramref name="spacing"/> is the Tile spacing setting (40, 24, 16 or 8); 238 × 357
    /// at Roomy, 280 × 420 docked. Rounded down to device pixels, so rounding never drops a column.
    /// </summary>
    public (double Column, double Gap) Grid(double width, double scale, double spacing, double raster = 1)
    {
        var gap = Math.Round(spacing * scale);
        var room = width - Math.Round(Left * scale) - Math.Round(Margin * scale);
        return (Math.Max(1, Math.Floor((room - (Columns - 1) * gap) / Columns * raster) / raster), gap);
    }
}
