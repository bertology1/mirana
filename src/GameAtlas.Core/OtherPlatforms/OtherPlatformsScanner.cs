using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>#306/#307: Other platforms in the normal Library sync: every launcher's folder, scanned again; #339: added games.</summary>
public sealed class OtherPlatformsScanner : ILibraryAwareScanner
{
    public StoreId Store => StoreId.Other;

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Game>>([]);

    public Task<IReadOnlyList<Game>> ScanAsync(GameAtlasSettings settings, GameLibrary previous, CancellationToken ct = default) =>
        Task.Run(() => All(settings, previous), ct);

    private static IReadOnlyList<Game> All(GameAtlasSettings settings, GameLibrary previous)
    {
        List<Game> list = [.. OtherPlatformsLibrary.Build(settings.Launchers, previous.Games, l => GameFiles.Scan(l.Folder, l.FileTypes), File.Exists)];
        list.AddRange(AddedGames.ToGames(settings.AddedGames, File.Exists)); // #339
        return list;
    }
}
