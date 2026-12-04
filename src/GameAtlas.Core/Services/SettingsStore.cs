using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

public sealed class SettingsStore(string file)
{
    private GameAtlasSettings? _value;

    public async Task<GameAtlasSettings> LoadAsync()
    {
        if (_value is not null) return _value;
        var saved = await Json.ReadAsync(file, GameAtlasJson.Default.GameAtlasSettings);
        var defaults = new GameAtlasSettings();
        if (saved is not null)
            foreach (var (store, on) in saved.EnabledStores) defaults.EnabledStores[store] = on;
        return _value = defaults;
    }

    public async Task SaveAsync(GameAtlasSettings settings)
    {
        _value = settings;
        await Json.WriteAsync(file, settings, GameAtlasJson.Default.GameAtlasSettings);
    }
}
