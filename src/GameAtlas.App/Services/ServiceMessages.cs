using GameAtlas.Core.Art;

namespace GameAtlas.App.Services;

/// <summary>What to tell the user when an online service (SteamGridDB, RAWG) returns nothing.</summary>
public static class ServiceMessages
{
    public static string Title(SgdbStatus status, string service) => status switch
    {
        SgdbStatus.NoKey => $"{service} isn't set up in this build.",
        SgdbStatus.InvalidKey => $"{service} rejected the API key.",
        SgdbStatus.RateLimited => $"{service} is busy right now.",
        SgdbStatus.Offline => $"Couldn't reach {service}.",
        SgdbStatus.Failed => $"{service} had a problem.",
        _ => "",
    };

    public static string Fix(SgdbStatus status, string service) => status switch
    {
        SgdbStatus.NoKey or SgdbStatus.InvalidKey => $"Add your own free {service} API key in Settings › Online services.",
        SgdbStatus.RateLimited => "Try again in a minute.",
        SgdbStatus.Offline => "Check your internet connection and try again.",
        _ => "Try again later.",
    };

    /// <summary>One line for Settings.</summary>
    public static string? Line(SgdbStatus status, string service) =>
        status == SgdbStatus.Ok ? null : $"{Title(status, service)} {Fix(status, service)}";
}
