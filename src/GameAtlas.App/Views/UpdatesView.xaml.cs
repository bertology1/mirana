using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Updates;
using Windows.Services.Store;
using Windows.System;

namespace GameAtlas.App.Views;

/// <summary>
/// One place for everything that keeps a gaming PC current: Game Atlas itself (Microsoft Store), Windows
/// Update, and graphics/handheld drivers. Searching happens here; installing Windows and driver updates is
/// handed to Windows Settings, which has the rights to do it (Game Atlas runs without admin), and vendor
/// driver tools are opened directly. Nothing installs or restarts without the user choosing it.
/// </summary>
public sealed partial class UpdatesView : UserControl, IInputView
{
    public const string ReleaseNotes =
        "Home shows your games along the top with details below — genres, release year, Metacritic, your play time and a short description (More with Y), from RAWG.io. " +
        "Your profile picture from Windows or your store profile in the top bar. This Updates page. The artwork picker explains SteamGridDB problems and has a darker, clearer layout. " +
        "Backgrounds drift slowly (Ken Burns), and the launch screen shows the game's art full screen.";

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

    public nint WindowHandle { get; set; }

    public UpdatesView()
    {
        InitializeComponent();
        Hints.SetHints(("X", "Check again"), ("B", "Back"), ("A", "Select"));
    }

    public bool NeedsAttention =>
        _store == SystemIntegration.UpdateCheck.Available || _windows.Count > 0 || _drivers.Count > 0 || _restartPending;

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
            case GameAction.B or GameAction.Menu: App.Services.Sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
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
            yield return new OptionRow("ga", version)
            {
                Section = "Game Atlas",
                Detail = "Test build: updates via CI artifact. Store installs update through the Microsoft Store.",
            };
        }
        else
        {
            var (label, detail) = _storeProgress is { } p ? ($"Installing… {p:P0}", "Game Atlas restarts when the update is done.")
                : _store switch
                {
                    SystemIntegration.UpdateCheck.Available => ("Install the Game Atlas update", "A new version is ready from the Microsoft Store."),
                    SystemIntegration.UpdateCheck.UpToDate => (version, "Up to date"),
                    SystemIntegration.UpdateCheck.Failed => (version, "Couldn't reach the Microsoft Store."),
                    _ => (version, _checking ? "Checking…" : "Not checked yet"),
                };
            yield return new OptionRow("ga", label)
            {
                Section = "Game Atlas",
                Detail = detail,
                Value = _store == SystemIntegration.UpdateCheck.Available && _storeProgress is null ? "Update" : null,
                Activate = _store == SystemIntegration.UpdateCheck.Available && _storeProgress is null ? InstallStoreUpdate : null,
            };
        }
        yield return new OptionRow("notes", $"What's new in {SystemIntegration.Version}") { Section = "Game Atlas", Detail = ReleaseNotes };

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
        StatusText.Text = _checking ? "Checking…" : NeedsAttention ? "Updates are waiting" : _checkedAt is null ? "" : "Everything is up to date";
        List.SetRows(BuildRows(), resetFocus);
    }
}
