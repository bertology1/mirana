using System.Text.Json;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// A message for Game Atlas to show over the game (#196). The background helper has no window, so it leaves the
/// message in overlay-notice.json in the shared LocalState folder; Game Atlas watches the file and shows it as a toast
/// that never takes focus. A note older than <see cref="MaxAge"/> is stale and never shown.
/// </summary>
public static class OverlayNotice
{
    public const string FileName = "overlay-notice.json";
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(4);

    public sealed record Note(string Message, DateTimeOffset At);

    /// <summary>Writes the note whole (temp file, then a replace), so a reader never sees half of it.</summary>
    public static void Write(string dataDir, string message, DateTimeOffset now)
    {
        var path = Path.Combine(dataDir, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Note(message, now), GameAtlas.Core.Services.PlainJson.Default.Note));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The note, if there is one and it was written in the last <see cref="MaxAge"/>; otherwise null.</summary>
    public static Note? ReadFresh(string path, DateTimeOffset now)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var note = JsonSerializer.Deserialize(stream, GameAtlas.Core.Services.PlainJson.Default.Note);
            if (note is null || string.IsNullOrWhiteSpace(note.Message)) return null;
            var age = now - note.At;
            return age >= TimeSpan.FromSeconds(-1) && age <= MaxAge ? note : null;
        }
        catch (Exception) { return null; }
    }
}
