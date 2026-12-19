using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Activity;
using GameAtlas.Core.Updates;
using Windows.System;

namespace GameAtlas.App.Views;

/// <summary>
/// Test builds update here from GitHub (the repo's test-* pre-releases): A downloads the newer build, then A on
/// Restart now has Windows close Game Atlas, install it and open it again (#324). Only in sideloaded test packages; the Store package has none of it.
/// </summary>
public sealed partial class UpdatesView
{
#if TEST_UPDATES
    private TestUpdateState _testState = TestUpdateState.NotChecked;
    private TestBuild? _testBuild;
    private double? _testDownload;
    /// <summary>#324: the downloaded package, waiting for Restart now.</summary>
    private string? _testReady;
    private bool _testInstalling;
    private string? _testError;

    private bool TestNeedsAttention => _testState == TestUpdateState.Available || _testReady is not null;

    /// <summary>At start (test builds only): a quiet check, so a newer build shows a toast and the Updates dot.</summary>
    public async Task CheckTestBuildAsync()
    {
        if (!TestUpdater.Enabled || TestBusy) return;
        var was = NeedsAttention;
        await CheckTestBuildCoreAsync();
        Rebuild();
        if (NeedsAttention != was) AttentionChanged?.Invoke(NeedsAttention);
    }

    /// <summary>Downloading, downloaded or installing: a check now would only lose the build being installed.</summary>
    private bool TestBusy => _testDownload is not null || _testInstalling || _testReady is not null;

    private async Task CheckTestBuildCoreAsync()
    {
        if (!TestUpdater.Enabled || TestBusy) return;
        _testState = TestUpdateState.Checking;
        _testError = null;
        var (state, build) = await TestUpdater.CheckAsync();
        _testState = state;
        _testBuild = build;
    }

    /// <summary>
    /// #324: the one Game Atlas row: up to date ✓, Update (A downloads), Downloading with its percent and bar,
    /// Restart now (A installs; Windows closes Game Atlas and opens the new build), or Couldn't install (A tries again).
    /// </summary>
    private IEnumerable<OptionRow> TestBuildRows(string version)
    {
        if (!TestUpdater.Enabled)
        {
            yield return new OptionRow("ga", version) { Section = "Game Atlas", Detail = "Development run: no updates.", Glyph = "\uE946" };
            yield break;
        }
        var row = TestBuilds.Row(_testState, _testBuild, SystemIntegration.FullVersion, _testDownload, _testReady is not null,
            _testInstalling, _testError, _checkedAt);
        Action? activate = null;
        string? hint = null;
        if (_testError is not null && _testBuild is not null) (activate, hint) = (_testReady is not null ? RestartForTestBuild : DownloadTestBuild, "Try again");
        else if (_testReady is not null && !_testInstalling) (activate, hint) = (RestartForTestBuild, "Restart now");
        else if (_testState == TestUpdateState.Available && _testBuild is not null && _testDownload is null && !_testInstalling) (activate, hint) = (DownloadTestBuild, "Update");
        else if (!TestBusy && !_checking) (activate, hint) = (() => _ = CheckAsync(), "Check again");
        yield return new OptionRow("ga", row.Title)
        {
            Section = "Game Atlas",
            Detail = row.Detail,
            Value = row.Value,
            Glyph = row.Tone switch { SelfUpdateTone.Ok => "\uE73E", SelfUpdateTone.Failed => "\uE7BA", _ => "\uE72C" },
            GlyphColor = row.Tone switch
            {
                SelfUpdateTone.Ok => Windows.UI.Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
                SelfUpdateTone.Failed => Windows.UI.Color.FromArgb(255, 0xE8, 0xB9, 0x31),
                SelfUpdateTone.Waiting => Windows.UI.Color.FromArgb(255, 0xF5, 0xC5, 0x18),
                _ => null,
            },
            Fraction = row.Progress,
            Busy = _testInstalling || _testState == TestUpdateState.Checking,
            Activate = activate,
            ActivateHint = hint,
        };
        if (_testBuild is { } b && (_testState == TestUpdateState.Available || _testReady is not null))
        {
            yield return new OptionRow("gaNotes", $"What's new in {TestBuilds.Label(b.Version)}")
            {
                Section = "Game Atlas",
                Detail = "Its test steps, on GitHub",
                Opens = true,
                Activate = () => _ = Launcher.LaunchUriAsync(new Uri($"{TestBuilds.ReleasesPage}/tag/{b.Tag}")),
            };
        }
        else yield return NotesRow();
    }

    /// <summary>A on Update: downloads the package. B leaves the page and the download carries on (bottom bar too).</summary>
    private async void DownloadTestBuild()
    {
        if (_testBuild is not { } build || _testDownload is not null || _testInstalling) return;
        var (onBattery, percent) = PowerInfo.Battery();
        var (allowed, message) = UpdatePolicy.CanInstall(onBattery, percent, build.Size);
        if (!allowed) { Toast?.Invoke(message!); return; }
        _testError = null;
        _testReady = null;
        _testDownload = 0;
        Rebuild();
        try
        {
            var file = await Task.Run(() => TestUpdater.DownloadAsync(build, p => DispatcherQueue.TryEnqueue(() =>
            {
                if (_testDownload is null) return;
                _testDownload = p;
                Rebuild();
            })));
            _testReady = file;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Test update download", ex);
            _testError = "The download didn't finish. Check the connection and try again.";
        }
        finally
        {
            _testDownload = null;
            Rebuild();
            AttentionChanged?.Invoke(NeedsAttention);
        }
    }

    /// <summary>A on Restart now: Windows closes Game Atlas, installs the package and opens it again.</summary>
    private async void RestartForTestBuild()
    {
        if (_testReady is not { } file || _testInstalling) return;
        if (!File.Exists(file)) { _testReady = null; DownloadTestBuild(); return; }
        _testError = null;
        _testInstalling = true;
        Rebuild();
        // On success Windows closes Game Atlas here and opens the new build; anything after this means it didn't install.
        var outcome = await Task.Run(() => TestUpdater.InstallAsync(file));
        _testInstalling = false;
        _testError = outcome;
        Rebuild();
    }

    /// <summary>#324: the download in the bottom bar's activity area while it runs.</summary>
    public ActivityItem? TestActivity => _testDownload is { } d && _testBuild is { } b
        ? new ActivityItem("ga-update", ActivityKind.Update, $"Downloading Game Atlas {TestBuilds.Label(b.Version)}",
            $"{(int)Math.Round(d * 100)}%", d, Glyph: "\uE72C")
        : null;
#else
    private bool TestNeedsAttention => false;

    public Task CheckTestBuildAsync() => Task.CompletedTask;

    private Task CheckTestBuildCoreAsync() => Task.CompletedTask;

    public ActivityItem? TestActivity => null;

    private IEnumerable<OptionRow> TestBuildRows(string version)
    {
        yield return new OptionRow("ga", version) { Section = "Game Atlas", Detail = "Updates come from the Microsoft Store", Glyph = "\uE946" };
        yield return NotesRow();
    }
#endif
}
