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

    /// <summary>A one-line note in log.txt (startup focus, controller count), so reports show what happened (#33).</summary>
    public static void Note(string where, string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "log.txt");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path); // keep it small
            File.AppendAllText(path, $"[{DateTimeOffset.Now:u}] {where} · {message}{Environment.NewLine}");
        }
        catch (Exception) { }
    }
}
