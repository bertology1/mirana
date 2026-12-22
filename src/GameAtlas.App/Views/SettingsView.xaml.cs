using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Updates;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Art;
using GameAtlas.Core.Profile;
using Windows.Storage.Pickers;
using Windows.UI;

namespace GameAtlas.App.Views;

public sealed partial class SettingsView : UserControl, IInputView
{
    /// <summary>A category in the rail (#57) and the row sections it shows.</summary>
    private sealed record Category(string Name, string Glyph, string Text, string[] Sections, bool KeepFirstHeader = false);

    private static int IndexOf(string name) => Array.FindIndex(Categories, c => c.Name == name);

    // #327: seven categories, grouped by what people come to do; nothing was removed, only moved.
    private static readonly Category[] Categories =
    [
        new("Accounts & profile", "\uE77B", "Who you are on the Home screen, and which stores Game Atlas reads your games from.", []),
        new("Library", "\uF0E2", "Stores, sync and Other platforms.", ["Library", "Other platforms", "Your launchers", "Good to know"]),
        new("Appearance", "\uE790", "Home screen, artwork, text and motion.", ["Home screen", "Artwork", "Text & motion", "Accessibility"], KeepFirstHeader: true),
        new("For You", "\uE734", "Suggestions, release reminders and where For You's numbers come from. Worked out on this handheld.", ["For You", "Data sources"]),
        new("Game improvements", "\uE7F4", "Game Bar controls and frame generation, set per game.", ["Game improvements", "Frame Generation"]),
        new("System", "\uE713", "Controls, sounds, notifications, start-up and the small print.",
            ["Controls", "Sounds", "Notifications", "Start-up and crash reports", "About Game Atlas", "Exit"], KeepFirstHeader: true),
        new("Updates", "\uE72C", "Game Atlas, Windows and drivers. Nothing installs or restarts unless you choose it.",
            ["Game Atlas", "Windows Update", "Drivers"], KeepFirstHeader: true), // #324
    ];

    private GameAtlasSettings _settings = new();
    private GameLibrary _library = GameLibrary.Empty;
    private bool _syncing;
    private bool? _startWithWindows;
    private ProfileInfo? _profile;
    private int _category;
    /// <summary>False: focus is on the category rail. True: on the chosen category's rows.</summary>
    private bool _inPane;
    private readonly List<Border> _railItems = [];

    public event Action? BackRequested;
    public event Action? SyncRequested;
    /// <summary>Library › Clear saved artwork (#64).</summary>
    public event Action? ClearArtworkRequested;
    public event Action? ExitRequested;
    public event Action<GameAtlasSettings>? SettingsChanged;
    public event Action<string>? Toast;
    /// <summary>Asks MainWindow to prompt for the user's own key for a service.</summary>
    public event Action<OnlineService>? ApiKeyRequested;
    /// <summary>#325: a long text for the sheet (title, sections); B closes it.</summary>
    public event Action<string, IReadOnlyList<GameAtlas.Core.Terms.TermsSection>>? SheetRequested;

    /// <summary>System › Activity log: the main window gathers it and shows it in the sheet.</summary>
    public event Action? ActivityLogRequested;
    /// <summary>#325: Fonts › the licence: MainWindow reads the licence files installed with the fonts.</summary>
    public event Action? FontLicenceRequested;

    private UpdatesView? _updates;

    /// <summary>#324: Settings › Updates shows this view's rows; its changes redraw the pane and the rail's dot.</summary>
    public UpdatesView? UpdatesSource
    {
        get => _updates;
        set
        {
            _updates = value;
            if (value is null) return;
            value.Changed += () =>
            {
                var shown = _category == IndexOf("Updates") || _category == IndexOf("System");
                if (shown && Visibility == Visibility.Visible) Rebuild();
                else UpdateRail();
            };
        }
    }

    /// <summary>#324: opens Settings › Updates with focus on its first row (the start-up toast).</summary>
    public void ShowUpdates()
    {
        ShowCategory(IndexOf("Updates"));
        _inPane = true;
        UpdateFocus();
    }
    /// <summary>#315: Settings › About › Performance opens the numbers measured on this device.</summary>
    public event Action? PerformanceRequested;
    /// <summary>#315: the Performance row's detail line ("8 of 24 numbers measured…").</summary>
    public Func<string>? PerformanceDetail { get; set; }
    /// <summary>Opens the Font style page (#82).</summary>
    public event Action? FontStyleRequested;
    /// <summary>#306: Add launcher (null) or edit one; true opens the program browser at once ("Program not found · Find it").</summary>
    public event Action<GameAtlas.Core.OtherPlatforms.Launcher?, bool>? AddLauncherRequested;
    /// <summary>#306: A on a launcher: scan its folder again.</summary>
    public event Action<GameAtlas.Core.OtherPlatforms.Launcher>? RescanLauncherRequested;
    /// <summary>#306: X on a launcher: Edit, Rescan, Remove.</summary>
    public event Action<GameAtlas.Core.OtherPlatforms.Launcher>? LauncherOptionsRequested;
    /// <summary>#287: A on Square artwork on Home: start its sync, cancel it, or turn it off.</summary>
    public event Action? SquareArtRequested;

    /// <summary>#287: the square-art sync: running (with its count), or stopped short (Failed). Null when idle.</summary>
    public sealed record SquareArtState(bool Running, int Done, int Total, bool Failed);

    private SquareArtState? _squareArt;

    /// <summary>#287: set by the main window as the sync moves; redraws the row.</summary>
    public SquareArtState? SquareArt
    {
        get => _squareArt;
        set { if (_squareArt == value) return; _squareArt = value; Rebuild(); }
    }
    /// <summary>Demo only (CI screenshots): Game options as it opens when you come back mid-game (#112).</summary>
    public event Action? NowPlayingPreviewRequested;
    /// <summary>Settings › Notifications › Show test notifications (#110).</summary>
    public event Action? TestNotificationsRequested;
    /// <summary>Window handle, needed to show Store update prompts and the file picker.</summary>
    public nint WindowHandle { get; set; }

    public SettingsView()
    {
        InitializeComponent();
        EdgeFade.Attach(AccountsScroller); // soft edges instead of hard cuts (#108)
        List.UsePaneLayout();
        List.FocusChanged += () => { if (_inPane) UpdateHints(); UpdateChips(); };
        BuildRail();
        StyleText();
        TypeScale.Changed += () => { StyleText(); BuildRail(); ShowCategory(_category, keepFocus: true); };
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        UpdateRail();
    }

    public void Update(GameAtlasSettings settings, GameLibrary library, bool syncing, ProfileInfo? profile)
    {
        (_settings, _library, _syncing, _profile) = (settings, library, syncing, profile);
        Rebuild();
    }

    /// <summary>
    /// The page reaches up into the top bar's row so "Settings" sits where Home and Library sit: the band is the top
    /// bar's height, and the title is centred in it below the bar's top padding.
    /// </summary>
    public void SetTitleBand(double height, double topPadding, double bottomPadding)
    {
        HeaderRow.Height = new GridLength(Math.Max(64, height));
        PageTitle.Margin = new Thickness(PageTitle.Margin.Left, topPadding - bottomPadding, 0, 0);
    }

    /// <summary>Opens with focus on a row, e.g. "profile" from the home screen's profile picture.</summary>
    public void FocusRow(string key)
    {
        if (key.StartsWith("profile", StringComparison.Ordinal))
        {
            ShowCategory(0);
            _inPane = true;
            SelectPaneItem(_paneItems.FindIndex(i => i.Key == "profile-picture"));
            UpdateFocus();
            return;
        }
        var rows = BuildRows().ToList();
        var section = rows.FirstOrDefault(r => r.Key == key || r.Key.StartsWith(key, StringComparison.Ordinal))?.Section;
        var index = Array.FindIndex(Categories, c => section is not null && c.Sections.Contains(section));
        if (index < 0) return;
        ShowCategory(index);
        _inPane = true;
        List.FocusKey(key);
        UpdateFocus();
    }

    /// <summary>Comes back where it was left (after Updates or a key prompt, say); the first time, on the rail.</summary>
    public async void OnShown()
    {
        ShowCategory(_category, keepFocus: true);
        _startWithWindows = await SystemIntegration.GetStartWithWindowsAsync();
        Rebuild();
    }

    /// <summary>
    /// LB/RB switch category anywhere. On the rail: Up/Down choose a category, A or Right go into it, B leaves
    /// Settings. In a category: its rows take the input, Left on a row with nothing to change and B go back to the rail.
    /// </summary>
    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (action is GameAction.LB or GameAction.RB)
        {
            sounds.Play(UiSound.Page);
            ShowCategory((_category + (action == GameAction.RB ? 1 : -1) + Categories.Length) % Categories.Length);
            return;
        }
        if (!_inPane)
        {
            switch (action)
            {
                case GameAction.Up or GameAction.Down:
                    var next = Math.Clamp(_category + (action == GameAction.Up ? -1 : 1), 0, Categories.Length - 1);
                    sounds.Play(next == _category ? UiSound.Bump : UiSound.Move);
                    if (next != _category) ShowCategory(next);
                    break;
                case GameAction.A or GameAction.Right:
                    sounds.Play(UiSound.Confirm);
                    _inPane = true;
                    UpdateFocus();
                    break;
                case GameAction.LT or GameAction.RT when _category != 0 && _sections.Count > 1: // #327
                    _inPane = true;
                    JumpSection(action == GameAction.RT ? 1 : -1);
                    UpdateFocus();
                    break;
                case GameAction.B:
                    sounds.Play(UiSound.Back);
                    BackRequested?.Invoke();
                    break;
            }
            return;
        }
        if (action is GameAction.LT or GameAction.RT && _category != 0 && JumpSection(action == GameAction.RT ? 1 : -1)) return; // #327
        if (_category == 0 ? AccountsAction(action) : PaneAction(action)) return;
        if (action == GameAction.B)
        {
            sounds.Play(UiSound.Back);
            LeavePane();
        }
    }

    private bool PaneAction(GameAction action)
    {
        if (action == GameAction.Left && List.Focused is not { Enabled: true, Adjust: not null })
        {
            App.Services.Sounds.Play(UiSound.Move);
            LeavePane();
            return true;
        }
        if (action == GameAction.Y && List.Focused?.Key == "ls-card" && _ls.Availability == GameAtlas.Core.FrameGen.LsAvailability.UnsupportedVersion && !_ls.Corrupt)
        {
            App.Services.Sounds.Play(UiSound.Open);
            ShowUpdates(); // #129: Y = Check for Game Atlas update
            return true;
        }
        if (List.HandleAction(action)) return true;
        if (action == GameAction.X && Categories[_category].Name == "Updates" && _updates is { } u) // #324: X checks again
        {
            u.CheckAgain();
            return true;
        }
        return false;
    }

    private void LeavePane()
    {
        _inPane = false;
        UpdateFocus();
    }

    private void ShowCategory(int index, bool keepFocus = false)
    {
        var changed = index != _category;
        if (changed) _layoutLook = -1; // #331
        _category = index;
        var category = Categories[index];
        if (changed && category.Sections.Contains("Frame Generation")) LsRefreshRequested?.Invoke(); // #122: when settings open
        PaneIcon.Glyph = category.Glyph;
        PaneTitle.Text = category.Name;
        PaneText.Text = category.Text;
        var updates = category.Name == "Updates";
        PaneStatus.Visibility = updates && _updates is not null ? Visibility.Visible : Visibility.Collapsed;
        if (updates && _updates is { } u)
        {
            PaneStatus.Text = u.HeaderStatus;
            if (changed) u.CheckIfNeverChecked();
        }
        var accounts = index == 0;
        List.Visibility = accounts ? Visibility.Collapsed : Visibility.Visible;
        AccountsScroller.Visibility = accounts ? Visibility.Visible : Visibility.Collapsed;
        AccountsFade.Visibility = AccountsScroller.Visibility;
        if (accounts)
        {
            if (changed || !keepFocus) { _paneIndex = 0; _paneKey = null; }
            BuildAccounts();
            if (!keepFocus) AccountsScroller.ChangeView(null, 0, null, disableAnimation: true);
        }
        else List.SetRows(RowsFor(category), resetFocus: !keepFocus);
        _sections = accounts ? [] : SectionsOf(category);
        UpdateChips(rebuild: true);
        UpdateRail();
        UpdateFocus();
    }

    private IEnumerable<OptionRow> RowsFor(Category category) =>
        BuildRows()
            .Where(r => r.Section is not null && category.Sections.Contains(r.Section))
            .OrderBy(r => Array.IndexOf(category.Sections, r.Section)) // #327: sections in the category's order (stable)
            // The pane's title already names the first section; later ones (Accessibility) keep their header. Exit sits
            // under About Game Atlas with no header of its own.
            .Select(r => (r.Section == category.Sections[0] && !category.KeepFirstHeader) || r.Section == "Exit" ? r with { Section = null } : r);

    private void Rebuild() => ShowCategory(_category, keepFocus: true);

    /// <summary>#331: the Home layout card looked at with ◀ ▶ (-1: the chosen one). Forgotten on leaving the page.</summary>
    private int _layoutLook = -1;

    // ---- #327: section chips, LT / RT -------------------------------------------------------------------------------

    /// <summary>The shown category's sections that have rows: each with its first row's key and every row's key.</summary>
    private List<(string Name, string First, HashSet<string> Keys)> _sections = [];

    private List<(string Name, string First, HashSet<string> Keys)> SectionsOf(Category category) =>
        BuildRows()
            .Where(r => r.Section is not null && category.Sections.Contains(r.Section))
            .GroupBy(r => r.Section == "Exit" ? "About Game Atlas" : r.Section!)
            .OrderBy(g => Array.IndexOf(category.Sections, g.Key))
            .Select(g => (g.Key, g.First().Key, g.Select(r => r.Key).ToHashSet()))
            .ToList();

    private int CurrentSection()
    {
        var key = List.Focused?.Key;
        var i = key is null ? -1 : _sections.FindIndex(s => s.Keys.Contains(key));
        return Math.Max(0, i);
    }

    /// <summary>LT (-1) / RT (+1): focus the first row of the section before or after; a bump at either end.</summary>
    private bool JumpSection(int step)
    {
        if (_sections.Count < 2) return false;
        var next = CurrentSection() + step;
        if (next < 0 || next >= _sections.Count) { App.Services.Sounds.Play(UiSound.Bump); return true; }
        App.Services.Sounds.Play(UiSound.Move);
        _inPane = true;
        List.FocusKey(_sections[next].First);
        UpdateFocus();
        return true;
    }

    private string? _chipsFor;

    /// <summary>Chips under the pane's title on a category with more than one section; the current one outlined.</summary>
    private void UpdateChips(bool rebuild = false)
    {
        if (_sections.Count < 2)
        {
            SectionChips.Visibility = Visibility.Collapsed;
            SectionChips.Children.Clear();
            _chipsFor = null;
            return;
        }
        var id = string.Join("|", _sections.Select(s => s.Name));
        if (rebuild || id != _chipsFor || SectionChips.Children.Count != _sections.Count)
        {
            _chipsFor = id;
            SectionChips.Children.Clear();
            for (var i = 0; i < _sections.Count; i++)
            {
                var index = i;
                var chip = new Border
                {
                    Padding = new Thickness(14, 6, 14, 6),
                    CornerRadius = new CornerRadius(16),
                    BorderThickness = new Thickness(2),
                    Child = new TextBlock { Text = _sections[i].Name, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(15) },
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, _sections[i].Name);
                chip.Tapped += (_, _) =>
                {
                    if (index >= _sections.Count) return;
                    App.Services.Sounds.Play(UiSound.Move);
                    _inPane = true;
                    List.FocusKey(_sections[index].First);
                    UpdateFocus();
                };
                SectionChips.Children.Add(chip);
            }
        }
        SectionChips.Visibility = Visibility.Visible;
        var current = _inPane ? CurrentSection() : -1;
        for (var i = 0; i < SectionChips.Children.Count; i++)
        {
            var chip = (Border)SectionChips.Children[i];
            var on = i == current;
            chip.BorderBrush = new SolidColorBrush(on ? Accent.Line : Microsoft.UI.Colors.Transparent);
            chip.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            ((TextBlock)chip.Child).Foreground = new SolidColorBrush(on ? TypeScale.Primary : TypeScale.SecondaryColor);
        }
    }

    private void UpdateFocus()
    {
        List.FocusVisible = _inPane;
        UpdateChips();
        HighlightPane();
        UpdateRail();
        UpdateHints();
    }

    private void UpdateHints()
    {
        if (!_inPane) Hints.SetHints(("B", "Back"), ("A", "Select"));
        else if (_category == 0 && _paneItems.ElementAtOrDefault(_paneIndex)?.Hint is { } hint)
            Hints.SetHints(("◀▶", "Change"), ("B", "Categories"), ("A", hint));
        else if (List.Focused is { SecondaryHint: { } x } focused)
            Hints.SetHints(("X", x), ("B", "Categories"), ("A", focused.ActivateHint ?? "Select")); // #306
        else if (Categories[_category].Name == "Updates")
            Hints.SetHints(("X", "Check again"), ("B", "Categories"), ("A", List.Focused?.ActivateHint ?? "Select")); // #324
        else Hints.SetHints(("◀▶", "Change"), ("B", "Categories"), ("A", List.Focused?.ActivateHint ?? "Select"));
    }

    private void StyleText()
    {
        PageTitle.FontFamily = TypeScale.DisplayFont;
        PageTitle.FontSize = TypeScale.Scaled(34);
        PaneTitle.FontFamily = TypeScale.DisplayFont;
        PaneTitle.FontSize = TypeScale.Scaled(32);
        PaneText.FontFamily = TypeScale.UiFont;
        PaneText.FontSize = TypeScale.Scaled(18);
        RailHintText.FontFamily = TypeScale.UiFont;
        RailHintText.FontSize = TypeScale.Scaled(15);
    }

    /// <summary>64 px sides and a 380 px rail at full HD; 40 px and a narrower rail on smaller windows.</summary>
    private void Fit(double width)
    {
        if (width <= 0) return;
        var narrow = width < 1500;
        var side = narrow ? 40 : 64;
        Body.Margin = new Thickness(side, narrow ? 12 : 20, side, 0);
        PageTitle.Margin = new Thickness(side, PageTitle.Margin.Top, 0, 0);
        RailColumn.Width = new GridLength(narrow ? 300 : 380);
        GapColumn.Width = new GridLength(narrow ? 32 : 48);
    }

    private void BuildRail()
    {
        Rail.Children.Clear();
        _railItems.Clear();
        _railShown = -1; // new items: bring the chosen one into view again (#236)
        for (var i = 0; i < Categories.Length; i++)
        {
            var index = i;
            var icon = new FontIcon { Glyph = Categories[i].Glyph, FontSize = 20 };
            var box = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Child = icon };
            var label = new TextBlock
            {
                Text = Categories[i].Name,
                FontFamily = TypeScale.UiFont,
                FontSize = TypeScale.Scaled(19),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var row = new Grid { ColumnSpacing = 16 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(box);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            // #324: a dot on Updates while something waits.
            var dot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(255, 0xF5, 0xC5, 0x18)), Visibility = Visibility.Collapsed,
            };
            Grid.SetColumn(dot, 2);
            row.Children.Add(dot);
            var item = new Border
            {
                MinHeight = 62,
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(12),
                BorderBrush = new SolidColorBrush(TypeScale.Primary),
                Child = row,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, Categories[i].Name);
            item.Tapped += (_, _) => { ShowCategory(index); _inPane = false; UpdateFocus(); };
            _railItems.Add(item);
            Rail.Children.Add(item);
        }
    }

    /// <summary>The chosen category on a lighter fill with an Ultraviolet icon; a white ring too while the rail has focus.</summary>
    private void UpdateRail()
    {
        for (var i = 0; i < _railItems.Count; i++)
        {
            var on = i == _category;
            var item = _railItems[i];
            item.Background = new SolidColorBrush(on ? Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF) : Microsoft.UI.Colors.Transparent);
            item.BorderThickness = new Thickness(on && !_inPane ? 3 : 0);
            var row = (Grid)item.Child;
            var box = (Border)row.Children[0];
            box.Background = new SolidColorBrush(on ? Accent.FillAt(0x2E) : Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
            ((FontIcon)box.Child).Foreground = new SolidColorBrush(on ? Accent.Line : TypeScale.SecondaryColor);
            var label = (TextBlock)row.Children[1];
            label.Foreground = new SolidColorBrush(on ? TypeScale.Primary : TypeScale.SecondaryColor);
            label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Medium;
            row.Children[2].Visibility = Categories[i].Name == "Updates" && _updates?.NeedsAttention == true ? Visibility.Visible : Visibility.Collapsed;
        }
        // #236: the chosen category is always on screen, whatever the text size.
        if (_railShown != _category && _category >= 0 && _category < _railItems.Count)
        {
            _railShown = _category;
            _railItems[_category].StartBringIntoView(new BringIntoViewOptions
            {
                AnimationDesired = Motion.Allowed,
                VerticalOffset = -12,
            });
        }
    }

    private int _railShown = -1;

    private void Change(GameAtlasSettings next) => SettingsChanged?.Invoke(next);

    private static string OnOff(bool on) => on ? "On" : "Off";

    /// <summary>#205: "Duotone + grain" from older settings becomes Game duotone once grain is its own setting.</summary>
    private static BackdropStyle Plain(BackdropStyle style) => style == BackdropStyle.DuotoneGrain ? BackdropStyle.GameDuotone : style;

    private static readonly GameAtlas.Core.Notifications.ToastPosition[] Positions =
    [
        GameAtlas.Core.Notifications.ToastPosition.BottomLeft, GameAtlas.Core.Notifications.ToastPosition.BottomCentre,
        GameAtlas.Core.Notifications.ToastPosition.BottomRight, GameAtlas.Core.Notifications.ToastPosition.TopLeft,
        GameAtlas.Core.Notifications.ToastPosition.TopCentre, GameAtlas.Core.Notifications.ToastPosition.TopRight,
    ];

    private static GameAtlas.Core.Notifications.ToastPosition Step(GameAtlas.Core.Notifications.ToastPosition p, int d)
    {
        var i = Array.IndexOf(Positions, p);
        return Positions[((i + Math.Sign(d == 0 ? 1 : d)) % Positions.Length + Positions.Length) % Positions.Length];
    }

    private static string PositionName(GameAtlas.Core.Notifications.ToastPosition p) => p switch
    {
        GameAtlas.Core.Notifications.ToastPosition.BottomLeft => "Bottom left",
        GameAtlas.Core.Notifications.ToastPosition.BottomRight => "Bottom right",
        GameAtlas.Core.Notifications.ToastPosition.TopLeft => "Top left",
        GameAtlas.Core.Notifications.ToastPosition.TopCentre => "Top centre",
        GameAtlas.Core.Notifications.ToastPosition.TopRight => "Top right",
        _ => "Bottom centre",
    };

    /// <summary>
    /// #306: Settings › Other platforms: Add launcher at the top (focused when the page opens), then one row per
    /// launcher ("PS1 · Opens with Retroloft", its folder and game count; A rescans, X opens its options), then the
    /// disclaimer.
    /// </summary>
    private IEnumerable<OptionRow> OtherPlatformRows()
    {
        yield return new OptionRow("add-launcher", "Add launcher")
        {
            Section = "Other platforms",
            Glyph = "\uE710",
            Detail = "Program, platform and game folder",
            Opens = true,
            Activate = () => AddLauncherRequested?.Invoke(null, false),
        };
        foreach (var launcher in _settings.Launchers)
        {
            var l = launcher;
            var (count, missing) = GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.Counts(l.Id, _library.Games);
            var programThere = File.Exists(l.ProgramPath);
            yield return new OptionRow("launcher-" + l.Id, $"{l.Platform} · Opens with {l.ProgramName}")
            {
                Section = "Your launchers",
                Glyph = "\uE7FC",
                Detail = programThere ? $"{l.Folder} · {(count == 1 ? "1 game" : $"{count} games")}" : "Program not found · Ⓐ Find it",
                Value = !programThere ? "!" : missing > 0 ? $"! {missing} missing" : "Rescan",
                ActivateHint = programThere ? "Rescan" : "Find it",
                Activate = programThere ? () => RescanLauncherRequested?.Invoke(l) : () => AddLauncherRequested?.Invoke(l, true),
                Secondary = () => LauncherOptionsRequested?.Invoke(l),
                SecondaryHint = "Launcher options",
            };
        }
        yield return new OptionRow("op-about", "Programs and games you already own")
        {
            Section = "Good to know",
            Glyph = "\uE946",
            Detail = GameAtlas.Core.OtherPlatforms.AddLauncherFlow.Disclaimer,
        };
    }

    private IEnumerable<OptionRow> BuildRows()
    {
        var s = _settings;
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
        foreach (var store in Enum.GetValues<StoreId>().Where(st => st != StoreId.Other)) // #306: not a store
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

        foreach (var row in OtherPlatformRows()) yield return row;

        // Home screen
        // #331: three picture cards; ◀ ▶ look, A (or a tap) switches, at once.
        var layout = (int)s.HomeLayout;
        var look = _layoutLook < 0 ? layout : _layoutLook;
        yield return new OptionRow("homeLayout", "Home layout")
        {
            Section = "Home screen",
            Detail = "The same games, arranged differently.",
            Choices = GameAtlas.Core.Navigation.HomeRow.LayoutNames,
            ChoiceIndex = layout,
            CardLook = look,
            CardPreview = i => HomeLayoutPreview.Draw((HomeLayout)i),
            CardTapped = i => { _layoutLook = i; Change(s with { HomeLayout = (HomeLayout)i }); },
            ActivateHint = look == layout ? null : "Switch",
            Activate = () => { if (look != layout) Change(s with { HomeLayout = (HomeLayout)look }); },
            Adjust = d =>
            {
                var next = Math.Clamp(look + Math.Sign(d), 0, GameAtlas.Core.Navigation.HomeRow.LayoutNames.Count - 1);
                _layoutLook = next;
                Rebuild();
            },
        };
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

        yield return new OptionRow("fontStyle", "Font style")
        {
            Section = "Text & motion",
            Detail = s.EasyReadText
                ? "Easy-read text is on (Accessibility), so all text uses Atkinson Hyperlegible Next."
                : "A retro pixel font, Bitcount or Famicom, or the clean Atlas.",
            Value = FontStyles.Label(s.FontStyle),
            Opens = true,
            Activate = () => FontStyleRequested?.Invoke(),
        };

        // #121: the backdrop's colour treatment.
        // #205: grain is its own setting below, so "Duotone + grain" (older settings) shows as Game duotone.
        BackdropStyle[] styles = [BackdropStyle.GameDuotone, BackdropStyle.AtlasDuotone, BackdropStyle.Original];
        string[] styleNames = ["Game duotone", "Atlas duotone", "Original art"];
        var styleIndex = Math.Max(0, Array.IndexOf(styles, s.BackdropStyle));
        yield return new OptionRow("backdropStyle", "Backdrop style")
        {
            Section = "Home screen",
            Detail = s.BackdropStyle switch
            {
                BackdropStyle.AtlasDuotone => "Every game in ink and Atlas teal. Calm and the same everywhere.",
                BackdropStyle.Original => "The artwork in full colour behind the dark scrim.",
                _ => "Two colours from each game's own art: its darkest shade and its most vivid colour. Text always sits on the dark tone.",
            },
            Choices = styleNames,
            ChoiceIndex = styleIndex,
            Enabled = s.Backdrop != BackdropMode.Off,
            Adjust = d => Change(s with { BackdropStyle = styles[(styleIndex + Math.Sign(d) + styles.Length) % styles.Length] }),
            Activate = () => Change(s with { BackdropStyle = styles[(styleIndex + 1) % styles.Length] }),
        };
        // #205: still film grain over the duotone backdrop, on by default.
        var grainOn = FilmGrain.ShowsOn(s.BackdropStyle, s.BackdropGrain);
        yield return new OptionRow("backdropGrain", "Film grain")
        {
            Section = "Home screen",
            Detail = s.BackdropStyle == BackdropStyle.Original
                ? "Only with the duotone styles."
                : "A still, fine grain over the backdrop, like a printed poster. Never over tiles or text.",
            Value = OnOff(grainOn),
            Enabled = s.Backdrop != BackdropMode.Off && s.BackdropStyle != BackdropStyle.Original,
            Activate = () => Change(s with { BackdropGrain = !grainOn, BackdropStyle = Plain(s.BackdropStyle) }),
            Adjust = _ => Change(s with { BackdropGrain = !grainOn, BackdropStyle = Plain(s.BackdropStyle) }),
        };

        // #225: a light blur of the duotone backdrop, baked once per game.
        yield return new OptionRow("backdropSoftFocus", "Soft focus")
        {
            Section = "Home screen",
            Detail = s.BackdropStyle == BackdropStyle.Original
                ? "Only with the duotone styles."
                : "Blurs the backdrop slightly, like a camera focused on the tiles.",
            Value = s.BackdropSoftFocus && s.BackdropStyle != BackdropStyle.Original ? "On (default)" : "Off", // #234
            Enabled = s.Backdrop != BackdropMode.Off && s.BackdropStyle != BackdropStyle.Original,
            Activate = () => Change(s with { BackdropSoftFocus = !s.BackdropSoftFocus }),
            Adjust = _ => Change(s with { BackdropSoftFocus = !s.BackdropSoftFocus }),
        };

        // #278: Home's bottom shadow: drifting smoke (default) or the plain fade.
        BottomShadow[] shadows = [BottomShadow.Smoke, BottomShadow.Smooth];
        var shadowIndex = Math.Max(0, Array.IndexOf(shadows, s.BottomShadow));
        yield return new OptionRow("bottomShadow", "Bottom shadow")
        {
            Section = "Home screen",
            Detail = s.BottomShadow == BottomShadow.Smooth
                ? "A plain soft fade behind the button prompts on Home."
                : "Soft smoke drifting slowly above the button prompts on Home. It only moves when plugged in.",
            Choices = ["Smoke", "Smooth"],
            ChoiceIndex = shadowIndex,
            Enabled = s.Backdrop != BackdropMode.Off,
            Adjust = d => Change(s with { BottomShadow = shadows[(shadowIndex + Math.Sign(d) + shadows.Length) % shadows.Length] }),
            Activate = () => Change(s with { BottomShadow = shadows[(shadowIndex + 1) % shadows.Length] }),
        };

        // #287: square artwork on Home: off by default, saved as On only once its sync has finished.
        var hasKey = App.Services.Artwork.Client.IsAvailable;
        var sq = _squareArt;
        yield return new OptionRow("squareTiles", "Square artwork on Home")
        {
            Section = "Artwork",
            Detail = sq switch
            {
                { Running: true } => sq.Total > 0
                    ? $"Getting square artwork · {sq.Done} of {sq.Total} {(sq.Total == 1 ? "game" : "games")}. Turns on when every game is done. Ⓐ Cancel"
                    : "Getting square artwork. Turns on when every game is done. Ⓐ Cancel",
                { Failed: true } => $"Couldn't finish: {sq.Done} of {sq.Total} · Ⓐ Try again",
                _ => "Square tiles from SteamGridDB for installed games. Library keeps posters.",
            },
            Value = sq is { Running: true } ? null : OnOff(s.Artwork.SquareTiles),
            Busy = sq is { Running: true },
            Pending = sq is { Running: true },
            Enabled = hasKey || s.Artwork.SquareTiles || sq is { Running: true },
            Reason = hasKey || s.Artwork.SquareTiles || sq is { Running: true } ? null : "Needs SteamGridDB. Add your key under Artwork.",
            Activate = () => SquareArtRequested?.Invoke(),
            Adjust = _ => SquareArtRequested?.Invoke(),
        };
        // #309: the store's icon in the corner of Home's tiles; on by default.
        yield return new OptionRow("storeIcons", "Store icons on tiles")
        {
            Section = "Home screen",
            Detail = "The store's icon in the corner of each Home tile. The Details panel always shows it.",
            Value = OnOff(s.StoreIconsOnHome),
            Activate = () => Change(s with { StoreIconsOnHome = !s.StoreIconsOnHome }),
            Adjust = _ => Change(s with { StoreIconsOnHome = !s.StoreIconsOnHome }),
        };
        // #350: the gap between tiles in every grid; ◀ ▶ changes it and the grids change at once.
        var spacing = s.TileSpacing;
        yield return new OptionRow("tileSpacing", "Tile spacing")
        {
            Section = "Home screen",
            Detail = $"{GameAtlas.Core.Navigation.TileSpacings.Gap(spacing):0} px between tiles on Home, in the Library and in Apps. Closer tiles are bigger.",
            Choices = GameAtlas.Core.Navigation.TileSpacings.Names,
            ChoiceIndex = (int)spacing,
            Adjust = d => { var next = GameAtlas.Core.Navigation.TileSpacings.Step(spacing, d); if (next != spacing) Change(s with { TileSpacing = next }); },
            Activate = () => Change(s with { TileSpacing = (GameAtlas.Core.Navigation.TileSpacing)(((int)spacing + 1) % GameAtlas.Core.Navigation.TileSpacings.Names.Length) }),
        };
        // #334: the info ticker in Home's bottom-left: a main switch and one per card. Activity and problems always show.
        GameAtlasSettings WithTicker(Action<GameAtlas.Core.HomeInfo.TickerSettings> change) { var t = s.Ticker.Copy(); change(t); return s with { Ticker = t }; }
        yield return new OptionRow("ticker", "Info ticker")
        {
            Section = "Home screen",
            Detail = "Home's bottom-left shows storage, updates waiting, play time and more, one at a time. Downloads and problems always show.",
            Value = OnOff(s.Ticker.On),
            Activate = () => Change(WithTicker(t => t.On = !t.On)),
            Adjust = _ => Change(WithTicker(t => t.On = !t.On)),
        };
        foreach (var (kind, name) in GameAtlas.Core.HomeInfo.InfoTicker.CardNames)
        {
            var shown = !s.Ticker.Hidden.Contains(kind);
            void Toggle() => Change(WithTicker(t => { if (!t.Hidden.Remove(kind)) t.Hidden.Add(kind); }));
            yield return new OptionRow("ticker" + kind, $"Ticker: {name}")
            {
                Section = "Home screen",
                Value = OnOff(shown),
                Enabled = s.Ticker.On,
                Reason = s.Ticker.On ? null : "Turn on Info ticker first.",
                Activate = Toggle,
                Adjust = _ => Toggle(),
            };
        }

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
        // #221: replaces the "Clear" font style; overrides whichever style is chosen.
        yield return new OptionRow("easyRead", "Easy-read text")
        {
            Section = "Accessibility",
            Detail = "All text in Atkinson Hyperlegible Next, a font made for low vision, whatever the font style.",
            Value = OnOff(s.EasyReadText),
            Activate = () => Change(s with { EasyReadText = !s.EasyReadText }),
            Adjust = _ => Change(s with { EasyReadText = !s.EasyReadText }),
        };
        yield return new OptionRow("reduceMotion", "Reduce motion")
        {
            Section = "Text & motion",
            Detail = "Turns off fades, slides, zooms and the backdrop's drift. Windows' Animation effects setting also turns them off.",
            Value = OnOff(s.ReduceMotion),
            Activate = () => Change(s with { ReduceMotion = !s.ReduceMotion }),
            Adjust = _ => Change(s with { ReduceMotion = !s.ReduceMotion }),
        };

        // For You (#76, #78)
        ContentRating[] ratings = [ContentRating.Everyone, ContentRating.Teen, ContentRating.Mature, ContentRating.Any];
        var ratingIndex = Math.Max(0, Array.IndexOf(ratings, s.ForYou.MaxRating));
        string RatingName(ContentRating r) => r switch
        {
            ContentRating.Everyone => "Everyone",
            ContentRating.Teen => "Up to Teen",
            ContentRating.Mature => "Up to Mature",
            _ => "Any rating",
        };
        ForYouSettings WithRating(ContentRating r) { var f = s.ForYou.Copy(); f.MaxRating = r; return f; }
        yield return new OptionRow("forYouRating", "Content rating for suggestions")
        {
            Section = "For You",
            Detail = "Suggestions and Coming soon only show games up to this rating (ESRB). Unrated games are left out at Everyone.",
            Value = RatingName(ratings[ratingIndex]),
            Adjust = d => Change(s with { ForYou = WithRating(ratings[Math.Clamp(ratingIndex + Math.Sign(d), 0, ratings.Length - 1)]) }),
            Activate = () => Change(s with { ForYou = WithRating(ratings[(ratingIndex + 1) % ratings.Length]) }),
        };
        var notForMe = s.ForYou.NotForMe.Count;
        yield return new OptionRow("forYouNotForMe", notForMe == 0 ? "No games marked Not for me" : $"Forget {notForMe} {(notForMe == 1 ? "game" : "games")} marked Not for me")
        {
            Section = "For You",
            Detail = "X on a suggestion hides it and makes similar games less likely. This brings them back.",
            Enabled = notForMe > 0,
            Activate = () => { var f = s.ForYou.Copy(); f.NotForMe = []; Change(s with { ForYou = f }); },
        };
        var reminders = s.ForYou.Reminders.Count;
        yield return new OptionRow("forYouReminders", reminders == 0 ? "No release reminders" : $"Clear {reminders} release {(reminders == 1 ? "reminder" : "reminders")}")
        {
            Section = "For You",
            Detail = reminders == 0 ? "X on a Coming soon game reminds you on release day." : string.Join(", ", s.ForYou.Reminders.Select(r => r.Title)),
            Enabled = reminders > 0,
            Activate = () => { var f = s.ForYou.Copy(); f.Reminders = []; Change(s with { ForYou = f }); },
        };
        // Frame-rate logging (#98): read-only check of whether Windows allows it; group membership is never changed here.
        var canTrace = GameAtlas.App.Services.FrameRateMonitor.CanTrace();
        yield return new OptionRow("frameLogging", "Frame-rate logging for Tuning")
        {
            Section = "For You",
            Detail = !s.FrameLogging ? "Off: Tuning can't learn how your games run at each power limit."
                : canTrace ? "Counts frames while a game you started from Game Atlas is in front, once a second, with Windows' event tracing (no overlay, nothing injected). One summary per session, saved on this handheld."
                : "Needs your account in Windows' Performance Log Users group (Computer Management › Local Users and Groups), then sign out and in. Game Atlas doesn't change this for you.",
            Value = OnOff(s.FrameLogging),
            Activate = () => Change(s with { FrameLogging = !s.FrameLogging }),
            Adjust = _ => Change(s with { FrameLogging = !s.FrameLogging }),
        };
        yield return new OptionRow("sourcePlay", "Play time and sessions")
        {
            Section = "Data sources",
            Detail = "Recorded by Game Atlas on this handheld when you start a game from it, plus the play time your stores report. Never uploaded.",
        };
        yield return new OptionRow("sourceAchievements", "Achievements")
        {
            Section = "Data sources",
            Detail = "From your store profile (Steam: your public profile page; no sign-in or key). Saved on this handheld.",
        };
        yield return new OptionRow("sourceCurated", "Endings, chapters and story length")
        {
            Section = "Data sources",
            Detail = "Game Atlas's own curated list, shipped with the app: which achievements mark an ending or a chapter. Games not on it show estimates.",
        };
        yield return new OptionRow("sourceBattery", "Battery")
        {
            Section = "Data sources",
            Detail = "Windows' own battery report (powercfg). No drivers or extra tools.",
        };
        yield return new OptionRow("sourceFrames", "Frame rate")
        {
            Section = "Data sources",
            Detail = "Windows' event tracing of the game's frames (the PresentMon method), logged with the power limit your Tuning profile set. Never uploaded.",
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

        // Notifications (#110)
        yield return new OptionRow("toastPosition", "Position")
        {
            Section = "Notifications",
            Detail = "Where notifications appear. They're always above the button hints and never take focus.",
            Value = PositionName(s.NotificationPosition),
            Activate = () => Change(s with { NotificationPosition = Step(s.NotificationPosition, 1) }),
            Adjust = d => Change(s with { NotificationPosition = Step(s.NotificationPosition, d) }),
        };
        yield return new OptionRow("toastChime", "Chime for big moments")
        {
            Section = "Notifications",
            Detail = "A short sound when something big happens, like a game you're waiting for coming out.",
            Value = OnOff(s.NotificationChime),
            Activate = () => Change(s with { NotificationChime = !s.NotificationChime }),
            Adjust = _ => Change(s with { NotificationChime = !s.NotificationChime }),
        };
        yield return new OptionRow("toastTest", "Show test notifications")
        {
            Section = "Notifications",
            Detail = "Plays four notifications one after another: done, attention, an error, and a big moment you can open by holding View.",
            Activate = () => TestNotificationsRequested?.Invoke(),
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
        // #336: on-device AI for artwork, one switch each, with the level it runs at on this handheld.
        OptionRow AiRow(string id, string title, bool on, bool supported, Func<GameAtlasSettings, bool, GameAtlasSettings> set) => new(id, title)
        {
            Section = "Artwork",
            Detail = AiArtwork.Describe(on, supported),
            Value = OnOff(on),
            Activate = () => Change(set(s, !on)),
            Adjust = _ => Change(set(s, !on)),
        };
        yield return AiRow("aiCrops", "Smart square crops", s.Artwork.SmartCrops, AiArtwork.ExtractorSupported,
            (x, v) => x with { Artwork = x.Artwork with { SmartCrops = v } });
        yield return AiRow("aiLogos", "Logo cut-outs", s.Artwork.LogoCutouts, AiArtwork.ExtractorSupported,
            (x, v) => x with { Artwork = x.Artwork with { LogoCutouts = v } });
        yield return AiRow("aiSharpen", "Sharpen small covers", s.Artwork.SharpenCovers, AiArtwork.ScalerSupported,
            (x, v) => x with { Artwork = x.Artwork with { SharpenCovers = v } });
        foreach (var row in ServiceRows()) yield return row;

        // #164: Game Atlas binds nothing to the device maker's buttons (Armoury Crate, Legion, MSI), with one exception:
        // Library on a ROG Xbox Ally opens the in-game drawer, while a game runs (LibraryTakeover). Settings is the cog in the top bar; Game options stays on X.
        yield return new OptionRow("buttonsSettings", "Settings: the cog in the top bar")
        {
            Section = "Controls", Glyph = "\uE713",
            Detail = "Press Up from the first row on any page, then A. Left and right move between the cog and your picture.",
        };
        // #361: the controllers Game Atlas sees now; an unknown one says "not supported yet" (its IDs are in the log).
        var pads = InputRouter.Current?.Connected ?? [];
        yield return new OptionRow("controllers", "Controllers")
        {
            Section = "Controls", Glyph = "\uE7FC",
            Detail = pads.Count == 0 ? "None connected. Xbox and PlayStation controllers work over USB or Bluetooth."
                : string.Join(" · ", pads),
        };
        yield return new OptionRow("buttonsOptions", "Game options: X on a game")
        {
            Section = "Controls", Glyph = "\uE7FC",
            Detail = "Your handheld's own buttons always do what its maker's app says.",
        };
        var library = GameAtlas.Core.Updates.Handhelds.IsXboxAlly(App.Services.Device.Value.HandheldName);
        yield return new OptionRow("buttonsDrawer", library ? "Pause screen: Library, or hold View and Menu" : "Pause screen: hold View and Menu")
        {
            Section = "Controls", Glyph = "\uE8F1",
            Detail = library
                ? "Press it while playing: the game minimises and Game Atlas shows it. The same again, or B, goes back. When you're not in a game started here, it does what Armoury Crate SE says."
                : "Hold both (Create and Options on PlayStation) for half a second while playing: the game minimises and Game Atlas shows it. The same again, or B, goes back.",
        };
        yield return new OptionRow("inGameShortcuts", "In-game shortcuts")
        {
            Section = "Controls", Glyph = "\uE945",
            Detail = "Hold for half a second while playing: View + RB turns frame generation on or off, View + LB the sound (Create + R1 and L1 on PlayStation). The game gets these buttons too.",
            Value = OnOff(s.InGameShortcuts),
            Activate = () => Change(s with { InGameShortcuts = !s.InGameShortcuts }),
            Adjust = _ => Change(s with { InGameShortcuts = !s.InGameShortcuts }),
        };

        if (App.Services.Analytics.Demo is not null)
            yield return new OptionRow("previewNow", "Preview: back in the middle of a game")
            {
                Section = "Start-up and crash reports",
                Detail = "Demo only. Game options as it opens when you come back while a game is still running.",
                Activate = () => NowPlayingPreviewRequested?.Invoke(),
            };
        foreach (var row in InGameControlsRows(s)) yield return row;
        foreach (var row in FrameGenRows(s)) yield return row;

        yield return new OptionRow("startup", "Start Game Atlas when Windows starts")
        {
            Section = "Start-up and crash reports",
            Detail = _startWithWindows is null ? "Available when Game Atlas is installed as a package" : null,
            Value = _startWithWindows switch { true => "On", false => "Off", null => null },
            Activate = _startWithWindows is null ? null : ToggleStartup,
        };
        yield return new OptionRow("home", "Xbox full screen home app")
        {
            Section = "Start-up and crash reports",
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
            Section = "Start-up and crash reports",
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
        if (_updates is { } updates)
            foreach (var row in updates.Rows()) yield return row; // #324: Settings › Updates

        // #325/#327: System › About Game Atlas: short rows; long texts open in a sheet.
        string perfDetail;
        try { perfDetail = PerformanceDetail?.Invoke() ?? ""; } catch (Exception) { perfDetail = ""; }
        yield return new OptionRow("version", "Version")
        {
            Section = "About Game Atlas",
            Value = GameAtlas.Core.Navigation.VersionLabel.Format(SystemIntegration.FullVersion, SystemIntegration.BuildKind),
        };
        yield return new OptionRow("activityLog", "Activity log")
        {
            Section = "About Game Atlas",
            Detail = "What Game Atlas noted lately. Copy it into a bug report.",
            Opens = true,
            Activate = () => ActivityLogRequested?.Invoke(),
        };
        yield return new OptionRow("performance", "Performance")
        {
            Section = "About Game Atlas",
            Detail = perfDetail,
            Opens = true,
            Activate = () => PerformanceRequested?.Invoke(),
        };
        yield return new OptionRow("creditSgdb", "Artwork from SteamGridDB")
        {
            Section = "About Game Atlas",
            Detail = "Covers, backgrounds and logos for games without their own",
        };
        // #356: IGDB's terms ask for attribution wherever its data is shown.
        yield return new OptionRow("creditIgdb", "Game data from IGDB")
        {
            Section = "About Game Atlas",
            Detail = "igdb.com · descriptions, genres, release years and developers, through the Game Atlas metadata service",
        };
        // #221: every bundled font is OFL; its licence file ships beside it (Assets\Fonts).
        yield return new OptionRow("licences", "Fonts")
        {
            Section = "About Game Atlas",
            Detail = GameAtlas.Core.Terms.AboutTexts.Fonts(FontStyles.All.Select(f => f.Name)),
            Opens = true,
            ActivateHint = "Licence",
            Activate = () => FontLicenceRequested?.Invoke(),
        };
        yield return new OptionRow("trademarks", "Trademarks")
        {
            Section = "About Game Atlas",
            Detail = GameAtlas.Core.Terms.AboutTexts.TrademarksSummary,
            Opens = true,
            Activate = () => SheetRequested?.Invoke("Trademarks", GameAtlas.Core.Terms.AboutTexts.Trademarks),
        };
        yield return new OptionRow("privacy", "Privacy")
        {
            Section = "About Game Atlas",
            Detail = GameAtlas.Core.Terms.AboutTexts.PrivacySummary,
            Opens = true,
            Activate = () => SheetRequested?.Invoke("Privacy", GameAtlas.Core.Terms.AboutTexts.Privacy),
        };
        yield return new OptionRow("beta-terms", "Beta terms")
        {
            Section = "About Game Atlas",
            Detail = GameAtlas.Core.Terms.AboutTexts.Agreed(s.TermsAcceptedAt),
            Opens = true,
            Activate = () => SheetRequested?.Invoke("Beta terms", GameAtlas.Core.Terms.BetaTerms.Sections),
        };
        // Last, so LT / RT land on About Game Atlas's first row (Version), not here.
        yield return new OptionRow("exit", "Exit Game Atlas") { Section = "Exit", Activate = () => ExitRequested?.Invoke() };
    }

    /// <summary>#325: the release notes in the sheet.</summary>
    public void ShowWhatsNew() =>
        SheetRequested?.Invoke($"What's new in {GameAtlas.Core.Terms.AboutTexts.WhatsNewVersion}",
            GameAtlas.Core.Terms.AboutTexts.WhatsNew.Select(l => new GameAtlas.Core.Terms.TermsSection("", l)).ToList());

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
        })
        {
            var detail = !available ? $"Not set up in this build: add your own free key to get {purpose}."
                : ServiceMessages.Line(status, name) is { } problem ? problem
                : vault.HasUserKey ? "Using your own key."
                : "Using Game Atlas's built-in access.";
            yield return new OptionRow($"key-{service}", vault.HasUserKey ? $"Change or remove your {name} API key" : $"Use your own {name} API key")
            {
                Section = "Artwork",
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

    private async void ToggleStartup()
    {
        var result = await SystemIntegration.SetStartWithWindowsAsync(_startWithWindows != true);
        if (result is null) Toast?.Invoke("Windows didn't allow it. Check Settings › Apps › Startup.");
        _startWithWindows = result ?? _startWithWindows;
        Rebuild();
    }

}
