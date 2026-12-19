using System.Diagnostics;
using System.Runtime.InteropServices;
using GameAtlas.Core.Amdnr;
using GameAtlas.Core.Display;
using GameAtlas.Core.FrameGen;
using Microsoft.Win32;

namespace GameAtlas.Broker;

/// <summary>
/// #340: the widget's AMDNR tab. Game Atlas never downloads AMDNR or its launcher: "Get AMDNR Launcher" opens the
/// official release page; a launcher the player saved is found in Downloads (or Game Atlas's ThirdParty\AMDNR folder),
/// opened through Explorer (unelevated, outside Game Atlas's package), and AMDNR's keys are sent to the game once
/// Game Bar closes.
/// </summary>
public sealed partial class BrokerSession
{
    private AmdnrDevice? _amdnrDevice;
    private string? _launcherPath;
    private AmdnrInGame? _amdnrInGame;
    /// <summary>A key to send to the game when Game Bar closes (Home or Insert).</summary>
    private ushort? _amdnrKey;
    private CancellationTokenSource? _menuKeys;

    private bool AmdnrShown => _amdnrDevice is { } d && AmdnrTab.Gate(d) != AmdnrGate.Hidden;

    /// <summary>Read each time the widget opens: the driver, the launcher and the game's folder can all change.</summary>
    private void ReadAmdnr()
    {
        try
        {
            _amdnrDevice = ReadDevice();
            if (!AmdnrShown) { _launcherPath = null; _amdnrInGame = null; return; }
            var folders = AmdnrTab.LauncherFolders(dataDir, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            _launcherPath = AmdnrTab.FindLauncher(folders, f => Directory.Exists(f) ? Directory.EnumerateFiles(f, "*.exe") : []);
            _amdnrInGame = _game is null ? null : AmdnrTab.InGame(GameFolders(),
                f => Directory.Exists(f) ? Directory.EnumerateFiles(f) : [],
                f => { try { return File.ReadAllText(f); } catch (Exception) { return null; } },
                FileVersion);
            Log.Write($"AMDNR: {AmdnrTab.Gate(_amdnrDevice)} ({_amdnrDevice.CpuName} / {_amdnrDevice.GpuName}, Adrenalin {_amdnrDevice.AdrenalinVersion ?? "?"}, " +
                $"HIP {(_amdnrDevice.HipRuntime ? "yes" : "no")}); launcher {(_launcherPath is null ? "not found" : "found")}; " +
                $"in game {(_amdnrInGame is null ? "no game" : _amdnrInGame.Installed ? _amdnrInGame.Version ?? "installed" : "not installed")}");
        }
        catch (Exception ex) { Log.Write($"AMDNR read failed: {ex.Message}"); }
    }

    private IEnumerable<string> GameFolders()
    {
        if (_exe?.Path is { } exe && Path.GetDirectoryName(exe) is { } dir) yield return dir;
        if (_game?.InstallDir is { Length: > 0 } install) yield return install;
    }

    private static string? FileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return (info.ProductVersion ?? info.FileVersion)?.Trim() is { Length: > 0 } v ? v : null;
        }
        catch (Exception) { return null; }
    }

    private static AmdnrDevice ReadDevice()
    {
        string? cpu = null, gpu = null, adrenalin = null;
        try { cpu = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string; }
        catch (Exception) { }
        try
        {
            using var display = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var name in display?.GetSubKeyNames() ?? [])
            {
                if (!name.All(char.IsDigit)) continue;
                using var key = display!.OpenSubKey(name);
                if (key?.GetValue("ProviderName") is not string provider || !provider.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase)) continue;
                gpu = key.GetValue("DriverDesc") as string ?? gpu;
                adrenalin = key.GetValue("RadeonSoftwareVersion") as string ?? adrenalin;
                if (gpu is not null) break;
            }
        }
        catch (Exception) { }
        var hip = File.Exists(Path.Combine(Environment.SystemDirectory, "amdhip64_7.dll"));
        return new AmdnrDevice(cpu, gpu, adrenalin, hip);
    }

    /// <summary>A on an AMDNR row.</summary>
    private void PressAmdnr(string row)
    {
        switch (row)
        {
            case AmdnrTab.GetId:
                Log.Write("AMDNR: opening the official release page");
                Shell(AmdnrTab.ReleasesUrl);
                _toast = "Release page opened on the desktop";
                break;
            case AmdnrTab.OpenId when _launcherPath is { } launcher && File.Exists(launcher):
                // Through Explorer: unelevated, and outside Game Atlas's package, so its data is the same as from Start.
                Log.Write("AMDNR: opening the launcher");
                Shell(launcher);
                _toast = "AMDNR Launcher opened on the desktop";
                break;
            case AmdnrTab.OpenId:
                ReadAmdnr();
                break;
            case AmdnrTab.ToggleId:
                _amdnrKey = AmdnrTab.HomeKey;
                _toast = "Neural Rendering toggles when you close Game Bar";
                break;
            case AmdnrTab.MenuId:
                _amdnrKey = AmdnrTab.InsertKey;
                _toast = "The AMDNR menu opens when you close Game Bar";
                break;
        }
    }

    /// <summary>Game Bar opened again: the menu keys stop (the widget has the controller now).</summary>
    private void AmdnrShownAgain()
    {
        _menuKeys?.Cancel();
        _menuKeys = null;
    }

    /// <summary>Game Bar closed: send the key the player chose, once the game is back in front.</summary>
    private void AmdnrHidden()
    {
        if (_amdnrKey is not { } key) return;
        _amdnrKey = null;
        var gamePid = LsHotkey.ProcessId((nint)_gameHwnd);
        if (gamePid == 0) { Log.Write("AMDNR: no game window for the key"); return; }
        bool IsGame(nint w) => LsHotkey.ProcessId(w) == gamePid;
        _ = Task.Run(async () =>
        {
            for (var i = 0; i < 20 && !LsHotkey.InFront(IsGame); i++) await Task.Delay(150);
            var sent = LsHotkey.PressIfInFront(key, IsGame);
            Log.Write($"AMDNR: {(key == AmdnrTab.HomeKey ? "Home" : "Insert")} {(sent ? "sent" : "not sent (the game isn't in front)")}");
            if (sent && key == AmdnrTab.InsertKey) StartMenuKeys(IsGame);
        });
    }

    /// <summary>
    /// While AMDNR's menu is open: D-pad → arrow keys, A → Enter, B closes the menu (Insert). Stops when the menu is
    /// closed, the game leaves the front, Game Bar opens, or after two minutes without a press.
    /// </summary>
    private void StartMenuKeys(Func<nint, bool> isGame)
    {
        _menuKeys?.Cancel();
        var cts = new CancellationTokenSource();
        _menuKeys = cts;
        _ = Task.Run(async () =>
        {
            var last = (ushort)0;
            var idle = Stopwatch.StartNew();
            try
            {
                while (!cts.IsCancellationRequested && idle.Elapsed < TimeSpan.FromMinutes(2))
                {
                    await Task.Delay(16, cts.Token);
                    if (!LsHotkey.InFront(isGame)) break;
                    var buttons = Pad();
                    var pressed = (ushort)(buttons & ~last);
                    last = buttons;
                    if (pressed == 0) continue;
                    idle.Restart();
                    if ((pressed & PadB) != 0) { LsHotkey.PressIfInFront(AmdnrTab.InsertKey, isGame); break; }
                    if ((pressed & PadUp) != 0) LsHotkey.PressIfInFront(0x26, isGame);
                    if ((pressed & PadDown) != 0) LsHotkey.PressIfInFront(0x28, isGame);
                    if ((pressed & PadLeft) != 0) LsHotkey.PressIfInFront(0x25, isGame);
                    if ((pressed & PadRight) != 0) LsHotkey.PressIfInFront(0x27, isGame);
                    if ((pressed & PadA) != 0) LsHotkey.PressIfInFront(0x0D, isGame);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Write($"AMDNR menu keys: {ex.Message}"); }
            Log.Write("AMDNR: menu keys stopped");
        });
    }

    private const ushort PadUp = 0x0001, PadDown = 0x0002, PadLeft = 0x0004, PadRight = 0x0008, PadA = 0x1000, PadB = 0x2000;

    /// <summary>The buttons held on any connected controller.</summary>
    private static ushort Pad()
    {
        ushort held = 0;
        for (uint i = 0; i < 4; i++)
            if (XInputGetState(i, out var state) == 0) held |= state.Buttons;
        return held;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint user, out XInputState state);

    /// <summary>#340: the AMDNR tab's title, notes and rows.</summary>
    private WidgetView WithAmdnr(WidgetView view)
    {
        if (!AmdnrShown || _amdnrDevice is not { } device) return view;
        var notes = new List<string> { AmdnrTab.RiskNote };
        var antiCheat = _model?.AntiCheat == true;
        if (antiCheat) notes.Add(AmdnrTab.AntiCheatNote);
        var facts = new AmdnrFacts(device, _launcherPath, _launcherPath is null ? null : FileVersion(_launcherPath), _game?.Title, _amdnrInGame, antiCheat);
        return view with
        {
            AmdnrTitle = AmdnrTab.Title,
            AmdnrCredit = AmdnrTab.Credit,
            AmdnrNotes = notes,
            AmdnrRows = AmdnrTab.Rows(facts),
        };
    }
}
