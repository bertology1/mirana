using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Updates;
using Windows.Services.Store;
using Windows.System;

namespace GameAtlas.App.Views;

/// <summary>
/// #324: shown in Settings › Updates (this control is no longer a page of its own: <see cref="Rows"/> and
/// <see cref="HeaderStatus"/> feed the Settings pane, <see cref="Changed"/> redraws it). One place for everything that keeps a gaming PC current: Game Atlas itself (Microsoft Store), Windows
/// Update, and graphics/handheld drivers. Searching happens here; installing Windows and driver updates is
/// handed to Windows Settings, which has the rights to do it (Game Atlas runs without admin), and vendor
/// driver tools are opened directly. Nothing installs or restarts without the user choosing it.
/// </summary>
public sealed partial class UpdatesView : UserControl, IInputView
{
    private SystemIntegration.UpdateCheck? _store;
    private IReadOnlyList<StorePackageUpdate> _storeUpdates = [];
    private double? _storeProgress;
    private IReadOnlyList<UpdateItem> _windows = [];
    private IReadOnlyList<UpdateItem> _drivers = [];
    private bool _restartPending;
    private bool _checking;
    private string? _windowsError;
    private DateTimeOffset? _checkedAt;

    public event Action? BackRequested;
    public event Action<string>? Toast;
    /// <summary>Asks MainWindow to confirm and restart the PC.</summary>
    public event Action? RestartRequested;
    /// <summary>True when something is waiting (an update or a restart): the dock shows a dot.</summary>
    public event Action<bool>? AttentionChanged;
    /// <summary>#324: the rows or the status changed (Settings › Updates redraws).</summary>
    public event Action? Changed;
    /// <summary>#325: "What's new in 0.27": open the notes in a sheet.</summary>
    public event Action? NotesRequested;

    public nint WindowHandle { get; set; }

    public UpdatesView()
    {
        InitializeComponent();
        Hints.SetHints(("X", "Check again"), ("B", "Back"), ("A", "Select"));
    }

    public bool NeedsAttention =>
        _store == SystemIntegration.UpdateCheck.Available || _windows.Count > 0 || _drivers.Count > 0 || _restartPending || TestNeedsAttention;

    /// <summary>#324: Settings › Updates' rows: Game Atlas, Windows Update, Drivers.</summary>
    public IEnumerable<OptionRow> Rows() => BuildRows();

    public bool Checking => _checking;

    /// <summary>Updates waiting: Game Atlas, each Windows and driver update, and a restart.</summary>
    public int WaitingCount =>
        (_store == SystemIntegration.UpdateCheck.Available || TestNeedsAttention ? 1 : 0) + _windows.Count + _drivers.Count + (_restartPending ? 1 : 0);

    /// <summary>#324: the accent line under Settings › Updates' title.</summary>
    public string HeaderStatus
    {
        get
        {
            if (_checking) return "Checking…";
            var at = _checkedAt is { } c ? $" · checked {c:t}" : "";
            var waiting = WaitingCount;
            if (waiting > 0) return (waiting == 1 ? "1 update waiting" : $"{waiting} updates waiting") + at;
            return _checkedAt is null ? "Not checked yet · X checks now" : "Everything is up to date" + at;
        }
    }

    /// <summary>X in Settings › Updates.</summary>
    public void CheckAgain()
    {
        if (_checking) return;
        App.Services.Sounds.Play(UiSound.Confirm);
        _ = CheckAsync();
    }

    /// <summary>Settings › Updates opened: the first time, check.</summary>
    public void CheckIfNeverChecked()
    {
        if (_checkedAt is null && !_checking) _ = CheckAsync();
    }

    public void OnShown()
    {
        Rebuild(resetFocus: true);
        if (_checkedAt is null && !_checking) _ = CheckAsync();
    }

    public void OnAction(GameAction action)
    {
        if (List.HandleAction(action)) return;
        switch (action)
        {
            case GameAction.X when !_checking: App.Services.Sounds.Play(UiSound.Confirm); _ = CheckAsync(); break;
            case GameAction.B: App.Services.Sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
        }
    }

    /// <summary>Checks the Store and Windows Update (searching needs no admin). Safe to call in the background.</summary>
    public async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        _windowsError = null;
        Rebuild();
        try
        {
            var storeTask = SystemIntegration.CheckStoreUpdatesAsync();
            var testTask = CheckTestBuildCoreAsync();
            var agent = App.Services.WindowsUpdate;
            if (agent.IsAvailable)
            {
                try
                {
                    var software = await agent.SearchAsync(UpdateKind.Software);
                    var drivers = await agent.SearchAsync(UpdateKind.Driver);
                    _windows = software.Select(UpdateMapper.Map).ToList();
                    _drivers = drivers.Select(UpdateMapper.Map).ToList();
                }
                catch (Exception)
                {
                    _windowsError = "Couldn't check Windows Update. Open Windows Update settings to check there.";
                }
                _restartPending = agent.RebootRequired;
            }
            (_store, _storeUpdates) = await storeTask;
            await testTask;
            _checkedAt = DateTimeOffset.Now;
        }
        finally
        {
            _checking = false;
            Rebuild();
            AttentionChanged?.Invoke(NeedsAttention);
        }
    }

    private IEnumerable<OptionRow> BuildRows()
    {
        // Game Atlas
        var version = $"Game Atlas {SystemIntegration.Version}";
        if (!SystemIntegration.IsStoreInstall)
        {
            foreach (var row in TestBuildRows(version)) yield return row;
        }
        else
        {
            var available = _store == SystemIntegration.UpdateCheck.Available;
            var (label, detail) = _storeProgress is { } p ? ($"Installing… {p:P0}", "Game Atlas restarts when the update is done.")
                : _store switch
                {
                    SystemIntegration.UpdateCheck.Available => ("Update Game Atlas", "A new version is ready from the Microsoft Store"),
                    SystemIntegration.UpdateCheck.UpToDate => (version, "Up to date" + (_checkedAt is { } checkedAt ? $" · checked {checkedAt:t}" : "")),
                    SystemIntegration.UpdateCheck.Failed => (version, "Couldn't reach the Microsoft Store · X checks again"),
                    _ => (version, _checking ? "Checking…" : "Updates come from the Microsoft Store"),
                };
            yield return new OptionRow("ga", label)
            {
                Section = "Game Atlas",
                Detail = detail,
                Glyph = available ? "\uE72C" : "\uE73E",
                GlyphColor = available ? Windows.UI.Color.FromArgb(255, 0xF5, 0xC5, 0x18) : _store == SystemIntegration.UpdateCheck.UpToDate ? Windows.UI.Color.FromArgb(255, 0x3F, 0xBF, 0x5A) : null,
                Value = available && _storeProgress is null ? "Update" : null,
                Help = "Updates come from the Microsoft Store.",
                Activate = available && _storeProgress is null ? InstallStoreUpdate : _storeProgress is null ? OpenStorePage : null,
                ActivateHint = available ? "Update" : "Microsoft Store",
            };
            yield return NotesRow();
        }

        // Windows Update
        yield return new OptionRow("wuStatus", _checking ? "Checking for updates…" : UpdatePolicy.Status(_windows.Count, _restartPending))
        {
            Section = "Windows Update",
            Detail = _windowsError ?? (_checkedAt is { } at ? $"Last checked {at:t}" : "Not checked yet"),
            Value = _restartPending ? "Restart" : null,
            Activate = _restartPending ? () => RestartRequested?.Invoke() : _checking ? null : () => _ = CheckAsync(),
            Help = _restartPending ? "Save your games first: restarting closes everything." : "X checks again.",
        };
        foreach (var u in _windows)
        {
            yield return new OptionRow($"wu-{u.Id}", u.Title)
            {
                Section = "Windows Update",
                Detail = Describe(u),
                Value = u.HandOffToSettings ? "Open" : "Install",
                Activate = () => Install(u),
                Help = u.HandOffToSettings
                    ? "Feature updates install from Windows Settings."
                    : "Installs from Windows Update settings, which has the rights to install it.",
            };
        }

        // Drivers
        var device = App.Services.Device.Value;
        foreach (var gpu in device.Gpus)
        {
            var tool = DeviceDetector.GpuTool(gpu.Vendor);
            yield return new OptionRow($"gpu-{gpu.Name}", gpu.Name)
            {
                Section = "Drivers",
                Detail = $"Driver {gpu.DriverVersion ?? "unknown"}" + (gpu.DriverDate is { } d ? $" · {d}" : "")
                         + (tool is null ? "" : $" · Check for new drivers in {tool.Name}"),
                Value = tool is null ? null : "Open",
                Activate = tool is null ? null : () => _ = OpenToolAsync(tool),
            };
        }
        if (DeviceDetector.OemTool(device) is { } oem)
        {
            yield return new OptionRow("oem", oem.Name)
            {
                Section = "Drivers",
                Detail = $"{oem.Purpose}" + (device.HandheldName is { } h ? $" for your {h}" : ""),
                Value = "Open",
                Activate = () => _ = OpenToolAsync(oem),
            };
        }
        foreach (var u in _drivers)
        {
            yield return new OptionRow($"drv-{u.Id}", u.Title)
            {
                Section = "Drivers",
                Detail = Describe(u),
                Value = "Install",
                Activate = () => Install(u),
                Help = "Driver updates install from Windows Update › Optional updates.",
            };
        }
        if (_drivers.Count == 0 && device.Gpus.Count == 0)
            yield return new OptionRow("drvNone", "No driver updates found") { Section = "Drivers" };
    }

    /// <summary>"What's new in 0.27": the installed version's notes, in a sheet.</summary>
    private OptionRow NotesRow() => new("notes", $"What's new in {GameAtlas.Core.Terms.AboutTexts.WhatsNewVersion}")
    {
        Section = "Game Atlas",
        Opens = true,
        Activate = () => NotesRequested?.Invoke(),
    };

    private void OpenStorePage()
    {
        try
        {
            var family = Windows.ApplicationModel.Package.Current.Id.FamilyName;
            _ = Launcher.LaunchUriAsync(new Uri($"ms-windows-store://pdp/?PFN={family}"));
        }
        catch (Exception) { Toast?.Invoke("Couldn't open the Microsoft Store."); }
    }

    private static string Describe(UpdateItem u) =>
        string.Join(" · ", new[] { u.Kb, u.SizeText, u.MayNeedRestart ? "may need a restart" : null, u.Optional ? "optional" : null }
            .Where(s => !string.IsNullOrEmpty(s)));

    private void Install(UpdateItem u)
    {
        var (onBattery, percent) = PowerInfo.Battery();
        var (allowed, message) = UpdatePolicy.CanInstall(onBattery, percent, u.SizeBytes);
        if (!allowed) { Toast?.Invoke(message!); return; }
        if (message is not null && u.SizeBytes > 500L * 1024 * 1024) Toast?.Invoke(message);
        var uri = u.Kind == UpdateKind.Driver ? "ms-settings:windowsupdate-optionalupdates"
            : u.HandOffToSettings ? "ms-settings:windowsupdate"
            : "ms-settings:windowsupdate-action";
        _ = Launcher.LaunchUriAsync(new Uri(uri));
    }

    private async void InstallStoreUpdate()
    {
        var (onBattery, percent) = PowerInfo.Battery();
        var (allowed, message) = UpdatePolicy.CanInstall(onBattery, percent, 0);
        if (!allowed) { Toast?.Invoke(message!); return; }
        _storeProgress = 0;
        Rebuild();
        var ok = await SystemIntegration.InstallStoreUpdatesAsync(_storeUpdates, WindowHandle,
            p => DispatcherQueue.TryEnqueue(() => { _storeProgress = p; Rebuild(); }));
        _storeProgress = null;
        if (!ok) Toast?.Invoke("The update didn't finish. Try again, or update from the Microsoft Store.");
        else { _store = SystemIntegration.UpdateCheck.UpToDate; _storeUpdates = []; }
        Rebuild();
        AttentionChanged?.Invoke(NeedsAttention);
    }

    /// <summary>Opens the vendor's app if it's installed, otherwise its download page.</summary>
    private async Task OpenToolAsync(VendorTool tool)
    {
        try
        {
            var exe = tool.ExeCandidates.FirstOrDefault(File.Exists);
            if (exe is not null)
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                return;
            }
            if (tool.AppsFolderId is { } id)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{id}") { UseShellExecute = true });
                return;
            }
            Toast?.Invoke($"{tool.Name} isn't installed. Opening its download page.");
            await Launcher.LaunchUriAsync(new Uri(tool.WebUrl));
        }
        catch (Exception)
        {
            Toast?.Invoke($"Couldn't open {tool.Name}.");
        }
    }

    private void Rebuild(bool resetFocus = false)
    {
        StatusText.Text = HeaderStatus;
        List.SetRows(BuildRows(), resetFocus);
        Changed?.Invoke();
    }
}
