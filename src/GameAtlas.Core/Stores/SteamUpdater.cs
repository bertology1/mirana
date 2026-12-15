using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GameAtlas.Core.Parsing;

namespace GameAtlas.Core.Stores;

/// <summary>What Steam did with an update Game Atlas marked, a few seconds after.</summary>
public enum UpdatePickup
{
    /// <summary>Steam hasn't looked at it yet.</summary>
    Waiting,
    /// <summary>Steam is updating (or already finished).</summary>
    Started,
    /// <summary>Steam rewrote the manifest without the update started: it didn't take it.</summary>
    Refused,
}

/// <summary>
/// #310: updates an installed Steam game without starting it and without Steam's window, the way #281 installs: the
/// game's existing <c>appmanifest_&lt;appid&gt;.acf</c> is marked "update started" (StateFlags | 1024) while Steam runs
/// hidden, and Steam queues the update. Only the StateFlags number changes; every other byte of Steam's file stays as it
/// was. It's written only when the file is still exactly what was read, and put back only if Steam never touched it.
/// This isn't something Steam documents: when Steam doesn't take it, Game Atlas says so (Try again) and never opens Steam.
/// </summary>
public static partial class SteamUpdater
{
    private const int UpdateRequired = 2, FullyInstalled = 4, UpdateRunning = 256, UpdatePaused = 512, UpdateStarted = 1024, Downloading = 1048576;

    [GeneratedRegex("(\"StateFlags\"\\s+\")(\\d+)(\")", RegexOptions.IgnoreCase)]
    private static partial Regex FlagsLine();

    /// <summary>The manifest's StateFlags, or null when there isn't exactly one readable value.</summary>
    public static int? Flags(string acf)
    {
        var matches = FlagsLine().Matches(acf);
        return matches.Count == 1 && int.TryParse(matches[0].Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var f) ? f : null;
    }

    /// <summary>
    /// The manifest with the update marked as started, or null when there's no update waiting to start: the game isn't
    /// fully installed, has no update waiting, or Steam is already updating it (or has paused it).
    /// </summary>
    public static string? MarkStarted(string acf)
    {
        if (Flags(acf) is not { } flags) return null;
        if ((flags & FullyInstalled) == 0 || (flags & UpdateRequired) == 0) return null;
        if ((flags & (UpdateRunning | UpdatePaused | UpdateStarted | Downloading)) != 0) return null;
        var next = (flags | UpdateStarted).ToString(CultureInfo.InvariantCulture);
        return FlagsLine().Replace(acf, m => m.Groups[1].Value + next + m.Groups[3].Value, 1);
    }

    /// <summary>Whether Steam is updating the game now (running, paused, started or downloading).</summary>
    public static bool IsUpdating(string acf) =>
        Flags(acf) is { } f && (f & FullyInstalled) != 0 && (f & (UpdateRunning | UpdatePaused | UpdateStarted | Downloading)) != 0;

    /// <summary>"1.2 GB" to download, when Steam has put it in the manifest; else null.</summary>
    public static long? UpdateBytes(string acf)
    {
        if (VdfNode.Parse(acf)["AppState"] is not { } state) return null;
        _ = long.TryParse(state.GetString("BytesToDownload"), out var toDownload);
        _ = long.TryParse(state.GetString("BytesDownloaded"), out var downloaded);
        var left = toDownload - downloaded;
        return left > 0 ? left : null;
    }

    /// <summary>
    /// Writes the marked manifest, only if the file is still exactly <paramref name="original"/> (Steam didn't change it
    /// since it was read). False when it changed, is gone, or can't be written.
    /// </summary>
    public static bool Write(string path, string original, string marked)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            var now = Read(stream);
            if (now != original) return false;
            var bytes = new UTF8Encoding(false).GetBytes(marked);
            stream.SetLength(0);
            stream.Write(bytes);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Puts the manifest back as it was, only if it's still exactly what Game Atlas wrote. True when nothing of Game Atlas's is left.</summary>
    public static bool RestoreIfUntouched(string path, string marked, string original)
    {
        try
        {
            if (!File.Exists(path)) return true;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            if (Normal(Read(stream)) != Normal(marked)) return true; // Steam has it: nothing to put back
            var bytes = new UTF8Encoding(false).GetBytes(original);
            stream.SetLength(0);
            stream.Write(bytes);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// What Steam did: the download folder appeared, or it rewrote the manifest as updating (or finished: no update
    /// waiting any more): Started. Rewritten with the update still waiting and not started: Refused. Unchanged or
    /// unreadable for a moment: Waiting.
    /// </summary>
    public static UpdatePickup Pickup(string? now, string marked, bool folderWasThere, bool folderNow)
    {
        if (folderNow && !folderWasThere) return UpdatePickup.Started;
        if (now is null || Normal(now) == Normal(marked)) return UpdatePickup.Waiting;
        if (Flags(now) is not { } f) return UpdatePickup.Waiting;
        if ((f & (UpdateRunning | UpdatePaused | UpdateStarted | Downloading)) != 0) return UpdatePickup.Started;
        if ((f & FullyInstalled) != 0 && (f & UpdateRequired) == 0) return UpdatePickup.Started; // already done
        return UpdatePickup.Refused;
    }

    /// <summary>How an update that was running ended, from the manifest after it left Steam's downloads.</summary>
    public static bool StillWaiting(string? acf) => acf is not null && Flags(acf) is { } f && (f & UpdateRequired) != 0;

    private static string Read(Stream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = reader.ReadToEnd();
        stream.Position = 0;
        return text;
    }

    private static string Normal(string s) => s.Replace("\r\n", "\n").Trim();
}
