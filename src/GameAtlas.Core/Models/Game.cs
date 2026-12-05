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
/// <remarks><see cref="Square"/> is a square version of the cover for home tiles; <see cref="Cover"/> keeps the
/// store's own (often portrait) cover for places where that fits.</remarks>
public sealed record GameArt(string? Cover = null, string? Hero = null, string? Logo = null, string? Icon = null, string? Square = null)
{
    /// <summary>What a square tile shows: the square version when there is one, otherwise the cover.</summary>
    public string? Tile => Square ?? Cover;

    public string? Get(ArtKind kind) => kind switch
    {
        ArtKind.Cover => Cover,
        ArtKind.Hero => Hero,
        ArtKind.Logo => Logo,
        ArtKind.Icon => Icon,
        ArtKind.Square => Square,
        _ => null,
    };

    public GameArt With(ArtKind kind, string? value) => kind switch
    {
        ArtKind.Cover => this with { Cover = value },
        ArtKind.Hero => this with { Hero = value },
        ArtKind.Logo => this with { Logo = value },
        ArtKind.Icon => this with { Icon = value },
        ArtKind.Square => this with { Square = value },
        _ => this,
    };

    /// <summary>Slots set in <paramref name="top"/> win; the rest come from this.</summary>
    public GameArt Overlay(GameArt? top) => top is null ? this : new(
        top.Cover ?? Cover, top.Hero ?? Hero, top.Logo ?? Logo, top.Icon ?? Icon, top.Square ?? Square);

    public bool IsEmpty => Cover is null && Hero is null && Logo is null && Icon is null && Square is null;
}

[JsonConverter(typeof(JsonStringEnumConverter<ArtKind>))]
public enum ArtKind { Cover, Hero, Logo, Icon, Square }

public sealed record Game
{
    /// <summary>Stable id: "&lt;store&gt;:&lt;store-specific id&gt;".</summary>
    public required string Id { get; init; }
    public required StoreId Store { get; init; }
    public required string StoreGameId { get; init; }
    public required string Title { get; init; }
    public string? InstallDir { get; init; }
    public required LaunchTarget Launch { get; init; }
    /// <summary>The artwork shown: <see cref="DefaultArt"/> with the user's overrides on top.</summary>
    public GameArt Art { get; init; } = new();
    /// <summary>Artwork from the store (plus automatic SteamGridDB fill-in), before user overrides.</summary>
    public GameArt? DefaultArt { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    /// <summary>Total play time from the store, where the store records it locally (Steam).</summary>
    public int? PlaytimeMinutes { get; init; }
    /// <summary>Install or update in progress, an update waiting, or not installed. Null: installed and up to date.</summary>
    public InstallState? State { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<InstallStatus>))]
public enum InstallStatus { NotInstalled, UpdateAvailable, Updating, UpdatePaused }

/// <summary>What the store says about a game's files (#21). Read at sync; Steam is the only store that records it locally.</summary>
public sealed record InstallState
{
    public InstallStatus Status { get; init; }
    /// <summary>0–1 while updating, when the store reports byte counts.</summary>
    public double? Progress { get; init; }

    /// <summary>The tile's badge text, e.g. "Updating 62%".</summary>
    [JsonIgnore]
    public string Badge => Status switch
    {
        InstallStatus.Updating when Progress is { } p => $"Updating {(int)Math.Floor(Math.Clamp(p, 0, 1) * 100)}%",
        InstallStatus.Updating => "Updating",
        InstallStatus.UpdatePaused => "Update paused",
        InstallStatus.UpdateAvailable => "Update available",
        _ => "Not installed",
    };

    /// <summary>Whether the tile shows a progress bar.</summary>
    [JsonIgnore]
    public bool ShowsProgress => Status is InstallStatus.Updating or InstallStatus.UpdatePaused && Progress is not null;
}

public sealed record StoreSyncResult(StoreId Store, bool Ok, int Count, string? Error = null);

public sealed record GameLibrary
{
    public IReadOnlyList<Game> Games { get; init; } = [];
    public IReadOnlyList<StoreSyncResult> Results { get; init; } = [];
    public DateTimeOffset? SyncedAt { get; init; }

    public static GameLibrary Empty { get; } = new();
}

[JsonConverter(typeof(JsonStringEnumConverter<BackdropMode>))]
public enum BackdropMode { On, Dimmed, Off }

[JsonConverter(typeof(JsonStringEnumConverter<VignetteStrength>))]
public enum VignetteStrength { Off, Subtle, Strong }

public sealed record SoundSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>0 to 1.</summary>
    public double Volume { get; set; } = 0.6;
}

public sealed record ArtworkSettings
{
    /// <summary>Fill in missing covers, heroes and logos from SteamGridDB during sync.</summary>
    public bool AutoFill { get; set; } = true;
    /// <summary>Hide images SteamGridDB flags as NSFW, humor or epilepsy-triggering.</summary>
    public bool HideFlagged { get; set; } = true;
}

// Settings use { get; set; } rather than init: the source-generated serializer sets init-only
// properties that are missing from the file to default(T), which would lose the initial values.
public sealed record GameAtlasSettings
{
    public Dictionary<StoreId, bool> EnabledStores { get; set; } = new()
    {
        [StoreId.Steam] = true,
        [StoreId.Epic] = true,
        [StoreId.Gog] = true,
        [StoreId.Xbox] = true,
    };

    public BackdropMode Backdrop { get; set; } = BackdropMode.On;
    /// <summary>Slow pan and zoom (Ken Burns) on the backdrop.</summary>
    public bool BackdropMotion { get; set; } = true;
    /// <summary>How strongly the home screen's backdrop fades into the UI at the edges.</summary>
    public VignetteStrength Vignette { get; set; } = VignetteStrength.Subtle;
    public Profile.ProfileSettings Profile { get; set; } = new();
    public DateTimeOffset? LastUpdateCheck { get; set; }
    public bool LaunchSplash { get; set; } = true;
    public SoundSettings Sounds { get; set; } = new();
    public ArtworkSettings Artwork { get; set; } = new();
    public LosslessScaling.LosslessSettings Lossless { get; set; } = new();
    /// <summary>Text size in percent: 100, 125 or 150 (#17).</summary>
    public int TextScale { get; set; } = 100;
    /// <summary>No scaling or sliding animations; focus is a ring only and swaps are instant (#25).</summary>
    public bool ReduceMotion { get; set; }

    public bool IsEnabled(StoreId store) => !EnabledStores.TryGetValue(store, out var on) || on;
}
