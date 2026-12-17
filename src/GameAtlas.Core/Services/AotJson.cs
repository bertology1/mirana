using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Services;

/// <summary>
/// #316: source-generated serializers for the files that used reflection-based JSON (play sessions, achievements, the
/// frame-gen notice), so they work in a Native AOT build. The file formats are unchanged: camelCase where they were.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GameAchievements))]
[JsonSerializable(typeof(List<PlaySession>))]
internal sealed partial class CamelJson : JsonSerializerContext;

[JsonSerializable(typeof(OverlayNotice.Note))]
internal sealed partial class PlainJson : JsonSerializerContext;

/// <summary>#316: the curated games file (comments and trailing commas allowed, names in any case).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = true)]
[JsonSerializable(typeof(CuratedGames.FileShape))]
internal sealed partial class CuratedJson : JsonSerializerContext;
