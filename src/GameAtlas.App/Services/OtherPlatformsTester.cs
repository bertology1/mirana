using System.Diagnostics;
using GameAtlas.Core.OtherPlatforms;

namespace GameAtlas.App.Services;

/// <summary>
/// #306's test launch: opens one game with the program, waits a few seconds, then closes the program again (politely
/// first, then for good). Only ever starts the program the user picked, with their game file. #311: a program whose
/// first process hands the game on (to a new process from its folder, or to a copy that was already open) counts as
/// opened; "closed straight away" means the program and everything it started really closed.
/// </summary>
public static class OtherPlatformsTester
{
    /// <summary>The result, and the command that was run (the failure's Advanced line, #311).</summary>
    public sealed record Outcome(bool Ok, string Title, string Detail, string Command);

    public static async Task<Outcome> RunAsync(Launcher launcher, FoundGame game, CancellationToken ct = default)
    {
        var launch = OtherLaunch.For(launcher.ProgramPath, launcher.Arguments, game.Discs[0]);
        var command = TestLaunch.CommandLine(launch.Path, launch.Arguments);
        var name = Path.GetFileNameWithoutExtension(OtherLaunch.FileName(launch.Path));
        var folder = Path.GetDirectoryName(launch.Path) ?? "";
        var before = Snapshot();
        var alreadyOpen = Running(name).Select(p => p.Id).Where(before.Contains).ToHashSet();
        Outcome Done((bool Ok, string Title, string Detail) r) => new(r.Ok, r.Title, r.Detail, command);

        Process? process = null;
        var started = DateTime.Now;
        try
        {
            var info = new ProcessStartInfo(launch.Path)
            {
                UseShellExecute = false,
                WorkingDirectory = launch.WorkingDirectory ?? "",
            };
            foreach (var a in launch.Arguments) info.ArgumentList.Add(a);
            CrashLog.Note("Other platforms", $"Test launch: {command} (in {launch.WorkingDirectory}){(alreadyOpen.Count > 0 ? $"; {name} was already open" : "")}");
            process = Process.Start(info);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Other platforms test launch", ex);
            return Done(TestLaunch.Judge(game.Title, launcher.ProgramName, ex, false, null));
        }
        if (process is null) return Done(TestLaunch.Judge(game.Title, launcher.ProgramName, new InvalidOperationException("Windows didn't start it."), false, null));
        using (process)
        {
            var exitedEarly = false;
            int? code = null;
            var ownId = process.Id;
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

            var handOff = TestHandOff.None;
            List<Process> took = [];
            if (exitedEarly && code is 0 or null)
            {
                // #311: the first process may only pass the game on. Give whatever it started the rest of the settle time,
                // then look for a new process from the program's folder that is still running.
                var left = TestLaunch.Settle - (DateTime.Now - started);
                if (left > TimeSpan.Zero) await Task.Delay(left, CancellationToken.None);
                took = NewFrom(folder, name, before, ownId, started);
                if (took.Count > 0) handOff = TestHandOff.NewProcess;
                else if (alreadyOpen.Count > 0 && Running(name).Any(p => alreadyOpen.Contains(p.Id))) handOff = TestHandOff.AlreadyOpen;
            }
            if (!exitedEarly) await CloseAsync(process);
            foreach (var p in took) { await CloseAsync(p); p.Dispose(); } // only what this test started; never a copy already open
            var result = TestLaunch.Judge(game.Title, launcher.ProgramName, null, exitedEarly, code, handOff);
            CrashLog.Note("Other platforms", $"Test launch: {(result.Ok ? "worked" : result.Title)}{(code is { } c ? $" (exit {c})" : "")}{(handOff != TestHandOff.None ? $"; handed to {handOff}" : "")}");
            return Done(result);
        }
    }

    private static HashSet<int> Snapshot()
    {
        var ids = new HashSet<int>();
        foreach (var p in Process.GetProcesses()) { ids.Add(p.Id); p.Dispose(); }
        return ids;
    }

    private static Process[] Running(string name)
    {
        try { return Process.GetProcessesByName(name); }
        catch (Exception) { return []; }
    }

    /// <summary>Processes started since the test began whose exe is in the program's folder (or has its name), still running.</summary>
    private static List<Process> NewFrom(string folder, string name, HashSet<int> before, int ownId, DateTime started)
    {
        var found = new List<Process>();
        var prefix = folder.TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcesses())
        {
            var keep = false;
            try
            {
                if (!before.Contains(p.Id) && p.Id != ownId && !p.HasExited && p.StartTime >= started.AddSeconds(-1))
                {
                    if (string.Equals(p.ProcessName, name, StringComparison.OrdinalIgnoreCase)) keep = true;
                    else if (folder.Length > 0 && p.MainModule?.FileName is { } file && file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) keep = true;
                }
            }
            catch (Exception) { } // another user's or an elevated process: not ours to look at
            if (keep) found.Add(p); else p.Dispose();
        }
        return found;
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
