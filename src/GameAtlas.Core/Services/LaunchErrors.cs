using System.ComponentModel;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

/// <summary>Turns launch failures into messages a player can act on.</summary>
public static class LaunchErrors
{
    private const int FileNotFound = 2;
    private const int PathNotFound = 3;
    private const int NoAssociation = 1155;
    private const int Cancelled = 1223;

    public static string Describe(Game game, Exception error)
    {
        var code = (error as Win32Exception)?.NativeErrorCode;
        return (game.Launch, code) switch
        {
            (ExeLaunch e, FileNotFound or PathNotFound) =>
                $"Couldn't find {game.Title}'s program ({e.Path[(e.Path.LastIndexOfAny(['\\', '/']) + 1)..]}). It may have been moved or uninstalled. Try syncing your library.",
            (UriLaunch, FileNotFound or NoAssociation) =>
                $"Couldn't start {game.Title}: its store app doesn't seem to be installed, so Windows can't open its game links.",
            (AppxLaunch, FileNotFound or NoAssociation) =>
                $"Couldn't start {game.Title}: Windows couldn't find the installed app. Try syncing your library.",
            (_, Cancelled) => $"{game.Title} didn't start: the request was cancelled.",
            _ => $"Couldn't start {game.Title}: {error.Message}",
        };
    }

    /// <summary>The store a game starts through, shown on the splash by its logo (#32, #38); null for a plain program.</summary>
    public static StoreId? Via(Game game) => game.Launch switch
    {
        ExeLaunch e when e.Path.EndsWith("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase) => StoreId.Gog,
        ExeLaunch => null,
        _ => game.Store,
    };

    /// <summary>"Starting via", followed on screen by the store's logo; "Starting…" for a plain program.</summary>
    public static string Status(Game game) =>
        game.Other is { } o ? $"Opening with {o.ProgramName}…" // #307
        : Via(game) is null ? "Starting…" : "Starting via";
}
