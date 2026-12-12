using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace GameAtlas.Core.Analytics;

/// <summary>
/// Reads Windows' own battery report (#79): <c>powercfg /batteryreport /xml</c>. Only Windows' data, no drivers
/// (WinRing0-style monitoring libraries are flagged by Defender). Elements are matched by local name, so the report's
/// namespace and version don't matter.
/// </summary>
public static class BatteryReport
{
    public static BatteryHealth? Parse(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (XmlException) { return null; }
        IEnumerable<XElement> All(string name) => doc.Descendants().Where(e => e.Name.LocalName == name);
        var battery = All("Battery").FirstOrDefault();
        if (battery is null) return null;
        long? Child(string name) => long.TryParse(battery.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value, out var v) ? v : null;
        var design = Child("DesignCapacity") ?? 0;
        var full = Child("FullChargeCapacity") ?? 0;
        if (design <= 0 || full <= 0) return null;
        var cycles = Child("CycleCount") is { } c and > 0 ? (int)c : (int?)null;

        var months = All("HistoryEntry")
            .Select(h => (Date: Date(h, "LocalEndDate") ?? Date(h, "EndDate"), Design: Long(h, "DesignCapacity"), Full: Long(h, "FullChargeCapacity")))
            .Where(h => h.Date is not null && h.Design > 0 && h.Full > 0)
            .GroupBy(h => new DateOnly(h.Date!.Value.Year, h.Date.Value.Month, 1))
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, Math.Min(1, (double)g.Last().Full / g.Last().Design)))
            .TakeLast(12)
            .ToList();

        var entries = All("UsageEntry")
            .Select(u => (At: Date(u, "LocalTimestamp") ?? Date(u, "Timestamp"), Ac: Flag(u, "Ac"), Charge: Long(u, "ChargeCapacity"), Full: Long(u, "FullChargeCapacity")))
            .Where(u => u.At is not null)
            .OrderBy(u => u.At)
            .ToList();
        var usage = new List<BatteryUsage>();
        for (var i = 0; i + 1 < entries.Count; i++)
        {
            var (at, ac, charge, cap) = entries[i];
            var fraction = cap > 0 ? Math.Clamp((double)charge / cap, 0, 1) : (full > 0 ? Math.Clamp((double)charge / full, 0, 1) : 0);
            usage.Add(new BatteryUsage(at!.Value, entries[i + 1].At!.Value, ac, fraction));
        }
        return new BatteryHealth(design, full, cycles, months, usage);
    }

    private static DateTimeOffset? Date(XElement e, string name) =>
        DateTimeOffset.TryParse((string?)e.Attribute(name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? d : null;

    private static long Long(XElement e, string name) => long.TryParse((string?)e.Attribute(name), out var v) ? v : 0;

    private static bool Flag(XElement e, string name) => (string?)e.Attribute(name) is "1" or "true" or "True";

    /// <summary>Hours plugged in at a full charge (99 % or more) since <paramref name="from"/>: what a charge limit avoids.</summary>
    public static double HoursPluggedInFull(BatteryHealth h, DateTimeOffset from) =>
        h.Usage.Where(u => u.PluggedIn && u.ChargeFraction >= 0.99 && u.End > from).Sum(u => Clip(u, from).TotalHours);

    /// <summary>Hours on battery per day for the last <paramref name="days"/> days, oldest first.</summary>
    public static IReadOnlyList<(DateOnly Day, double Hours)> HoursOnBatteryByDay(BatteryHealth h, DateTimeOffset now, int days = 7)
    {
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        return Enumerable.Range(0, days).Select(i => today.AddDays(i - days + 1)).Select(day =>
        {
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), now.Offset);
            var end = start.AddDays(1);
            var hours = h.Usage.Where(u => !u.PluggedIn && u.End > start && u.Start < end)
                .Sum(u => (Min(u.End, end) - Max(u.Start, start)).TotalHours);
            return (day, Math.Round(hours, 1));
        }).ToList();
    }

    private static TimeSpan Clip(BatteryUsage u, DateTimeOffset from) => u.End - Max(u.Start, from);
    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
