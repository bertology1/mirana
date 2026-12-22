namespace GameAtlas.Core.InGame;

/// <summary>A process as Windows lists it. <paramref name="Name"/> has no .exe; <paramref name="Started"/> is null when it can't be read.</summary>
public sealed record ProcessEntry(int Id, int Parent, string Name, DateTimeOffset? Started = null);

/// <summary>
/// #369: what one launch started, so Quit can close all of it and nothing else: the program Game Atlas started, the
/// window that came to the front, the launcher the game came from, and everything those started. Never a store client,
/// never part of Windows, and never anything that was already running before Play.
/// </summary>
public sealed class LaunchedProcesses
{
    /// <summary>Store clients and Windows' own: never closed, and nothing is followed up through them.</summary>
    private static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        // Game Atlas and what it uses
        "GameAtlas", "GameAtlas.Broker", "GameAtlas.Widget", "LosslessScaling",
        // Stores
        "steam", "steamwebhelper", "steamservice", "gameoverlayui", "gameoverlayui64", "EpicGamesLauncher", "EpicWebHelper", "EpicOnlineServicesUserHelper",
        "GalaxyClient", "GalaxyClient Helper", "GalaxyClientService", "GalaxyCommunication", "GOG Galaxy Notifications Renderer",
        "XboxPcApp", "XboxPcAppFT", "XboxPcTray", "GamingServices", "GamingServicesNet", "WinStore.App",
        "EADesktop", "EALauncher", "EABackgroundService", "Origin", "OriginWebHelperService", "upc", "UbisoftConnect", "UplayWebCore",
        "Battle.net", "Agent", "RiotClientServices", "RiotClientUx", "itch", "Amazon Games",
        // Windows
        "explorer", "svchost", "services", "wininit", "winlogon", "csrss", "smss", "lsass", "System", "Idle", "Registry", "dwm", "sihost", "taskhostw",
        "RuntimeBroker", "dllhost", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "ShellHost",
        "TextInputHost", "LockApp", "ctfmon", "fontdrvhost", "WmiPrvSE", "backgroundTaskHost", "taskmgr", "SystemSettings", "userinit",
        "GameBar", "GameBarFTServer", "GameBarPresenceWriter", "XboxGameBarWidgets", "GameInputSvc", "GameInputRedistService",
    };

    private readonly Dictionary<int, ProcessEntry> _before;
    private readonly HashSet<int> _roots = [];

    public LaunchedProcesses(string gameId, IEnumerable<ProcessEntry> before, DateTimeOffset at)
    {
        GameId = gameId;
        At = at;
        _before = Index(before);
    }

    public string GameId { get; }
    public DateTimeOffset At { get; }

    /// <summary>The program Game Atlas started itself (Other platforms, added games, Launch directly).</summary>
    public void AddStarted(int id) => _roots.Add(id);

    /// <summary>The window that came to the front and was taken for the game.</summary>
    public void AddFront(int id) => _roots.Add(id);

    /// <summary>
    /// Everything this launch started that's still there, children before their parents.
    /// <paramref name="gameProcess"/>: the game's own program name when it's known.
    /// </summary>
    public IReadOnlyList<ProcessEntry> Running(IReadOnlyCollection<ProcessEntry> now, string? gameProcess)
    {
        var all = Index(now);
        var roots = _roots.Where(all.ContainsKey).Select(id => all[id]).ToList();
        if (gameProcess is { Length: > 0 })
            roots.AddRange(all.Values.Where(p => p.Name.Equals(gameProcess, StringComparison.OrdinalIgnoreCase)));

        var found = new Dictionary<int, ProcessEntry>();
        var queue = new Queue<ProcessEntry>();
        void Take(ProcessEntry p) { if (Ours(p) && found.TryAdd(p.Id, p)) queue.Enqueue(p); }
        foreach (var root in roots.Where(Ours))
        {
            // Up to the game's own launcher, as long as this launch started that too.
            var top = root;
            for (var hops = 0; hops < 8 && all.TryGetValue(top.Parent, out var parent) && Ours(parent) && IsChild(top, parent); hops++) top = parent;
            Take(top);
            Take(root);
        }
        // A program that started the game and ended itself leaves children that still name it as their parent.
        foreach (var p in all.Values)
            if (_roots.Contains(p.Parent) && !all.ContainsKey(p.Parent)) Take(p);
        var order = new List<ProcessEntry>();
        while (queue.Count > 0)
        {
            var next = queue.Dequeue();
            order.Add(next);
            foreach (var child in all.Values.Where(c => c.Parent == next.Id && c.Id != next.Id && IsChild(c, next))) Take(child);
        }
        order.Reverse();
        return order;
    }

    /// <summary>The game was already running before Play (started outside Game Atlas): Quit leaves it alone.</summary>
    public bool WasRunning(IReadOnlyCollection<ProcessEntry> now, string? gameProcess) =>
        gameProcess is { Length: > 0 } && now.Any(p => p.Name.Equals(gameProcess, StringComparison.OrdinalIgnoreCase) && InBefore(p));

    private bool Ours(ProcessEntry p) => p.Id > 4 && !Never.Contains(p.Name) && !InBefore(p)
        && (p.Started is not { } s || s >= At - TimeSpan.FromSeconds(2));

    /// <summary>The same process, not a new one that got an old number.</summary>
    private bool InBefore(ProcessEntry p) => _before.TryGetValue(p.Id, out var b)
        && b.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)
        && (b.Started is null || p.Started is null || b.Started == p.Started);

    /// <summary>Windows reuses process numbers: a "parent" that started after its child isn't its parent.</summary>
    private static bool IsChild(ProcessEntry child, ProcessEntry parent) =>
        child.Started is not { } c || parent.Started is not { } p || c >= p;

    private static Dictionary<int, ProcessEntry> Index(IEnumerable<ProcessEntry> list)
    {
        var d = new Dictionary<int, ProcessEntry>();
        foreach (var p in list) d[p.Id] = p;
        return d;
    }
}
