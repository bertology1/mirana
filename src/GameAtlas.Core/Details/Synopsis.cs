using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Details;

/// <summary>
/// #332: a short, spoiler-free synopsis from Wikipedia's plot section, as plain text. Kept apart from the lookup, so it
/// can be tested: which section to use, how much of it, and whether an article is the game at all.
/// </summary>
public static partial class SynopsisText
{
    /// <summary>About how long the synopsis may be: whole sentences up to this, never cut mid-sentence.</summary>
    public const int MaxLength = 180;

    /// <summary>A sentence longer than this on its own is too long for two lines: no synopsis rather than a cut one.</summary>
    public const int LongestSentence = 260;

    private static readonly string[] Preferred = ["Premise", "Setting"];
    private static readonly string[] Story = ["Plot", "Story", "Synopsis"];

    /// <summary>
    /// The text to trim from a plain-text article ("== Plot ==" headings, as Wikipedia's extracts give them): the
    /// Premise or Setting section when there is one (at any level), else the first paragraph of Plot, Story or
    /// Synopsis. Null when there's none of them.
    /// </summary>
    public static string? Section(string extract)
    {
        var sections = Sections(extract);
        foreach (var names in new[] { Preferred, Story })
            foreach (var (title, body) in sections)
                if (names.Any(n => title.Equals(n, StringComparison.OrdinalIgnoreCase)) && FirstParagraph(body) is { } p)
                    return p;
        return null;
    }

    /// <summary>
    /// #342: what Home shows: the story's start (<see cref="Section"/>) when the article has one, else the article's
    /// opening paragraph (what the game is), with notes in brackets ("(Japanese: …)", "(stylized as …)") taken out.
    /// </summary>
    public static string? Description(string extract) =>
        Trim(Section(extract)) ?? Trim(Lead(extract) is { } lead ? Parenthetical().Replace(lead, "") : null);

    /// <summary>The first paragraph before the first heading.</summary>
    public static string? Lead(string extract) =>
        extract.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).TakeWhile(l => !Heading().IsMatch(l)).FirstOrDefault(l => l.Length > 0);

    /// <summary>#342: ™, ® and © aren't part of the title Wikipedia knows.</summary>
    /// <summary>
    /// #349: a Wikidata genre label shortened for Home's facts line: "action role-playing game" → "Action role-playing",
    /// "platform game" → "Platform", "first-person shooter" → "First-person shooter". Null for nothing, or a label that
    /// is only "video game".
    /// </summary>
    public static string? Genre(string? label)
    {
        var g = (label ?? "").Trim();
        if (g.Equals("video game", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var end in new[] { " video game", " game" })
            if (g.EndsWith(end, StringComparison.OrdinalIgnoreCase)) { g = g[..^end.Length].TrimEnd(); break; }
        if (g.Length == 0 || g.Equals("video game", StringComparison.OrdinalIgnoreCase) || g.Length > 28) return null;
        return char.ToUpperInvariant(g[0]) + g[1..];
    }

    /// <summary>#358: a whole description as plain text: one space between words, paragraphs kept.</summary>
    public static string Plain(string text) =>
        string.Join("\n\n", text.Replace("\r", "").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Spaces().Replace(p, " ").Trim()).Where(p => p.Length > 0));

    public static string SearchTitle(string title) => Spaces().Replace(title.Replace("™", " ").Replace("®", " ").Replace("©", " "), " ").Trim();

    /// <summary>The headings and bodies of a plain-text extract, in order; text before the first heading is left out.</summary>
    public static IReadOnlyList<(string Title, string Body)> Sections(string extract)
    {
        var list = new List<(string, string)>();
        string? title = null;
        var body = new StringBuilder();
        foreach (var raw in extract.Replace("\r\n", "\n").Split('\n'))
        {
            var heading = Heading().Match(raw.Trim());
            if (heading.Success)
            {
                if (title is not null) list.Add((title, body.ToString()));
                title = heading.Groups[1].Value.Trim();
                body.Clear();
            }
            else if (title is not null) body.AppendLine(raw);
        }
        if (title is not null) list.Add((title, body.ToString()));
        return list;
    }

    private static string? FirstParagraph(string body) =>
        body.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    /// <summary>
    /// Whole sentences from the start until about <see cref="MaxLength"/> characters; never past the paragraph given
    /// (that's where twists start), never cut mid-sentence. Null when even the first sentence is too long.
    /// </summary>
    public static string? Trim(string? paragraph, int max = MaxLength)
    {
        if (string.IsNullOrWhiteSpace(paragraph)) return null;
        var text = Bracketed().Replace(paragraph, "");
        text = Spaces().Replace(text, " ").Trim();
        var sentences = SplitSentences(text);
        if (sentences.Count == 0 || sentences[0].Length > LongestSentence) return null;
        var result = sentences[0];
        foreach (var s in sentences.Skip(1))
        {
            if (result.Length + 1 + s.Length > max) break;
            result += " " + s;
        }
        return result;
    }

    /// <summary>Sentences: ends at . ! ? followed by a space and a capital or a quote; "Dr." and initials don't end one.</summary>
    public static List<string> SplitSentences(string text)
    {
        var list = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('.' or '!' or '?')) continue;
            var end = i + 1;
            while (end < text.Length && text[end] is '"' or '\'' or '”' or '’' or ')') end++;
            if (end < text.Length && text[end] != ' ') continue;
            var word = text[start..(i + 1)].Split(' ').Last();
            if (Abbreviation().IsMatch(word)) continue;
            if (end + 1 < text.Length && !char.IsUpper(text[end + 1]) && text[end + 1] is not ('"' or '“' or '\'')) continue;
            list.Add(text[start..end].Trim());
            start = end + 1;
            i = end;
        }
        if (start < text.Length)
        {
            var rest = text[start..].Trim();
            // An unfinished last piece (no full stop) isn't a sentence: leave it out.
            if (rest.Length > 0 && rest[^1] is '.' or '!' or '?' or '"' or '”') list.Add(rest);
        }
        return list;
    }

    /// <summary>
    /// The article is this game, for certain: its title (less a "(video game)" or "(1998 video game)" note) equals the
    /// game's, ignoring case, marks and punctuation.
    /// </summary>
    public static bool SameTitle(string article, string game)
    {
        var bare = Disambiguation().Replace(article, "");
        return Normal(bare) == Normal(game) && Normal(game).Length > 0;
    }

    /// <summary>For Other platforms: the article names the platform somewhere ("released for the PlayStation").</summary>
    public static bool NamesPlatform(string extract, string platform)
    {
        if (!PlatformNames.TryGetValue(platform, out var names)) names = [platform];
        return names.Any(n => extract.Contains(n, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Dictionary<string, string[]> PlatformNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PS1"] = ["PlayStation"], ["PS2"] = ["PlayStation 2"], ["PSP"] = ["PlayStation Portable", "PSP"],
        ["NES"] = ["Nintendo Entertainment System", "NES", "Famicom"], ["SNES"] = ["Super Nintendo", "SNES", "Super Famicom"],
        ["N64"] = ["Nintendo 64"], ["GameCube"] = ["GameCube"], ["Wii"] = ["Wii"], ["Wii U"] = ["Wii U"],
        ["GB"] = ["Game Boy"], ["GBC"] = ["Game Boy Color"], ["GBA"] = ["Game Boy Advance"], ["NDS"] = ["Nintendo DS"],
        ["Genesis"] = ["Genesis", "Mega Drive"], ["Saturn"] = ["Saturn"], ["Dreamcast"] = ["Dreamcast"], ["Arcade"] = ["arcade"],
    };

    public static string Normal(string title)
    {
        var text = title.Replace("&", " and ").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    [GeneratedRegex(@"^={2,}\s*(.+?)\s*={2,}$")]
    private static partial Regex Heading();
    [GeneratedRegex(@"\s*\[[^\]]*\]")]
    private static partial Regex Bracketed();
    [GeneratedRegex(@"\s*\((?:[^()]|\([^()]*\))*\)")]
    private static partial Regex Parenthetical();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"^(?:[A-Z]\.|Dr\.|Mr\.|Mrs\.|Ms\.|St\.|Jr\.|Sr\.|vs\.|e\.g\.|i\.e\.|U\.S\.|c\.)$")]
    private static partial Regex Abbreviation();
    [GeneratedRegex(@"\s*\((?:[^()]*\s)?video game\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Disambiguation();
}

/// <summary>One game's synopsis as remembered: Wikipedia's trimmed text (or none), the article, and the player's own.</summary>
public sealed record SynopsisEntry
{
    /// <summary>The trimmed text; null when the game has no plot section or the match wasn't certain.</summary>
    public string? Text { get; init; }
    /// <summary>The Wikipedia article it came from, for the credit and a later refresh.</summary>
    public string? Article { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
    /// <summary>The player's own description (Wrong game? › Description): replaces Wikipedia's for this game.</summary>
    public string? Own { get; init; }
    /// <summary>The title the lookup used; a different title (Wrong game? changed the match) looks up again.</summary>
    public string? ForTitle { get; init; }
    /// <summary>#342: the lookup rules the answer came from; an empty answer from older rules is looked up again.</summary>
    public int Rules { get; init; }
    /// <summary>#349: the main genre from Wikidata, shortened for Home ("Action role-playing", "Platform").</summary>
    public string? Genre { get; init; }
    /// <summary>#356: where Text came from: "Steam", "IGDB" or "Wikipedia" (null in older answers: Wikipedia).</summary>
    public string? Source { get; init; }
    /// <summary>#358: the whole description from the same source, for the details sheet (Home shows the short Text).</summary>
    public string? Full { get; init; }
    /// <summary>#358: from IGDB: the first release date ("2020-09-17") and the developer.</summary>
    public string? Released { get; init; }
    public string? Developer { get; init; }
}

/// <summary>#358: what the details sheet shows: the whole text, its credit, and genre · year · developer.</summary>
public sealed record GameDetails(string? Text, string? Credit, string? Genre, string? Year, string? Developer)
{
    /// <summary>Genre · year · developer, leaving out what isn't known; empty when none is.</summary>
    public string Facts => string.Join(" · ", new[] { Genre, Year, Developer }.Where(f => !string.IsNullOrWhiteSpace(f)));
}

/// <summary>What Home shows: the text, and the credit under it (null for the player's own words).</summary>
public sealed record Synopsis(string Text, string? Credit)
{
    /// <summary>#356: the line under the description, by where it came from.</summary>
    public static string CreditFor(string? source) => source switch
    {
        "Steam" => "From Steam",
        "IGDB" => "Data from IGDB",
        _ => "From Wikipedia",
    };
}

/// <summary>
/// #332: looks each game up on Wikipedia once (search, then the article's plain text and its Wikidata item) and
/// remembers the answer for good, refreshed every half year. Only a certain match is used: the article's title is the
/// game's, Wikidata says it's a video game, and for Other platforms the article names the platform. Requests carry a
/// contactable User-Agent, as Wikimedia asks. Nothing is sent but the game's title.
/// #356: Wikipedia is now the last source: the game's own Steam store description first, then the Game Atlas metadata
/// service (IGDB), then Wikipedia. The genre comes from IGDB when it has one, else Wikidata.
/// </summary>
public sealed class SynopsisService(HttpClient http, string cacheFile, string userAgent, GameMetadataClient? metadata = null)
{
    /// <summary>How long a looked-up answer (text or none) is kept before it's checked again.</summary>
    public static readonly TimeSpan Refresh = TimeSpan.FromDays(180);

    /// <summary>#342: raised when the lookup finds more than before (2: the lead, redirects; 3: the genre, #349).</summary>
    public const int CurrentRules = 5; // #356: Steam and IGDB first; #358: the whole text, year and developer

    /// <summary>Wikidata classes taken as "a video game": video game, remake, remaster, expansion.</summary>
    private static readonly HashSet<string> VideoGame = ["Q7889", "Q4393107", "Q65963104", "Q209163"];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, SynopsisEntry>? _cache;

    public Action<string>? Log { get; init; }

    /// <summary>What Home shows for the game now, from the cache only: the player's own text first.</summary>
    public Synopsis? For(Game game)
    {
        var cache = _cache ??= Load();
        if (!cache.TryGetValue(game.Id, out var e)) return null;
        if (!string.IsNullOrWhiteSpace(e.Own)) return new Synopsis(e.Own.Trim(), null);
        return e.Text is { Length: > 0 } t ? new Synopsis(t, Synopsis.CreditFor(e.Source)) : null;
    }

    /// <summary>The player's own description, or null to use Wikipedia's again.</summary>
    public void SetOwn(Game game, string? text)
    {
        var cache = _cache ??= Load();
        cache.TryGetValue(game.Id, out var e);
        cache[game.Id] = (e ?? new SynopsisEntry()) with { Own = string.IsNullOrWhiteSpace(text) ? null : text.Trim() };
        Save(cache);
    }

    /// <summary>The demo (CI screenshots): a Wikipedia-style description, kept in memory only, never looked up.</summary>
    public void Seed(Game game, string text, string? genre = null)
    {
        var cache = _cache ??= Load();
        cache[game.Id] = new SynopsisEntry { Text = text, Article = game.Title, CheckedAt = DateTimeOffset.UtcNow, ForTitle = game.Title, Rules = CurrentRules, Genre = genre, Source = "Wikipedia" };
    }

    /// <summary>#358: everything the details sheet shows, from the cache only (the player's own words first, no credit).</summary>
    public GameDetails Details(Game game)
    {
        if (!(_cache ??= Load()).TryGetValue(game.Id, out var e)) return new GameDetails(null, null, null, null, null);
        var year = e.Released is { Length: >= 4 } r && r[..4].All(char.IsAsciiDigit) ? r[..4] : null;
        var own = string.IsNullOrWhiteSpace(e.Own) ? null : e.Own.Trim();
        var text = own ?? (e.Full is { Length: > 0 } f ? f : e.Text);
        var credit = own is null && text is not null ? Synopsis.CreditFor(e.Source) : null;
        return new GameDetails(text, credit, e.Genre, year, e.Developer);
    }

    /// <summary>#349: the game's main genre, from the cache only; null when unknown.</summary>
    public string? Genre(Game game) => (_cache ??= Load()).TryGetValue(game.Id, out var e) ? e.Genre : null;

    /// <summary>The player's own description for the game, if any.</summary>
    public string? Own(Game game) => (_cache ??= Load()).TryGetValue(game.Id, out var e) ? e.Own : null;

    /// <summary>Whether the game still needs a lookup: never looked up, its title changed, or the answer is old.</summary>
    public bool Needs(Game game, DateTimeOffset now)
    {
        var cache = _cache ??= Load();
        return !cache.TryGetValue(game.Id, out var e) || e.ForTitle != game.Title || now - e.CheckedAt > Refresh
            || e.Rules < CurrentRules; // #342/#349/#356: newer rules find more (the genre; Steam and IGDB), so look again once
    }

    /// <summary>Looks the game up if it needs it. True when the answer changed what Home shows.</summary>
    public async Task<bool> LookupAsync(Game game, CancellationToken ct = default)
    {
        if (!Needs(game, DateTimeOffset.UtcNow)) return false;
        await _gate.WaitAsync(ct);
        try
        {
            if (!Needs(game, DateTimeOffset.UtcNow)) return false;
            var before = For(game);
            var beforeGenre = Genre(game);
            var (reached, text, source, article, genre, full, released, developer) = await FindAllAsync(game, ct);
            if (!reached) return false; // couldn't reach any source: try again later
            var cache = _cache!;
            cache.TryGetValue(game.Id, out var e);
            cache[game.Id] = (e ?? new SynopsisEntry()) with { Text = text, Article = article, CheckedAt = DateTimeOffset.UtcNow, ForTitle = game.Title, Rules = CurrentRules, Genre = genre, Source = source, Full = full, Released = released, Developer = developer };
            Save(cache);
            Log?.Invoke($"{game.Title}: {(text is null ? "no synopsis" : "synopsis from " + source)}{(genre is null ? "" : ", genre")}");
            return For(game) != before || genre != beforeGenre;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            Log?.Invoke($"{game.Title}: lookup failed ({ex.GetType().Name})");
            return false;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// #356: every source in order. Reached is true when at least one answered (found or not), so the answer is kept;
    /// a source that can't be reached is simply skipped this time.
    /// </summary>
    private async Task<(bool Reached, string? Text, string? Source, string? Article, string? Genre, string? Full, string? Released, string? Developer)> FindAllAsync(Game game, CancellationToken ct)
    {
        bool reached = false;
        string? text = null, source = null, article = null, genre = null, full = null, released = null, developer = null;

        if (GameMetadataClient.SteamAppId(game) is { } app)
        {
            try
            {
                if (await GetAsync(SteamDescription.Url(app), ct) is { } store)
                {
                    reached = true;
                    if (SteamDescription.Parse(store.GetRawText(), app) is { } t)
                        (text, source, full) = (t, "Steam", SteamDescription.Whole(store.GetRawText(), app));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException) { }
        }

        if (metadata is { Enabled: true })
        {
            var (ok, found) = await metadata.GetAsync(game, ct);
            reached |= ok;
            if (found is not null)
            {
                genre = GameMetadataClient.Genre(found.Genres);
                (released, developer) = (found.Released, found.Developer);
                if (text is null && SynopsisText.Trim(found.Synopsis) is { } t) (text, source, full) = (t, "IGDB", SynopsisText.Plain(found.Synopsis!));
            }
        }

        if (text is null || genre is null)
        {
            try
            {
                var wiki = await FindAsync(game, ct);
                if (wiki.Certain || wiki.Text is not null || wiki.Article is not null) reached = true;
                article = wiki.Article;
                if (text is null && wiki.Text is not null) (text, source) = (wiki.Text, "Wikipedia");
                genre ??= wiki.Genre;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException)
            {
                if (!reached) throw;
            }
        }
        return (reached, text, source, article, genre, full, released, developer);
    }

    /// <summary>(text, article, certain): certain is true when Wikipedia answered, whether or not there was a synopsis.</summary>
    private async Task<(string? Text, string? Article, bool Certain, string? Genre)> FindAsync(Game game, CancellationToken ct)
    {
        var title = SynopsisText.SearchTitle(game.Title);
        var search = await GetAsync("https://en.wikipedia.org/w/api.php?action=query&list=search&srlimit=5&format=json&formatversion=2&srsearch="
            + Uri.EscapeDataString(title + " (video game)"), ct);
        if (search is null) return (null, null, false, null);
        var titles = search.Value.GetProperty("query").GetProperty("search").EnumerateArray()
            .Select(r => r.GetProperty("title").GetString() ?? "").Where(t => SynopsisText.SameTitle(t, title)).ToList();
        // "Title (video game)" is the surer article when both it and a plain "Title" come back. #342: with no exact
        // title, the title itself is tried as an article (Wikipedia's redirects lead from store titles to the game).
        var candidates = titles.Count > 0
            ? [titles.OrderByDescending(t => t.Contains("video game", StringComparison.OrdinalIgnoreCase)).First()]
            : new List<string> { title + " (video game)", title };

        string? found = null;
        foreach (var candidate in candidates)
        {
            var page = await GetAsync("https://en.wikipedia.org/w/api.php?action=query&prop=extracts%7Cpageprops&explaintext=1&exsectionformat=wiki&redirects=1&format=json&formatversion=2&titles="
                + Uri.EscapeDataString(candidate), ct);
            if (page is null) return (null, null, false, null);
            var p = page.Value.GetProperty("query").GetProperty("pages")[0];
            if (p.TryGetProperty("missing", out _)) continue;
            var article = p.TryGetProperty("title", out var t) ? t.GetString() ?? candidate : candidate;
            found ??= article;
            var extract = p.TryGetProperty("extract", out var x) ? x.GetString() ?? "" : "";
            var item = p.TryGetProperty("pageprops", out var props) && props.TryGetProperty("wikibase_item", out var q) ? q.GetString() : null;
            if (item is null) continue;

            var entity = await GetAsync($"https://www.wikidata.org/wiki/Special:EntityData/{Uri.EscapeDataString(item)}.json", ct);
            if (entity is null) return (null, null, false, null);
            if (!IsVideoGame(entity.Value, item)) continue;
            if (game.Other is { } other && !SynopsisText.NamesPlatform(extract, other.Platform)) return (null, article, true, null);
            return (SynopsisText.Description(extract), article, true, await GenreAsync(entity.Value, item, ct));
        }
        return (null, found, true, null);
    }

    /// <summary>#349: the first genre (P136) on the game's Wikidata item, by its English label; null when none.</summary>
    private async Task<string?> GenreAsync(JsonElement entity, string item, CancellationToken ct)
    {
        if (!entity.GetProperty("entities").TryGetProperty(item, out var e) || !e.TryGetProperty("claims", out var claims)
            || !claims.TryGetProperty("P136", out var p136)) return null;
        var id = p136.EnumerateArray()
            .Select(c => c.TryGetProperty("mainsnak", out var snak) && snak.TryGetProperty("datavalue", out var dv)
                && dv.TryGetProperty("value", out var v) && v.TryGetProperty("id", out var i) ? i.GetString() : null)
            .FirstOrDefault(i => i is { Length: > 1 } && i[0] == 'Q' && i[1..].All(char.IsDigit));
        if (id is null) return null;
        var labels = await GetAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&props=labels&languages=en&format=json&ids={id}", ct);
        if (labels is null || !labels.Value.TryGetProperty("entities", out var all) || !all.TryGetProperty(id, out var g)
            || !g.TryGetProperty("labels", out var l) || !l.TryGetProperty("en", out var en) || !en.TryGetProperty("value", out var value)) return null;
        return SynopsisText.Genre(value.GetString());
    }

    private static bool IsVideoGame(JsonElement entity, string item)
    {
        if (!entity.GetProperty("entities").TryGetProperty(item, out var e) || !e.TryGetProperty("claims", out var claims)
            || !claims.TryGetProperty("P31", out var p31)) return false;
        foreach (var claim in p31.EnumerateArray())
            if (claim.TryGetProperty("mainsnak", out var snak) && snak.TryGetProperty("datavalue", out var dv)
                && dv.TryGetProperty("value", out var v) && v.TryGetProperty("id", out var id) && VideoGame.Contains(id.GetString() ?? ""))
                return true;
        return false;
    }

    private async Task<JsonElement?> GetAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.Clone();
    }

    private Dictionary<string, SynopsisEntry> Load()
    {
        try { return File.Exists(cacheFile) ? JsonSerializer.Deserialize(File.ReadAllText(cacheFile), SynopsisJson.Default.DictionaryStringSynopsisEntry) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void Save(Dictionary<string, SynopsisEntry> cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            File.WriteAllText(cacheFile, JsonSerializer.Serialize(cache, SynopsisJson.Default.DictionaryStringSynopsisEntry));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

[JsonSerializable(typeof(Dictionary<string, SynopsisEntry>))]
internal sealed partial class SynopsisJson : JsonSerializerContext;
