using System.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.LosslessScaling;

/// <summary>
/// Finds Lossless Scaling (Steam app 993090), writes GameAtlas-owned per-game profiles into its
/// Settings.xml and makes sure it is running with them when a game launches.
/// </summary>
/// <remarks>
/// LS keeps its settings in memory and writes them back when it exits, so the file is only changed
/// while LS isn't running: if a profile needs to change, LS is closed first and started again.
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

    /// <summary>
    /// Called just before a game starts. Writes the game's profile (or removes it when LS is turned
    /// off for the game) and starts LS minimised. Returns a message when something went wrong.
    /// </summary>
    public string? PrepareLaunch(Game game, LosslessSettings settings, LsEnvironment env)
    {
        var options = settings.For(game.Id);
        var exe = FindExe(settings.ExePathOverride);
        if (exe is null) return options.Enabled ? "Lossless Scaling isn't installed." : null;

        var file = LsSettingsFile.Load(SettingsPath);
        bool changed;
        if (options.Enabled)
        {
            var process = GameExecutables.For(game, options);
            if (process is null) return $"Couldn't find {game.Title}'s program, so Lossless Scaling wasn't set up.";
            changed = file.Upsert(game.Title, process, options, env.HdrOn, settings.AutoScaleDelay, env.RefreshRate);
        }
        else
        {
            changed = file.Remove(game.Title);
        }

        if (changed)
        {
            // LS would overwrite the file with its in-memory copy when it exits.
            var wasRunning = Close(TimeSpan.FromSeconds(4));
            file = Reapply(game, options, settings, env); // re-read: LS may have just saved its own changes
            file.Save();
            if (wasRunning && !options.Enabled) Start(exe);
        }
        if (options.Enabled && !IsRunning()) Start(exe);
        return null;
    }

    private LsSettingsFile Reapply(Game game, LsOptions options, LosslessSettings settings, LsEnvironment env)
    {
        var file = LsSettingsFile.Load(SettingsPath);
        if (options.Enabled)
            file.Upsert(game.Title, GameExecutables.For(game, options)!, options, env.HdrOn, settings.AutoScaleDelay, env.RefreshRate);
        else
            file.Remove(game.Title);
        return file;
    }

    /// <summary>When the user comes back to GameAtlas: closes LS if GameAtlas started it and the setting asks for it.</summary>
    public void OnReturnedToGameAtlas(LosslessSettings settings)
    {
        if (!_startedByUs || !settings.CloseOnReturn) return;
        Close(TimeSpan.FromSeconds(4));
        _startedByUs = false;
    }

    private void Start(string exe)
    {
        using var _ = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Minimized,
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
