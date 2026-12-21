using System.Net;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Tests;

/// <summary>#332: the Wikipedia synopsis: the section, the length, a certain match, the cache and the player's own text.</summary>
public class SynopsisTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ga-synopsis-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { }
    }

    private const string Article = """
        Xenogears is a 1998 role-playing video game developed by Square for the PlayStation.

        == Gameplay ==
        Players control a party.

        == Plot ==
        === Setting ===
        The game takes place on a world where a church rules the land. Giant robots called Gears are dug up from ancient ruins. Their origin is unknown to most people.
        Later the hero learns the shocking truth about his past.
        === Story ===
        Fei is a young man living in a quiet village. He is attacked one night.

        == Reception ==
        It was acclaimed.
        """;

    [Fact]
    public void Setting_comes_first_and_only_its_first_paragraph()
    {
        var section = SynopsisText.Section(Article);
        Assert.StartsWith("The game takes place", section);
        Assert.DoesNotContain("shocking truth", section);
    }

    [Fact]
    public void Plot_is_used_when_there_is_no_premise_or_setting_and_nothing_without_a_story_section()
    {
        Assert.Equal("A thief wakes in a cell.", SynopsisText.Section("Intro.\n== Plot ==\nA thief wakes in a cell.\nLater, twists.\n"));
        Assert.Null(SynopsisText.Section("Intro.\n== Gameplay ==\nMatch three gems.\n== Reception ==\nGood.\n"));
    }

    [Fact]
    public void Whole_sentences_up_to_about_180_characters_and_no_cut_sentence()
    {
        var text = SynopsisText.Trim(SynopsisText.Section(Article));
        Assert.Equal("The game takes place on a world where a church rules the land. Giant robots called Gears are dug up from ancient ruins. Their origin is unknown to most people.", text);
        Assert.True(text!.Length <= SynopsisText.MaxLength);
        Assert.Equal("Dr. Mario cures a virus.", SynopsisText.Trim("Dr. Mario cures a virus. [1]"));
        Assert.Null(SynopsisText.Trim(new string('a', 300) + "."));
        Assert.Null(SynopsisText.Trim("An unfinished line without a stop"));
    }

    [Fact]
    public void Only_the_same_title_is_a_certain_match()
    {
        Assert.True(SynopsisText.SameTitle("Xenogears", "XENOGEARS"));
        Assert.True(SynopsisText.SameTitle("Hades (video game)", "Hades"));
        Assert.True(SynopsisText.SameTitle("Prey (2017 video game)", "Prey"));
        Assert.True(SynopsisText.SameTitle("Ratchet & Clank (2016 video game)", "Ratchet and Clank"));
        Assert.False(SynopsisText.SameTitle("Hades II", "Hades"));
        Assert.False(SynopsisText.SameTitle("Hades", "Hades II"));
    }

    private static Game G(string title, string? platform = null) => new()
    {
        Id = "g-" + title, Store = StoreId.Steam, StoreGameId = title, Title = title, Launch = new UriLaunch("x:"),
        Other = platform is null ? null : new GameAtlas.Core.OtherPlatforms.OtherGame { LauncherId = "l", Platform = platform, ProgramName = "P", ProgramPath = "p.exe" },
    };

    private sealed class Fake(Func<string, string?> answer) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];
        public string? Agent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Urls.Add(url);
            Agent = request.Headers.UserAgent.ToString();
            var body = answer(url);
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static string Json(string s) => System.Text.Json.JsonSerializer.Serialize(s);

    private static Func<string, string?> Wiki(string classId = "Q7889") => url =>
        url.Contains("list=search") ? """{"query":{"search":[{"title":"Xenogears"},{"title":"Xenosaga"}]}}"""
        : url.Contains("prop=extracts") ? "{\"query\":{\"pages\":[{\"title\":\"Xenogears\",\"pageprops\":{\"wikibase_item\":\"Q1\"},\"extract\":" + Json(Article) + "}]}}"
        : url.Contains("wikidata") ? "{\"entities\":{\"Q1\":{\"claims\":{\"P31\":[{\"mainsnak\":{\"datavalue\":{\"value\":{\"id\":\"" + classId + "\"}}}}]}}}}"
        : null;

    [Fact]
    public async Task A_story_game_gets_its_setup_once_with_a_contactable_user_agent()
    {
        var fake = new Fake(Wiki());
        var service = new SynopsisService(new HttpClient(fake), Path.Combine(_dir, "s.json"), "GameAtlas/1.0 (https://example.org)");
        var game = G("Xenogears");

        Assert.True(await service.LookupAsync(game));
        Assert.Equal(new Synopsis("The game takes place on a world where a church rules the land. Giant robots called Gears are dug up from ancient ruins. Their origin is unknown to most people.", "From Wikipedia"), service.For(game));
        Assert.Contains("example.org", fake.Agent);
        var calls = fake.Urls.Count;
        Assert.False(await service.LookupAsync(game));
        Assert.Equal(calls, fake.Urls.Count);

        // Kept for good: a new service reads it from the file without asking again.
        var again = new SynopsisService(new HttpClient(new Fake(_ => throw new InvalidOperationException("no request expected"))), Path.Combine(_dir, "s.json"), "x");
        Assert.NotNull(again.For(game));
        Assert.False(again.Needs(game, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Not_a_video_game_on_Wikidata_or_the_wrong_platform_shows_nothing()
    {
        var notGame = new SynopsisService(new HttpClient(new Fake(Wiki("Q11424"))), Path.Combine(_dir, "a.json"), "x");
        await notGame.LookupAsync(G("Xenogears"));
        Assert.Null(notGame.For(G("Xenogears")));

        var platform = new SynopsisService(new HttpClient(new Fake(Wiki())), Path.Combine(_dir, "b.json"), "x");
        await platform.LookupAsync(G("Xenogears", "N64"));
        Assert.Null(platform.For(G("Xenogears", "N64")));
        var ps1 = new SynopsisService(new HttpClient(new Fake(Wiki())), Path.Combine(_dir, "c.json"), "x");
        await ps1.LookupAsync(G("Xenogears", "PS1"));
        Assert.NotNull(ps1.For(G("Xenogears", "PS1")));
    }

    [Fact]
    public async Task Offline_is_tried_again_later_and_the_players_own_text_wins()
    {
        var service = new SynopsisService(new HttpClient(new Fake(_ => null)), Path.Combine(_dir, "d.json"), "x");
        var game = G("Xenogears");
        Assert.False(await service.LookupAsync(game));
        Assert.True(service.Needs(game, DateTimeOffset.UtcNow));

        service.SetOwn(game, "  My own words.  ");
        Assert.Equal(new Synopsis("My own words.", null), service.For(game));
        service.SetOwn(game, null);
        Assert.Null(service.For(game));
    }
}

/// <summary>#335: AI levels and running rules.</summary>
public class AiRulesTests
{
    [Fact]
    public void The_level_follows_the_switch_and_the_chip()
    {
        Assert.Equal(GameAtlas.Core.Ai.AiLevel.Npu, GameAtlas.Core.Ai.AiRules.Level(featureOn: true, npuSupported: true));
        Assert.Equal(GameAtlas.Core.Ai.AiLevel.GpuCpu, GameAtlas.Core.Ai.AiRules.Level(featureOn: true, npuSupported: false));
        Assert.Equal(GameAtlas.Core.Ai.AiLevel.Off, GameAtlas.Core.Ai.AiRules.Level(featureOn: false, npuSupported: true));
        Assert.Equal(GameAtlas.Core.Ai.AiLevel.Off, GameAtlas.Core.Ai.AiRules.Level(true, false, gpuCpuSupported: false));
    }

    [Fact]
    public void Never_during_a_game_and_the_slower_level_only_while_charging()
    {
        var npu = GameAtlas.Core.Ai.AiLevel.Npu;
        var gpu = GameAtlas.Core.Ai.AiLevel.GpuCpu;
        Assert.True(GameAtlas.Core.Ai.AiRules.MayRun(npu, new(GameRunning: false, Charging: false, Idle: true)));
        Assert.False(GameAtlas.Core.Ai.AiRules.MayRun(npu, new(GameRunning: true, Charging: true, Idle: true)));
        Assert.False(GameAtlas.Core.Ai.AiRules.MayRun(gpu, new(false, Charging: false, Idle: true)));
        Assert.True(GameAtlas.Core.Ai.AiRules.MayRun(gpu, new(false, Charging: true, Idle: true)));
        Assert.Equal("Waits until the handheld is charging", GameAtlas.Core.Ai.AiRules.Waiting(gpu, new(false, false, true)));
        Assert.Equal("Paused while you play", GameAtlas.Core.Ai.AiRules.Waiting(npu, new(true, true, true)));
        Assert.Equal("Runs while charging (slower on this device)", GameAtlas.Core.Ai.AiRules.Describe(gpu));
    }
}

/// <summary>#342: descriptions for games with no story section, and store titles that differ from the article.</summary>
public class SynopsisLookupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ga-synopsis2-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { }
    }

    private const string NoPlot = """
        Hades (stylized as HADES) is a 2020 roguelike action game developed and published by Supergiant Games. Players control Zagreus as he attempts to escape the underworld.

        == Gameplay ==
        Players fight through rooms.
        """;

    [Fact]
    public void No_story_section_uses_the_lead_without_bracketed_notes()
    {
        Assert.Equal("Hades is a 2020 roguelike action game developed and published by Supergiant Games.", SynopsisText.Description(NoPlot)![..82]);
        Assert.DoesNotContain("stylized", SynopsisText.Description(NoPlot));
        Assert.Equal("Final Fantasy VII is a 1997 role-playing game.",
            SynopsisText.Description("Final Fantasy VII (Japanese: ファイナルファンタジーVII (Hepburn: Fainaru))  is a 1997 role-playing game.\n== Plot ==\n"));
        Assert.Null(SynopsisText.Description("== Gameplay ==\nMatch three gems."));
    }

    [Fact]
    public void Trademark_signs_are_dropped_from_the_title()
    {
        Assert.Equal("ELDEN RING", SynopsisText.SearchTitle("ELDEN RING™"));
        Assert.Equal("Tom Clancy's The Division 2", SynopsisText.SearchTitle("Tom Clancy's® The Division 2"));
    }

    private static Func<string, string?> Wiki(bool searchFinds, string extract) => url =>
        url.Contains("list=search") ? (searchFinds ? """{"query":{"search":[{"title":"Hades (video game)"}]}}""" : """{"query":{"search":[{"title":"Something Else"}]}}""")
        : url.Contains("prop=extracts") && url.Contains("Remastered%20%28video%20game%29") ? """{"query":{"pages":[{"title":"Spirit Tide Remastered (video game)","missing":true}]}}"""
        : url.Contains("prop=extracts") ? "{\"query\":{\"pages\":[{\"title\":\"Hades (video game)\",\"pageprops\":{\"wikibase_item\":\"Q1\"},\"extract\":" + System.Text.Json.JsonSerializer.Serialize(extract) + "}]}}"
        : url.Contains("wikidata") ? """{"entities":{"Q1":{"claims":{"P31":[{"mainsnak":{"datavalue":{"value":{"id":"Q7889"}}}}]}}}}"""
        : null;

    private static Game G(string title) => new() { Id = "g-" + title, Store = StoreId.Steam, StoreGameId = title, Title = title, Launch = new UriLaunch("x:") };

    [Fact]
    public async Task A_store_title_reaches_the_article_through_redirects()
    {
        var service = new SynopsisService(new HttpClient(new FakeHttp(Wiki(false, NoPlot))), Path.Combine(_dir, "a.json"), "x");
        var game = G("Spirit Tide Remastered");
        Assert.True(await service.LookupAsync(game));
        Assert.StartsWith("Hades is a 2020", service.For(game)!.Text);
    }

    [Fact]
    public void Empty_answers_from_the_older_rules_are_looked_up_again()
    {
        var file = Path.Combine(_dir, "old.json");
        Directory.CreateDirectory(_dir);
        var game = G("Hades");
        File.WriteAllText(file, "{\"g-Hades\":{\"CheckedAt\":\"" + DateTimeOffset.UtcNow.ToString("o") + "\",\"ForTitle\":\"Hades\"}}");
        var service = new SynopsisService(new HttpClient(new FakeHttp(_ => null)), file, "x");
        Assert.True(service.Needs(game, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Genre_labels_are_shortened_for_the_facts_line()
    {
        Assert.Equal("Action role-playing", SynopsisText.Genre("action role-playing game"));
        Assert.Equal("Platform", SynopsisText.Genre("platform game"));
        Assert.Equal("First-person shooter", SynopsisText.Genre("first-person shooter"));
        Assert.Equal("Roguelike", SynopsisText.Genre("roguelike video game"));
        Assert.Null(SynopsisText.Genre("video game"));
        Assert.Null(SynopsisText.Genre(null));
        Assert.Null(SynopsisText.Genre(""));
    }

    [Fact]
    public async Task The_genre_comes_from_Wikidata_and_older_answers_fetch_it_once()
    {
        Func<string, string?> answer = url =>
            url.Contains("wbgetentities") && url.Contains("ids=Q42") ? """{"entities":{"Q42":{"labels":{"en":{"value":"roguelike video game"}}}}}"""
            : url.Contains("wikidata") ? """{"entities":{"Q1":{"claims":{"P31":[{"mainsnak":{"datavalue":{"value":{"id":"Q7889"}}}}],"P136":[{"mainsnak":{"datavalue":{"value":{"id":"Q42"}}}}]}}}}"""
            : Wiki(true, NoPlot)(url);
        var file = Path.Combine(_dir, "genre.json");
        Directory.CreateDirectory(_dir);
        var game = G("Hades");
        // Looked up under the older rules, with an article: needs one more lookup, for the genre.
        File.WriteAllText(file, "{\"g-Hades\":{\"Text\":\"x\",\"Article\":\"Hades (video game)\",\"Rules\":2,\"CheckedAt\":\"" + DateTimeOffset.UtcNow.ToString("o") + "\",\"ForTitle\":\"Hades\"}}");
        var service = new SynopsisService(new HttpClient(new FakeHttp(answer)), file, "x");
        Assert.True(service.Needs(game, DateTimeOffset.UtcNow));
        Assert.True(await service.LookupAsync(game));
        Assert.Equal("Roguelike", service.Genre(game));
        Assert.False(service.Needs(game, DateTimeOffset.UtcNow));
    }

    private sealed class FakeHttp(Func<string, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = answer(request.RequestUri!.ToString());
            return Task.FromResult(body is null
                ? new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
