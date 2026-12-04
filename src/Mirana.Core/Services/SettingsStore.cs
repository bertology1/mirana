using Mirana.Core.Models;

namespace Mirana.Core.Services;

public sealed class SettingsStore(string file)
{
    private MiranaSettings? _value;

    public async Task<MiranaSettings> LoadAsync()
    {
        if (_value is not null) return _value;
        var saved = await Json.ReadAsync(file, MiranaJson.Default.MiranaSettings);
        var defaults = new MiranaSettings();
        if (saved is not null)
            foreach (var (store, on) in saved.EnabledStores) defaults.EnabledStores[store] = on;
        return _value = defaults;
    }

    public async Task SaveAsync(MiranaSettings settings)
    {
        _value = settings;
        await Json.WriteAsync(file, settings, MiranaJson.Default.MiranaSettings);
    }
}
