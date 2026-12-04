using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

public interface IStoreScanner
{
    StoreId Store { get; }
    Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default);
}

/// <summary>Thrown when a store's launcher isn't installed. Shown as "not installed", not as an error.</summary>
public sealed class StoreNotInstalledException(StoreId store)
    : Exception($"{store.Display()} is not installed")
{
    public StoreId Store { get; } = store;
}
