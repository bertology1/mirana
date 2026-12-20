using System.Text.Json;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using GameAtlas.Core.Terms;

namespace GameAtlas.Core.Tests;

/// <summary>#261: the Beta Terms, agreed to once on first launch.</summary>
public class BetaTermsTests
{
    [Fact]
    public void A_new_install_and_a_beta_user_who_updated_are_asked_once()
    {
        Assert.True(BetaTerms.NeedsConsent(new GameAtlasSettings()));
        // A settings file from before #261 has no terms keys: asked on the next launch.
        var old = JsonSerializer.Deserialize("{\"InGameControlsAsked\":true}", GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.True(BetaTerms.NeedsConsent(old));
    }

    [Fact]
    public void Agreeing_records_the_version_time_and_app_and_is_never_asked_again()
    {
        var at = new DateTimeOffset(2026, 12, 9, 16, 30, 0, TimeSpan.FromHours(8));
        var s = BetaTerms.Accept(new GameAtlasSettings(), at, "0.19.600.0");
        Assert.Equal(BetaTerms.Version, s.TermsAcceptedVersion);
        Assert.Equal(TimeSpan.Zero, s.TermsAcceptedAt!.Value.Offset);
        Assert.Equal(at, s.TermsAcceptedAt);
        Assert.Equal("0.19.600.0", s.TermsAcceptedAppVersion);
        Assert.False(BetaTerms.NeedsConsent(s));

        // Saved and read back (a restart or an update): still agreed.
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(s, GameAtlasJson.Default.GameAtlasSettings), GameAtlasJson.Default.GameAtlasSettings)!;
        Assert.False(BetaTerms.NeedsConsent(back));
        Assert.Equal(s.TermsAcceptedAt, back.TermsAcceptedAt);
        // A later terms version doesn't ask again: the screen is shown once.
        Assert.False(BetaTerms.NeedsConsent(back with { TermsAcceptedVersion = "beta-0.9" }));
    }

    [Fact]
    public void Let_s_go_stays_off_until_the_box_is_ticked()
    {
        var m = new TermsConsentModel();
        Assert.Equal(TermsFocus.Agree, m.Focus);
        Assert.False(m.Agreed);
        m.Right();
        Assert.Equal(TermsFocus.Agree, m.Focus); // Let's go can't take focus while it's off
        Assert.Equal(TermsOutcome.None, m.TapGo());

        Assert.Equal(TermsOutcome.None, m.A()); // ticks the box, moves to Let's go
        Assert.True(m.Agreed);
        Assert.Equal(TermsFocus.Go, m.Focus);
        Assert.Equal(TermsOutcome.Accept, m.A());
    }

    [Fact]
    public void Unticking_goes_back_to_the_box_and_turns_let_s_go_off()
    {
        var m = new TermsConsentModel();
        m.A();
        m.Left();
        Assert.Equal(TermsFocus.Agree, m.Focus);
        m.A();
        Assert.False(m.Agreed);
        Assert.Equal(TermsFocus.Agree, m.Focus);
        Assert.Equal(TermsOutcome.None, m.TapGo());
    }

    [Fact]
    public void Y_reads_the_terms_and_b_comes_back_to_the_box_b_again_quits()
    {
        var m = new TermsConsentModel();
        m.A(); // ticked, on Let's go
        m.Y();
        Assert.True(m.Reading);
        Assert.Equal(TermsOutcome.None, m.A()); // A does nothing while reading
        Assert.Equal(TermsOutcome.None, m.B());
        Assert.False(m.Reading);
        Assert.Equal(TermsFocus.Agree, m.Focus);
        Assert.True(m.Agreed);
        Assert.Equal(TermsOutcome.Quit, m.B());
    }

    [Fact]
    public void The_cards_only_claim_what_game_atlas_does()
    {
        Assert.Equal(4, BetaTerms.Cards.Count);
        Assert.Equal([TermsIcon.Flask, TermsIcon.Puzzle, TermsIcon.Scale, TermsIcon.Shield], BetaTerms.Cards.Select(c => c.Icon));
        var all = string.Join(" ", BetaTerms.Cards.Select(c => c.Title + " " + c.Text).Concat(BetaTerms.Sections.Select(s => s.Heading + " " + s.Body)));
        foreach (var word in new[] { "TDP", "power limit", "frame cap", "OptiScaler", "FPS limit" })
            Assert.DoesNotContain(word, all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_terms_in_the_app_match_beta_terms_md()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "BETA-TERMS.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var md = Squash(File.ReadAllText(Path.Combine(dir!.FullName, "BETA-TERMS.md")));
        Assert.Contains(BetaTerms.Version, md);
        Assert.Contains(BetaTerms.LastUpdated, md);
        foreach (var s in BetaTerms.Sections)
        {
            Assert.Contains("## " + s.Heading, md);
            Assert.Contains(Squash(s.Body), md);
        }
    }

    [Fact]
    public void The_terms_link_fits_in_the_qr_code()
    {
        var qr = GameAtlas.Core.Share.QrCode.Encode(BetaTerms.TermsUrl);
        Assert.True(qr.Version <= GameAtlas.Core.Share.QrCode.MaxVersion);
    }

    [Fact]
    public void Crash_reports_are_asked_on_the_first_run_screen_and_off_until_ticked()
    {
        var m = new TermsConsentModel(offerCrashReports: true);
        Assert.False(m.SendCrashReports);
        Assert.False(m.Up());
        Assert.True(m.Down());
        Assert.Equal(TermsFocus.CrashReports, m.Focus);
        Assert.False(m.Down());
        Assert.Equal(TermsOutcome.None, m.A());
        Assert.True(m.SendCrashReports);
        Assert.Equal(TermsFocus.CrashReports, m.Focus); // ticking it doesn't move on
        m.Right();
        Assert.Equal(TermsFocus.CrashReports, m.Focus); // Let's go is off until "I agree" is ticked
        Assert.True(m.Up());
        m.A(); // I agree
        Assert.Equal(TermsFocus.Go, m.Focus);
        Assert.Equal(TermsOutcome.Accept, m.A());
        Assert.True(m.CrashReportsAnswer);

        var at = DateTimeOffset.UtcNow;
        Assert.Equal(GameAtlas.Core.Diagnostics.CrashReportMode.Always, BetaTerms.Accept(new GameAtlasSettings(), at, "1", true).CrashReports);
        Assert.Equal(GameAtlas.Core.Diagnostics.CrashReportMode.Never, BetaTerms.Accept(new GameAtlasSettings(), at, "1", false).CrashReports);
        Assert.Equal(GameAtlas.Core.Diagnostics.CrashReportMode.Ask, BetaTerms.Accept(new GameAtlasSettings(), at, "1").CrashReports);
    }

    [Fact]
    public void Without_crash_reports_in_the_build_the_question_isnt_asked()
    {
        var m = new TermsConsentModel();
        Assert.False(m.Down());
        m.ToggleCrashReports();
        Assert.False(m.SendCrashReports);
        Assert.Null(m.CrashReportsAnswer);
    }

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ");
}
