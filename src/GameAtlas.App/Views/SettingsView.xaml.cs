using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using Windows.Services.Store;
using Windows.Storage.Pickers;

namespace GameAtlas.App.Views;

public sealed partial class SettingsView : UserControl, IInputView
{
    private GameAtlasSettings _settings = new();
    private GameLibrary _library = GameLibrary.Empty;
    private bool _syncing;
    private bool? _startWithWindows;
    private string _updateLabel = "Check for updates";
    private string? _updateDetail;
    private IReadOnlyList<StorePackageUpdate> _pendingUpdates = [];
    private bool _busy;

    public event Action? BackRequested;
    public event Action? SyncRequested;
    public event Action? ExitRequested;
    public event Action<GameAtlasSettings>? SettingsChanged;
    public event Action<string>? Toast;
    /// <summary>Asks MainWindow to prompt for the user's own SteamGridDB key.</summary>
    public event Action? ApiKeyRequested;
    /// <summary>Opens the Lossless Scaling page for the defaults new games start from.</summary>
    public event Action? LosslessDefaultsRequested;

    /// <summary>Window handle, needed to show Store update prompts and the file picker.</summary>
    public nint WindowHandle { get; set; }

    public SettingsView()
    {
        InitializeComponent();
        Hints.SetHints(("◀▶", "Change"), ("B", "Back"), ("A", "Select"));
    }

    public void Update(GameAtlasSettings settings, GameLibrary library, bool syncing)
    {
        (_settings, _library, _syncing) = (settings, library, syncing);
        Rebuild();
    }

    public async void OnShown()
    {
        Rebuild(resetFocus: true);
        _startWithWindows = await SystemIntegration.GetStartWithWindowsAsync();
        Rebuild();
    }

    public void OnAction(GameAction action)
    {
        if (List.HandleAction(action)) return;
        if (action is GameAction.B or GameAction.Menu)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }

    private void Change(GameAtlasSettings next) => SettingsChanged?.Invoke(next);

    private static string OnOff(bool on) => on ? "On" : "Off";

    private IEnumerable<OptionRow> BuildRows()
    {
        var s = _settings;
        var synced = _library.SyncedAt is { } t ? $"Last synced {t.ToLocalTime():g}" : "Never synced";
        yield return new OptionRow("sync", _syncing ? "Syncing…" : "Sync library now")
        {
            Section = "Library", Detail = synced, Activate = _syncing ? null : () => SyncRequested?.Invoke(),
        };
        foreach (var store in Enum.GetValues<StoreId>())
        {
            var on = s.IsEnabled(store);
            var r = _library.Results.FirstOrDefault(x => x.Store == store);
            void Flip() => Change(s with { EnabledStores = new(s.EnabledStores) { [store] = !on } });
            yield return new OptionRow($"store-{store}", store.Display())
            {
                Section = "Library",
                Detail = !on ? "Not synced" : r is null ? "Not synced yet" : r.Ok ? $"{r.Count} installed games" : r.Error,
                Value = OnOff(on), Activate = Flip, Adjust = _ => Flip(),
            };
        }

        // Home screen
        BackdropMode[] modes = [BackdropMode.On, BackdropMode.Dimmed, BackdropMode.Off];
        yield return new OptionRow("backdrop", "Backdrop")
        {
            Section = "Home screen",
            Detail = "The selected game's artwork fills the screen.",
            Value = s.Backdrop.ToString(),
            Adjust = d => Change(s with { Backdrop = modes[(Array.IndexOf(modes, s.Backdrop) + Math.Sign(d) + modes.Length) % modes.Length] }),
        };
        yield return new OptionRow("splash", "Launch splash screen")
        {
            Section = "Home screen",
            Detail = "Shows the game's artwork while it starts.",
            Value = OnOff(s.LaunchSplash),
            Activate = () => Change(s with { LaunchSplash = !s.LaunchSplash }),
            Adjust = _ => Change(s with { LaunchSplash = !s.LaunchSplash }),
        };

        // Sounds
        yield return new OptionRow("sounds", "Navigation sounds")
        {
            Section = "Sounds",
            Detail = "Sounds stop while a game is running, and follow the system volume and mute.",
            Value = OnOff(s.Sounds.Enabled),
            Activate = () => Change(s with { Sounds = s.Sounds with { Enabled = !s.Sounds.Enabled } }),
            Adjust = _ => Change(s with { Sounds = s.Sounds with { Enabled = !s.Sounds.Enabled } }),
        };
        yield return new OptionRow("volume", "Volume")
        {
            Section = "Sounds",
            Enabled = s.Sounds.Enabled,
            Value = $"{Math.Round(s.Sounds.Volume * 100)}%",
            Help = "Left/right: 10% steps. LB/RB: 0% or 100%.",
            Adjust = d =>
            {
                var v = Math.Abs(d) >= 10 ? (d > 0 ? 1 : 0) : Math.Round(Math.Clamp(s.Sounds.Volume + d * 0.1, 0, 1), 1);
                Change(s with { Sounds = s.Sounds with { Volume = v } });
                App.Services.Sounds.Play(UiSound.Confirm); // preview
            },
        };

        // Artwork
        var keyDetail = ApiKeyVault.HasUserKey ? "Using your own key."
            : App.Services.Artwork.Client.IsAvailable ? "Using Game Atlas's built-in access. Add your own key to use it instead."
            : "This build has no SteamGridDB access. Add your own free key from steamgriddb.com to use artwork features.";
        yield return new OptionRow("autoArt", "Fill in missing artwork")
        {
            Section = "Artwork",
            Detail = "Looks up covers, backgrounds and logos on SteamGridDB for games that have none.",
            Value = OnOff(s.Artwork.AutoFill),
            Activate = () => Change(s with { Artwork = s.Artwork with { AutoFill = !s.Artwork.AutoFill } }),
            Adjust = _ => Change(s with { Artwork = s.Artwork with { AutoFill = !s.Artwork.AutoFill } }),
        };
        yield return new OptionRow("flagged", "Hide flagged images")
        {
            Section = "Artwork",
            Detail = "Hides images SteamGridDB marks as NSFW, humor or epilepsy-triggering.",
            Value = OnOff(s.Artwork.HideFlagged),
            Activate = () => Change(s with { Artwork = s.Artwork with { HideFlagged = !s.Artwork.HideFlagged } }),
            Adjust = _ => Change(s with { Artwork = s.Artwork with { HideFlagged = !s.Artwork.HideFlagged } }),
        };
        yield return new OptionRow("apiKey", ApiKeyVault.HasUserKey ? "Change or remove your SteamGridDB API key" : "Use your own SteamGridDB API key")
        {
            Section = "Artwork",
            Detail = keyDetail,
            Help = "Advanced. Your key is stored encrypted in Windows' Credential Locker and is never shown.",
            Activate = () => ApiKeyRequested?.Invoke(),
        };

        // Lossless Scaling
        var lsExe = App.Services.LosslessExe;
        if (lsExe is null)
        {
            yield return new OptionRow("lsMissing", "Lossless Scaling isn't installed")
            {
                Section = "Lossless Scaling",
                Detail = "Install it from Steam to set it up for each game from Game Atlas, or choose where it is.",
                Activate = PickLosslessExe,
            };
        }
        else
        {
            var ls = s.Lossless;
            yield return new OptionRow("lsDefaults", "Default settings for games")
            {
                Section = "Lossless Scaling",
                Detail = "Where each game's Lossless Scaling settings start. Turn it on per game from the game's options (Y).",
                Activate = () => LosslessDefaultsRequested?.Invoke(),
            };
            yield return new OptionRow("lsClose", "Close Lossless Scaling when you return")
            {
                Section = "Lossless Scaling",
                Detail = "Closes it when you come back to Game Atlas, if Game Atlas started it.",
                Value = OnOff(ls.CloseOnReturn),
                Activate = () => Change(s with { Lossless = ls with { CloseOnReturn = !ls.CloseOnReturn } }),
                Adjust = _ => Change(s with { Lossless = ls with { CloseOnReturn = !ls.CloseOnReturn } }),
            };
            yield return new OptionRow("lsDelay", "Scaling delay")
            {
                Section = "Lossless Scaling",
                Detail = "How long Lossless Scaling waits after the game's window appears before it starts scaling.",
                Value = $"{ls.AutoScaleDelay} s",
                Adjust = d => Change(s with { Lossless = ls with { AutoScaleDelay = Math.Clamp(ls.AutoScaleDelay + (Math.Abs(d) >= 10 ? Math.Sign(d) * 5 : d), 0, 30) } }),
            };
            yield return new OptionRow("lsPath", "Lossless Scaling location")
            {
                Section = "Lossless Scaling",
                Detail = lsExe,
                Activate = PickLosslessExe,
            };
        }

        yield return new OptionRow("startup", "Start Game Atlas when Windows starts")
        {
            Section = "System",
            Detail = _startWithWindows is null ? "Available when Game Atlas is installed as a package" : null,
            Value = _startWithWindows switch { true => "On", false => "Off", null => null },
            Activate = _startWithWindows is null ? null : ToggleStartup,
        };
        yield return new OptionRow("home", "Xbox full screen home app")
        {
            Section = "System",
            Detail = SystemIntegration.SupportsFullScreenExperience
                ? "Choose Game Atlas in Settings › Gaming › Full screen experience › Home app."
                : "Needs Windows 11 version 24H2 or later.",
            Value = SystemIntegration.SupportsFullScreenExperience ? "Available" : null,
        };
        yield return new OptionRow("exit", "Exit Game Atlas") { Section = "System", Activate = () => ExitRequested?.Invoke() };

        yield return new OptionRow("update", _updateLabel)
        {
            Section = "About",
            Detail = _updateDetail ?? $"Game Atlas {SystemIntegration.Version}",
            Activate = _busy ? null : CheckOrInstallUpdates,
        };
    }

    private async void PickLosslessExe()
    {
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            picker.FileTypeFilter.Add(".exe");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;
            if (!file.Name.Equals(LosslessScalingService.ProcessName + ".exe", StringComparison.OrdinalIgnoreCase))
            {
                Toast?.Invoke("That isn't LosslessScaling.exe.");
                return;
            }
            Change(_settings with { Lossless = _settings.Lossless with { ExePathOverride = file.Path } });
        }
        catch (Exception)
        {
            Toast?.Invoke("Couldn't open the file picker.");
        }
    }

    private async void ToggleStartup()
    {
        var result = await SystemIntegration.SetStartWithWindowsAsync(_startWithWindows != true);
        if (result is null) Toast?.Invoke("Windows didn't allow it. Check Settings › Apps › Startup.");
        _startWithWindows = result ?? _startWithWindows;
        Rebuild();
    }

    private async void CheckOrInstallUpdates()
    {
        _busy = true;
        if (_pendingUpdates.Count > 0)
        {
            _updateLabel = "Installing update…";
            Rebuild();
            var ok = await SystemIntegration.InstallStoreUpdatesAsync(_pendingUpdates, WindowHandle);
            if (!ok) Toast?.Invoke("The update didn't finish. Try again from the Microsoft Store.");
            _pendingUpdates = [];
            _updateLabel = "Check for updates";
        }
        else
        {
            _updateLabel = "Checking for updates…";
            Rebuild();
            var (result, updates) = await SystemIntegration.CheckStoreUpdatesAsync();
            _pendingUpdates = updates;
            (_updateLabel, _updateDetail) = result switch
            {
                SystemIntegration.UpdateCheck.Available => ("Install update", $"Game Atlas {SystemIntegration.Version} · a new version is available"),
                SystemIntegration.UpdateCheck.UpToDate => ("Check for updates", $"Game Atlas {SystemIntegration.Version} · up to date"),
                SystemIntegration.UpdateCheck.NotFromStore => ("Check for updates", $"Game Atlas {SystemIntegration.Version} · updates arrive through the Microsoft Store"),
                _ => ("Check for updates", $"Game Atlas {SystemIntegration.Version} · couldn't reach the Microsoft Store"),
            };
        }
        _busy = false;
        Rebuild();
    }

    private void Rebuild(bool resetFocus = false) => List.SetRows(BuildRows(), resetFocus);
}
