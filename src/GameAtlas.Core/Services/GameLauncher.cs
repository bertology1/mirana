using System.Diagnostics;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Services;

public static class GameLauncher
{
    public static void Launch(LaunchTarget target)
    {
        var info = target switch
        {
            UriLaunch u => new ProcessStartInfo(u.Uri) { UseShellExecute = true },
            // The shell's AppsFolder activates any packaged app by its AUMID.
            AppxLaunch a => new ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{a.Aumid}") { UseShellExecute = true },
            ExeLaunch e => CreateExe(e),
            _ => throw new NotSupportedException(target.GetType().Name),
        };
        using var _ = Process.Start(info);
    }

    private static ProcessStartInfo CreateExe(ExeLaunch e) => CreateExe(e, shell: true);

    /// <summary>
    /// The start info for <paramref name="e"/>. <paramref name="shell"/> false starts the program itself, with its
    /// arguments passed one by one, the way Other platforms' Test launch does (#319); true goes through the Windows shell,
    /// which shortcuts (.lnk) and programs that ask to run as administrator need.
    /// </summary>
    internal static ProcessStartInfo CreateExe(ExeLaunch e, bool shell)
    {
        var info = new ProcessStartInfo(e.Path)
        {
            UseShellExecute = shell,
            WorkingDirectory = e.WorkingDirectory ?? Path.GetDirectoryName(e.Path) ?? "",
        };
        foreach (var a in e.Arguments) info.ArgumentList.Add(a);
        return info;
    }

    /// <summary>Windows' "The requested operation requires elevation" (ERROR_ELEVATION_REQUIRED).</summary>
    internal const int ElevationRequired = 740;

    /// <summary>
    /// Other platforms (#319): starts the program directly, as the Test launch does, and hands back its process so the
    /// caller can tell whether it closed straight away. A program that needs to run as administrator goes through the
    /// shell instead (no process to watch then).
    /// </summary>
    public static Process? StartDirect(ExeLaunch e)
    {
        try
        {
            return Process.Start(CreateExe(e, shell: false));
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ElevationRequired)
        {
            using var _ = Process.Start(CreateExe(e, shell: true));
            return null;
        }
    }
}
