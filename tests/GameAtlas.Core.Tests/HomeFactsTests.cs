using GameAtlas.Core.Details;

namespace GameAtlas.Core.Tests;

/// <summary>#148: the words on Home's icon chips and the description under them.</summary>
public class HomeFactsTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 h")]
    [InlineData(3859, "64 h")]
    public void Playtime(int? minutes, string? expected) => Assert.Equal(expected, HomeFacts.Playtime(minutes));

    [Theory]
    [InlineData(1, "1 minute played")]
    [InlineData(45, "45 minutes played")]
    [InlineData(90, "1 hour played")]
    [InlineData(3859, "64 hours played")]
    public void PlaytimeName(int minutes, string expected) => Assert.Equal(expected, HomeFacts.PlaytimeName(minutes));

    [Theory]
    [InlineData(0, "Today")]
    [InlineData(1, "Yesterday")]
    [InlineData(3, "3 days ago")]
    [InlineData(8, "Last week")]
    [InlineData(21, "3 weeks ago")]
    [InlineData(40, "Last month")]
    [InlineData(150, "5 months ago")]
    [InlineData(400, "Last year")]
    [InlineData(800, "2 years ago")]
    public void PlayedAgo(int daysBack, string expected)
    {
        var today = new DateTime(2026, 12, 8, 15, 0, 0, DateTimeKind.Local);
        var when = new DateTimeOffset(today.AddDays(-daysBack));
        Assert.Equal(expected, HomeFacts.PlayedAgo(when, today));
    }

    [Fact]
    public void Description_drops_a_tagline_heading()
    {
        var text = "The Unknown Journey Continues…\nHollow Knight: Silksong is the epic sequel to Hollow Knight.";
        Assert.Equal("Hollow Knight: Silksong is the epic sequel to Hollow Knight.", HomeFacts.Description(text));
    }

    [Fact]
    public void Description_drops_a_title_like_first_line_without_punctuation()
    {
        Assert.Equal("Build a farm.", HomeFacts.Description("A New Life Awaits\n\nBuild a farm."));
    }

    [Fact]
    public void Description_drops_the_separate_tagline_and_the_title()
    {
        Assert.Equal("Fight your way out.", HomeFacts.Description("Escape the vault. Fight your way out.", tagline: "Escape the vault."));
        Assert.Equal("Fight your way out.", HomeFacts.Description("Ember Vault\nFight your way out.", title: "Ember Vault"));
    }

    [Theory]
    [InlineData("Explore a vast world.\n\nThen fight.", "Explore a vast world. Then fight.")] // a sentence first: kept
    [InlineData("A short heading…", "A short heading…")] // nothing after it: kept
    [InlineData("Is this the end?\nNo.", "Is this the end? No.")]
    public void Description_keeps_prose_as_one_paragraph(string text, string expected) => Assert.Equal(expected, HomeFacts.Description(text));

    [Fact]
    public void Description_of_nothing_is_empty() => Assert.Equal("", HomeFacts.Description(null));
}
