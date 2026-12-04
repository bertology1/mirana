namespace GameAtlas.Core.Platform;

public static class AssetResolver
{
    /// <summary>
    /// Package manifests reference "Assets\Logo.png" while the files on disk are
    /// "Logo.scale-200.png", "Logo.targetsize-256.png", ... Returns the largest variant.
    /// </summary>
    public static string? ResolveQualified(string path)
    {
        if (File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path);
        if (dir is null || !Directory.Exists(dir)) return null;
        var ext = Path.GetExtension(path);
        var stem = Path.GetFileNameWithoutExtension(path);
        string? best = null;
        var bestScore = -1;
        foreach (var f in Directory.EnumerateFiles(dir, stem + ".*" + ext))
        {
            var name = Path.GetFileName(f).ToLowerInvariant();
            var score = 1;
            foreach (var marker in new[] { "scale-", "targetsize-" })
            {
                var at = name.IndexOf(marker, StringComparison.Ordinal);
                if (at < 0) continue;
                var digits = new string(name[(at + marker.Length)..].TakeWhile(char.IsDigit).ToArray());
                if (int.TryParse(digits, out var n)) score = Math.Max(score, n);
            }
            if (name.Contains("altform") || name.Contains("contrast")) score -= 1; // prefer the plain variant
            if (score > bestScore) (best, bestScore) = (f, score);
        }
        return best;
    }

    /// <summary>Joins a manifest-relative path ("Assets\Logo.png") onto a folder on any OS.</summary>
    public static string Combine(string folder, string relative) =>
        Path.Combine(folder, relative.Replace('\\', Path.DirectorySeparatorChar));
}
