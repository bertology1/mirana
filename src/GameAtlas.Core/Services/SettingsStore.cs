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
                if (attempt >= 50)
                {
                    // #314: at sign-in the file can stay busy for seconds (a virus scan, the widget's broker). The last
                    // good copy rather than failing the whole start; the real file is read again at the next load.
                    if (await ReadBackupAsync() is { } busyBackup)
                    {
                        Log?.Invoke($"settings.json stayed busy ({ex.GetType().Name}); using the last good copy (settings.json.bak) for now");
                        return Finish(busyBackup, keepStamp: false);
                    }
                    throw;
                }
                await Task.Delay(100);
            }
        }
        _stamp = stamp;
        if (saved is null && await ReadBackupAsync() is { } backup)
        {
            // #289: the last file that saved and read back fine, rather than the defaults (which ask for the Beta Terms
            // again and lose every choice).
            if (File.Exists(file))
            {
                try { File.Copy(file, file + ".unreadable", overwrite: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            Log?.Invoke($"settings.json {(File.Exists(file) ? "couldn't be read" : "was missing")}; using the last good copy (settings.json.bak)");
            saved = backup;
        }
        if (saved is null)
        {
            // There but unreadable: keep a copy to look at, rather than lose every answer without a trace (#211).
            if (File.Exists(file))
            {
                try { File.Copy(file, file + ".unreadable", overwrite: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Log?.Invoke("settings.json couldn't be read; starting from the defaults (a copy is in settings.json.unreadable)");
            }
            return _value = WithKeptLists(new GameAtlasSettings { LsDelayLowered = true }); // nothing saved on the old default (#251)
        }
        return Finish(saved, keepStamp: true);
    }

    private GameAtlasSettings Finish(GameAtlasSettings saved, bool keepStamp)
    {
        if (!keepStamp) _stamp = default; // read the real file again next time
        // Stores added after the file was written default to on.
        var stores = new GameAtlasSettings().EnabledStores;
        foreach (var (store, on) in saved.EnabledStores) stores[store] = on;
        return _value = WithKeptLists(FrameGen.FrameGenSettings.LowerOldDelays(FontStyles.Migrate(saved)) with
        {
            EnabledStores = stores,
            Sounds = saved.Sounds ?? new(),
            Artwork = saved.Artwork ?? new(),
            Profile = saved.Profile ?? new(),
            Ticker = saved.Ticker ?? new(),
            Collections = saved.Collections ?? [],
            CloseBeforeGamesApps = saved.CloseBeforeGamesApps ?? [],
        });
    }

    /// <summary>What the last load put back from kept-lists.json (#313), e.g. "2 apps"; null if nothing. Save to keep it.</summary>
    public string? Restored { get; private set; }

    private string KeptFile => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "kept-lists.json");

    private GameAtlasSettings WithKeptLists(GameAtlasSettings loaded)
    {
        KeptLists? kept = null;
        try { kept = File.Exists(KeptFile) ? System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(KeptFile), GameAtlasJson.Default.KeptLists) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException) { }
        var (settings, restored) = KeptLists.Restore(loaded, kept);
        Restored = restored;
        if (restored is not null) Log?.Invoke($"settings.json had lost {restored}; put back from kept-lists.json");
        return settings;
    }

    /// <summary>#313: the lists kept a second time. Only Game Atlas's own saves write it; a failure is skipped.</summary>
    private async Task KeepListsAsync(GameAtlasSettings settings)
    {
        try { await Json.WriteAsync(KeptFile, KeptLists.Of(settings), GameAtlasJson.Default.KeptLists); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log?.Invoke($"kept-lists.json couldn't be saved: {ex.GetType().Name}"); }
    }

    public async Task SaveAsync(GameAtlasSettings settings)
    {
        _value = settings;
        await _gate.WaitAsync();
        try
        {
            await Json.WriteAsync(file, settings, GameAtlasJson.Default.GameAtlasSettings);
            _stamp = Stamp();
            Restored = null;
            Backup();
            await KeepListsAsync(settings);
        }
        catch (Exception ex)
        {
            Log?.Invoke($"settings.json couldn't be saved: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// #214: reads the file afresh (never a copy held in memory), applies <paramref name="change"/> and saves, all
    /// while holding the store, so only the fields the change touches can differ from what's on disk. For a process
    /// that changes a few fields of a file another process owns (the broker). If the file is there but can't be read
    /// (busy or unreadable), nothing is saved and this throws: saving over it would undo the other process's changes.
    /// </summary>
    public async Task<GameAtlasSettings> UpdateAsync(Func<GameAtlasSettings, GameAtlasSettings> change)
    {
        await _gate.WaitAsync();
        try
        {
            GameAtlasSettings current;
            if (!File.Exists(file)) current = new GameAtlasSettings();
            else
            {
                GameAtlasSettings? read = null;
                for (var attempt = 1; ; attempt++)
                {
                    try { read = await Json.ReadAsync(file, GameAtlasJson.Default.GameAtlasSettings); break; }
                    catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
                }
                current = read ?? throw new InvalidDataException("settings.json couldn't be read; not saving over it");
            }
            var next = change(current);
            await Json.WriteAsync(file, next, GameAtlasJson.Default.GameAtlasSettings);
            _value = next;
            _stamp = Stamp();
            Backup();
            return next;
        }
        catch (Exception ex)
        {
            Log?.Invoke($"settings.json couldn't be updated: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        finally { _gate.Release(); }
    }

    private string BackupFile => file + ".bak";

    /// <summary>#289: a copy of the file just saved, kept as the last good one. A copy that fails is skipped.</summary>
    private void Backup()
    {
        try { File.Copy(file, BackupFile, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private async Task<GameAtlasSettings?> ReadBackupAsync()
    {
        try { return await Json.ReadAsync(BackupFile, GameAtlasJson.Default.GameAtlasSettings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private DateTime Stamp()
    {
        try { return File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue; }
        catch (IOException) { return DateTime.MinValue; }
    }
}
