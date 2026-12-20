using GameAtlas.Core.Models;

namespace GameAtlas.Core.Terms;

/// <summary>The large outlined icon in a first-run card's corner (#261).</summary>
public enum TermsIcon { Flask, Puzzle, Scale, Shield }

/// <summary>One of the four cards on the first-run screen (#261).</summary>
public sealed record TermsCard(string Title, string Text, TermsIcon Icon);

/// <summary>One section of the full Beta Terms; paragraphs are separated by a blank line.</summary>
public sealed record TermsSection(string Heading, string Body);

/// <summary>
/// #261: the Beta Terms the player agrees to once, on first launch. The full text is also in BETA-TERMS.md at the
/// root of the repository (the Store's "Additional license terms" link); a test keeps the two the same. The cards
/// only claim what Game Atlas really does.
/// </summary>
public static class BetaTerms
{
    /// <summary>Saved as TermsAcceptedVersion. A new version doesn't ask again (the screen is shown once): #346 (beta-1.1, cleanup
    /// and Windows settings) needs no new consent, since neither does anything without its own OK.</summary>
    public const string Version = "beta-1.1";
    public const string LastUpdated = "20 December 2026";
    public const string TermsUrl = "https://github.com/bertology1/mirana/blob/claude/friendly-faraday-1f9y9d/BETA-TERMS.md";
    public const string PrivacyUrl = "https://github.com/bertology1/mirana/blob/claude/friendly-faraday-1f9y9d/PRIVACY.md";

    public const string Title = "Welcome to the Game Atlas beta";
    public const string Intro = "Thanks for trying it early. A few things to know before you jump in:";
    public const string AgreeText = "I agree to the Beta Terms and Privacy Policy";

    public static IReadOnlyList<TermsCard> Cards { get; } =
    [
        new("It’s still in beta",
            "Features may change, and you might hit the odd bug. Game Atlas is provided as is while we polish it, and your feedback shapes what comes next.",
            TermsIcon.Flask),
        new("Works with your other apps",
            "Your games still launch through their own stores. If you use Lossless Scaling, Game Atlas can start it and adjust its profiles for you, and it backs up your settings first. When you ask, it can also clean up leftover files and open or change Windows settings for gaming. It always asks first.",
            TermsIcon.Puzzle),
        new("Their rules still apply",
            "Game stores, online games and Lossless Scaling each have their own terms. Using Game Atlas doesn’t change those.",
            TermsIcon.Scale),
        new("You’re in control of your data",
            "Crash reports are only sent if you say yes. The Privacy Policy explains exactly what Game Atlas keeps and why.",
            TermsIcon.Shield),
    ];

    public static IReadOnlyList<TermsSection> Sections { get; } =
    [
        new("1. About these terms",
            "These Beta Terms are an agreement between you and mshroom, the developer of Game Atlas, for using the beta of Game Atlas. By ticking \"I agree\" and choosing Let's go, you accept them and the Privacy Policy. If you don't agree, choose Quit and don't use Game Atlas."),
        new("2. It's a beta",
            "Game Atlas is still being built. Features may change, move or be removed, and you may find bugs. We may update the beta, pause it or end it at any time.\n\n" +
            "Game Atlas is provided \"as is\" and \"as available\", without warranties of any kind, as far as the law allows. Keep your own backups of anything that matters to you."),
        new("3. What Game Atlas does on your PC",
            "Game Atlas lists the games you have in Steam, the Xbox app, Epic Games and GOG, shows their artwork and starts them through each store's own app. It doesn't install, buy or change games itself; installing, updating and uninstalling are handed to the store.\n\n" +
            "If you use Lossless Scaling and turn frame generation on for a game, Game Atlas starts Lossless Scaling and adds or changes that game's profile in Lossless Scaling's settings file. It backs up the file before each change, changes only the profiles it made, and doesn't change Lossless Scaling's settings on a version it hasn't been tested with.\n\n" +
            "When you ask, Game Atlas can also clean up files and help with Windows settings for gaming. Clean up removes only the kinds of files it lists (leftovers from uninstalled games, old temporary files, crash dumps and, if you tick them, shader caches and Game Atlas's own artwork cache) and never your saves, screenshots or personal files. For Windows settings it opens the matching Windows Settings page, or makes a change only after you say OK. It always asks first."),
        new("4. Other apps and services",
            "Game stores, online games, anti-cheat systems and Lossless Scaling each have their own terms, and those still apply to you. Game Atlas isn't made by, or affiliated with, any of them. Some online games don't allow overlays or frame generation tools: Game Atlas warns you about the games it knows of, but it's up to you to follow each game's rules."),
        new("5. Your data",
            "Game Atlas runs on your device. It sends a crash report only when you say yes, and you can change that in Settings. The Privacy Policy explains what Game Atlas reads, what it keeps and why."),
        new("6. Feedback",
            "If you send us feedback or ideas, we may use them to improve Game Atlas without owing you anything for them. Please don't include personal details you don't want to share."),
        new("7. Limits of responsibility",
            "As far as the law allows, mshroom isn't responsible for any loss of data, game progress or settings, or for any indirect or consequential loss, from using the beta. Nothing in these terms limits rights you have under the law where you live that can't be limited."),
        new("8. Changes and contact",
            "We may update these terms; the version in Game Atlas and online always shows the date it was last updated. Questions or problems: https://github.com/bertology1/mirana/issues."),
    ];

    /// <summary>True until the player has agreed once; never again after that, whatever the app or terms version.</summary>
    public static bool NeedsConsent(GameAtlasSettings settings) => string.IsNullOrWhiteSpace(settings.TermsAcceptedVersion);

    /// <summary>
    /// #289: the agreement put back from the marker kept beside settings.json, for a settings file that lost it. The
    /// time is the marker's (when known); the app version that agreed isn't known any more, so it stays as it is.
    /// </summary>
    public static GameAtlasSettings Restore(GameAtlasSettings settings, DateTimeOffset? agreedAt) => settings with
    {
        TermsAcceptedVersion = Version,
        TermsAcceptedAt = agreedAt is { } at && at != DateTimeOffset.MinValue ? at.ToUniversalTime() : settings.TermsAcceptedAt,
    };

    /// <summary>The settings with this agreement recorded: the terms version, when (UTC) and the app version.</summary>
    /// <summary>The crash reports question on the first-run screen: off until the player ticks it.</summary>
    public const string CrashReportsText = "Send crash reports automatically";
    public const string CrashReportsDetail = "No names, accounts, game titles, folders or keys. You can change this in Settings.";

    /// <param name="sendCrashReports">The first-run answer: on sends them automatically, off never; null leaves the setting.</param>
    public static GameAtlasSettings Accept(GameAtlasSettings settings, DateTimeOffset now, string appVersion, bool? sendCrashReports = null) => settings with
    {
        TermsAcceptedVersion = Version,
        TermsAcceptedAt = now.ToUniversalTime(),
        TermsAcceptedAppVersion = appVersion,
        CrashReports = sendCrashReports switch
        {
            true => Diagnostics.CrashReportMode.Always,
            false => Diagnostics.CrashReportMode.Never,
            null => settings.CrashReports,
        },
    };
}

/// <summary>Which part of the first-run screen's bottom bar has focus (#261).</summary>
public enum TermsFocus { Agree, CrashReports, Go }

/// <summary>What a press on the first-run screen asks the app to do (#261).</summary>
public enum TermsOutcome { None, Accept, Quit }

/// <summary>
/// #261: the first-run screen's controller logic. Focus starts on the unticked "I agree" box; A ticks it and moves to
/// Let's go, which only works once the box is ticked. Y reads the full terms; B there goes back to the box. B on the
/// screen quits without agreeing. Focus never leaves the screen.
/// </summary>
public sealed class TermsConsentModel(bool offerCrashReports = false)
{
    public bool Agreed { get; private set; }
    /// <summary>The crash reports box (below "I agree"), only in a build that can send them. Unticked at first.</summary>
    public bool OffersCrashReports => offerCrashReports;
    public bool SendCrashReports { get; private set; }
    public TermsFocus Focus { get; private set; } = TermsFocus.Agree;
    public bool Reading { get; private set; }
    public bool CanGo => Agreed;

    /// <summary>The answer to save: null when the question wasn't asked.</summary>
    public bool? CrashReportsAnswer => offerCrashReports ? SendCrashReports : null;

    public TermsOutcome A()
    {
        if (Reading) return TermsOutcome.None;
        switch (Focus)
        {
            case TermsFocus.Agree: ToggleAgree(); return TermsOutcome.None;
            case TermsFocus.CrashReports: ToggleCrashReports(); return TermsOutcome.None;
            default: return Agreed ? TermsOutcome.Accept : TermsOutcome.None;
        }
    }

    public TermsOutcome B()
    {
        if (!Reading) return TermsOutcome.Quit;
        Reading = false;
        Focus = TermsFocus.Agree;
        return TermsOutcome.None;
    }

    public void Y() => Reading = true;

    /// <summary>Left from Let's go returns to the box it came from (I agree).</summary>
    public void Left() { if (!Reading && Focus == TermsFocus.Go) Focus = TermsFocus.Agree; }

    public void Right() { if (!Reading && Agreed) Focus = TermsFocus.Go; }

    /// <summary>Up/Down move between the two boxes; false when there's nowhere to go (the cards scroll instead).</summary>
    public bool Up()
    {
        if (Reading || Focus != TermsFocus.CrashReports) return false;
        Focus = TermsFocus.Agree;
        return true;
    }

    public bool Down()
    {
        if (Reading || !offerCrashReports || Focus != TermsFocus.Agree) return false;
        Focus = TermsFocus.CrashReports;
        return true;
    }

    /// <summary>A on the box, or a tap: ticks or unticks it. Ticking moves to Let's go; unticking stays on the box.</summary>
    public void ToggleAgree()
    {
        Agreed = !Agreed;
        Focus = Agreed ? TermsFocus.Go : TermsFocus.Agree;
    }

    /// <summary>A on the crash reports box, or a tap: ticks or unticks it; focus stays.</summary>
    public void ToggleCrashReports()
    {
        if (!offerCrashReports) return;
        SendCrashReports = !SendCrashReports;
        Focus = TermsFocus.CrashReports;
    }

    /// <summary>A tap on Let's go: the same as A there.</summary>
    public TermsOutcome TapGo() => !Reading && Agreed ? TermsOutcome.Accept : TermsOutcome.None;
}
