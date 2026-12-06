using System.Globalization;
using System.Text;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

/// <summary>
/// Library search (Y on Home). Case- and accent-insensitive, ignores punctuation ("hollowknight", "Hollow-Knight"
/// and "hollow knight" all match), and also matches initials ("re4" finds "Resident Evil 4"). Best matches first:
/// the whole title, then the title's start, then a word's start, then initials, then anywhere; ties go to the game
/// played most recently.
/// </summary>
public static class LibrarySearch
{
    public static IReadOnlyList<Game> Find(IEnumerable<Game> games, string query, int max = 50)
    {
        var q = Normalize(query);
        if (q.Length == 0) return [];
        var compact = q.Replace(" ", "");
        return games
            .Select(g => (Game: g, Score: Score(g.Title, q, compact)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Game.LastPlayed ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.Game.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(max)
            .Select(x => x.Game)
            .ToList();
    }

    private static int Score(string title, string q, string compact)
    {
        var t = Normalize(title);
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tCompact = string.Concat(words);
        if (t == q || tCompact == compact) return 100;
        if (t.StartsWith(q, StringComparison.Ordinal) || tCompact.StartsWith(compact, StringComparison.Ordinal)) return 80;
        if (words.Any(w => w.StartsWith(q, StringComparison.Ordinal))) return 60;
        if (Initials(words).StartsWith(compact, StringComparison.Ordinal) && compact.Length >= 2) return 50;
        if (t.Contains(q, StringComparison.Ordinal) || tCompact.Contains(compact, StringComparison.Ordinal)) return 30;
        return 0;
    }

    /// <summary>First letter of each word, keeping numbers whole: "Resident Evil 4" → "re4".</summary>
    private static string Initials(string[] words) =>
        string.Concat(words.Select(w => w.All(char.IsDigit) ? w : w[..1]));

    /// <summary>Lower case, accents removed, anything but letters and digits turned into single spaces.</summary>
    public static string Normalize(string s)
    {
        var decomposed = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().TrimEnd();
    }
}
