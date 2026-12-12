namespace GameAtlas.Core.Services;

/// <summary>
/// Prompts Game Atlas shows only once per install (#211): the in-game controls card, the Lossless Scaling setup
/// offer. The answer is kept twice: in settings.json, and as a small file of its own in the data folder's "once"
/// folder, written straight away. A settings save that fails, or another process saving an older copy of
/// settings.json, can lose the flag in the settings file but not the marker, so the prompt stays answered.
/// Uninstalling removes the data folder, and with it every marker: a fresh install asks again.
/// </summary>
public static class OnceMarker
{
    public const string InGameControls = "in-game-controls";
    public const string LsSetup = "ls-setup";
    /// <summary>#289: the Beta Terms agreed to, kept beside settings.json so a settings file that lost it gets it back.</summary>
    public const string BetaTerms = "beta-terms";
    /// <summary>#302: Square artwork on Home, on or off, kept beside settings.json so a settings file that lost it gets it back.</summary>
    public const string SquareTiles = "square-tiles";

    /// <summary>
    /// #302: what Home's tile shape should be at start-up. The marker is written whenever the player turns Square artwork
    /// on or off, so when it disagrees with settings.json the settings file is the one that lost the choice.
    /// </summary>
    public static (bool Square, bool Restored) SquareTilesAtStart(bool inSettings, bool? choice) =>
        choice is { } c && c != inSettings ? (c, true) : (inSettings, false);

    private static string PathOf(string dataDir, string key) => Path.Combine(dataDir, "once", key);

    /// <summary>When the prompt was first shown, or null if it never was (or the marker can't be read).</summary>
    public static DateTimeOffset? ShownAt(string dataDir, string key)
    {
        try
        {
            var file = PathOf(dataDir, key);
            if (!File.Exists(file)) return null;
            return DateTimeOffset.TryParse(File.ReadAllText(file).Trim(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : File.GetLastWriteTimeUtc(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTimeOffset.MinValue; } // there, just busy
    }

    public static bool Has(string dataDir, string key) => ShownAt(dataDir, key) is not null;

    /// <summary>Records the prompt as shown. Keeps the first time if it's already there. False if it couldn't be written.</summary>
    public static bool Set(string dataDir, string key, DateTimeOffset now)
    {
        try
        {
            var file = PathOf(dataDir, key);
            if (File.Exists(file)) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string ChoicePath(string dataDir, string key) => Path.Combine(dataDir, "once", key + ".choice");

    /// <summary>
    /// #214: the player's last answer to the prompt (In-game controls on or off), kept beside the marker so a settings
    /// file that lost it gets it back. Null if never answered or unreadable.
    /// </summary>
    public static bool? Choice(string dataDir, string key)
    {
        try
        {
            var file = ChoicePath(dataDir, key);
            if (!File.Exists(file)) return null;
            return File.ReadAllText(file).Trim() switch { "on" => true, "off" => false, _ => null };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static bool SetChoice(string dataDir, string key, bool on)
    {
        try
        {
            var file = ChoicePath(dataDir, key);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, on ? "on" : "off");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Whether to show a once-only prompt, and whether settings.json lost the answer and should get it back.
    /// Shown only when neither the settings flag nor the marker says it was shown before.
    /// </summary>
    public static (bool Show, bool RestoreFlag, string Why) Decide(bool flagInSettings, DateTimeOffset? markerAt) =>
        (flagInSettings, markerAt) switch
        {
            (true, null) => (false, false, "already answered (settings)"),
            (true, _) => (false, false, $"already answered on {Day(markerAt)}"),
            (false, null) => (true, false, "never shown on this install"),
            (false, _) => (false, true, $"already answered on {Day(markerAt)}; the settings file had lost it, put back"),
        };

    private static string Day(DateTimeOffset? at) =>
        at is { } a && a != DateTimeOffset.MinValue ? a.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "an earlier day";
}
