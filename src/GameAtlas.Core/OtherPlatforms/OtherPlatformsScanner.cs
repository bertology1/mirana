using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.OtherPlatforms;

/// <summary>#306/#307: Other platforms in the normal Library sync: every launcher's folder, scanned again.</summary>
public sealed class OtherPlatformsScanner : ILibraryAwareScanner
{
    public StoreId Store => StoreId.Other;

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Game>>([]);

    public Task<IReadOnlyList<Game>> ScanAsync(GameAtlasSettings settings, GameLibrary previous, CancellationToken ct = default) =>
        Task.Run(() => OtherPlatformsLibrary.Build(settings.Launchers, previous.Games,
            l => GameFiles.Scan(l.Folder, l.FileTypes), File.Exists), ct);
}
