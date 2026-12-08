using GameAtlas.Core.FrameGen;
using Windows.Storage;

namespace GameAtlas.Broker;

/// <summary>
/// Atlas Broker (#170). One instance at a time: a second start (the widget opening again) only tells the running one
/// to connect to the widget again, then exits.
/// </summary>
public static class Program
{
    public const string MutexName = @"Local\GameAtlas.Broker";
    public const string ConnectEventName = @"Local\GameAtlas.Broker.Connect";

    [STAThread]
    public static int Main()
    {
        using var single = new Mutex(true, MutexName, out var first);
        if (!first)
        {
            try { using var signal = EventWaitHandle.OpenExisting(ConnectEventName); signal.Set(); }
            catch (Exception) { }
            return 0;
        }

        var dataDir = DataDirectory();
        Log.Start(Path.Combine(dataDir, "broker.log"));
        LosslessService.Note = (area, message) => Log.Write($"{area}: {message}");
        LosslessService.Error = (area, ex) => Log.Write($"{area}: {ex.GetType().Name}: {ex.Message}");
        Log.Write("Started");
        try
        {
            using var connect = new EventWaitHandle(false, EventResetMode.AutoReset, ConnectEventName);
            var host = new BrokerHost(new BrokerSession(dataDir), connect);
            host.RunAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex) { Log.Write($"Stopped by {ex}"); return 1; }
        Log.Write("Exited");
        return 0;
    }

    /// <summary>The package's LocalFolder, shared with Game Atlas and the widget.</summary>
    private static string DataDirectory()
    {
        try { return ApplicationData.Current.LocalFolder.Path; }
        catch (InvalidOperationException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameAtlas");
        }
    }
}

/// <summary>A small log next to Game Atlas's own, kept under 256 KB.</summary>
internal static class Log
{
    private static string? _file;
    private static readonly Lock Gate = new();

    public static void Start(string file)
    {
        _file = file;
        try { if (File.Exists(file) && new FileInfo(file).Length > 256 * 1024) File.Delete(file); }
        catch (Exception) { }
    }

    public static void Write(string line)
    {
        if (_file is null) return;
        lock (Gate)
        {
            try { File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}"); }
            catch (Exception) { }
        }
    }
}
