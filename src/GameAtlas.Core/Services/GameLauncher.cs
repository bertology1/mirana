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

    private static ProcessStartInfo CreateExe(ExeLaunch e)
    {
        var info = new ProcessStartInfo(e.Path)
        {
            UseShellExecute = true,
            WorkingDirectory = e.WorkingDirectory ?? Path.GetDirectoryName(e.Path) ?? "",
        };
        foreach (var a in e.Arguments) info.ArgumentList.Add(a);
        return info;
    }
}
