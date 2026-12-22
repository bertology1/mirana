using Windows.Storage;

namespace GameAtlas.App.Services;

/// <summary>Appends unexpected errors to crash.txt in the app's data folder (no network, no personal data).</summary>
public static class CrashLog
{
    public static string Folder
    {
        get
        {
            try { return ApplicationData.Current.LocalFolder.Path; }
            catch (Exception) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameAtlas"); }
        }
    }

    public static void Write(string where, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(Path.Combine(Folder, "crash.txt"),
                $"[{DateTimeOffset.Now:u}] {where} · Game Atlas {SystemIntegration.Version}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception) { } // nothing more we can do
    }

    [ThreadStatic] private static bool _inExceptionLog;
    private static int _exceptionsLogged;
    private static string? _exceptionLog;

    /// <summary>
    /// exceptions.txt: every exception as it's thrown (the first 40 of a run), written at once. Some failures end the
    /// process without reaching any handler (an exception in a dispatcher callback), so crash.txt never sees them;
    /// this file still names the last one thrown. Started afresh each run.
    /// </summary>
    public static void StartExceptionLog()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            _exceptionLog = Path.Combine(Folder, "exceptions.txt");
            File.WriteAllText(_exceptionLog, $"[{DateTimeOffset.Now:u}] Game Atlas {SystemIntegration.Version} started{Environment.NewLine}");
        }
        catch (Exception) { return; }
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (_inExceptionLog || _exceptionLog is null || Interlocked.Increment(ref _exceptionsLogged) > 40) return;
            _inExceptionLog = true;
            try
            {
                var stack = new System.Diagnostics.StackTrace(1, false).ToString().Split(Environment.NewLine).Take(14);
                File.AppendAllText(_exceptionLog,
                    $"[{DateTimeOffset.Now:HH:mm:ss.fff}] thread {Environment.CurrentManagedThreadId} · {e.Exception.GetType().FullName}: {e.Exception.Message}{Environment.NewLine}{string.Join(Environment.NewLine, stack)}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (Exception) { }
            finally { _inExceptionLog = false; }
        };
    }

    /// <summary>A file in the data folder, read even while it's being written; null when there's none.</summary>
    public static string? Read(string name)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(Folder, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception) { return null; }
    }

    /// <summary>A one-line note in log.txt (startup focus, controller count), so reports show what happened (#33).</summary>
    public static void Note(string where, string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "log.txt");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) // keep it small: the newest half stays
                File.WriteAllText(path, GameAtlas.Core.Diagnostics.ActivityLog.KeepNewest(File.ReadAllText(path), 128 * 1024));
            File.AppendAllText(path, $"[{DateTimeOffset.Now:u}] {where} · {message}{Environment.NewLine}");
        }
        catch (Exception) { }
    }
}
