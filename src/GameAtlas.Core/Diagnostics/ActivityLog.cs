using System.Text;

namespace GameAtlas.Core.Diagnostics;

/// <summary>
/// The text of Settings › System › Activity log: the latest lines of log.txt and the latest errors, newest first, with
/// account names, folders and keys removed. Game titles stay: they're what a bug report is about.
/// </summary>
public static class ActivityLog
{
    public const int MaxLog = 30_000, MaxErrors = 8_000;

    public static string Compose(string header, string? log, string? crash, IEnumerable<string?> sensitive)
    {
        var secrets = sensitive.ToList();
        var text = new StringBuilder(header).Append("\n\n");
        var lines = Newest((log ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0), MaxLog);
        text.Append(lines.Count == 0 ? "Nothing noted yet." : Scrubber.Scrub(string.Join('\n', lines), secrets));
        var errors = Newest(CrashLogReader.Parse((crash ?? "").Replace("\r\n", "\n"))
            .Select(e => $"[{e.Time:u}] {e.Where}\n{e.Text}"), MaxErrors);
        if (errors.Count > 0) text.Append("\n\nErrors\n").Append(Scrubber.Scrub(string.Join("\n\n", errors), secrets));
        return text.ToString();
    }

    /// <summary>The newest half of a log that got too long, from the start of a line.</summary>
    public static string KeepNewest(string text, int keep)
    {
        if (text.Length <= keep) return text;
        var line = text.IndexOf('\n', text.Length - keep);
        return line < 0 ? "" : text[(line + 1)..];
    }

    /// <summary>Oldest-first items, turned newest first, up to <paramref name="max"/> characters (always at least one, cut to fit).</summary>
    private static List<string> Newest(IEnumerable<string> items, int max)
    {
        var kept = new List<string>();
        var length = 0;
        foreach (var item in Enumerable.Reverse(items.ToList()))
        {
            if (kept.Count > 0 && length + item.Length > max) break;
            kept.Add(item.Length > max ? item[..max] : item);
            length += item.Length + 1;
        }
        return kept;
    }
}
