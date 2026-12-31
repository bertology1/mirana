using GameAtlas.Core.Parsing;

namespace GameAtlas.Core.Stores;

/// <summary>A Steam account that has signed in on this PC (config\loginusers.vdf).</summary>
public sealed record SteamUser(string SteamId64, string AccountName, string PersonaName, bool MostRecent, long Timestamp)
{
    /// <summary>The 32-bit account id used for the userdata folder.</summary>
    public string AccountId => ulong.TryParse(SteamId64, out var id) && id > SteamAccount.IdBase ? (id - SteamAccount.IdBase).ToString() : "";
}

/// <summary>What Steam's file has of one app: minutes in all, minutes in the last two weeks as Steam last wrote them (0 when it doesn't), and when it was last played.</summary>
public sealed record LocalPlay(string AppId, int Minutes, int TwoWeeks, DateTimeOffset? LastPlayed);

/// <summary>Local Steam account data: who is signed in, their avatar and play time per game.</summary>
public static class SteamAccount
{
    public const ulong IdBase = 76561197960265728;

    public static IReadOnlyList<SteamUser> ParseLoginUsers(string vdf)
    {
        var users = VdfNode.Parse(vdf)["users"];
        if (users is null) return [];
        var list = new List<SteamUser>();
        foreach (var (id, node) in users.Children)
        {
            if (!id.All(char.IsDigit)) continue;
            _ = long.TryParse(node.GetString("Timestamp"), out var ts);
            list.Add(new SteamUser(id, node.GetString("AccountName") ?? "", node.GetString("PersonaName") ?? "",
                node.GetString("MostRecent") == "1", ts));
        }
        return list;
    }

    /// <summary>The account most recently signed in: MostRecent=1, else the newest timestamp.</summary>
    public static SteamUser? CurrentUser(string steamRoot)
    {
        var file = Path.Combine(steamRoot, "config", "loginusers.vdf");
        if (!File.Exists(file)) return null;
        try
        {
            var users = ParseLoginUsers(File.ReadAllText(file));
            return users.FirstOrDefault(u => u.MostRecent) ?? users.OrderByDescending(u => u.Timestamp).FirstOrDefault();
        }
        catch (IOException) { return null; }
    }

    /// <summary>Steam's cached copy of the user's avatar, when it exists.</summary>
    public static string? AvatarPath(string steamRoot, SteamUser user)
    {
        var path = Path.Combine(steamRoot, "config", "avatarcache", user.SteamId64 + ".png");
        return File.Exists(path) ? path : null;
    }

    /// <summary>The public profile XML, whose &lt;avatarFull&gt; is the avatar URL.</summary>
    public static string ProfileXmlUrl(SteamUser user) => $"https://steamcommunity.com/profiles/{user.SteamId64}?xml=1";

    public static string? ParseAvatarFull(string profileXml)
    {
        try
        {
            var url = System.Xml.Linq.XDocument.Parse(profileXml).Root?.Element("avatarFull")?.Value?.Trim();
            return url is not null && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null;
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>Minutes played per app id, from userdata\&lt;account&gt;\config\localconfig.vdf.</summary>
    public static IReadOnlyDictionary<string, int> Playtimes(string steamRoot, SteamUser user)
    {
        var file = Path.Combine(steamRoot, "userdata", user.AccountId, "config", "localconfig.vdf");
        if (user.AccountId.Length == 0 || !File.Exists(file)) return new Dictionary<string, int>();
        try { return ParsePlaytimes(File.ReadAllText(file)); }
        catch (IOException) { return new Dictionary<string, int>(); }
    }

    public static IReadOnlyDictionary<string, int> ParsePlaytimes(string vdf)
    {
        var apps = VdfNode.Parse(vdf).Get("UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
        var result = new Dictionary<string, int>();
        if (apps is null) return result;
        foreach (var (appId, node) in apps.Children)
            if (int.TryParse(node.GetString("Playtime"), out var minutes) && minutes > 0) result[appId] = minutes;
        return result;
    }

    /// <summary>Apps in the account's local config (played, or with cloud saves): app id, minutes played, last played.</summary>
    public static IReadOnlyList<(string AppId, int Minutes, DateTimeOffset? LastPlayed)> ParseLocalApps(string vdf) =>
        [.. ParseLocalPlay(vdf).Select(p => (p.AppId, p.Minutes, p.LastPlayed))];

    /// <summary>The same with Steam's figure for the last two weeks (#453), from the signed-in account's file; empty without one.</summary>
    public static IReadOnlyList<LocalPlay> LocalPlay(string steamRoot, SteamUser user)
    {
        var file = Path.Combine(steamRoot, "userdata", user.AccountId, "config", "localconfig.vdf");
        if (user.AccountId.Length == 0 || !File.Exists(file)) return [];
        try { return ParseLocalPlay(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static IReadOnlyList<LocalPlay> ParseLocalPlay(string vdf)
    {
        var apps = VdfNode.Parse(vdf).Get("UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
        var result = new List<LocalPlay>();
        if (apps is null) return result;
        foreach (var (appId, node) in apps.Children)
        {
            if (!appId.All(char.IsDigit)) continue;
            _ = int.TryParse(node.GetString("Playtime"), out var minutes);
            _ = long.TryParse(node.GetString("LastPlayed"), out var last);
            _ = int.TryParse(node.GetString("Playtime2wks"), out var weeks); // not every version of Steam writes it
            result.Add(new LocalPlay(appId, minutes, weeks, last > 0 ? DateTimeOffset.FromUnixTimeSeconds(last) : null));
        }
        return result;
    }
}
