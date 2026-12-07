using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAtlas.Core.Analytics;

/// <summary>
/// Curated facts about one game (#78) that stores don't give: which achievements mark chapters (in story order),
/// which unlock on an ending, how many endings there are, and how long the main story takes. Keyed by Game Atlas's
/// game id (e.g. "steam:1145360"). Every field is optional.
/// </summary>
public sealed record CuratedGame
{
    public required string Id { get; init; }
    /// <summary>Achievement ids that unlock as each chapter is finished, first to last.</summary>
    public IReadOnlyList<string> Chapters { get; init; } = [];
    /// <summary>Achievement ids that unlock on reaching an ending. Any of them marks the game Beaten.</summary>
    public IReadOnlyList<string> Endings { get; init; } = [];
    /// <summary>How many endings there are, when it isn't simply the number of ending achievements.</summary>
    public int? EndingCount { get; init; }
    /// <summary>Hours to the first ending, from a source Game Atlas is allowed to use.</summary>
    public double? MainStoryHours { get; init; }
    /// <summary>Only playable online with others: not counted in the beat rate.</summary>
    public bool MultiplayerOnly { get; init; }
    /// <summary>Where the facts came from, for whoever maintains the list.</summary>
    public string? Source { get; init; }

    [JsonIgnore] public int EndingTotal => EndingCount ?? Endings.Count;
}

/// <summary>
/// The curated list (#78): a JSON file shipped with the app (Assets/curated-games.json), merged with an optional
/// file of the same shape in the app's data folder, whose entries win. See docs/curated-games.md.
/// </summary>
public sealed class CuratedGames
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed record FileShape(int Version, List<CuratedGame>? Games);

    private readonly Dictionary<string, CuratedGame> _games;

    public CuratedGames(IEnumerable<CuratedGame> games) =>
        _games = games.GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

    public static CuratedGames Empty { get; } = new([]);

    public int Count => _games.Count;

    public CuratedGame? Find(string gameId) => _games.GetValueOrDefault(gameId);

    /// <summary>Reads one curated file; a missing or broken file is empty, never an error.</summary>
    public static IReadOnlyList<CuratedGame> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var file = JsonSerializer.Deserialize<FileShape>(json, Json);
            return file?.Games?.Where(g => !string.IsNullOrWhiteSpace(g.Id)).ToList() ?? [];
        }
        catch (JsonException) { return []; }
    }

    /// <summary>The shipped list, then the user's own file on top.</summary>
    public static CuratedGames Load(string? shippedPath, string? userPath)
    {
        static string? Read(string? p) { try { return p is not null && File.Exists(p) ? File.ReadAllText(p) : null; } catch (IOException) { return null; } }
        return new CuratedGames(Parse(Read(shippedPath)).Concat(Parse(Read(userPath))));
    }

    public static string Serialize(IEnumerable<CuratedGame> games) =>
        JsonSerializer.Serialize(new FileShape(1, games.ToList()), new JsonSerializerOptions(Json) { WriteIndented = true });
}
