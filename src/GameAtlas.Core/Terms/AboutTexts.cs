using System.Globalization;

namespace GameAtlas.Core.Terms;

/// <summary>
/// #325: the words in Settings › About. Every row is at most two lines; the long texts (what's new, trademarks,
/// privacy, Beta Terms) open in a scrolling sheet, B closes it.
/// </summary>
public static class AboutTexts
{
    /// <summary>The version these notes are for (the minor in Package.appxmanifest).</summary>
    public const string WhatsNewVersion = "0.27";

    /// <summary>The same lines as "What's new in this version" in docs/store-submission.md (a test keeps them equal).</summary>
    public static IReadOnlyList<string> WhatsNew { get; } =
    [
        "Other platforms: add games that open with a program you've already installed. Settings › Library › Add launcher walks you through it in seven steps (program, platform, program setup, game folder, file types, launch options, then a test before anything is added). Program setup checks that the program is ready to open games and opens it so you can finish its own first-time setup.",
        "Your games from Other platforms show in the Library under their own pill, with a platform filter (All, PS1, SNES…) and a platform badge on every tile.",
        "Games on several discs are one tile, even when each disc is in a folder of its own; A asks which disc to start, with the last one you played highlighted.",
        "Game Atlas doesn't install programs or provide game files.",
        "Update a game without starting it: Update now in Game options, or every update at once from the Library's Updates view. Steam updates in the background without opening its window.",
        "New setting: hide the store icons on Home's tiles for clean artwork (Settings › Appearance › Store icons on tiles).",
        "The Game Bar widget's Image tab adds Brightness, Contrast and Gamma next to Saturation, on AMD handhelds.",
        "Apps you add on the Apps tab, and your launchers, stay after the device restarts, and the error at start-up after a restart is gone.",
        "Home comes in four layouts, picked in Settings › Appearance: Top Shelf, Footlights (details on top, games along the bottom), Wall of Fame (a poster grid, recently played first) and Stage Left (the game's details on the left, a grid of your games on the right).",
        "Choose how close tiles sit in every grid, from Roomy to Tight (Settings › Appearance › Tile spacing); closer tiles are bigger.",
        "Home shows a short description of the focused game: from its Steam store page, else from IGDB, else from Wikipedia, with the source under it; write your own in Wrong game? › Description. Game options › About this game shows the whole description with genre, release year and developer. On handhelds with an AI chip, artwork can use it: square crops centred on the character, title logos cut out of the key art, and small covers sharpened (Settings › Appearance › Artwork).",
        "Home's bottom-left shows storage, updates waiting, today's play time, battery time left and release reminders, one at a time; choose them in Settings › Appearance › Home screen.",
        "Add a game that isn't on any store from its program: Library › Installed › Add a game.",
        "Game Bar widget: an AMDNR tab on supported AMD chips (experimental, third-party; Game Atlas downloads nothing).",
        "Settings is grouped into seven categories, with an Updates page for Game Atlas, Windows and drivers; LT and RT jump between the sections of a page, and long texts open in a sheet.",
        "Home shows each fact once: genre, play time and the store's logo on one line under the logo, and when you last played in Your sessions.",
        "Clean up & get ready to play (For You › Your handheld › Y): see how much space leftovers from uninstalled games, old temporary files and caches take, and hold A to remove the ones you tick; check Windows settings that matter for games and open their Settings pages; and Close before games asks to close apps you pick when a game starts.",
        "PlayStation controllers (DualSense, DualSense Edge, DualShock 4) work in Game Atlas over USB or Bluetooth, and the button prompts follow the controller you pressed last: PlayStation shapes, L1/R1, Create and Options, or Xbox letters.",
    ];

    public const string TrademarksSummary = "Store names and logos belong to their owners";

    public static IReadOnlyList<TermsSection> Trademarks { get; } =
    [
        new("Trademarks",
            "Steam and the Steam logo are trademarks and/or registered trademarks of Valve Corporation. " +
            "Xbox is a trademark of the Microsoft group of companies. Epic Games is a trademark of Epic Games, Inc. " +
            "GOG and GOG.com are trademarks of CD PROJEKT S.A."),
        new("Not affiliated",
            "Game Atlas is not affiliated with or endorsed by these companies. Game names and artwork belong to their owners."),
    ];

    public const string PrivacySummary = "What Game Atlas sends, and what stays on this handheld";

    public static IReadOnlyList<TermsSection> Privacy { get; } =
    [
        new("Stays on this handheld",
            "Your game list, play time, settings, artwork and profile picture are kept in Game Atlas's own folder on this device. " +
            "Game Atlas reads the stores' own files on this PC to list your games; it never asks for a store password and doesn't sign in to any store. " +
            "Your own SteamGridDB key, if you add one, is kept encrypted in Windows' Credential Locker."),
        new("What Game Atlas sends",
            "Nothing about you: no account, no analytics, no ads, no tracking. The only requests it makes are for public artwork " +
            "(Steam's image servers and SteamGridDB, with the game's title or Steam app ID), a short description of each game from Steam's store, the Game Atlas metadata service (IGDB data) and Wikipedia (with its title or Steam app ID), " +
            "your public Steam profile picture if you choose it, " +
            "and update checks (the Microsoft Store and Windows Update; test builds also read the public list of test builds on GitHub)."),
        new("Crash reports",
            "Only if you say yes (Settings › System › Crash reports). A report is cleaned of your names, accounts, game titles, folders and keys before it is sent to Sentry, which stores it so the crash can be fixed."),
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
