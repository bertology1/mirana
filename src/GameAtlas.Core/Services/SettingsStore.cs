using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

/// <summary>
/// settings.json. Game Atlas and the widget's broker (#170) both write it, so a load reads the file again whenever
/// it changed on disk since this store last read or wrote it: a stale copy saved back would undo the other's changes
/// (the in-game controls answer and the Lossless Scaling setup were lost that way).
/// </summary>
public sealed class SettingsStore(string file)
{
    private GameAtlasSettings? _value;
    private DateTime _stamp;

    public async Task<GameAtlasSettings> LoadAsync()
    {
        if (_value is not null && Stamp() == _stamp) return _value;
        _stamp = Stamp();
        var saved = await Json.ReadAsync(file, GameAtlasJson.Default.GameAtlasSettings);
        if (saved is null) return _value = new GameAtlasSettings();
        // Stores added after the file was written default to on.
        var stores = new GameAtlasSettings().EnabledStores;
        foreach (var (store, on) in saved.EnabledStores) stores[store] = on;
        return _value = saved with
        {
            EnabledStores = stores,
            Sounds = saved.Sounds ?? new(),
            Artwork = saved.Artwork ?? new(),
            Profile = saved.Profile ?? new(),
        };
    }

    public async Task SaveAsync(GameAtlasSettings settings)
    {
        _value = settings;
        await Json.WriteAsync(file, settings, GameAtlasJson.Default.GameAtlasSettings);
        _stamp = Stamp();
    }

    private DateTime Stamp()
    {
        try { return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue; }
        catch (IOException) { return DateTime.MinValue; }
    }
}
