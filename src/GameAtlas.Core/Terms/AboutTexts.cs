using System.Globalization;

namespace GameAtlas.Core.Terms;

/// <summary>
/// #325: the words in Settings › About. Every row is at most two lines; the long texts (what's new, trademarks,
/// privacy, Beta Terms) open in a scrolling sheet, B closes it.
/// </summary>
public static class AboutTexts
{
    /// <summary>The version these notes are for (the minor in Package.appxmanifest).</summary>
    public const string WhatsNewVersion = "0.28";

    /// <summary>The same lines as "What's new in this version" in docs/store-submission.md (a test keeps them equal).</summary>
    public static IReadOnlyList<string> WhatsNew { get; } =
    [
        "The Library has a side rail: All games, Installed, Updates, Favourites, every store, Other platforms and your collections, with their counts. Press Left from the first column to open it; LT and RT still move one category at a time. Chips under the heading narrow a category to Not played, In progress or Beaten.",
        "Collections: make your own groups of games. Name one with the controller, tick the games in it, or use Add to collection in Game options. Deleting a collection never removes a game.",
        "Pause screen: while a game you started from Game Atlas is running, press the Library button on a ROG Xbox Ally, or hold View and Menu (Create and Options) for half a second on other devices. The game minimises and Game Atlas shows Resume, its frame generation and scaling settings, and Quit. B, or the same button again, goes back to the game. Online games keep running while minimised.",
        "In-game shortcuts: hold View and RB (Create and R1) to turn frame generation on or off, or View and LB (Create and L1) for the sound, without leaving the game. Frame generation uses Lossless Scaling (sold separately). Turn the shortcuts off in Settings › System › Controls.",
        "Quit game closes everything the launch started, and says so only once it has closed. A game that stays open asks first; force quit has to be held. Stores and programs you already had open are left alone.",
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
