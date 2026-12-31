namespace GameAtlas.Core.Details;

/// <summary>
/// #468: one set of genres for every store: Steam's tag numbers, the same ones the SteamOS version uses, so the genre row
/// and its icons are shared. The Microsoft Store's categories are matched to them.
/// </summary>
public static class GameGenres
{
    public const int Action = 19, Adventure = 21, Rpg = 122, Strategy = 9, Simulation = 599, Sports = 701, Racing = 699, Puzzle = 1664,
        Horror = 1667, Casual = 597, Platformer = 1625, Fighting = 1743, Shooter = 1774, Roguelike = 1716, Survival = 1662,
        VisualNovel = 3799, ActionRoguelike = 42804, ActionRpg = 4231, TurnBased = 1677;

    private static readonly Dictionary<int, string> Names = new()
    {
        [Action] = "Action", [Adventure] = "Adventure", [Rpg] = "RPG", [Strategy] = "Strategy", [Simulation] = "Simulation", [Sports] = "Sports",
        [Racing] = "Racing", [Puzzle] = "Puzzle", [Horror] = "Horror", [Casual] = "Casual", [Platformer] = "Platformer", [Fighting] = "Fighting",
        [Shooter] = "Shooter", [Roguelike] = "Roguelike", [Survival] = "Survival", [VisualNovel] = "Visual Novel",
        [ActionRoguelike] = "Action Roguelike", [ActionRpg] = "Action RPG", [TurnBased] = "Turn-Based",
    };

    /// <summary>Steam's broad genres (their own numbers), for a game Steam lists no tags for. The rest (Indie, Early Access…) say nothing about what it is.</summary>
    private static readonly Dictionary<int, int> SteamGenres = new()
    {
        [1] = Action, [2] = Strategy, [3] = Rpg, [4] = Casual, [9] = Racing, [18] = Sports, [25] = Adventure, [28] = Simulation,
    };

    /// <summary>The Microsoft Store's game categories. One that isn't here (Card &amp; board, Casino, Classics…) has no icon: the game shows under All genres.</summary>
    private static readonly Dictionary<string, int[]> XboxCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Action & adventure"] = [Action, Adventure], ["Family & kids"] = [Casual], ["Fighting"] = [Fighting], ["Platformer"] = [Platformer],
        ["Puzzle & trivia"] = [Puzzle], ["Racing & flying"] = [Racing], ["Role playing"] = [Rpg], ["Shooter"] = [Shooter],
        ["Simulation"] = [Simulation], ["Sports"] = [Sports], ["Strategy"] = [Strategy], ["Word"] = [Puzzle],
        ["Multi-Player Online Battle Arena"] = [Strategy],
    };

    /// <summary>The genre's name; null for a tag that isn't a genre.</summary>
    public static string? Name(int tag) => Names.GetValueOrDefault(tag);

    public static int? FromSteamGenre(int genre) => SteamGenres.TryGetValue(genre, out var tag) ? tag : null;

    public static IReadOnlyList<int> FromXbox(IEnumerable<string> categories) =>
        categories.SelectMany(c => XboxCategories.GetValueOrDefault(c.Trim().Replace(" and ", " & ")) ?? []).Distinct().ToList();

    /// <summary>
    /// #475: the genres to show as icons, at most three, none twice: Action RPG and Action Roguelike have the icon of RPG and Roguelike. Without tags, the
    /// genre's name if it's one of these.
    /// </summary>
    public static IReadOnlyList<int> Icons(IReadOnlyList<int> genres, string? name = null)
    {
        if (genres.Count == 0) genres = Names.Where(n => n.Value.Equals(name?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(n => n.Key).ToList();
        return genres.Where(Names.ContainsKey).DistinctBy(g => g switch { ActionRpg => Rpg, ActionRoguelike => Roguelike, _ => g }).Take(3).ToList();
    }

    /// <summary>The genres among a game's tags, in the store's order.</summary>
    public static IReadOnlyList<int> Of(IReadOnlyList<int>? tags) => tags?.Where(Names.ContainsKey).ToList() ?? [];
}
