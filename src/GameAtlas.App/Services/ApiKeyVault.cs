using Windows.Security.Credentials;

namespace GameAtlas.App.Services;

/// <summary>
/// An online service's API key. The user's own key lives in the Windows Credential Locker (encrypted per
/// user); otherwise the key built in at CI time is used. Keys are never written to settings, logs or the UI.
/// </summary>
public sealed class ApiKeyVault(string resource, string builtInKey, string builtInProxy, string envKey, string envProxy)
{
    private const string UserName = "api-key";
    private string? _cached;
    private bool _loaded;

    public static ApiKeyVault SteamGridDb { get; } = new("GameAtlas.SteamGridDB",
        BuildSecrets.SteamGridDbApiKey, BuildSecrets.SteamGridDbProxyUrl, "STEAMGRIDDB_API_KEY", "STEAMGRIDDB_PROXY_URL");

    public static ApiKeyVault Rawg { get; } = new("GameAtlas.RAWG",
        BuildSecrets.RawgApiKey, BuildSecrets.RawgProxyUrl, "RAWGIO_API_KEY", "RAWG_PROXY_URL");

    public string? UserKey
    {
        get
        {
            if (_loaded) return _cached;
            _loaded = true;
            try
            {
                var credential = new PasswordVault().Retrieve(resource, UserName);
                credential.RetrievePassword();
                _cached = credential.Password;
            }
            catch (Exception) { _cached = null; } // none stored
            return _cached;
        }
    }

    public bool HasUserKey => !string.IsNullOrEmpty(UserKey);

    public void SetUserKey(string? key)
    {
        var vault = new PasswordVault();
        try { vault.Remove(vault.Retrieve(resource, UserName)); } catch (Exception) { }
        key = key?.Trim();
        if (!string.IsNullOrEmpty(key)) vault.Add(new PasswordCredential(resource, UserName, key));
        _cached = string.IsNullOrEmpty(key) ? null : key;
        _loaded = true;
    }

    /// <summary>The user's key, else the one built in at CI time, else the developer's environment variable.</summary>
    public string? EffectiveKey() =>
        UserKey
        ?? (string.IsNullOrEmpty(builtInKey) ? null : builtInKey)
        ?? Environment.GetEnvironmentVariable(envKey);

    /// <summary>A proxy that holds the key (set at build time), or null to call the service directly.</summary>
    public Uri? ProxyUri() =>
        HasUserKey ? null // the user's own key always goes straight to the service
        : Uri.TryCreate(builtInProxy, UriKind.Absolute, out var u) ? u
        : Uri.TryCreate(Environment.GetEnvironmentVariable(envProxy), UriKind.Absolute, out var e) ? e
        : null;
}

public enum OnlineService { SteamGridDb, Rawg }
