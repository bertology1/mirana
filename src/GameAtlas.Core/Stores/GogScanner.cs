using System.Text.RegularExpressions;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;

namespace GameAtlas.Core.Stores;

public sealed partial class GogScanner(IRegistry registry) : IStoreScanner
{
    private const string GamesKey = @"SOFTWARE\WOW6432Node\GOG.com\Games";
    private const string GalaxyKey = @"SOFTWARE\WOW6432Node\GOG.com\GalaxyClient\paths";

    public StoreId Store => StoreId.Gog;

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.Run(Scan, ct);

    private IReadOnlyList<Game> Scan()
    {
        var ids = registry.GetSubKeyNames(RegistryRoot.LocalMachine, GamesKey);
        var galaxyDir = registry.GetValue(RegistryRoot.LocalMachine, GalaxyKey, "client");
        if (ids.Count == 0 && galaxyDir is null) throw new StoreNotInstalledException(Store);
        var galaxyExe = galaxyDir is null ? null : Path.Combine(galaxyDir, "GalaxyClient.exe");

        var games = new List<Game>();
        foreach (var sub in ids)
        {
            string? V(string name) => registry.GetValue(RegistryRoot.LocalMachine, $@"{GamesKey}\{sub}", name);
            var id = V("gameID");
            var title = V("gameName");
            if (id is null || title is null) continue;
            var dependsOn = V("dependsOn");
            if (!string.IsNullOrEmpty(dependsOn) && dependsOn != id) continue; // DLC

            var installDir = V("path");
            var exe = V("exe");
            LaunchTarget? launch = null;
            if (galaxyExe is not null && installDir is not null)
            {
                launch = new ExeLaunch(galaxyExe, ["/command=runGame", $"/gameId={id}", $"/path={installDir}"], galaxyDir);
            }
            else if (exe is not null)
            {
                launch = new ExeLaunch(exe, SplitArgs(V("launchParam") ?? ""), V("workingDir") ?? installDir);
            }
            if (launch is null) continue;
            games.Add(new Game
            {
                Id = $"gog:{id}",
                Store = StoreId.Gog,
                StoreGameId = id,
                Title = title,
                InstallDir = installDir,
                Launch = launch,
            });
        }
        return games;
    }

    internal static IReadOnlyList<string> SplitArgs(string s) =>
        ArgPattern().Matches(s).Select(m => m.Value.Trim('"')).ToList();

    [GeneratedRegex("\"[^\"]*\"|\\S+")]
    private static partial Regex ArgPattern();
}
