using GameAtlas.Core.Updates;

namespace GameAtlas.App.Services;

/// <summary>
/// The Windows Update Agent through its COM automation API (Microsoft.Update.Session). Searching needs no
/// admin rights; installing does, so Game Atlas hands installs to Windows Settings (see README, "Updates").
/// </summary>
public sealed class WindowsUpdateAgent : IWindowsUpdateAgent
{
    private static Type? SessionType => Type.GetTypeFromProgID("Microsoft.Update.Session");

    /// <summary>The agent is a late-bound COM object; a Native AOT build (#316) has no late binding, so it's off there.</summary>
    public bool IsAvailable => System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported && SessionType is not null;

    public bool RebootRequired
    {
        get
        {
            try
            {
                dynamic info = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.SystemInfo")!)!;
                return (bool)info.RebootRequired;
            }
            catch (Exception) { return false; }
        }
    }

    public Task<IReadOnlyList<RawUpdate>> SearchAsync(UpdateKind kind, CancellationToken ct = default) => Task.Run(() =>
    {
        ct.ThrowIfCancellationRequested();
        dynamic session = Activator.CreateInstance(SessionType ?? throw new InvalidOperationException("Windows Update isn't available."))!;
        session.ClientApplicationID = "Game Atlas";
        dynamic searcher = session.CreateUpdateSearcher();
        var type = kind == UpdateKind.Driver ? "Driver" : "Software";
        dynamic result = searcher.Search($"IsInstalled=0 and IsHidden=0 and Type='{type}'");
        var list = new List<RawUpdate>();
        int count = result.Updates.Count;
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            dynamic u = result.Updates[i];
            list.Add(new RawUpdate
            {
                Title = (string)u.Title,
                KbArticleIds = Strings(() => u.KBArticleIDs),
                MaxDownloadSize = Try(() => (decimal)u.MaxDownloadSize, 0m),
                Type = Try(() => (int)u.Type, kind == UpdateKind.Driver ? 2 : 1),
                Categories = Names(() => u.Categories),
                RebootBehavior = Try(() => (int)u.InstallationBehavior.RebootBehavior, 0),
                BrowseOnly = Try(() => (bool)u.BrowseOnly, false),
                DriverClass = kind == UpdateKind.Driver ? Try<string?>(() => (string)u.DriverClass, null) : null,
                DriverProvider = kind == UpdateKind.Driver ? Try<string?>(() => (string)u.DriverProvider, null) : null,
                DriverVerDate = kind == UpdateKind.Driver ? Try<DateTime?>(() => (DateTime)u.DriverVerDate, null) : null,
                UpdateId = Try<string?>(() => (string)u.Identity.UpdateID, null),
            });
        }
        return (IReadOnlyList<RawUpdate>)list;
    }, ct);

    private static T Try<T>(Func<T> read, T fallback)
    {
        try { return read(); } catch (Exception) { return fallback; }
    }

    private static IReadOnlyList<string> Strings(Func<dynamic> collection) => Try<IReadOnlyList<string>>(() =>
    {
        dynamic c = collection();
        int n = c.Count;
        var list = new List<string>();
        for (var i = 0; i < n; i++) list.Add((string)c[i]);
        return list;
    }, []);

    private static IReadOnlyList<string> Names(Func<dynamic> collection) => Try<IReadOnlyList<string>>(() =>
    {
        dynamic c = collection();
        int n = c.Count;
        var list = new List<string>();
        for (var i = 0; i < n; i++) list.Add((string)c[i].Name);
        return list;
    }, []);
}
