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

/// <summary>#324: how the Game Atlas row looks: green ✓, the update yellow ↻, in progress, or amber.</summary>
public enum SelfUpdateTone { Ok, Waiting, Busy, Failed }

/// <summary>#324: the Game Atlas row in Settings › Updates. <see cref="Value"/> is the A action's words or the percent.</summary>
public sealed record SelfUpdateRow(string Title, string Detail, string? Value, SelfUpdateTone Tone, double? Progress = null);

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

    /// <summary>
    /// #324: Settings › Updates › the Game Atlas row, one row that changes with the update: up to date, available,
    /// downloading (with its percent and bar), ready (Restart now) and failed (Try again). Never a pop-up.
    /// </summary>
    public static SelfUpdateRow Row(TestUpdateState state, TestBuild? build, Version installed, double? downloaded,
        bool ready, bool installing, string? error, DateTimeOffset? checkedAt = null)
    {
        var mine = $"Game Atlas {Label(installed)}";
        var at = checkedAt is { } c ? $" · checked {c:t}" : "";
        if (build is { } b)
        {
            var next = Label(b.Version);
            if (installing)
                return new(mine, $"Game Atlas closes and opens again on {next}", null, SelfUpdateTone.Busy);
            if (downloaded is { } d)
            {
                var size = b.Size > 0 ? $"{Megabytes((long)(b.Size * d))} of {SizeText(b.Size)}" : "Downloading";
                return new($"Downloading Game Atlas {next}", $"{size} · B leaves this page; it keeps going",
                    $"{(int)Math.Round(d * 100)}%", SelfUpdateTone.Busy, d);
            }
            if (error is not null) return new("Couldn't install the update", error, "Try again", SelfUpdateTone.Failed);
            if (ready)
                return new("Restart to finish updating", $"Game Atlas closes and opens again on {next} (about 10 s)", "Restart now", SelfUpdateTone.Waiting);
            if (state == TestUpdateState.Available)
                return new($"Update to Game Atlas {next}", $"{SizeText(b.Size)} · Game Atlas restarts when it's done", "Update", SelfUpdateTone.Waiting);
        }
        if (error is not null) return new("Couldn't install the update", error, "Try again", SelfUpdateTone.Failed);
        return state switch
        {
            TestUpdateState.Checking => new(mine, "Checking…", null, SelfUpdateTone.Busy),
            TestUpdateState.UpToDate => new(mine, "Up to date" + at, "✓", SelfUpdateTone.Ok),
            TestUpdateState.AotTrial => new(mine, "Native AOT trial: install new trial builds by hand", null, SelfUpdateTone.Ok),
            TestUpdateState.Failed => new(mine, "Couldn't reach GitHub · X checks again", null, SelfUpdateTone.Failed),
            _ => new(mine, "Not checked yet · X checks now", null, SelfUpdateTone.Ok),
        };
    }

    private static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024):0}";

    public static string SizeText(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    /// <summary>
    /// Why Windows didn't install the package, from the error code of the deployment: an untrusted signature means the
    /// build was signed with another certificate, which only the install script can trust (it needs admin). Windows
    /// often reports that as 0x80073CF0 ("package could not be opened") with the certificate code only in the message
    /// (#326), so the message is checked for it too.
    /// </summary>
    public static string InstallError(int hresult, string? message)
    {
        var code = unchecked((uint)hresult);
        if (code is 0x800B0109 or 0x800B010A or 0x800B0100 || Untrusted(message)) return Untrusted();
        return code switch
        {
            0x80073CFB => "This build is already installed.",
            0x80073D02 => "Close Game Atlas's Game Bar widget, then try again.",
            0x80073CF9 or 0x80073D05 or 0x80073CF6 => "Windows couldn't install it. Restart the device and try again.",
            _ => $"Windows couldn't install it (0x{code:X8}). {message}".Trim(),
        };
    }

    private static string Untrusted() =>
        "The update's certificate isn't trusted on this device. Run Install-GameAtlas.ps1 once; after that, updates install here.";

    private static bool Untrusted(string? message) =>
        message is not null && (message.Contains("800B0109", StringComparison.OrdinalIgnoreCase)
            || message.Contains("800B010A", StringComparison.OrdinalIgnoreCase)
            || message.Contains("800B0100", StringComparison.OrdinalIgnoreCase));
}
