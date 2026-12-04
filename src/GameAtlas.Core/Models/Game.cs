using System.Text.Json.Serialization;

namespace GameAtlas.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<StoreId>))]
public enum StoreId { Steam, Epic, Gog, Xbox }

public static class StoreNames
{
    public static string Display(this StoreId store) => store switch
    {
        StoreId.Steam => "Steam",
        StoreId.Epic => "Epic Games",
        StoreId.Gog => "GOG",
        StoreId.Xbox => "Xbox",
        _ => store.ToString(),
    };
}

/// <summary>How a game is started. Stored as data so it can be cached and tested.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(UriLaunch), "uri")]
[JsonDerivedType(typeof(ExeLaunch), "exe")]
[JsonDerivedType(typeof(AppxLaunch), "appx")]
public abstract record LaunchTarget;

/// <summary>A store protocol link such as steam://rungameid/620.</summary>
public sealed record UriLaunch(string Uri) : LaunchTarget;

public sealed record ExeLaunch(string Path, IReadOnlyList<string> Arguments, string? WorkingDirectory) : LaunchTarget
{
    public bool Equals(ExeLaunch? other) =>
        other is not null && Path == other.Path && WorkingDirectory == other.WorkingDirectory &&
        Arguments.SequenceEqual(other.Arguments);

    public override int GetHashCode() => HashCode.Combine(Path, WorkingDirectory, Arguments.Count);
}

/// <summary>A packaged app, started by its Application User Model ID (PackageFamilyName!AppId).</summary>
public sealed record AppxLaunch(string Aumid) : LaunchTarget;

/// <summary>Artwork as absolute local paths or https URLs.</summary>
public sealed record GameArt(string? Cover = null, string? Hero = null, string? Logo = null);

public sealed record Game
{
    /// <summary>Stable id: "&lt;store&gt;:&lt;store-specific id&gt;".</summary>
    public required string Id { get; init; }
    public required StoreId Store { get; init; }
    public required string StoreGameId { get; init; }
    public required string Title { get; init; }
    public string? InstallDir { get; init; }
    public required LaunchTarget Launch { get; init; }
    public GameArt Art { get; init; } = new();
    public DateTimeOffset? LastPlayed { get; init; }
}

public sealed record StoreSyncResult(StoreId Store, bool Ok, int Count, string? Error = null);

public sealed record GameLibrary
{
    public IReadOnlyList<Game> Games { get; init; } = [];
    public IReadOnlyList<StoreSyncResult> Results { get; init; } = [];
    public DateTimeOffset? SyncedAt { get; init; }

    public static GameLibrary Empty { get; } = new();
}

public sealed record GameAtlasSettings
{
    public Dictionary<StoreId, bool> EnabledStores { get; init; } = new()
    {
        [StoreId.Steam] = true,
        [StoreId.Epic] = true,
        [StoreId.Gog] = true,
        [StoreId.Xbox] = true,
    };

    public bool IsEnabled(StoreId store) => !EnabledStores.TryGetValue(store, out var on) || on;
}
