using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

/// <summary>
/// settings.json. Game Atlas and the widget's broker (#170) both write it, so a load reads the file again whenever
/// it changed on disk since this store last read or wrote it: a stale copy saved back would undo the other's changes
/// (the in-game controls answer and the Lossless Scaling setup were lost that way). Loads and saves take turns, and a
/// read that the file's sharing refuses keeps the copy already loaded.
/// </summary>
public sealed class SettingsStore(string file)
{
    private GameAtlasSettings? _value;
    private DateTime _stamp;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Where the store notes what went wrong (log.txt in Game Atlas, broker.log in the broker) (#211).</summary>
    public Action<string>? Log { get; set; }

    public async Task<GameAtlasSettings> LoadAsync()
    {
        await _gate.WaitAsync();
        try { return await ReadAsync(); }
        finally { _gate.Release(); }
    }

    private async Task<GameAtlasSettings> ReadAsync()
    {
        if (_value is not null && Stamp() == _stamp) return _value;
        var stamp = Stamp();
        GameAtlasSettings? saved = null;
        for (var attempt = 1; ; attempt++)
        {
            try { saved = await Json.ReadAsync(file, GameAtlasJson.Default.GameAtlasSettings); break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_value is not null) return _value; // read again next time
                if (attempt >= 20) throw;
                await Task.Delay(100);
            }
        }
        _stamp = stamp;
        if (saved is null)
        {
            // There but unreadable: keep a copy to look at, rather than lose every answer without a trace (#211).
            if (File.Exists(file))
            {
                try { File.Copy(file, file + ".unreadable", overwrite: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Log?.Invoke("settings.json couldn't be read; starting from the defaults (a copy is in settings.json.unreadable)");
            }
            return _value = new GameAtlasSettings();
        }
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
        await _gate.WaitAsync();
        try
        {
            await Json.WriteAsync(file, settings, GameAtlasJson.Default.GameAtlasSettings);
            _stamp = Stamp();
        }
        catch (Exception ex)
        {
            Log?.Invoke($"settings.json couldn't be saved: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        finally { _gate.Release(); }
    }

    private DateTime Stamp()
    {
        try { return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue; }
        catch (IOException) { return DateTime.MinValue; }
    }
}
