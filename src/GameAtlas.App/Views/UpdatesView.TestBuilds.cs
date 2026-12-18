using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Updates;
using Windows.System;

namespace GameAtlas.App.Views;

/// <summary>
/// Test builds update here from GitHub (the repo's test-* pre-releases): A downloads the newer build, Windows closes
/// Game Atlas, installs it and opens it again. Only in sideloaded test packages; the Store package has none of it.
/// </summary>
public sealed partial class UpdatesView
{
#if TEST_UPDATES
    private TestUpdateState _testState = TestUpdateState.NotChecked;
    private TestBuild? _testBuild;
    private double? _testDownload;
    private bool _testInstalling;
    private string? _testError;

    private bool TestNeedsAttention => _testState == TestUpdateState.Available;

    /// <summary>At start (test builds only): a quiet check, so a newer build shows a toast and the Updates dot.</summary>
    public async Task CheckTestBuildAsync()
    {
        if (!TestUpdater.Enabled || _testDownload is not null || _testInstalling) return;
        var was = NeedsAttention;
        await CheckTestBuildCoreAsync();
        Rebuild();
        if (NeedsAttention != was) AttentionChanged?.Invoke(NeedsAttention);
    }

    private async Task CheckTestBuildCoreAsync()
    {
        if (!TestUpdater.Enabled || _testDownload is not null || _testInstalling) return;
        _testState = TestUpdateState.Checking;
        _testError = null;
        var (state, build) = await TestUpdater.CheckAsync();
        _testState = state;
        _testBuild = build;
    }

    private IEnumerable<OptionRow> TestBuildRows(string version)
    {
        if (!TestUpdater.Enabled)
        {
            yield return new OptionRow("ga", version) { Section = "Game Atlas", Detail = "Development run: no updates." };
            yield break;
        }
        var busy = _testDownload is not null || _testInstalling;
        var (title, detail) = TestBuilds.Row(_testState, _testBuild, SystemIntegration.FullVersion, _testDownload, _testInstalling, _testError);
        var canInstall = _testState == TestUpdateState.Available && _testBuild is not null && !busy;
        yield return new OptionRow("ga", title)
        {
            Section = "Game Atlas",
            Detail = detail,
            Value = canInstall ? "Update" : null,
            Activate = canInstall ? InstallTestBuild : busy || _checking ? null : () => _ = CheckAsync(),
            Help = canInstall ? "Downloads the new test build from GitHub, then Windows installs it. Your settings and library stay."
                : "Test builds update here. Store installs update through the Microsoft Store.",
        };
        if (_testBuild is { } b && _testState == TestUpdateState.Available)
        {
            yield return new OptionRow("gaNotes", $"What's in test build {TestBuilds.Label(b.Version)}")
            {
                Section = "Game Atlas",
                Detail = "Opens the build's page on GitHub, with its test steps.",
                Value = "Open",
                Activate = () => _ = Launcher.LaunchUriAsync(new Uri($"{TestBuilds.ReleasesPage}/tag/{b.Tag}")),
            };
        }
    }

    private async void InstallTestBuild()
    {
        if (_testBuild is not { } build || _testDownload is not null || _testInstalling) return;
        var (onBattery, percent) = PowerInfo.Battery();
        var (allowed, message) = UpdatePolicy.CanInstall(onBattery, percent, build.Size);
        if (!allowed) { Toast?.Invoke(message!); return; }
        _testError = null;
        _testDownload = 0;
        Rebuild();
        string file;
        try
        {
            file = await Task.Run(() => TestUpdater.DownloadAsync(build, p => DispatcherQueue.TryEnqueue(() =>
            {
                if (_testDownload is null) return;
                _testDownload = p;
                Rebuild();
            })));
        }
        catch (Exception ex)
        {
            CrashLog.Write("Test update download", ex);
            _testDownload = null;
            _testError = "The download didn't finish. Check the connection, then press A to try again.";
            _testState = TestUpdateState.Available;
            Rebuild();
            return;
        }
        _testDownload = null;
        _testInstalling = true;
        Rebuild();
        // On success Windows closes Game Atlas here and opens the new build; anything after this means it didn't install.
        var outcome = await Task.Run(() => TestUpdater.InstallAsync(file));
        _testInstalling = false;
        _testError = outcome;
        Rebuild();
        Toast?.Invoke(outcome);
    }
#else
    private bool TestNeedsAttention => false;

    public Task CheckTestBuildAsync() => Task.CompletedTask;

    private Task CheckTestBuildCoreAsync() => Task.CompletedTask;

    private IEnumerable<OptionRow> TestBuildRows(string version)
    {
        yield return new OptionRow("ga", version) { Section = "Game Atlas", Detail = "Store installs update through the Microsoft Store." };
    }
#endif
}
