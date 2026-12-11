using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using GameAtlas.Core.Terms;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#289: agreeing to the Beta Terms survives a restart, even when settings.json doesn't.</summary>
public class TermsConsentTests
{
    private static GameAtlasSettings Agreed() =>
        BetaTerms.Accept(new GameAtlasSettings(), new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero), "0.25.1.0");

    [Fact]
    public async Task Agreement_is_read_back_after_a_save()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        await new SettingsStore(file).SaveAsync(Agreed());
        Assert.False(BetaTerms.NeedsConsent(await new SettingsStore(file).LoadAsync()));
    }

    [Fact]
    public async Task Unreadable_file_falls_back_to_the_last_good_copy()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        await new SettingsStore(file).SaveAsync(Agreed());
        File.WriteAllText(file, ""); // emptied by a power cut
        var notes = new List<string>();
        var loaded = await new SettingsStore(file) { Log = notes.Add }.LoadAsync();
        Assert.False(BetaTerms.NeedsConsent(loaded));
        Assert.Contains(notes, n => n.Contains("settings.json.bak"));
        Assert.True(File.Exists(file + ".unreadable"));
    }

    [Fact]
    public async Task Missing_file_falls_back_to_the_last_good_copy()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        await new SettingsStore(file).SaveAsync(Agreed());
        File.Delete(file);
        Assert.False(BetaTerms.NeedsConsent(await new SettingsStore(file).LoadAsync()));
    }

    [Fact]
    public async Task Fresh_install_still_asks()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        Assert.True(BetaTerms.NeedsConsent(await new SettingsStore(file).LoadAsync()));
    }

    [Fact]
    public async Task Broker_update_keeps_the_backup_current()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "settings.json");
        await new SettingsStore(file).SaveAsync(new GameAtlasSettings());
        await new SettingsStore(file).UpdateAsync(_ => Agreed());
        File.WriteAllText(file, "{ broken");
        Assert.False(BetaTerms.NeedsConsent(await new SettingsStore(file).LoadAsync()));
    }

    [Fact]
    public void Marker_puts_the_agreement_back_when_settings_lost_it()
    {
        using var dir = new TempDir();
        var at = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        Assert.True(OnceMarker.Set(dir.Path, OnceMarker.BetaTerms, at));
        var lost = new GameAtlasSettings();
        var (show, restore, _) = OnceMarker.Decide(!BetaTerms.NeedsConsent(lost), OnceMarker.ShownAt(dir.Path, OnceMarker.BetaTerms));
        Assert.False(show);
        Assert.True(restore);
        var back = BetaTerms.Restore(lost, at);
        Assert.False(BetaTerms.NeedsConsent(back));
        Assert.Equal(at, back.TermsAcceptedAt);
    }

    [Fact]
    public void No_marker_and_no_agreement_shows_the_terms()
    {
        using var dir = new TempDir();
        var (show, restore, _) = OnceMarker.Decide(false, OnceMarker.ShownAt(dir.Path, OnceMarker.BetaTerms));
        Assert.True(show);
        Assert.False(restore);
    }
}
