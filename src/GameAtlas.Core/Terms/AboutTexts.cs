using System.Globalization;

namespace GameAtlas.Core.Terms;

/// <summary>
/// #325: the words in Settings › About. Every row is at most two lines; the long texts (what's new, trademarks,
/// privacy, Beta Terms) open in a scrolling sheet, B closes it.
/// </summary>
public static class AboutTexts
{
    /// <summary>The version these notes are for (the minor in Package.appxmanifest).</summary>
    public const string WhatsNewVersion = "0.30";

    /// <summary>The same lines as "What's new in this version" in docs/store-submission.md (a test keeps them equal).</summary>
    public static IReadOnlyList<string> WhatsNew { get; } =
    [
        "A sidebar on every page: Home, Library, Apps, For You, Settings and your profile picture. Press Left from the first column to go to it, or LB and RB (L1 and R1) to change page from anywhere.",
        "Everything is drawn at one scale, so the text and the covers keep the same size next to each other on every screen and at every Windows display scale. Choose the tile size, Large, Medium or Small, for your handheld's screen and for a TV or monitor (Settings, Appearance).",
        "The Library is all covers, with one row of genres above them. Choose Library in the sidebar again, or tap the heading, for the categories, the sort and Update all.",
        "Menu (☰) on a game opens a short menu: play, favourite, add to collection, hide from Home or uninstall. X opens the game's page and Y searches, on Home and in the Library alike.",
        "Tiles are easier to read: a small sign shows when a game isn't installed or has an update, the percentage while it installs, and on Home the selected game stands out.",
        "Make it yours: six accent colours, and a sidebar in your own order without the pages you don't use (Settings › Appearance).",
        "Games you hide from Home are in one list, where you can show them again (Settings › Appearance › Hidden games).",
        "For You is new, with three tabs you switch with LT and RT (L2 and R2). Deals shows the sale that is on, the games on your Steam wishlist that are on sale, and the sales that come next.",
        "Buzz, the second tab, shows what is going on on Steam: trending games, the most played today and this week's top sellers.",
        "You, the third tab, shows games you own and haven't played yet, games you might like, the game to pick up again, what you played most, your latest achievement, the power each game uses and your device's health. Y takes a game off the list for good.",
        "You might like suggests well reviewed games like the ones you play, and names the game each is like. It's worked out on your device: what you play is never sent.",
        "Your yearly recap opens from the menu on your profile picture. A game's status and Share your progress are on its page, and Clean up & get ready to play is in Settings › System.",
        "Stage Left shows each game's latest update, your achievements and your last seven days, and fills free spots with games you own.",
        "Stage Left fills the screen down to the end of the sidebar: bigger covers, a wider logo and more space between the lines, with the genres as icons.",
        "Your profile picture is your Steam picture first, then your Windows one (Settings › Accounts & profile).",
        "Dark game logos have a soft glow, so you can read them on any backdrop.",
        "Home sits on one middle line with the sidebar, and shows each thing once: the bar at the bottom names the buttons, and where a description comes from is on the game page.",
        "You can tap or click the names in the bar at the bottom: each does what its button does, on every page.",
        "Pause screen: while a game you started from Game Atlas is running, hold View and Menu (Create and Options) for half a second, or press the Library button on a ROG Xbox Ally. The game minimises and Game Atlas shows Resume and Quit. Online games keep running while minimised.",
        "Each game's description, genre, release year and artwork now come from its own store: Steam or the Microsoft Store. A game without artwork shows a card with its name.",
        "Epic Games and GOG aren't supported for now. Your games are still installed, and you can add one from its program: Library, Installed, Add a game.",
        "The Game Bar widget is gone; the pause screen works on every device. The widget's picture (brightness, contrast, colour) controls are in AMD Software.",
        "Sound shortcut: hold View and LB (Create and L1) to turn the sound off or on without leaving the game.",
        "Collections: make your own groups of games. Name one with the controller, tick the games in it, or use Add to collection in a game's menu.",
        "Installing from Steam says what Steam is doing, also for very big games: reserving space, downloading with the percentage and time left, or putting files in place. If it stops, it says why.",
        "Xbox games are uninstalled in Windows Settings: Game Atlas opens the game's page there and you confirm. Add app lists every app in Windows' own app list.",
    ];

    public const string TrademarksSummary = "Store names and logos belong to their owners";

    public static IReadOnlyList<TermsSection> Trademarks { get; } =
    [
        new("Trademarks",
            "Steam and the Steam logo are trademarks and/or registered trademarks of Valve Corporation. " +
            "Xbox is a trademark of the Microsoft group of companies."),
        new("Not affiliated",
            "Game Atlas is not affiliated with or endorsed by these companies. Game names and artwork belong to their owners."),
    ];

    public const string PrivacySummary = "What Game Atlas sends, and what stays on this handheld";

    public static IReadOnlyList<TermsSection> Privacy { get; } =
    [
        new("Stays on this handheld",
            "Your game list, play time, settings, artwork and profile picture are kept in Game Atlas's own folder on this device. " +
            "So are your play sessions, the games you marked Not for me, the power each game uses, and copies of prices, charts and store pictures (about 100 MB at most). " +
            "Game Atlas reads the stores' own files on this PC to list your games; it never asks for a store password and doesn't sign in to any store."),
        new("What Game Atlas sends",
            "No account, no analytics, no ads, no tracking. Your library and what you play are never sent. The services below see your IP address, like every service you connect to, and only what's named here."),
        new("Steam",
            "The app ID of a game, for its description, artwork, price and latest update, with your Windows language and region. For You also asks for Steam's charts and most popular games, which are the same questions for everyone, for your region's prices, and for the public announcement of a sale. " +
            "Your public Steam account number, for your public wishlist, your achievements in games you play and your Steam profile picture, unless you choose another picture. No password or sign-in."),
        new("Microsoft",
            "An Xbox game's package name, for its description and artwork, with your Windows language and region. Update checks go through the Microsoft Store and Windows Update."),
        new("Wikipedia and Wikidata",
            "The title of a game no store knows, for a short description."),
        new("GitHub",
            "The public list of Steam's sale dates, once a day at most; nothing about you is in it. Test builds also ask for the list of test builds, and download the one you choose to install."),
        new("Crash reports",
            "Only if you say yes (Settings › System › Crash reports). A report goes to Sentry (sentry.io). It is cleaned of your names, accounts, game titles, folders and keys before it is sent, and stored there so the crash can be fixed."),
        new("The full policy",
            "PRIVACY.md at https://github.com/bertology1/mirana. Questions: open an issue there."),
    ];

    /// <summary>"Agreed 11 Dec 2026", in the device's time zone; "Not agreed yet" before the first-run screen.</summary>
    public static string Agreed(DateTimeOffset? at) =>
        at is { } a ? "Agreed " + a.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "Not agreed yet";

    /// <summary>The fonts row's detail: the licence and the font names, one line.</summary>
    public static string Fonts(IEnumerable<string> names) => "SIL Open Font License 1.1 · " + string.Join(", ", names);

    /// <summary>
    /// #325: the font licences for the sheet: each font's copyright line, then the licence text once (the files are
    /// the same OFL 1.1 after their copyright lines). <paramref name="files"/> are each font's name and licence file text.
    /// </summary>
    public static IReadOnlyList<TermsSection> FontLicences(IEnumerable<(string Name, string Text)> files)
    {
        var sections = new List<TermsSection>();
        string? licence = null;
        foreach (var (name, text) in files)
        {
            var normal = text.Replace("\r\n", "\n");
            var split = normal.IndexOf("This Font Software is licensed", StringComparison.Ordinal);
            var copyright = (split > 0 ? normal[..split] : "").Trim();
            sections.Add(new(name, copyright.Length > 0 ? copyright : "Licensed under the SIL Open Font License 1.1."));
            if (licence is null && split >= 0) licence = normal[split..].Trim();
        }
        if (licence is not null) sections.Add(new("SIL Open Font License 1.1", licence));
        return sections;
    }
}
