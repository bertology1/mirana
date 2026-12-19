using GameAtlas.Core.Updates;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>In-app updates for test builds, read from GitHub releases.</summary>
public class TestBuildsTests
{
    private const string Json = """
    [
      { "tag_name": "test-0.27.752.0", "draft": false, "prerelease": true, "assets": [
          { "name": "GameAtlas.App_0.27.752.0_x64.msix", "browser_download_url": "https://github.com/bertology1/mirana/releases/download/test-0.27.752.0/GameAtlas.App_0.27.752.0_x64.msix", "size": 73400320 },
          { "name": "WHATS-NEW.md", "browser_download_url": "https://github.com/bertology1/mirana/releases/download/test-0.27.752.0/WHATS-NEW.md", "size": 2048 } ] },
      { "tag_name": "test-0.27.760.0", "draft": true, "prerelease": true, "assets": [
          { "name": "GameAtlas.App_0.27.760.0_x64.msix", "browser_download_url": "https://example.com/a.msix", "size": 1 } ] },
      { "tag_name": "test-0.27.755.0", "draft": false, "prerelease": true, "assets": [] },
      { "tag_name": "test-0.27.749.0", "draft": false, "prerelease": true, "assets": [
          { "name": "GameAtlas.App_0.27.749.0_x64.msix", "browser_download_url": "https://github.com/x.msix", "size": 1 } ] },
      { "tag_name": "v1.0", "draft": false, "prerelease": false, "assets": [] }
    ]
    """;

    [Fact]
    public void PicksTheNewestPublishedBuildWithAPackage()
    {
        var releases = TestBuilds.Parse(Json);
        Assert.Equal(5, releases.Count);
        var build = TestBuilds.Newest(releases, new Version(0, 27, 746, 0));
        Assert.NotNull(build);
        Assert.Equal(new Version(0, 27, 752, 0), build!.Version); // the draft and the release without a package are skipped
        Assert.EndsWith("_x64.msix", build.Package.AbsoluteUri);
        Assert.Equal(73400320, build.Size);
        Assert.EndsWith("WHATS-NEW.md", build.Notes!.AbsoluteUri);
    }

    [Fact]
    public void NothingWhenUpToDateOrNoPackageForTheArchitecture()
    {
        var releases = TestBuilds.Parse(Json);
        Assert.Null(TestBuilds.Newest(releases, new Version(0, 27, 752, 0)));
        Assert.Null(TestBuilds.Newest(releases, new Version(0, 27, 746, 0), "arm64"));
        Assert.Equal((TestUpdateState.UpToDate, null), TestBuilds.Check(releases, new Version(0, 27, 752, 0)));
    }

    [Fact]
    public void TheAotTrialIsNotOfferedTheNormalBuild()
    {
        var (state, build) = TestBuilds.Check(TestBuilds.Parse(Json), new Version(0, 27, 746, 1));
        Assert.Equal(TestUpdateState.AotTrial, state);
        Assert.Null(build);
    }

    [Fact]
    public void OnlyTestTagsAndHttpsPackagesCount()
    {
        Assert.Equal(new Version(0, 27, 750, 0), TestBuilds.VersionOf("test-0.27.750.0"));
        Assert.Null(TestBuilds.VersionOf("v0.27.750.0"));
        Assert.Null(TestBuilds.VersionOf("test-latest"));
        var http = TestBuilds.Parse("""[{ "tag_name": "test-0.28.1.0", "assets": [{ "name": "GameAtlas.App_0.28.1.0_x64.msix", "browser_download_url": "http://example.com/a.msix", "size": 1 }] }]""");
        Assert.Null(TestBuilds.Newest(http, new Version(0, 27, 0, 0)));
        Assert.Empty(TestBuilds.Parse("{\"message\":\"API rate limit exceeded\"}"));
        Assert.Empty(TestBuilds.Parse("not json"));
    }

    [Fact]
    public void RowsSayWhatHappens()
    {
        var installed = new Version(0, 27, 746, 0);
        var build = TestBuilds.Newest(TestBuilds.Parse(Json), installed)!;
        var at = new DateTimeOffset(2026, 12, 19, 15, 10, 0, TimeSpan.Zero);
        var available = TestBuilds.Row(TestUpdateState.Available, build, installed, null, false, false, null, at);
        Assert.Equal(("Update to Game Atlas 0.27.752", "70 MB · Game Atlas restarts when it's done", "Update", SelfUpdateTone.Waiting),
            (available.Title, available.Detail, available.Value, available.Tone));
        var downloading = TestBuilds.Row(TestUpdateState.Available, build, installed, 0.43, false, false, null);
        Assert.Equal("Downloading Game Atlas 0.27.752", downloading.Title);
        Assert.Equal("30 of 70 MB · B leaves this page; it keeps going", downloading.Detail);
        Assert.Equal("43%", downloading.Value);
        Assert.Equal(0.43, downloading.Progress);
        var ready = TestBuilds.Row(TestUpdateState.Available, build, installed, null, true, false, null);
        Assert.Equal(("Restart to finish updating", "Restart now"), (ready.Title, ready.Value));
        Assert.Contains("0.27.752", ready.Detail);
        var failed = TestBuilds.Row(TestUpdateState.Available, build, installed, null, false, false, "Reason.");
        Assert.Equal(("Couldn't install the update", "Reason.", "Try again", SelfUpdateTone.Failed), (failed.Title, failed.Detail, failed.Value, failed.Tone));
        var upToDate = TestBuilds.Row(TestUpdateState.UpToDate, null, installed, null, false, false, null, at);
        Assert.Equal("Game Atlas 0.27.746", upToDate.Title);
        Assert.StartsWith("Up to date · checked ", upToDate.Detail);
        Assert.Equal(SelfUpdateTone.Ok, upToDate.Tone);
    }

    [Fact]
    public void InstallErrorsExplainTheCertificate()
    {
        Assert.StartsWith("The update's certificate isn't trusted", TestBuilds.InstallError(unchecked((int)0x800B0109), null));
        // #326: Windows reports the certificate inside "package could not be opened".
        Assert.StartsWith("The update's certificate isn't trusted", TestBuilds.InstallError(unchecked((int)0x80073CF0),
            "Package could not be opened. error 0x800B0109: The root certificate of the signature in the app package or bundle must be trusted."));
        Assert.Equal("Windows couldn't install it (0x80073CF0). Package could not be opened.",
            TestBuilds.InstallError(unchecked((int)0x80073CF0), "Package could not be opened."));
        Assert.Equal("Windows couldn't install it (0x80070005). Access is denied.", TestBuilds.InstallError(unchecked((int)0x80070005), "Access is denied."));
    }
}
