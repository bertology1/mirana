using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;
using GameAtlas.Core.Art;
using GameAtlas.Core.Profile;
using Windows.Storage.Pickers;

namespace GameAtlas.App.Views;

public sealed partial class SettingsView : UserControl, IInputView
{
    private GameAtlasSettings _settings = new();
    private GameLibrary _library = GameLibrary.Empty;
    private bool _syncing;
    private bool? _startWithWindows;
    private ProfileInfo? _profile;

    public event Action? BackRequested;
    public event Action? SyncRequested;
    /// <summary>Library › Clear saved artwork (#64).</summary>
    public event Action? ClearArtworkRequested;
    public event Action? ExitRequested;
    public event Action<GameAtlasSettings>? SettingsChanged;
    public event Action<string>? Toast;
    /// <summary>Asks MainWindow to prompt for the user's own key for a service.</summary>
    public event Action<OnlineService>? ApiKeyRequested;
    public event Action? UpdatesRequested;
    /// <summary>Opens the Lossless Scaling page for the defaults new games start from.</summary>
    public event Action? LosslessDefaultsRequested;

    /// <summary>Window handle, needed to show Store update prompts and the file picker.</summary>
    public nint WindowHandle { get; set; }

    public SettingsView()
    {
        InitializeComponent();
        Hints.SetHints(("◀▶", "Change"), ("B", "Back"), ("A", "Select"));
    }

    public void Update(GameAtlasSettings settings, GameLibrary library, bool syncing, ProfileInfo? profile)
    {
        (_settings, _library, _syncing, _profile) = (settings, library, syncing, profile);
        Rebuild();
    }

    /// <summary>Opens with focus on a row, e.g. "profile" from the home screen's profile picture.</summary>
    public void FocusRow(string key) => List.FocusKey(key);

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
        foreach (var row in ProfileRows(s)) yield return row;
        foreach (var row in AccountRows(s)) yield return row;
        var synced = _library.SyncedAt is { } t ? $"Last synced {t.ToLocalTime():g}" : "Never synced";
        yield return new OptionRow("sync", _syncing ? "Syncing…" : "Sync library now")
        {
            Section = "Library", Detail = synced, Activate = _syncing ? null : () => SyncRequested?.Invoke(),
        };
        yield return new OptionRow("clear-art", "Clear saved artwork")
        {
            Section = "Library",
            Detail = "Deletes the artwork saved on this PC, except images you picked. The next sync saves it again.",
            Activate = _syncing ? null : () => ClearArtworkRequested?.Invoke(),
        };
        foreach (var store in Enum.GetValues<StoreId>())
        {
            var on = s.IsEnabled(store);
            var r = _library.Results.FirstOrDefault(x => x.Store == store);
            void Flip() => Change(s with { EnabledStores = new(s.EnabledStores) { [store] = !on } });
            yield return new OptionRow($"store-{store}", "")
            {
                Section = "Library", Store = store,
                Detail = !on ? "Not synced" : r is null ? "Not synced yet" : r.Ok ? $"{r.Count} installed {(r.Count == 1 ? "game" : "games")}" : r.Error,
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
        yield return new OptionRow("motion", "Backdrop motion")
        {
            Section = "Home screen",
            Detail = "The artwork drifts slowly. Stops by itself, and never runs on battery saver, during games or with Windows animation effects off.",
            Value = OnOff(s.BackdropMotion),
            Enabled = s.Backdrop != BackdropMode.Off,
            Activate = () => Change(s with { BackdropMotion = !s.BackdropMotion }),
            Adjust = _ => Change(s with { BackdropMotion = !s.BackdropMotion }),
        };
        VignetteStrength[] vignettes = [VignetteStrength.Off, VignetteStrength.Subtle, VignetteStrength.Strong];
        yield return new OptionRow("vignette", "Vignette")
        {
            Section = "Home screen",
            Detail = "Darkens the artwork's edges so the text and tiles stand out.",
            Value = s.Vignette.ToString(),
            Enabled = s.Backdrop != BackdropMode.Off,
            Adjust = d => Change(s with { Vignette = vignettes[Math.Clamp(Array.IndexOf(vignettes, s.Vignette) + Math.Sign(d), 0, 2)] }),
            Activate = () => Change(s with { Vignette = vignettes[(Array.IndexOf(vignettes, s.Vignette) + 1) % 3] }),
        };
        yield return new OptionRow("splash", "Launch splash screen")
        {
            Section = "Home screen",
            Detail = "Shows the game's artwork while it starts.",
            Value = OnOff(s.LaunchSplash),
            Activate = () => Change(s with { LaunchSplash = !s.LaunchSplash }),
            Adjust = _ => Change(s with { LaunchSplash = !s.LaunchSplash }),
        };

        // Accessibility (#17, #25)
        double[] sizes = [1.0, 1.25, 1.5];
        var sizeIndex = Math.Max(0, Array.FindIndex(sizes, x => Math.Abs(x - s.TextScale) < 0.01));
        yield return new OptionRow("textSize", "Text size")
        {
            Section = "Accessibility",
            Detail = "Makes all text bigger. Screens rearrange to fit.",
            Value = $"{Math.Round(sizes[sizeIndex] * 100)}%",
            Adjust = d => Change(s with { TextScale = sizes[Math.Clamp(sizeIndex + Math.Sign(d), 0, 2)] }),
            Activate = () => Change(s with { TextScale = sizes[(sizeIndex + 1) % 3] }),
        };
        yield return new OptionRow("reduceMotion", "Reduce motion")
        {
            Section = "Accessibility",
            Detail = "Turns off fades, slides, zooms and the backdrop's drift. Windows' Animation effects setting also turns them off.",
            Value = OnOff(s.ReduceMotion),
            Activate = () => Change(s with { ReduceMotion = !s.ReduceMotion }),
            Adjust = _ => Change(s with { ReduceMotion = !s.ReduceMotion }),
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
        foreach (var row in ServiceRows()) yield return row;

        // Lossless Scaling
        var lsExe = App.Services.LosslessExe;
        if (lsExe is null)
        {
            yield return new OptionRow("lsMissing", "Lossless Scaling isn't installed")
            {
                Section = "Lossless Scaling",
                Detail = "Install Lossless Scaling to set it up for each game from Game Atlas, or choose where it is.",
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
        GameAtlas.Core.Diagnostics.CrashReportMode[] crashModes =
            [GameAtlas.Core.Diagnostics.CrashReportMode.Ask, GameAtlas.Core.Diagnostics.CrashReportMode.Always, GameAtlas.Core.Diagnostics.CrashReportMode.Never];
        var canReport = CrashReporter.CanSend;
        yield return new OptionRow("crashReports", "Crash reports")
        {
            Section = "System",
            Detail = !canReport ? "Not available in this build."
                : s.CrashReports switch
                {
                    GameAtlas.Core.Diagnostics.CrashReportMode.Always => "Sent automatically after a crash. No names, accounts, game titles, folders or keys.",
                    GameAtlas.Core.Diagnostics.CrashReportMode.Never => "Never sent. Details stay in crash.txt on this PC.",
                    _ => "After a crash, Game Atlas asks before sending a report. You can see exactly what's in it first.",
                },
            Value = !canReport ? null : s.CrashReports switch
            {
                GameAtlas.Core.Diagnostics.CrashReportMode.Always => "Always send",
                GameAtlas.Core.Diagnostics.CrashReportMode.Never => "Never",
                _ => "Ask",
            },
            Enabled = canReport,
            Adjust = d => Change(s with { CrashReports = crashModes[Math.Clamp(Array.IndexOf(crashModes, s.CrashReports) + Math.Sign(d), 0, 2)] }),
            Activate = () => Change(s with { CrashReports = crashModes[(Array.IndexOf(crashModes, s.CrashReports) + 1) % 3] }),
        };
        yield return new OptionRow("exit", "Exit Game Atlas") { Section = "System", Activate = () => ExitRequested?.Invoke() };

        yield return new OptionRow("updates", "Updates")
        {
            Section = "About",
            Detail = $"Game Atlas {SystemIntegration.Version} · Game Atlas, Windows and driver updates",
            Activate = () => UpdatesRequested?.Invoke(),
        };
        yield return new OptionRow("creditRawg", "Data from RAWG.io")
        {
            Section = "About",
            Detail = "Game descriptions, genres, release dates and Metacritic scores come from RAWG.io.",
        };
        yield return new OptionRow("creditSgdb", "Artwork from SteamGridDB")
        {
            Section = "About",
            Detail = "Covers, backgrounds, logos and icons for games without their own come from SteamGridDB.",
        };
        yield return new OptionRow("trademarks", "Trademarks")
        {
            Section = "About",
            Detail = "Steam and the Steam logo are trademarks and/or registered trademarks of Valve Corporation. "
                + "Xbox is a trademark of the Microsoft group of companies. Epic Games is a trademark of Epic Games, Inc. "
                + "GOG and GOG.com are trademarks of CD PROJEKT S.A. Game Atlas is not affiliated with or endorsed by these companies; "
                + "game names and artwork belong to their owners.",
        };
    }

    private IEnumerable<OptionRow> ProfileRows(GameAtlasSettings s)
    {
        var profile = App.Services.Profile;
        var p = s.Profile;
        var current = p.Source ?? _profile?.Source;
        var initials = _profile?.Initials ?? "";
        foreach (var c in profile.Candidates(p))
        {
            var chosen = c.Available && current == c.Source && (c.Source != ProfileSource.Custom || c.Image is not null);
            var source = c.Source;
            yield return new OptionRow($"profile-{c.Source}", c.Source == ProfileSource.Steam ? "" : c.Label)
            {
                Section = "Profile",
                Detail = c.Available ? (c.Reason ?? c.DisplayName) : c.Reason,
                Enabled = c.Available,
                Image = c.Image is { } img && !img.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? img : null,
                Initials = c.Available ? (c.DisplayName is { } n ? new ProfileInfo(null, null, n).Initials : initials) : null,
                Value = chosen ? "In use" : null,
                Activate = !c.Available ? null
                    : source == ProfileSource.Custom ? PickProfilePicture
                    : () => Change(s with { Profile = p with { Source = source } }),
                Store = source == ProfileSource.Steam ? StoreId.Steam : null,
                Help = source == ProfileSource.Steam ? "Uses the avatar the store app saved on this PC, or your public profile picture there." : null,
            };
        }
        yield return new OptionRow("profile-auto", "Choose automatically")
        {
            Section = "Profile",
            Detail = "Windows account picture, then your store profile picture, then your initials.",
            Value = p.Source is null ? "In use" : null,
            Activate = () => Change(s with { Profile = p with { Source = null } }),
        };
        yield return new OptionRow("profile-name", "Show my name on the home screen")
        {
            Section = "Profile",
            Detail = _profile?.DisplayName,
            Value = OnOff(p.ShowName),
            Activate = () => Change(s with { Profile = p with { ShowName = !p.ShowName } }),
            Adjust = _ => Change(s with { Profile = p with { ShowName = !p.ShowName } }),
        };
    }

    /// <summary>
    /// Settings › Accounts (#31): Steam follows the Steam app's sign-in, GOG reads GOG Galaxy's library; nothing is
    /// signed in to here. Epic and Xbox show their installed games now; owned games come later.
    /// </summary>
    private IEnumerable<OptionRow> AccountRows(GameAtlasSettings s)
    {
        foreach (var store in Enum.GetValues<StoreId>())
        {
            var account = _library.Accounts.FirstOrDefault(a => a.Store == store)
                ?? new StoreAccount(store, store is StoreId.Steam or StoreId.Gog ? AccountState.Off : AccountState.ComingLater,
                    Detail: store is StoreId.Steam or StoreId.Gog ? "Sync to check" : "Owned games coming later. Installed games show now.");
            if (account.State == AccountState.ComingLater)
            {
                yield return new OptionRow($"account-{store}", "")
                {
                    Section = "Accounts", Store = store, Value = "Coming later", Enabled = false,
                    Reason = "Owned games come in a later update. Installed games already show.",
                };
                continue;
            }

            var showing = s.ShowsOwned(store);
            var (value, detail, action, help) = account.State switch
            {
                AccountState.Connected => ("Connected",
                    $"{account.Name} · {account.Owned} {(account.Owned == 1 ? "game" : "games")} owned",
                    (Action?)(() => SyncRequested?.Invoke()),
                    "A refreshes the list. Game Atlas reads it from the store's app on this PC and never sees your password."),
                AccountState.NotSignedIn => ("Not signed in", account.Detail,
                    () => Open(store == StoreId.Steam ? "steam://open/main" : "goggalaxy://openGalaxy"),
                    "A opens the store's app so you can sign in. Game Atlas picks it up on the next sync."),
                AccountState.AppNotInstalled => ("Not installed", account.Detail,
                    () => Open(store == StoreId.Steam ? "https://store.steampowered.com/about/" : "https://www.gog.com/galaxy"),
                    "A opens the download page."),
                AccountState.Error => ("Problem", account.Detail, () => SyncRequested?.Invoke(), "A tries again."),
                _ => (showing ? "Not synced yet" : "Hidden", showing ? "Sync to check" : "Games you own but haven't installed are hidden.",
                    (Action?)(() => SyncRequested?.Invoke()), null),
            };
            yield return new OptionRow($"account-{store}", "")
            {
                Section = "Accounts", Store = store, Value = value, Detail = detail, Help = help,
                Activate = _syncing ? null : action,
                Reason = _syncing ? "Syncing…" : null,
                Enabled = s.IsEnabled(store) && !_syncing,
            };
            if (!s.IsEnabled(store)) continue;
            void Flip() => Change(s with { OwnedGames = new(s.OwnedGames) { [store] = !showing } });
            yield return new OptionRow($"owned-{store}", "Show games you haven't installed")
            {
                Section = "Accounts", Store = store,
                Value = OnOff(showing), Activate = Flip, Adjust = _ => Flip(),
                Modified = !showing, Reset = showing ? null : Flip,
            };
        }
    }

    private void Open(string uri)
    {
        try { _ = Windows.System.Launcher.LaunchUriAsync(new Uri(uri)); }
        catch (Exception) { Toast?.Invoke("Couldn't open it."); }
    }

    private IEnumerable<OptionRow> ServiceRows()
    {
        foreach (var (service, name, vault, status, available, purpose) in new[]
        {
            (OnlineService.SteamGridDb, "SteamGridDB", ApiKeyVault.SteamGridDb, App.Services.Artwork.Client.LastStatus,
                App.Services.Artwork.Client.IsAvailable, "artwork"),
            (OnlineService.Rawg, "RAWG", ApiKeyVault.Rawg, App.Services.Details.Client.LastStatus,
                App.Services.Details.Client.IsAvailable, "game details"),
        })
        {
            var detail = !available ? $"Not set up in this build: add your own free key to get {purpose}."
                : ServiceMessages.Line(status, name) is { } problem ? problem
                : vault.HasUserKey ? "Using your own key."
                : "Using Game Atlas's built-in access.";
            yield return new OptionRow($"key-{service}", vault.HasUserKey ? $"Change or remove your {name} API key" : $"Use your own {name} API key")
            {
                Section = "Online services",
                Detail = detail,
                Value = !available || status == SgdbStatus.InvalidKey || status == SgdbStatus.NoKey ? "Needs a key" : status == SgdbStatus.Ok ? "Working" : null,
                Help = "Your key is stored encrypted in Windows' Credential Locker and is never shown.",
                Activate = () => ApiKeyRequested?.Invoke(service),
            };
        }
    }

    private async void PickProfilePicture()
    {
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }) picker.FileTypeFilter.Add(ext);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;
            Change(_settings with { Profile = _settings.Profile with { Source = ProfileSource.Custom, CustomImage = file.Path } });
        }
        catch (Exception)
        {
            Toast?.Invoke("Couldn't open the file picker.");
        }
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

    private void Rebuild(bool resetFocus = false) => List.SetRows(BuildRows(), resetFocus);
}
