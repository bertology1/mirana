using System.Text.RegularExpressions;

namespace GameAtlas.Core.Diagnostics;

/// <summary>
/// Removes anything personal from crash report text (#36): user and account names, game titles, keys and tokens,
/// e-mail addresses, Steam IDs and folder paths (a path keeps only its file name, e.g. <c>&lt;path&gt;\LibraryView.cs</c>).
/// </summary>
public static partial class Scrubber
{
    public const string Redacted = "<redacted>";

    /// <param name="sensitive">Exact strings to remove wherever they appear: the Windows user name, store account
    /// names, game titles, API keys. Case-insensitive; very short values (under 3 characters) are ignored.</param>
    public static string Scrub(string? text, IEnumerable<string?> sensitive)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // Folders first (a name inside a path would otherwise break the path apart), then the exact strings.
        text = UserFolder().Replace(text, "%USER%");
        text = DrivePath().Replace(text, "<path>\\");
        text = UncPath().Replace(text, "<path>\\");
        text = UnixHome().Replace(text, "<path>/");

        // Longest first, so "Portal 2" goes before "Portal".
        foreach (var s in sensitive.Where(s => s is { Length: >= 3 }).Select(s => s!.Trim()).Where(s => s.Length >= 3)
                     .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(s => s.Length))
            text = Regex.Replace(text, Regex.Escape(s), Redacted, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        text = Email().Replace(text, Redacted);
        text = SteamId().Replace(text, Redacted);
        text = KeyValue().Replace(text, m => m.Groups[1].Value + Redacted);
        text = Bearer().Replace(text, "Bearer " + Redacted);
        text = LongHex().Replace(text, Redacted);
        return text;
    }

    [GeneratedRegex(@"(?i)[a-z]:\\users\\[^\\/\r\n""<>|:*?]+")]
    private static partial Regex UserFolder();

    // The folder part of a Windows path (C:\a\b\, %USER%\a\): what follows the last backslash is kept.
    [GeneratedRegex(@"(?i)(?:[a-z]:|%USER%)\\(?:[^\\/\r\n""<>|:*?]+\\)*")]
    private static partial Regex DrivePath();

    [GeneratedRegex(@"\\\\[^\\/\s""<>|:*?]+\\(?:[^\\/\r\n""<>|:*?]+\\)*")]
    private static partial Regex UncPath();

    [GeneratedRegex(@"/(?:home|Users)/[^/\s]+/(?:[^/\s]+/)*")]
    private static partial Regex UnixHome();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b7656119\d{10}\b")]
    private static partial Regex SteamId();

    [GeneratedRegex(@"(?i)\b((?:api[_-]?key|key|token|access[_-]?token|refresh[_-]?token|secret|password|sentry_key)\s*[=:]\s*""?)[^\s""&,;]+")]
    private static partial Regex KeyValue();

    [GeneratedRegex(@"(?i)\bBearer\s+[A-Za-z0-9._\-]+")]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\b[A-Fa-f0-9]{32,}\b")]
    private static partial Regex LongHex();
}
