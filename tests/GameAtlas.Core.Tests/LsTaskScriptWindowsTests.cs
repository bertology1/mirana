using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>
/// The Lossless Scaling task's script (#123, setup 2), run for real on Windows (the CI Windows job runs this class) with
/// a stand-in "LosslessScaling.exe": a copy of Character Map. First run: started and minimised. Second run: stopped.
/// Skipped elsewhere.
/// </summary>
public class LsTaskScriptWindowsTests
{
    [Fact]
    public async Task Script_starts_and_minimises_then_stops()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ga-ls-" + Guid.NewGuid().ToString("N")[..8]));
        var exe = Path.Combine(dir.FullName, "LosslessScaling.exe");
        // Character Map: a classic one-window program on every Windows edition (Notepad may be a Store app now).
        File.Copy(Path.Combine(Environment.SystemDirectory, "charmap.exe"), exe);
        // Out of System32 it also needs its language resources beside it, or it exits at once.
        foreach (var mui in Directory.EnumerateFiles(Environment.SystemDirectory, "charmap.exe.mui", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true }))
        {
            var culture = Directory.CreateDirectory(Path.Combine(dir.FullName, Path.GetFileName(Path.GetDirectoryName(mui)!)));
            File.Copy(mui, Path.Combine(culture.FullName, "LosslessScaling.exe.mui"), overwrite: true);
        }
        try
        {
            Assert.Equal(0, await RunScriptAsync(exe));
            var started = Process.GetProcessesByName(LsLocator.ProcessName);
            Assert.True(started.Length > 0, "the stand-in wasn't running after the script (it may have exited at start)");
            var window = nint.Zero;
            foreach (var p in started) { p.Refresh(); if (p.MainWindowHandle != nint.Zero) window = p.MainWindowHandle; }
            Assert.NotEqual(nint.Zero, window);
            Assert.True(IsIconic(window), "the stand-in's window should be minimised");

            Assert.Equal(0, await RunScriptAsync(exe));
            await Task.Delay(1000);
            Assert.Empty(Process.GetProcessesByName(LsLocator.ProcessName));
        }
        finally
        {
            foreach (var p in Process.GetProcessesByName(LsLocator.ProcessName)) using (p) try { p.Kill(); } catch (Exception) { }
            try { dir.Delete(recursive: true); } catch (Exception) { }
        }
    }

    private static async Task<int> RunScriptAsync(string exe)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(LsTask.Script(exe)));
        using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
        })!;
        var error = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        // PowerShell reports progress ("Preparing modules for first use") on the error stream as CLIXML: only real errors count.
        Assert.False(error.Contains("S=\"Error\"", StringComparison.Ordinal) || (error.Length > 0 && !error.Contains("CLIXML", StringComparison.Ordinal)), error);
        return p.ExitCode;
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
}
