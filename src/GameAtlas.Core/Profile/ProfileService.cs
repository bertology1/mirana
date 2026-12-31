using System.Text.Json.Serialization;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Profile;

[JsonConverter(typeof(JsonStringEnumConverter<ProfileSource>))]
/// <summary>#467: Gog and Epic only so older settings still load; they give the default picture.</summary>
public enum ProfileSource { Windows, Steam, Custom, Xbox, Gog, Epic }

public sealed record ProfileSettings
{
    /// <summary>Null: the default order (#474: Steam → Windows → the standard blank user image).</summary>
    public ProfileSource? Source { get; set; }
    public string? CustomImage { get; set; }
    /// <summary>No longer used: the top bar shows the picture only (#84). Kept so older settings files still load.</summary>
    public bool ShowName { get; set; } = true;
}

/// <summary>One place a profile picture can come from, shown in Settings › Profile.</summary>
public sealed record ProfileCandidate(ProfileSource Source, string Label, bool Available, string? Reason, string? Image, string? DisplayName);

/// <summary>The picture and name shown in the home top bar.</summary>
public sealed record ProfileInfo(ProfileSource? Source, string? ImagePath, string DisplayName)
{
    public string Initials => string.Concat(DisplayName.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries).Take(2)
        .Select(w => char.ToUpperInvariant(w[0])));
}

/// <summary>
/// Finds profile pictures for each source and copies the chosen one to profile.png in Game Atlas's
/// data folder, so it shows offline and is only refreshed on sync.
/// </summary>
public sealed class ProfileService(IRegistry registry, HttpClient http, string dataFolder, string? windowsSid, string windowsUserName,
    string? steamRootOverride = null)
{
    public const string AccountPictureKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users";

    public string CachedImage => Path.Combine(dataFolder, "profile.png");
    private string CachedInfo => Path.Combine(dataFolder, "profile.txt");

    /// <summary>The Windows account picture: the registry lists the files Windows made for each size.</summary>
    public string? WindowsPicture()
    {
        if (string.IsNullOrEmpty(windowsSid)) return null;
        foreach (var size in new[] { "Image448", "Image240", "Image1080", "Image208", "Image192", "Image96" })
        {
            var path = registry.GetValue(RegistryRoot.LocalMachine, $@"{AccountPictureKey}\{windowsSid}", size);
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
        }
        return null;
    }

    public (SteamUser? User, string? Root) Steam()
    {
        var root = new SteamScanner(registry, steamRootOverride).FindSteamRoot();
        return root is null ? (null, null) : (SteamAccount.CurrentUser(root), root);
    }

    public IReadOnlyList<ProfileCandidate> Candidates(ProfileSettings settings)
    {
        var list = new List<ProfileCandidate>();
        var windows = WindowsPicture();
        list.Add(new ProfileCandidate(ProfileSource.Windows, "Windows account", windows is not null,
            windows is null ? "Your Windows account has no picture." : null, windows, windowsUserName));

        var (user, root) = Steam();
        var steamImage = user is not null && root is not null ? SteamAccount.AvatarPath(root, user) : null;
        list.Add(new ProfileCandidate(ProfileSource.Steam, "Steam", user is not null,
            root is null ? "Steam isn't installed." : user is null ? "Steam not signed in." : null,
            steamImage ?? (user is null ? null : SteamAccount.ProfileXmlUrl(user)), user?.PersonaName));

        var custom = settings.CustomImage is { } c && File.Exists(c) ? c : null;
        list.Add(new ProfileCandidate(ProfileSource.Custom, "Custom picture", true,
            custom is null ? "Choose an image file." : null, custom, windowsUserName));

        list.Add(new ProfileCandidate(ProfileSource.Xbox, "Xbox", false, "Needs Xbox sign-in. Coming in a later update.", null, null));
        return list;
    }

    /// <summary>The cached profile, without touching the network or other apps' files.</summary>
    public ProfileInfo Cached()
    {
        string name = windowsUserName;
        ProfileSource? source = null;
        try
        {
            if (File.Exists(CachedInfo))
            {
                var lines = File.ReadAllLines(CachedInfo);
                if (lines.Length > 0 && Enum.TryParse<ProfileSource>(lines[0], out var s)) source = s;
                if (lines.Length > 1 && lines[1].Length > 0) name = lines[1];
            }
        }
        catch (IOException) { }
        return new ProfileInfo(source, File.Exists(CachedImage) ? CachedImage : null, name);
    }

    /// <summary>Resolves the chosen (or default) source and refreshes profile.png. Fails quietly and keeps the cache.</summary>
    public async Task<ProfileInfo> RefreshAsync(ProfileSettings settings, CancellationToken ct = default)
    {
        var candidates = Candidates(settings);
        IEnumerable<ProfileCandidate> order = settings.Source is { } chosen and not (ProfileSource.Gog or ProfileSource.Epic)
            ? candidates.Where(c => c.Source == chosen)
            : candidates.Where(c => c.Source is ProfileSource.Steam or ProfileSource.Windows).OrderBy(c => c.Source == ProfileSource.Steam ? 0 : 1);
        var steamId = Steam().User?.SteamId64;
        foreach (var c in order.Where(c => c.Available && c.Image is not null))
        {
            var ok = await CopyAsync(c, ct);
            if (!ok)
            {
                // #474: offline, or Steam has no copy here: the last picture of this Steam account, not another one.
                if (c.Source == ProfileSource.Steam && KeptSteam(steamId) is { } kept) return kept;
                continue;
            }
            var info = new ProfileInfo(c.Source, CachedImage, c.DisplayName ?? windowsUserName);
            await WriteInfoAsync(info, c.Source == ProfileSource.Steam ? steamId : null);
            return info;
        }
        // Nothing usable: initials. Keep an old picture only if it came from the same choice.
        var fallback = new ProfileInfo(null, null, settings.Source == ProfileSource.Steam
            ? candidates.First(c => c.Source == ProfileSource.Steam).DisplayName ?? windowsUserName : windowsUserName);
        try { if (File.Exists(CachedImage)) File.Delete(CachedImage); } catch (IOException) { }
        await WriteInfoAsync(fallback);
        return fallback;
    }

    /// <summary>The picture kept from Steam, unless it's known to be another account's.</summary>
    private ProfileInfo? KeptSteam(string? steamId)
    {
        var kept = Cached();
        if (kept is not { Source: ProfileSource.Steam, ImagePath: not null }) return null;
        try { return File.ReadAllLines(CachedInfo) is [_, _, { Length: > 0 } id, ..] && id != steamId ? null : kept; }
        catch (IOException) { return null; }
    }

    private async Task<bool> CopyAsync(ProfileCandidate c, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(dataFolder);
            var tmp = CachedImage + ".tmp";
            if (c.Image!.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var url = c.Image;
                if (url.Contains("steamcommunity.com/profiles/"))
                {
                    var xml = await http.GetStringAsync(url, ct);
                    url = SteamAccount.ParseAvatarFull(xml);
                    if (url is null) return false;
                }
                var bytes = await http.GetByteArrayAsync(url, ct);
                await File.WriteAllBytesAsync(tmp, bytes, ct);
            }
            else
            {
                File.Copy(c.Image, tmp, overwrite: true);
            }
            File.Move(tmp, CachedImage, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task WriteInfoAsync(ProfileInfo info, string? steamId = null)
    {
        try
        {
            Directory.CreateDirectory(dataFolder);
            await File.WriteAllLinesAsync(CachedInfo, [info.Source?.ToString() ?? "", info.DisplayName, steamId ?? ""]);
        }
        catch (IOException) { }
    }
}
