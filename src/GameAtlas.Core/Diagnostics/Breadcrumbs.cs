using System.Globalization;

namespace GameAtlas.Core.Diagnostics;

public sealed record Breadcrumb(DateTimeOffset Time, string Category, string Message);

/// <summary>
/// The last steps the app took (#36): screens opened, actions pressed, launches by store. Only fixed, non-personal
/// strings go in (never titles, names or paths). Kept in memory and written to disk so a crash that closes the app
/// still leaves a trail for the next launch.
/// </summary>
public sealed class Breadcrumbs(int capacity = 50)
{
    private readonly Queue<Breadcrumb> _items = new();
    private readonly object _gate = new();

    public void Add(string category, string message, DateTimeOffset? time = null)
    {
        lock (_gate)
        {
            _items.Enqueue(new Breadcrumb(time ?? DateTimeOffset.UtcNow, Clean(category), Clean(message)));
            while (_items.Count > capacity) _items.Dequeue();
        }
    }

    public IReadOnlyList<Breadcrumb> Snapshot()
    {
        lock (_gate) return _items.ToList();
    }

    /// <summary>One crumb per line: time (ISO 8601), tab, category, tab, message.</summary>
    public void Save(string path)
    {
        var lines = Snapshot().Select(b => $"{b.Time.UtcDateTime.ToString("o", CultureInfo.InvariantCulture)}\t{b.Category}\t{b.Message}");
        var tmp = path + ".tmp";
        File.WriteAllLines(tmp, lines);
        File.Move(tmp, path, overwrite: true);
    }

    public static IReadOnlyList<Breadcrumb> Load(string path)
    {
        if (!File.Exists(path)) return [];
        var list = new List<Breadcrumb>();
        foreach (var line in File.ReadAllLines(path))
        {
            var parts = line.Split('\t');
            if (parts.Length == 3 && DateTimeOffset.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t))
                list.Add(new Breadcrumb(t, parts[1], parts[2]));
        }
        return list;
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
