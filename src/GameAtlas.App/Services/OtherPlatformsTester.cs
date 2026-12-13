using System.Diagnostics;
using GameAtlas.Core.OtherPlatforms;

namespace GameAtlas.App.Services;

/// <summary>
/// #306's test launch: opens one game with the program, waits a few seconds, then closes the program again (politely
/// first, then for good). Only ever starts the program the user picked, with their game file.
/// </summary>
public static class OtherPlatformsTester
{
    public static async Task<(bool Ok, string Title, string Detail)> RunAsync(Launcher launcher, FoundGame game, CancellationToken ct = default)
    {
        var launch = OtherLaunch.For(launcher.ProgramPath, launcher.Arguments, game.Discs[0]);
        Process? process = null;
        try
        {
            var info = new ProcessStartInfo(launch.Path)
            {
                UseShellExecute = false,
                WorkingDirectory = launch.WorkingDirectory ?? "",
            };
            foreach (var a in launch.Arguments) info.ArgumentList.Add(a);
            process = Process.Start(info);
            CrashLog.Note("Other platforms", $"Test launch: {OtherLaunch.FileName(launcher.ProgramPath)} with one game file");
        }
        catch (Exception ex)
        {
            CrashLog.Write("Other platforms test launch", ex);
            return TestLaunch.Judge(game.Title, launcher.ProgramName, ex, false, null);
        }
        if (process is null) return TestLaunch.Judge(game.Title, launcher.ProgramName, new InvalidOperationException("Windows didn't start it."), false, null);
        using (process)
        {
            var exitedEarly = false;
            int? code = null;
            try
            {
                using var settle = CancellationTokenSource.CreateLinkedTokenSource(ct);
                settle.CancelAfter(TestLaunch.Settle);
                await process.WaitForExitAsync(settle.Token);
                exitedEarly = true;
                code = process.ExitCode;
            }
            catch (OperationCanceledException) { } // still running: it opened
            catch (Exception ex) { CrashLog.Write("Other platforms test wait", ex); }
            if (!exitedEarly) await CloseAsync(process);
            var result = TestLaunch.Judge(game.Title, launcher.ProgramName, null, exitedEarly, code);
            CrashLog.Note("Other platforms", $"Test launch: {(result.Ok ? "worked" : result.Title)}{(code is { } c ? $" (exit {c})" : "")}");
            return result;
        }
    }

    /// <summary>Asks the program to close (its main window), then ends it and anything it started after 3 s.</summary>
    private static async Task CloseAsync(Process process)
    {
        try
        {
            if (process.HasExited) return;
            process.CloseMainWindow();
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await process.WaitForExitAsync(wait.Token); }
            catch (OperationCanceledException) { process.Kill(entireProcessTree: true); }
        }
        catch (Exception ex) { CrashLog.Write("Other platforms test close", ex); }
    }
}
