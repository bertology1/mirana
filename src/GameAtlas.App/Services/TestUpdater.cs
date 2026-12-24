#if TEST_UPDATES
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using GameAtlas.Core.Updates;
using Windows.Management.Deployment;
using Windows.Storage;

namespace GameAtlas.App.Services;

/// <summary>
/// Test builds update themselves from the repo's GitHub releases. The repo is public, so nothing here signs in or
/// carries a token. Compiled only into sideloaded test packages (TEST_UPDATES): the Store package never has it.
/// </summary>
public static class TestUpdater
{
    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("GameAtlas-test-updates", "1.0"));
        return http;
    }

    /// <summary>Only a sideloaded test package updates this way (not a Store install, not a development run).</summary>
    public static bool Enabled => SystemIntegration.BuildKind == GameAtlas.Core.Navigation.BuildKind.Test;

    private static string Arch => RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";

    public static async Task<(TestUpdateState State, TestBuild? Build)> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, TestBuilds.ReleasesUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var response = await Http.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                CrashLog.Note("Test updates", $"Check: GitHub answered {(int)response.StatusCode}");
                return (TestUpdateState.Failed, null);
            }
            var result = TestBuilds.Check(TestBuilds.Parse(await response.Content.ReadAsStringAsync(cts.Token)), SystemIntegration.FullVersion, Arch);
            CrashLog.Note("Test updates", $"Check: {result.State}{(result.Build is { } b ? $" {b.Version}" : "")}");
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            CrashLog.Note("Test updates", $"Check failed: {ex.GetType().Name}");
            return (TestUpdateState.Failed, null);
        }
    }

    /// <summary>Downloads the package to the app's temporary folder; <paramref name="progress"/> gets 0…1.</summary>
    public static async Task<string> DownloadAsync(TestBuild build, Action<double> progress, CancellationToken ct = default)
    {
        var folder = Path.Combine(ApplicationData.Current.TemporaryFolder.Path, "test-update");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); // never keep an older download around
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"GameAtlas-{build.Version}.msix");
        using var response = await Http.GetAsync(build.Package, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? build.Size;
        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = File.Create(file))
        {
            var buffer = new byte[1 << 16];
            long done = 0;
            var last = -1;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                var percent = total > 0 ? (int)(done * 100 / total) : 0;
                if (percent != last) { last = percent; progress(Math.Min(1, percent / 100.0)); }
            }
        }
        if (build.Size > 0 && new FileInfo(file).Length != build.Size)
            throw new IOException("The download was incomplete. Try again.");
        CrashLog.Note("Test updates", $"Downloaded {build.Version} ({new FileInfo(file).Length} bytes)");
        return file;
    }

    /// <summary>
    /// Asks Windows to install the package as an update. Windows closes Game Atlas (and its widget and broker) to
    /// install it, then opens it again because it's registered for restart. Returns only when the install didn't
    /// happen; the text says why.
    /// </summary>
    public static async Task<string> InstallAsync(string file)
    {
        CrashLog.Note("Test updates", $"Install: {Path.GetFileName(file)}");
        _ = RegisterApplicationRestart(IntPtr.Zero, 0);
        try
        {
            var result = await new PackageManager().AddPackageAsync(new Uri(file), null, DeploymentOptions.ForceApplicationShutdown);
            if (result.ExtendedErrorCode is { HResult: not 0 } error)
            {
                if (error.HResult == AccessDenied && OpenInstaller(file)) return InstallerOpen;
                CrashLog.Note("Test updates", $"Install failed: 0x{unchecked((uint)error.HResult):X8} {result.ErrorText}");
                return TestBuilds.InstallError(error.HResult, result.ErrorText);
            }
            return "Installed. Close Game Atlas and open it again to use the new build.";
        }
        catch (Exception ex)
        {
            CrashLog.Write("Test update install", ex);
            if (ex.HResult == AccessDenied && OpenInstaller(file)) return InstallerOpen;
            return TestBuilds.InstallError(ex.HResult, ex.Message);
        }
        finally
        {
            _ = UnregisterApplicationRestart(); // still running: the update didn't take, so a later crash doesn't reopen it
        }
    }

    private const int AccessDenied = unchecked((int)0x80070005);
    private const string InstallerOpen = "Windows' installer is open: choose Update there. Game Atlas closes while it installs.";

    /// <summary>
    /// #377: without the packageManagement capability Windows may refuse an install the app asks for itself. Its own
    /// installer then opens the package, and the player confirms there.
    /// </summary>
    private static bool OpenInstaller(string file)
    {
        try
        {
            CrashLog.Note("Test updates", "Windows didn't allow the install from here: opening its installer");
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) { CrashLog.Write("Test update installer", ex); return false; }
    }

    [DllImport("kernel32.dll")] private static extern int RegisterApplicationRestart(IntPtr commandLine, int flags);
    [DllImport("kernel32.dll")] private static extern int UnregisterApplicationRestart();
}
#endif
