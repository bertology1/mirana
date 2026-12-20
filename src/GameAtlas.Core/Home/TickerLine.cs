using System.Text.RegularExpressions;

namespace GameAtlas.Core.HomeInfo;

/// <summary>
/// #352: Home's bottom-left on one line: icon · title · mini bar · value · dots. The title is never cut; the value is
/// shortened first (sizes "of 1 TB" go), then ends in "…". The full text stays in the Narrator name.
/// </summary>
public static partial class TickerLine
{
    /// <summary>A card's title and value for the line: "Internal SSD" and "212 GB free of 1 TB".</summary>
    public static (string Title, string Value) Of(TickerCard card) => Split(card.Title, card.Detail);

    /// <summary>
    /// The title's own value goes after it ("Drive: 212 GB free" → "Drive" · "212 GB free"; "3 updates · 4.8 GB" →
    /// "3 updates" · "4.8 GB"); a title with none takes the second line as its value.
    /// </summary>
    public static (string Title, string Value) Split(string title, string? detail)
    {
        var colon = title.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0) return (title[..colon], title[(colon + 2)..]);
        var dot = title.IndexOf(" · ", StringComparison.Ordinal);
        if (dot > 0) return (title[..dot], title[(dot + 3)..]);
        return (title, detail ?? "");
    }

    /// <summary>
    /// The value with sizes "of …" left out: "212 GB free of 1 TB" → "212 GB free"; "42% · 31.2 of 74 GB · 18 min
    /// left" → "42% · 18 min left". The same text when there's nothing to leave out.
    /// </summary>
    public static string Short(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var parts = value.Split(" · ")
            .Where(p => !OnlyOf().IsMatch(p))
            .Select(p => TrailingOf().Replace(p, ""))
            .Where(p => p.Length > 0);
        return string.Join(" · ", parts);
    }

    /// <summary>The full text for the Narrator: "Internal SSD, 212 GB free of 1 TB".</summary>
    public static string Spoken(string title, string value) => string.IsNullOrEmpty(value) ? title : $"{title}, {value}";

    [GeneratedRegex(@"^\s*[\d.,]+\s*(?:[KMGT]B\s*)?of\s+[\d.,]+\s*[KMGT]B\s*$")]
    private static partial Regex OnlyOf();

    [GeneratedRegex(@"\s+of\s+[\d.,]+\s*[KMGT]B\b")]
    private static partial Regex TrailingOf();
}
