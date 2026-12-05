using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

public sealed class SettingsStore(string file)
{
    private GameAtlasSettings? _value;

    public async Task<GameAtlasSettings> LoadAsync()
    {
        if (_value is not null) return _value;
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
            Lossless = saved.Lossless ?? new(),
            Profile = saved.Profile ?? new(),
        };
    }

    public async Task SaveAsync(GameAtlasSettings settings)
    {
        _value = settings;
        await Json.WriteAsync(file, settings, GameAtlasJson.Default.GameAtlasSettings);
    }
}
