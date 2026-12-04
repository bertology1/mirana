using Windows.Security.Credentials;

namespace GameAtlas.App.Services;

/// <summary>
/// The user's own SteamGridDB API key, kept in the Windows Credential Locker (encrypted per user).
/// It is never written to settings.json, logs or the UI.
/// </summary>
public static class ApiKeyVault
{
    private const string Resource = "GameAtlas.SteamGridDB";
    private const string UserName = "api-key";
    private static string? _cached;
    private static bool _loaded;

    public static string? UserKey
    {
        get
        {
            if (_loaded) return _cached;
            _loaded = true;
            try
            {
                var credential = new PasswordVault().Retrieve(Resource, UserName);
                credential.RetrievePassword();
                _cached = credential.Password;
            }
            catch (Exception) { _cached = null; } // none stored
            return _cached;
        }
    }

    public static bool HasUserKey => !string.IsNullOrEmpty(UserKey);

    public static void SetUserKey(string? key)
    {
        var vault = new PasswordVault();
        try { vault.Remove(vault.Retrieve(Resource, UserName)); } catch (Exception) { }
        key = key?.Trim();
        if (!string.IsNullOrEmpty(key)) vault.Add(new PasswordCredential(Resource, UserName, key));
        _cached = string.IsNullOrEmpty(key) ? null : key;
        _loaded = true;
    }

    /// <summary>The user's key, else the one built in at CI time, else the developer's environment variable.</summary>
    public static string? EffectiveKey() =>
        UserKey
        ?? (string.IsNullOrEmpty(BuildSecrets.SteamGridDbApiKey) ? null : BuildSecrets.SteamGridDbApiKey)
        ?? Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY");

    /// <summary>A proxy that holds the key (set at build time), or null to call SteamGridDB directly.</summary>
    public static Uri? ProxyUri() =>
        HasUserKey ? null // the user's own key always goes straight to SteamGridDB
        : Uri.TryCreate(BuildSecrets.SteamGridDbProxyUrl, UriKind.Absolute, out var u) ? u
        : Uri.TryCreate(Environment.GetEnvironmentVariable("STEAMGRIDDB_PROXY_URL"), UriKind.Absolute, out var e) ? e
        : null;
}
