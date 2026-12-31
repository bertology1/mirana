using GameAtlas.Core.Details;
using GameAtlas.Core.ForYou;

namespace GameAtlas.Core.Demo;

/// <summary>For You's store data in the --demo screenshots (#451, #452): made-up prices, places and dates; nothing is asked. Never used outside --demo.</summary>
public static class DemoShop
{
    public static ShopShown Create(DateTimeOffset now)
    {
        static string Art(int id, string kind) => $"steam/apps/{id}/{kind}.jpg";
        DateTimeOffset Day(int n, int hour = 18) => new(now.Date.AddDays(n).AddHours(hour), now.Offset);
        var ends = Day(9);
        WishSale W(int id, string name, int off, string price, string was) => new(id, name, Art(id, "library_600x900"), new(off, price, was, ends));
        WishSale[] sales =
        [
            W(105600, "Terraria", 80, "$1.99", "$9.99"), W(292030, "The Witcher 3: Wild Hunt", 75, "$9.99", "$39.99"), W(1145350, "Hades II", 50, "$14.99", "$29.99"), W(548430, "Deep Rock Galactic", 40, "$17.99", "$29.99"),
            W(646570, "Slay the Spire", 35, "$16.24", "$24.99"), W(892970, "Valheim", 25, "$14.99", "$19.99"), W(1868140, "DAVE THE DIVER", 20, "$15.99", "$19.99"),
        ];
        RankedGame R(int n, int id, string name, int genre, int? moved, int? players, string price, int off = 0) =>
            new(id, name, Art(id, n == 0 ? "library_hero" : "header"), [genre], moved, players, price, off > 0 ? new(off, price, "$39.99", ends) : null);
        RankedGame[] trending =
        [
            R(0, 1145350, "Hades II", GameGenres.ActionRoguelike, 58, null, "$14.99", 50), R(1, 892970, "Valheim", GameGenres.Survival, 41, null, "$14.99", 25), R(2, 1086940, "Baldur's Gate 3", GameGenres.Rpg, 22, null, "$44.99"),
            R(3, 105600, "Terraria", GameGenres.Adventure, 17, null, "$1.99", 80), R(4, 548430, "Deep Rock Galactic", GameGenres.Shooter, 9, null, "$17.99", 40), R(5, 413150, "Stardew Valley", GameGenres.Simulation, 6, null, "$14.99"), R(6, 646570, "Slay the Spire", GameGenres.Strategy, null, null, "$16.24", 35),
        ];
        RankedGame[] playing =
        [
            R(0, 730, "Counter-Strike 2", GameGenres.Shooter, 0, 1_311_202, "Free"), R(1, 570, "Dota 2", GameGenres.Strategy, 1, 770_898, "Free"), R(2, 578080, "PUBG: BATTLEGROUNDS", GameGenres.Shooter, -1, 682_601, "Free"),
            R(3, 1172470, "Apex Legends", GameGenres.Shooter, 3, 195_658, "Free"), R(4, 1086940, "Baldur's Gate 3", GameGenres.Rpg, 2, 98_400, "$44.99"), R(5, 413150, "Stardew Valley", GameGenres.Simulation, null, 88_250, "$14.99"), R(6, 105600, "Terraria", GameGenres.Adventure, -2, 48_849, "$1.99"),
        ];
        RankedGame[] sellers =
        [
            R(0, 1086940, "Baldur's Gate 3", GameGenres.Rpg, 2, null, "$44.99"), R(1, 1145350, "Hades II", GameGenres.ActionRoguelike, null, null, "$14.99", 50), R(2, 730, "Counter-Strike 2", GameGenres.Shooter, -2, null, "Free"),
            R(3, 292030, "The Witcher 3: Wild Hunt", GameGenres.Rpg, 5, null, "$9.99", 75), R(4, 892970, "Valheim", GameGenres.Survival, 0, null, "$14.99", 25), R(5, 413150, "Stardew Valley", GameGenres.Simulation, 1, null, "$14.99"), R(6, 1868140, "DAVE THE DIVER", GameGenres.Adventure, -3, null, "$15.99", 20),
        ];
        var dates = new SaleCalendar([new("Winter Sale", "winter", Day(-5), ends), new("Spring Sale", "spring", Day(82), Day(89)), new("Summer Sale", "summer", Day(180), Day(194))],
            [new("Shop Keeper Fest", "amber", Day(24), Day(31)), new("Puzzle Fest", "violet", Day(52), Day(59)), new("Ocean Fest", "teal", Day(110), Day(117))]);
        // #453: You might like. Their tags are chosen to be like the demo library's games.
        PopularGame P(int id, string name, int good, params int[] tags) => new(id, name, Art(id, "library_600x900"), [.. tags], good);
        PopularGame[] popular =
        [
            P(588650, "Dead Cells", 97, GameGenres.ActionRoguelike, GameGenres.Roguelike, GameGenres.Action, GameGenres.Rpg, GameGenres.Platformer), P(599140, "Graveyard Keeper", 85, GameGenres.Simulation, GameGenres.Rpg, GameGenres.Casual, GameGenres.Adventure),
            P(250900, "The Binding of Isaac: Rebirth", 97, GameGenres.ActionRoguelike, GameGenres.Roguelike, GameGenres.Action), P(606150, "Moonlighter", 82, GameGenres.ActionRoguelike, GameGenres.Rpg, GameGenres.Simulation, GameGenres.Action),
            P(632360, "Risk of Rain 2", 95, GameGenres.ActionRoguelike, GameGenres.Roguelike, GameGenres.Action, GameGenres.Shooter), P(1868140, "DAVE THE DIVER", 96, GameGenres.Adventure, GameGenres.Rpg, GameGenres.Simulation, GameGenres.Casual),
            P(311690, "Enter the Gungeon", 95, GameGenres.Roguelike, GameGenres.ActionRoguelike, GameGenres.Action), P(1435790, "Escape Simulator", 92, GameGenres.Puzzle, GameGenres.Simulation, GameGenres.Casual),
        ];
        var prices = new Dictionary<int, StorePrice> { [606150] = new(75, "$4.99", "$19.99", ends), [1868140] = new(20, "$15.99", "$19.99", ends) };
        const string art = "images/27766192/";
        return new ShopShown(sales, now.AddHours(-3), new Dictionary<Chart, IReadOnlyList<RankedGame>> { [Chart.Trending] = trending, [Chart.Playing] = playing, [Chart.Sellers] = sellers },
            new Dictionary<Chart, DateTimeOffset?> { [Chart.Trending] = now.AddHours(-2), [Chart.Playing] = now.AddHours(-2), [Chart.Sellers] = now.AddHours(-2) }, dates,
            new Dictionary<string, SaleArt> { [dates.Sales[0].Key] = new($"{art}84fc04d1f2bbb15ace64ccf15e426e174026ae24.jpg", $"{art}4e19dfc6965e1f6a7a14ec5e475ee8cc18a5727f.jpg") },
            popular, now.AddDays(-2), prices);
    }
}
