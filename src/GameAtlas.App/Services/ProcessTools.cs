using System.Diagnostics;
using System.Runtime.InteropServices;
using GameAtlas.Core.InGame;

namespace GameAtlas.App.Services;

/// <summary>#369: Windows' processes for Quit: a list with parents and start times, asking windows to close, and ending them.</summary>
public static partial class ProcessTools
{
    /// <summary>Every process now. An empty list when Windows doesn't give one.</summary>
    public static IReadOnlyList<ProcessEntry> Snapshot()
    {
        var list = new List<ProcessEntry>(400);
        var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot is 0 or -1) return list;
        try
        {
            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
            {
                var name = entry.File;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                list.Add(new ProcessEntry((int)entry.Id, (int)entry.Parent, name, Started(entry.Id)));
            }
        }
        finally { CloseHandle(snapshot); }
        return list;
    }

    private static DateTimeOffset? Started(uint id)
    {
        var process = OpenProcess(QueryLimited, false, id);
        if (process == 0) return null;
        try { return GetProcessTimes(process, out var created, out _, out _, out _) && created > 0 ? DateTimeOffset.FromFileTime(created) : null; }
        finally { CloseHandle(process); }
    }

    public static int ProcessOf(nint window)
    {
        GetWindowThreadProcessId(window, out var id);
        return (int)id;
    }

    /// <summary>Windows won't let Game Atlas end it: it runs as administrator (or as the system).</summary>
    public static bool IsProtected(int id)
    {
        var process = OpenProcess(Terminate, false, (uint)id);
        if (process == 0) return Marshal.GetLastWin32Error() == 5; // access denied; anything else means it has ended
        CloseHandle(process);
        return false;
    }

    /// <summary>Asks every open window of these processes to close, as its × does; the programs decide what happens next. Returns the ones asked.</summary>
    public static IReadOnlyCollection<int> AskToClose(IReadOnlyCollection<int> ids)
    {
        var windows = new List<nint>();
        var asked = new HashSet<int>();
        if (ids.Count == 0) return asked;
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && ProcessOf(window) is var id && ids.Contains(id)) { windows.Add(window); asked.Add(id); }
            return true;
        }, 0);
        foreach (var w in windows) PostMessageW(w, WmClose, 0, 0);
        return asked;
    }

    /// <summary>Only after the player held A on Force quit.</summary>
    public static void End(IReadOnlyCollection<ProcessEntry> processes)
    {
        foreach (var p in processes)
        {
            try
            {
                using var process = Process.GetProcessById(p.Id);
                if (process.ProcessName.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) process.Kill();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                if (ex is System.ComponentModel.Win32Exception) CrashLog.Note("Quit game", $"{p.Name} couldn't be ended: {ex.Message}");
            }
        }
    }

    private const uint SnapProcess = 2, QueryLimited = 0x1000, Terminate = 1, WmClose = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size, Usage, Id;
        public nint HeapId;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
    }

    private delegate bool EnumProc(nint window, nint data);

    [DllImport("kernel32.dll")] private static extern nint CreateToolhelp32Snapshot(uint flags, uint process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32NextW(nint snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(nint process, out long created, out long ended, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}
