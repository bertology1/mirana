namespace GameAtlas.Core.Tests;

internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gameatlas-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string Write(string relative, string content)
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public string Touch(string relative) => Write(relative, "");

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (IOException) { }
    }
}

internal sealed class FakeRegistry : Platform.IRegistry
{
    public Dictionary<string, Dictionary<string, string>> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? GetValue(Platform.RegistryRoot root, string key, string name) =>
        Keys.TryGetValue(key, out var v) ? v.GetValueOrDefault(name) : null;

    public IReadOnlyList<string> GetSubKeyNames(Platform.RegistryRoot root, string key) =>
        Keys.Keys.Where(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))
            .Select(k => k[(key.Length + 1)..]).Where(k => !k.Contains('\\')).ToList();
}
