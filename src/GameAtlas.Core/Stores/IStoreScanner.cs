using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

public interface IStoreScanner
{
    StoreId Store { get; }
    Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default);
}

/// <summary>A scanner that needs the settings and the Library as it was (#306: Other platforms).</summary>
public interface ILibraryAwareScanner : IStoreScanner
{
    Task<IReadOnlyList<Game>> ScanAsync(GameAtlasSettings settings, GameLibrary previous, CancellationToken ct = default);
}

/// <summary>Thrown when a store's launcher isn't installed. Shown as "not installed", not as an error.</summary>
public sealed class StoreNotInstalledException(StoreId store)
    : Exception("The store app is not installed")
{
    public StoreId Store { get; } = store;
}
