using System.Globalization;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>How a write to Settings.xml ended (#125).</summary>
public enum LsWriteResult
{
    /// <summary>Written and verified.</summary>
    Applied,
    /// <summary>Nothing to change: the file and LS were left alone.</summary>
    NoChange,
    /// <summary>The gate (#124) said read-only, corrupt or missing.</summary>
    NotWritable,
    /// <summary>Another write holds the lock, or LS couldn't be stopped.</summary>
    LsBusy,
    /// <summary>The write failed; the original file is in place.</summary>
    Failed,
    /// <summary>#374: Windows redirected the write to the package's private copy; LS's own file is unchanged.</summary>
    PrivateCopy,
}

/// <summary>
/// Stopping and starting Lossless Scaling around a write (#125). The app does it through the scheduled task (#123), or
/// through the Helper (#131) once there is one, so stop and start happen at LS's own integrity level.
/// </summary>
public interface ILsProcess
{
    bool IsRunning();
    /// <summary>Asks LS to close (WM_CLOSE), waits up to <paramref name="grace"/>, then ends it. False if it's still running.</summary>
    Task<bool> StopAsync(TimeSpan grace, CancellationToken ct);
    /// <summary>Starts LS hidden in the tray (#123).</summary>
    Task StartAsync(CancellationToken ct);
}

/// <summary>Steps of a write, for logs and for tests that stop the write at each one.</summary>
public enum LsWriteStep { Gate, Lock, StopLs, Backup, Edit, Write, Verify, RestartLs }

/// <summary>
/// The one way Game Atlas changes Lossless Scaling's Settings.xml (#125). LS reads the file only when it starts, keeps
/// no backup and is known to wipe it, so every write can fail at any step and leave the file as it was:
/// gate → lock → stop LS → back up → edit → overwrite the file in place (#374) → re-read and check → start LS again.
/// A failed check puts the backup back. Only the parts the edit touches change; the rest stays byte for byte.
/// </summary>
public sealed class LsSettingsWriter(string settingsPath, string backupDir, Func<Version> lsVersion, ILsProcess ls)
{
    public const int BackupsKept = 10;
    /// <summary>The lock file shared with the Helper (#131), next to the backups.</summary>
    public const string LockFileName = "ls-settings.lock";
    private static readonly SemaphoreSlim InProcess = new(1, 1);

    /// <summary>Writes even on an untested LS version (the hidden "Try with this LS version" developer setting).</summary>
    public bool AllowUntested { get; set; }
    /// <summary>Called as each step starts (tests stop a write there; the app logs it).</summary>
    public Action<LsWriteStep>? Step { get; set; }
    public Action<string>? Log { get; set; }
    public TimeSpan StopGrace { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(200);
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    public async Task<LsWriteResult> ApplyAsync(Func<XDocument, bool> mutate, CancellationToken ct = default)
    {
        Step?.Invoke(LsWriteStep.Gate);
        var gate = LsSettingsReader.Read(settingsPath, lsVersion(), AllowUntested);
        if (!gate.CanWrite) { Log?.Invoke($"Not writable: {gate.Gate} {gate.Problem}"); return LsWriteResult.NotWritable; }

        Step?.Invoke(LsWriteStep.Lock);
        if (!await InProcess.WaitAsync(TimeSpan.FromSeconds(5), ct)) return LsWriteResult.LsBusy;
        var crossProcess = await CrossProcessLockAsync(ct);
        try
        {
            if (crossProcess is null) return LsWriteResult.LsBusy;

            var file = LsXmlFile.ReadText(settingsPath);
            if (!LsSettingsReader.TryLoad(file.Text, out var doc, out var problem)) { Log?.Invoke(problem!); return LsWriteResult.NotWritable; }
            // The edit runs on a copy first: nothing to change means LS keeps running and the file isn't touched.
            if (!mutate(doc!)) return LsWriteResult.NoChange;

            Step?.Invoke(LsWriteStep.StopLs);
            var wasRunning = ls.IsRunning();
            if (wasRunning && !await ls.StopAsync(StopGrace, ct)) { Log?.Invoke("Lossless Scaling didn't stop"); return LsWriteResult.LsBusy; }
            try
            {
                Step?.Invoke(LsWriteStep.Backup);
                var backup = Backup();

                Step?.Invoke(LsWriteStep.Edit);
                // Read again now LS has stopped: it may have saved on its way out.
                file = LsXmlFile.ReadText(settingsPath);
                if (!LsSettingsReader.TryLoad(file.Text, out doc, out problem)) { Log?.Invoke(problem!); return LsWriteResult.Failed; }
                if (!mutate(doc!)) return LsWriteResult.NoChange;
                var bytes = file.Encode(file.Render(doc!));

                Step?.Invoke(LsWriteStep.Write);
                if (await OverwriteAsync(bytes, backup, ct) is var written && written != LsWriteResult.Applied) return written;

                Step?.Invoke(LsWriteStep.Verify);
                var check = LsSettingsReader.Read(settingsPath, lsVersion(), allowUntested: true);
                if (check.Gate != LsWriteGate.Writable)
                {
                    Log?.Invoke($"Verification failed ({check.Problem}); restoring {Path.GetFileName(backup)}");
                    PutBack(backup);
                    return LsWriteResult.Failed;
                }
                return LsWriteResult.Applied;
            }
            finally
            {
                if (wasRunning)
                {
                    Step?.Invoke(LsWriteStep.RestartLs);
                    try { await ls.StartAsync(CancellationToken.None); }
                    catch (Exception e) { Log?.Invoke($"Lossless Scaling didn't start again: {e.Message}"); }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log?.Invoke($"Write failed: {e.Message}");
            return LsWriteResult.Failed;
        }
        finally
        {
            crossProcess?.Dispose();
            InProcess.Release();
        }
    }

    /// <summary>Puts a backup back (the "Restore Lossless Scaling settings from …?" prompt; never silently).</summary>
    public async Task<LsWriteResult> RestoreAsync(string backup, CancellationToken ct = default)
    {
        if (!File.Exists(backup) || !LsSettingsReader.TryLoad(LsXmlFile.ReadText(backup).Text, out _, out _)) return LsWriteResult.Failed;
        if (!await InProcess.WaitAsync(TimeSpan.FromSeconds(5), ct)) return LsWriteResult.LsBusy;
        var crossProcess = await CrossProcessLockAsync(ct);
        try
        {
            if (crossProcess is null) return LsWriteResult.LsBusy;
            var wasRunning = ls.IsRunning();
            if (wasRunning && !await ls.StopAsync(StopGrace, ct)) return LsWriteResult.LsBusy;
            try
            {
                if (!File.Exists(settingsPath)) { Log?.Invoke("There's no Settings.xml to restore: start Lossless Scaling once"); return LsWriteResult.Failed; }
                var bytes = await File.ReadAllBytesAsync(backup, ct);
                return await OverwriteAsync(bytes, Backup(), ct); // the damaged file is kept too, in case it matters to someone
            }
            finally { if (wasRunning) await ls.StartAsync(CancellationToken.None); }
        }
        finally
        {
            crossProcess?.Dispose();
            InProcess.Release();
        }
    }

    /// <summary>Game Atlas's backups, newest first.</summary>
    public IReadOnlyList<(string Path, DateTime Taken)> Backups()
    {
        if (!Directory.Exists(backupDir)) return [];
        return Directory.EnumerateFiles(backupDir, "Settings-*.xml")
            .Select(p => (Path: p, Taken: ParseTaken(p)))
            .Where(b => b.Taken is not null)
            .Select(b => (b.Path, b.Taken!.Value))
            .OrderByDescending(b => b.Value)
            .ToList();
    }

    /// <summary>The newest backup that is valid XML, if it's newer than <paramref name="after"/> (LS's last update).</summary>
    public (string Path, DateTime Taken)? RestoreCandidate(DateTime after) =>
        Backups().Where(b => b.Taken > after).Cast<(string Path, DateTime Taken)?>()
            .FirstOrDefault(b => LsSettingsReader.TryLoad(LsXmlFile.ReadText(b!.Value.Path).Text, out _, out _));

    private string Backup()
    {
        Directory.CreateDirectory(backupDir);
        var stamp = Now().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var path = Path.Combine(backupDir, $"Settings-{stamp}.xml");
        for (var n = 1; File.Exists(path); n++) path = Path.Combine(backupDir, $"Settings-{stamp}-{n}.xml");
        File.Copy(settingsPath, path);
        foreach (var old in Backups().Skip(BackupsKept))
        {
            try { File.Delete(old.Path); } catch (IOException) { }
        }
        return path;
    }

    private static DateTime? ParseTaken(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path)["Settings-".Length..];
        if (name.Length < 15) return null;
        if (!DateTime.TryParseExact(name[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return null;
        // Same-second backups (Settings-…-2) sort after the first.
        return name.Length > 16 && int.TryParse(name[16..], out var n) ? t.AddTicks(n) : t;
    }

    /// <summary>
    /// #374: the bytes over the file that is there: no temp file and no swap, which Windows would keep in the package's
    /// private copy of AppData where LS never looks. Three tries 200 ms apart while the file is in use. A missing file is
    /// never created. When it can't be finished, <paramref name="backup"/> is written back.
    /// </summary>
    private async Task<LsWriteResult> OverwriteAsync(byte[] bytes, string? backup, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var started = false;
            try
            {
                using (var file = new FileStream(settingsPath, FileMode.Open, FileAccess.Write, FileShare.Read))
                {
                    started = true;
                    file.Write(bytes);
                    file.SetLength(bytes.Length);
                    file.Flush(flushToDisk: true);
                }
                if (PrivateCopy is not { } copy || !File.Exists(copy)) return LsWriteResult.Applied;
                Log?.Invoke("Windows kept the change in Game Atlas's private copy; Lossless Scaling's own file is unchanged");
                SetPrivateCopyAside();
                return LsWriteResult.PrivateCopy;
            }
            catch (IOException e) when (attempt < 3 && e is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Log?.Invoke($"Settings.xml is in use ({e.Message}); trying again");
                await Task.Delay(RetryDelay, started ? CancellationToken.None : ct); // half written: it's always finished or put back
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log?.Invoke($"Couldn't write Settings.xml: {e.Message}");
                if (started && backup is not null) PutBack(backup);
                return LsWriteResult.Failed;
            }
        }
    }

    private void PutBack(string backup)
    {
        try
        {
            var bytes = File.ReadAllBytes(backup);
            using var file = new FileStream(settingsPath, FileMode.Open, FileAccess.Write, FileShare.Read);
            file.Write(bytes);
            file.SetLength(bytes.Length);
            file.Flush(flushToDisk: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log?.Invoke($"Couldn't restore {Path.GetFileName(backup)}: {e.Message}"); }
    }

    /// <summary>
    /// Where Windows keeps this package's own version of Settings.xml when a write is redirected; null outside a package.
    /// Game Atlas would read it instead of the real file.
    /// </summary>
    public string? PrivateCopy { get; init; }

    /// <summary>The private copy for a package's data folder (…\Packages\family\LocalState); null for any other folder.</summary>
    public static string? PrivateCopyFor(string dataDir)
    {
        var state = Path.TrimEndingDirectorySeparator(dataDir);
        return Path.GetFileName(state).Equals("LocalState", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(state) is { } package
            ? Path.Combine(package, "LocalCache", "Local", "Lossless Scaling", "Settings.xml") : null;
    }

    /// <summary>
    /// A private copy left by an earlier build moves to the backups, so Game Atlas and Lossless Scaling see the same file
    /// again. True when there was one.
    /// </summary>
    public static bool SetPrivateCopyAside(string? copy, string backupDir, Action<string>? log)
    {
        if (copy is null || !File.Exists(copy)) return false;
        try
        {
            Directory.CreateDirectory(backupDir);
            File.Move(copy, Path.Combine(backupDir, $"Private-{DateTime.Now:yyyyMMdd-HHmmss}.xml"), overwrite: true);
            log?.Invoke("Game Atlas had a private copy of Settings.xml that Lossless Scaling never read; it's now with the backups");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke($"The private copy of Settings.xml couldn't be moved: {e.Message}"); }
        return true;
    }

    private void SetPrivateCopyAside() => SetPrivateCopyAside(PrivateCopy, backupDir, Log);

    /// <summary>
    /// One writer at a time across processes (Game Atlas and the Helper, #131): a lock file opened with no sharing. Not a
    /// named mutex, which belongs to the thread that took it, while a write awaits LS between steps. Released if the
    /// process dies, so a crash never leaves it held.
    /// </summary>
    private async Task<FileStream?> CrossProcessLockAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(backupDir);
        var path = Path.Combine(backupDir, LockFileName);
        for (var attempt = 0; attempt < 25; attempt++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None); }
            catch (IOException) { await Task.Delay(200, ct); }
        }
        return null;
    }
}

/// <summary>
/// Changes waiting to be written in one transaction (#125): the game page flushes when the player leaves it, never on
/// every D-pad press, and never during play. Keyed, so the last change to the same thing wins.
/// </summary>
public sealed class LsChangeBatch
{
    private readonly Dictionary<string, Func<XDocument, bool>> _changes = [];
    private readonly Lock _gate = new();

    public bool IsEmpty { get { lock (_gate) return _changes.Count == 0; } }

    public void Queue(string key, Func<XDocument, bool> change) { lock (_gate) _changes[key] = change; }

    public async Task<LsWriteResult> FlushAsync(LsSettingsWriter writer, CancellationToken ct = default)
    {
        List<Func<XDocument, bool>> changes;
        lock (_gate) changes = [.. _changes.Values];
        if (changes.Count == 0) return LsWriteResult.NoChange;
        var result = await writer.ApplyAsync(doc =>
        {
            var any = false;
            foreach (var change in changes) any |= change(doc);
            return any;
        }, ct);
        // Kept for a retry unless written (or nothing needed writing).
        if (result is LsWriteResult.Applied or LsWriteResult.NoChange)
            lock (_gate) foreach (var (key, value) in _changes.ToList()) if (changes.Contains(value)) _changes.Remove(key);
        return result;
    }
}
