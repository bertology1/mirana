using System.Globalization;

namespace GameAtlas.Core.Diagnostics;

/// <summary>
/// Detects a session that didn't end cleanly (#36): a <c>running</c> file is written at start and deleted on a clean
/// exit. A leftover file only means "maybe": Windows shutting down or the app being ended from Task Manager leave one
/// too, so a report also needs evidence (a crash.txt entry or a Windows error event since that start).
/// </summary>
public sealed class SessionMarker(string folder)
{
    private string Path => System.IO.Path.Combine(folder, "running");

    /// <summary>When the previous session started, if it didn't end cleanly. Read by <see cref="Start"/>.</summary>
    public DateTimeOffset? PreviousUncleanStart { get; private set; }

    public void Start(DateTimeOffset now)
    {
        PreviousUncleanStart = null;
        try
        {
            if (File.Exists(Path))
            {
                var text = File.ReadAllText(Path).Trim();
                PreviousUncleanStart = DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
                    ? t : File.GetLastWriteTimeUtc(Path);
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path, now.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void MarkClean()
    {
        try { File.Delete(Path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
