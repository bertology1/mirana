using System.Globalization;
using System.Text.RegularExpressions;

namespace GameAtlas.Core.Diagnostics;

public sealed record CrashLogEntry(DateTimeOffset Time, string Where, string Text)
{
    /// <summary>The exception type from the first line of the details ("System.InvalidOperationException").</summary>
    public string? ExceptionType => Regex.Match(Text, @"^\s*([A-Za-z_][\w.]*(?:Exception|Error))\b", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null;
}

/// <summary>Reads crash.txt entries written after a given byte offset, so each one is reported once (#36).</summary>
public static partial class CrashLogReader
{
    public static (IReadOnlyList<CrashLogEntry> Entries, long End) ReadSince(string path, long offset)
    {
        if (!File.Exists(path)) return ([], 0);
        string text;
        long end;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            end = stream.Length;
            if (offset < 0 || offset > end) offset = 0; // the file was cleared or replaced
            stream.Position = offset;
            using var reader = new StreamReader(stream);
            text = reader.ReadToEnd();
        }
        return (Parse(text), end);
    }

    public static IReadOnlyList<CrashLogEntry> Parse(string text)
    {
        var list = new List<CrashLogEntry>();
        var headers = Header().Matches(text);
        for (var i = 0; i < headers.Count; i++)
        {
            var h = headers[i];
            var bodyStart = h.Index + h.Length;
            var bodyEnd = i + 1 < headers.Count ? headers[i + 1].Index : text.Length;
            _ = DateTimeOffset.TryParse(h.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time);
            list.Add(new CrashLogEntry(time, h.Groups[2].Value.Trim(), text[bodyStart..bodyEnd].Trim()));
        }
        return list;
    }

    // "[2026-12-05 18:00:00Z] Library · Game Atlas 0.4.0.0"
    [GeneratedRegex(@"^\[([^\]]+)\]\s*([^·\r\n]*)·[^\r\n]*\r?\n", RegexOptions.Multiline)]
    private static partial Regex Header();
}
