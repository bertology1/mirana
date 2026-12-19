using GameAtlas.Core.Terms;
using Xunit;

namespace GameAtlas.Core.Tests;

public class AboutTextsTests
{
    [Fact]
    public void Whats_new_matches_the_store_listing()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "docs", "store-submission.md"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var doc = File.ReadAllText(Path.Combine(dir!.FullName, "docs", "store-submission.md"));
        var start = doc.IndexOf($"## What's new in this version ({AboutTexts.WhatsNewVersion}.0)", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var end = doc.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        var lines = doc[start..end].Split('\n').Where(l => l.StartsWith("• ", StringComparison.Ordinal)).Select(l => l[2..].Trim()).ToList();
        Assert.Equal(lines, AboutTexts.WhatsNew);
    }

    [Fact]
    public void Rows_are_short()
    {
        Assert.Equal("Agreed 11 Dec 2026", AboutTexts.Agreed(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal("Not agreed yet", AboutTexts.Agreed(null));
        Assert.Equal("SIL Open Font License 1.1 · Bitcount, Famicom, Atlas", AboutTexts.Fonts(["Bitcount", "Famicom", "Atlas"]));
        Assert.True(AboutTexts.TrademarksSummary.Length < 60);
        Assert.True(AboutTexts.PrivacySummary.Length < 60);
    }

    [Fact]
    public void Font_licences_list_each_font_then_the_licence_once()
    {
        var ofl = "This Font Software is licensed under the SIL Open Font License, Version 1.1.\r\nPREAMBLE";
        var sections = AboutTexts.FontLicences([("Inter", "Copyright 2016 Inter\r\n\r\n" + ofl), ("Outfit", "Copyright 2021 Outfit\n\n" + ofl)]);
        Assert.Equal(["Inter", "Outfit", "SIL Open Font License 1.1"], sections.Select(s => s.Heading));
        Assert.Equal("Copyright 2016 Inter", sections[0].Body);
        Assert.EndsWith("PREAMBLE", sections[2].Body);
    }
}
