using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using Xunit;

namespace GameAtlas.Core.Tests;

public class RecommenderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static OwnedGame Owned(string title, int minutes, PlayStatus status = PlayStatus.Playing, string[]? genres = null, string[]? dev = null, int daysAgo = 5) =>
        new(title, genres ?? ["RPG"], [], dev ?? [], minutes, Now.AddDays(-daysAgo), status);

    private static Candidate Cand(int id, string title, string[] genres, string[]? dev = null, string? released = "2024-05-01", bool tba = false, string? rating = "teen") =>
        new(id, title, genres, [], dev ?? [], released, tba, null, rating, 80);

    private static readonly OwnedGame[] Three =
    [
        Owned("Paper Crowns", 900, PlayStatus.Beaten),
        Owned("Tidewright", 38 * 60),
        Owned("Lantern Vale", 200, genres: ["Puzzle"]),
    ];

    [Fact]
    public void FewerThanThreeQualifyingGamesGiveNoSuggestions()
    {
        OwnedGame[] owned = [Owned("A", 600), Owned("B", 300), Owned("Installed only", 0), Owned("Barely", 60)];
        Assert.Empty(Recommender.Suggest(owned, [Cand(1, "X", ["RPG"])], [], ContentRating.Any, Now));
    }

    [Fact]
    public void InstalledButUnplayedGamesNeverShapeSuggestions()
    {
        OwnedGame[] owned = [.. Three, Owned("Unplayed Racer", 0, PlayStatus.NotStarted, ["Racing"])];
        var s = Recommender.Suggest(owned, [Cand(1, "Fast Cars", ["Racing"]), Cand(2, "Another RPG", ["RPG"])], [], ContentRating.Any, Now);
        Assert.Equal(["Another RPG"], s.Select(x => x.Game.Title));
    }

    [Fact]
    public void OwnedGamesAreNeverSuggested()
    {
        var s = Recommender.Suggest(Three, [Cand(1, "Tidewright™", ["RPG"]), Cand(2, "New RPG", ["RPG"])], [], ContentRating.Any, Now);
        Assert.DoesNotContain(s, x => x.Game.Title.StartsWith("Tidewright"));
    }

    [Fact]
    public void AbandonedGamesCountAgainstSimilarSuggestions()
    {
        OwnedGame[] owned = [.. Three, Owned("Dropped Shooter", 300, PlayStatus.Abandoned, ["Shooter"]), Owned("Another Dropped", 200, PlayStatus.Abandoned, ["Shooter"])];
        var withShooter = Recommender.Suggest(owned, [Cand(1, "Shooter RPG", ["RPG", "Shooter"]), Cand(2, "Plain RPG", ["RPG"])], [], ContentRating.Any, Now);
        Assert.Equal("Plain RPG", withShooter[0].Game.Title);
    }

    [Fact]
    public void NotForMeRemovesTheGameAndLowersSimilarOnes()
    {
        NotForMe[] no = [new(1, "Puzzle One", ["Puzzle"], [])];
        var s = Recommender.Suggest(Three, [Cand(1, "Puzzle One", ["Puzzle"]), Cand(2, "Puzzle Two", ["Puzzle"]), Cand(3, "RPG Two", ["RPG"])], no, ContentRating.Any, Now);
        Assert.DoesNotContain(s, x => x.Game.Id == 1);
        Assert.Equal("RPG Two", s[0].Game.Title);
    }

    [Fact]
    public void EverySuggestionHasAOneLineReason()
    {
        var s = Recommender.Suggest(Three, [Cand(1, "Ember Choir", ["RPG"]), Cand(2, "Mossbound", ["Puzzle"]), Cand(3, "Studio Game", ["Action"], ["Crown Works"])],
            [], ContentRating.Any, Now);
        Assert.All(s, x => Assert.False(string.IsNullOrWhiteSpace(x.Reason)));
        Assert.Contains(s, x => x.Reason == "Because you beat Paper Crowns");
        Assert.DoesNotContain(s, x => x.Reason.Contains('\n'));
    }

    [Fact]
    public void ContentRatingFilter()
    {
        Assert.False(Recommender.Allowed("mature", ContentRating.Teen));
        Assert.True(Recommender.Allowed("teen", ContentRating.Teen));
        Assert.True(Recommender.Allowed("mature", ContentRating.Any));
        Assert.False(Recommender.Allowed(null, ContentRating.Everyone));
    }

    [Theory]
    [InlineData("2027-03-12", false, "Mar 12, 2027")]
    [InlineData("2027-04-30", true, "Spring 2027")]
    [InlineData("2027-12-31", true, "Winter 2028")]
    [InlineData(null, true, "Date to be announced")]
    public void ReleaseShowsTheSeasonUntilTheDateIsSet(string? released, bool tba, string expected) =>
        Assert.Equal(expected, Recommender.When(released, tba));

    [Fact]
    public void ComingSoonPutsSequelsAndStudiosFirst()
    {
        OwnedGame[] owned = [Owned("Ashen Meridian", 3000, dev: ["North Forge"]), Owned("Paper Crowns", 900, PlayStatus.Beaten, dev: ["Crown Works"]), Owned("Tidewright", 600)];
        Candidate[] soon =
        [
            Cand(1, "Some RPG", ["RPG"], released: "2027-06-01"),
            Cand(2, "Paperfall", ["Puzzle"], ["Crown Works"], "2027-04-30", tba: true),
            Cand(3, "Ashen Meridian II", ["Action"], released: "2027-03-12"),
            Cand(4, "Already Out", ["RPG"], released: "2020-01-01"),
        ];
        var list = Recommender.ComingSoon(owned, soon, [], ContentRating.Any, Now);
        Assert.Equal(["Ashen Meridian II", "Paperfall", "Some RPG"], list.Select(u => u.Game.Title));
        Assert.Equal("Sequel to your most-played game", list[0].Reason);
        Assert.Equal("From the studio behind Paper Crowns", list[1].Reason);
        Assert.Equal("Spring 2027", list[1].When);
    }

    [Theory]
    [InlineData("Ashen Meridian II", "Ashen Meridian", true)]
    [InlineData("Paper Crowns: Encore", "Paper Crowns", true)]
    [InlineData("Paperfall", "Paper", false)]
    [InlineData("Tidewright", "Tidewright", false)]
    public void Sequels(string candidate, string played, bool expected) => Assert.Equal(expected, Recommender.IsSequel(candidate, played));
}

public class DemoForYouTests
{
    [Fact]
    public void DemoShelvesFillTheMockup()
    {
        var now = DateTimeOffset.Now;
        var lib = GameAtlas.Core.Demo.DemoLibrary.Create(now);
        var input = GameAtlas.Core.Demo.DemoAnalytics.Create(lib.Games, now);
        Assert.NotNull(input.Shelves);
        Assert.Equal(5, input.Shelves!.Suggestions.Count);
        Assert.Equal(3, input.Shelves.Soon.Count);
        Assert.DoesNotContain(input.Shelves.Suggestions, s => s.Game.Title == "Gridlock Arena"); // like the abandoned shooter
    }
}
