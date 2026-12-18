using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAtlas.Core.Updates;

/// <summary>A GitHub release as the releases API returns it (only the parts test updates read).</summary>
public sealed record GitHubRelease
{
    public string TagName { get; init; } = "";
    public string? Name { get; init; }
    public bool Draft { get; init; }
    public bool Prerelease { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public List<GitHubAsset> Assets { get; init; } = [];
}

public sealed record GitHubAsset
{
    public string Name { get; init; } = "";
    public string BrowserDownloadUrl { get; init; } = "";
    public long Size { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(List<GitHubRelease>))]
internal sealed partial class GitHubJson : JsonSerializerContext;

/// <summary>A newer test build than the one installed, ready to download.</summary>
public sealed record TestBuild(Version Version, string Tag, Uri Package, long Size, Uri? Notes);

public enum TestUpdateState
{
    /// <summary>Not checked yet, or a Store install (the Microsoft Store updates those).</summary>
    NotChecked,
    Checking,
    UpToDate,
    Available,
    /// <summary>The Native AOT trial (.1): it's installed by hand, so it isn't offered the normal build.</summary>
    AotTrial,
    Failed,
}

/// <summary>
/// In-app updates for test builds: CI publishes every test build as a GitHub pre-release tagged
/// <c>test-0.27.750.0</c>, with the x64 package and WHATS-NEW.md. The repo is public, so reading the releases and
/// downloading the package needs no sign-in and no token. Store installs never use this: the Microsoft Store updates them.
/// </summary>
public static class TestBuilds
{
    public const string TagPrefix = "test-";
    public const string ReleasesUrl = "https://api.github.com/repos/bertology1/mirana/releases?per_page=30";
    public const string ReleasesPage = "https://github.com/bertology1/mirana/releases";

    /// <summary>The releases in the API's answer; empty when it isn't a list of releases.</summary>
    public static IReadOnlyList<GitHubRelease> Parse(string json)
    {
        try { return JsonSerializer.Deserialize(json, GitHubJson.Default.ListGitHubRelease) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>"test-0.27.750.0" → 0.27.750.0; null for any other tag.</summary>
    public static Version? VersionOf(string tag) =>
        tag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase)
        && Version.TryParse(tag[TagPrefix.Length..], out var v) && v.Revision >= 0 ? v : null;

    /// <summary>
    /// The newest published test build newer than <paramref name="installed"/>, with a package for
    /// <paramref name="architecture"/> (x64 or arm64); null when there is none.
    /// </summary>
    public static TestBuild? Newest(IEnumerable<GitHubRelease> releases, Version installed, string architecture = "x64")
    {
        TestBuild? best = null;
        foreach (var r in releases)
        {
            if (r.Draft || VersionOf(r.TagName) is not { } v || v.Revision != 0 || v <= installed) continue;
            if (best is not null && v <= best.Version) continue;
            var package = r.Assets.FirstOrDefault(a => a.Name.EndsWith(".msix", StringComparison.OrdinalIgnoreCase)
                && a.Name.Contains($"_{architecture}", StringComparison.OrdinalIgnoreCase));
            if (package is null || !Uri.TryCreate(package.BrowserDownloadUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps) continue;
            var notes = r.Assets.FirstOrDefault(a => a.Name.Equals("WHATS-NEW.md", StringComparison.OrdinalIgnoreCase));
            best = new TestBuild(v, r.TagName, url, package.Size,
                notes is not null && Uri.TryCreate(notes.BrowserDownloadUrl, UriKind.Absolute, out var n) ? n : null);
        }
        return best;
    }

    /// <summary>What the check found for <paramref name="installed"/>: the AOT trial (.1) is never offered an update.</summary>
    public static (TestUpdateState State, TestBuild? Build) Check(IEnumerable<GitHubRelease> releases, Version installed, string architecture = "x64")
    {
        if (installed.Revision > 0) return (TestUpdateState.AotTrial, null);
        return Newest(releases, installed, architecture) is { } b ? (TestUpdateState.Available, b) : (TestUpdateState.UpToDate, null);
    }

    /// <summary>"0.27.750" (the fourth part is always 0 for a test build).</summary>
    public static string Label(Version v) => $"{v.Major}.{v.Minor}.{v.Build}";

    /// <summary>The Updates row for a test build: its title and detail line.</summary>
    public static (string Title, string Detail) Row(TestUpdateState state, TestBuild? build, Version installed, double? downloaded, bool installing, string? error)
    {
        var mine = $"Game Atlas {Label(installed)} · test build";
        if (installing) return ($"Installing test build {Label(build!.Version)}…", "Game Atlas closes, installs it and opens again.");
        if (downloaded is { } d && build is not null) return ($"Downloading test build {Label(build.Version)}… {d:P0}", "Keep Game Atlas open until it's done.");
        if (error is not null) return (mine, error);
        return state switch
        {
            TestUpdateState.Available when build is not null =>
                ($"Install test build {Label(build.Version)}", $"A newer test build is ready ({SizeText(build.Size)}). Game Atlas closes, installs it and opens again."),
            TestUpdateState.Checking => (mine, "Checking for a newer test build…"),
            TestUpdateState.UpToDate => (mine, "Up to date: this is the newest test build."),
            TestUpdateState.AotTrial => (mine, "Native AOT trial: install new trial builds by hand. The normal test build updates here."),
            TestUpdateState.Failed => (mine, "Couldn't reach GitHub to check for a newer test build. X checks again."),
            _ => (mine, "Not checked yet. X checks for a newer test build."),
        };
    }

    public static string SizeText(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    /// <summary>
    /// Why Windows didn't install the package, from the error code of the deployment: an untrusted signature means the
    /// build was signed with another certificate, which only the install script can trust (it needs admin).
    /// </summary>
    public static string InstallError(int hresult, string? message) => unchecked((uint)hresult) switch
    {
        0x800B0109 or 0x800B010A or 0x800B0100 => "This build is signed differently. Install it once with Install-GameAtlas.ps1; after that, test builds update here.",
        0x80073CFB => "This build is already installed.",
        0x80073D02 => "Close Game Atlas's Game Bar widget, then try again.",
        0x80073CF9 or 0x80073D05 or 0x80073CF6 => "Windows couldn't install it. Restart the device and try again.",
        _ => $"Windows couldn't install it (0x{unchecked((uint)hresult):X8}). {message}".Trim(),
    };
}
