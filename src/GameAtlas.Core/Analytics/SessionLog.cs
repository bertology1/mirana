using System.Text.Json;

namespace GameAtlas.Core.Analytics;

/// <summary>
/// The play sessions Game Atlas has seen (#79, #80), saved in the data folder as sessions.json. Kept for two years.
/// Nothing leaves the device.
/// </summary>
public sealed class SessionLog(string path)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static readonly TimeSpan Keep = TimeSpan.FromDays(730);
    private readonly object _gate = new();
    private List<PlaySession>? _sessions;

    public IReadOnlyList<PlaySession> All
    {
        get { lock (_gate) return [.. Load()]; }
    }

    private List<PlaySession> Load()
    {
        if (_sessions is not null) return _sessions;
        try { _sessions = File.Exists(path) ? JsonSerializer.Deserialize<List<PlaySession>>(File.ReadAllText(path), Json) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _sessions = []; }
        return _sessions;
    }

    /// <summary>Adds a session (ignored under a minute: a launcher that closed straight away) and saves.</summary>
    public void Add(PlaySession session)
    {
        if (session.Length < TimeSpan.FromMinutes(1)) return;
        lock (_gate)
        {
            var list = Load();
            list.Add(session);
            list.RemoveAll(s => session.End - s.End > Keep);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(list, Json));
            }
            catch (IOException) { }
        }
    }

    /// <summary>The first day Game Atlas recorded anything, for "since you installed".</summary>
    public DateTimeOffset? Since => All.Count > 0 ? All.Min(s => s.Start) : null;
}
