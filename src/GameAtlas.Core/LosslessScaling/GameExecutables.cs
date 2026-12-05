using GameAtlas.Core.Models;

namespace GameAtlas.Core.LosslessScaling;

/// <summary>Works out a game's main executable, which Lossless Scaling profiles match by process name.</summary>
public static class GameExecutables
{
    private static readonly string[] NotTheGame =
    [
        "unins", "uninstall", "crash", "report", "redist", "vcredist", "vc_redist", "dxsetup", "dxwebsetup",
        "setup", "installer", "easyanticheat", "eac_", "beservice", "battleye", "cleanup", "helper", "launcherpatcher",
        "updater", "update", "cefprocess", "webhelper", "dotnet", "touchup", "ue4prereq", "ueprereq", "prereq", "overlay",
        "service", "benchmark", "config", "settings", "editor", "server",
    ];

    /// <summary>The program file the user chose for this game, otherwise <see cref="Guess"/>.</summary>
    public static string? For(Game game, LsOptions? options) =>
        string.IsNullOrWhiteSpace(options?.ProgramFile) ? Guess(game) : Path.GetFileName(options.ProgramFile);

    /// <summary>The executable's file name (e.g. "Game-Win64-Shipping.exe"), or null when none could be found.</summary>
    public static string? Guess(Game game)
    {
        if (game.Launch is ExeLaunch exe && !IsStoreClient(exe.Path))
            return FileName(exe.Path);
        if (string.IsNullOrEmpty(game.InstallDir) || !Directory.Exists(game.InstallDir)) return null;

        var candidates = new List<(string Path, long Size, int Depth)>();
        Collect(game.InstallDir, 0, candidates);
        if (candidates.Count == 0) return null;

        // Unreal games start a small bootstrapper that runs Binaries\Win64\<Name>-Win64-Shipping.exe.
        var shipping = candidates.Where(c => Path.GetFileName(c.Path).Contains("-Shipping", StringComparison.OrdinalIgnoreCase)).ToList();
        var pool = shipping.Count > 0 ? shipping : candidates;
        var titleKey = Key(game.Title);
        return pool
            .OrderByDescending(c => titleKey.Length > 2 && Key(Path.GetFileNameWithoutExtension(c.Path)).Contains(titleKey) ? 1 : 0)
            .ThenByDescending(c => c.Size)
            .ThenBy(c => c.Depth)
            .Select(c => Path.GetFileName(c.Path))
            .First();
    }

    private static void Collect(string dir, int depth, List<(string, long, int)> into)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.exe"))
            {
                var name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (NotTheGame.Any(name.Contains)) continue;
                into.Add((f, new FileInfo(f).Length, depth));
            }
            if (depth >= 4) return;
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var n = Path.GetFileName(sub).ToLowerInvariant();
                if (n is "_commonredist" or "redist" or "redistributables" or "directx" or "support" or "__installer" or "engine") continue;
                Collect(sub, depth + 1, into);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Works for Windows paths on any OS (stored launch targets always use backslashes).</summary>
    private static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static bool IsStoreClient(string path) =>
        FileName(path).Equals("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase);

    private static string Key(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
