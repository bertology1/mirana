using System.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.LosslessScaling;

/// <summary>
/// Finds Lossless Scaling (Steam app 993090), writes GameAtlas-owned per-game profiles into its
/// Settings.xml and keeps it running silently in the background (#111).
/// </summary>
/// <remarks>
/// LS keeps its settings in memory and writes them back when it exits, so the file is only changed
/// while LS isn't running. Game Atlas starts LS once, hidden and set to live in the tray, when Game Atlas starts (or
/// before the first game that uses it), and from then on relies on LS's AutoScale and each profile's process Filter:
/// LS is never restarted at Play. Profiles are written when you change them, never while a game is running; a change
/// made mid-game waits until you're back. The window watchdog (App side) hides LS's window if it shows anyway.
/// </remarks>
public sealed class LosslessScalingService(IRegistry registry, string? settingsPathOverride = null, string? steamRootOverride = null)
{
    public const string SteamAppId = "993090";
    public const string ProcessName = "LosslessScaling";

    private bool _startedByUs;

    public string SettingsPath { get; } = settingsPathOverride ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lossless Scaling", "Settings.xml");

    /// <summary>LosslessScaling.exe, or null when LS isn't installed.</summary>
    public string? FindExe(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath)) return overridePath;
        var steam = new SteamScanner(registry, steamRootOverride);
        var root = steam.FindSteamRoot();
        if (root is null) return null;
        var libraries = new List<string> { root };
        var folders = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(folders))
        {
            try { libraries.AddRange(SteamScanner.ParseLibraryFolders(File.ReadAllText(folders))); }
            catch (IOException) { }
        }
        foreach (var lib in libraries)
        {
            var manifest = Path.Combine(lib, "steamapps", $"appmanifest_{SteamAppId}.acf");
            var dir = "Lossless Scaling";
            if (File.Exists(manifest))
            {
                try { dir = SteamScanner.ParseAppManifest(File.ReadAllText(manifest))?.InstallDir is { Length: > 0 } d ? d : dir; }
                catch (IOException) { }
            }
            var exe = Path.Combine(lib, "steamapps", "common", dir, ProcessName + ".exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    public static bool IsRunning() => Process.GetProcessesByName(ProcessName).Length > 0;

    /// <summary>The profile as LS's file has it, or null when GameAtlas hasn't written one.</summary>
    public LsOptions? ReadProfile(Game game)
    {
        try { return LsSettingsFile.Load(SettingsPath).ReadProfile(game.Title); }
        catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Game ids whose profile changed while a game was running: written when you're back (#111).</summary>
    private readonly HashSet<string> _pending = [];

    /// <summary>True once Game Atlas has started LS this session (hidden).</summary>
    public bool StartedByUs => _startedByUs;

    /// <summary>
    /// At Game Atlas start: when any game uses LS and it isn't running, set it to live in the tray and start it
    /// hidden, so Play never has to. Returns true when it started LS.
    /// </summary>
    public bool WarmUp(LosslessSettings settings)
    {
        if (!settings.AnyGameUses || IsRunning()) return false;
        var exe = FindExe(settings.ExePathOverride);
        if (exe is null) return false;
        PrepareFile(LsSettingsFile.Load(SettingsPath));
        Start(exe);
        return true;
    }

    /// <summary>
    /// When you change a game's Lossless Scaling settings (#111): writes its profile straight away while no game is
    /// running (LS, hidden in the tray, is closed and started again for it), or keeps it for when you're back.
    /// Returns true when the change waits for the game to end ("applies next time you play").
    /// </summary>
    public bool ApplyProfile(Game game, LosslessSettings settings, LsEnvironment env, bool gameRunning)
    {
        if (gameRunning) { _pending.Add(game.Id); return true; }
        var exe = FindExe(settings.ExePathOverride);
        if (exe is null) return false;
        var file = LsSettingsFile.Load(SettingsPath);
        if (!Change(file, game, settings, env)) return false;
        var wasRunning = Close(TimeSpan.FromSeconds(4));
        file = LsSettingsFile.Load(SettingsPath); // re-read: LS may have just saved its own changes
        Change(file, game, settings, env);
        PrepareFile(file, force: true);
        if (wasRunning || settings.For(game.Id).Enabled) Start(exe);
        return false;
    }

    /// <summary>
    /// Called just before a game starts. Normally the profile is already written and LS is already running hidden, so
    /// this does nothing. Starts LS hidden if it isn't running yet. Only when the profile is out of date (changed
    /// outside Game Atlas, or the first Play after an update) is it written here, before the game starts. Returns a
    /// message when something went wrong.
    /// </summary>
    public string? PrepareLaunch(Game game, LosslessSettings settings, LsEnvironment env)
    {
        var options = settings.For(game.Id);
        var exe = FindExe(settings.ExePathOverride);
        if (exe is null) return options.Enabled ? "Lossless Scaling isn't installed." : null;
        if (options.Enabled && GameExecutables.Guess(game) is null)
            return $"Couldn't find {game.Title}'s program, so Lossless Scaling wasn't set up.";

        var file = LsSettingsFile.Load(SettingsPath);
        if (Change(file, game, settings, env))
        {
            // LS would overwrite the file with its in-memory copy when it exits. No game is running yet.
            var wasRunning = Close(TimeSpan.FromSeconds(4));
            file = LsSettingsFile.Load(SettingsPath);
            Change(file, game, settings, env);
            PrepareFile(file, force: true);
            if (wasRunning || options.Enabled) Start(exe);
            return null;
        }
        if (options.Enabled && !IsRunning())
        {
            PrepareFile(file);
            Start(exe);
        }
        return null;
    }

    /// <summary>Adds, updates or removes the game's profile in <paramref name="file"/>. True when it changed.</summary>
    private static bool Change(LsSettingsFile file, Game game, LosslessSettings settings, LsEnvironment env)
    {
        var options = settings.For(game.Id);
        if (!options.Enabled) return file.Remove(game.Title);
        return GameExecutables.Guess(game) is { } process
            && file.Upsert(game.Title, process, options, env.HdrOn, settings.AutoScaleDelay, env.RefreshRate);
    }

    /// <summary>Tray options on, then saved. Only while LS isn't running.</summary>
    private static void PrepareFile(LsSettingsFile file, bool force = false)
    {
        if (file.EnsureRunsInBackground() || force) file.Save();
    }

    /// <summary>LS's Scale shortcut from its Settings.xml (#112), Ctrl+Alt+S when it has none.</summary>
    public LsHotkey ReadHotkey()
    {
        try { return LsSettingsFile.Load(SettingsPath).Hotkey; }
        catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException) { return LsHotkey.Default; }
    }

    /// <summary>
    /// When the user comes back to GameAtlas and no game is running any more: writes profiles changed mid-game, and
    /// closes LS if GameAtlas started it and the setting asks for it.
    /// </summary>
    public void OnReturnedToGameAtlas(LosslessSettings settings, IEnumerable<Game> games, LsEnvironment env, bool gameRunning)
    {
        if (gameRunning) return;
        if (_pending.Count > 0)
        {
            foreach (var game in games.Where(g => _pending.Contains(g.Id)).ToList())
                ApplyProfile(game, settings, env, gameRunning: false);
            _pending.Clear();
        }
        if (!_startedByUs || !settings.CloseOnReturn) return;
        Close(TimeSpan.FromSeconds(4));
        _startedByUs = false;
    }

    private void Start(string exe)
    {
        using var _ = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            // Hidden; LS is set to live in the tray, and the App's watchdog hides its window if it shows anyway.
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        });
        _startedByUs = true;
    }

    /// <summary>Asks LS to close (so it saves its settings), then ends it if it doesn't. Returns whether it was running.</summary>
    private static bool Close(TimeSpan timeout)
    {
        var running = Process.GetProcessesByName(ProcessName);
        foreach (var p in running)
        {
            using (p)
            {
                try
                {
                    if (p.CloseMainWindow() && p.WaitForExit(timeout)) continue;
                    p.Kill();
                    p.WaitForExit(timeout);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return running.Length > 0;
    }
}
