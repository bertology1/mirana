using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.Services.Store;

namespace GameAtlas.App.Views;

public sealed partial class SettingsView : UserControl, IInputView
{
    private sealed record Row(string Key, string Section, string Label, string? Detail, string? Value, Action? Activate);

    private readonly List<(Row Row, Border Element)> _rows = [];
    private GameAtlasSettings _settings = new();
    private GameLibrary _library = GameLibrary.Empty;
    private bool _syncing;
    private bool? _startWithWindows;
    private string _updateLabel = "Check for updates";
    private string? _updateDetail;
    private IReadOnlyList<StorePackageUpdate> _pendingUpdates = [];
    private bool _busy;
    private int _index;

    public event Action? BackRequested;
    public event Action? SyncRequested;
    public event Action? ExitRequested;
    public event Action<GameAtlasSettings>? SettingsChanged;
    public event Action<string>? Toast;

    /// <summary>Window handle, needed to show Store update prompts.</summary>
    public nint WindowHandle { get; set; }

    public SettingsView()
    {
        InitializeComponent();
        Hints.SetHints(("B", "Back"), ("A", "Select"));
    }

    public void Update(GameAtlasSettings settings, GameLibrary library, bool syncing)
    {
        (_settings, _library, _syncing) = (settings, library, syncing);
        Rebuild();
    }

    public async void OnShown()
    {
        _startWithWindows = await SystemIntegration.GetStartWithWindowsAsync();
        Rebuild();
    }

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.Up: Select(_index - 1); break;
            case GameAction.Down: Select(_index + 1); break;
            case GameAction.A: _rows.ElementAtOrDefault(_index).Row?.Activate?.Invoke(); break;
            case GameAction.B or GameAction.Menu: BackRequested?.Invoke(); break;
        }
    }

    private IEnumerable<Row> BuildRows()
    {
        var synced = _library.SyncedAt is { } t ? $"Last synced {t.ToLocalTime():g}" : "Never synced";
        yield return new("sync", "Library", _syncing ? "Syncing…" : "Sync library now", synced, null,
            _syncing ? null : () => SyncRequested?.Invoke());

        foreach (var store in Enum.GetValues<StoreId>())
        {
            var on = _settings.IsEnabled(store);
            var r = _library.Results.FirstOrDefault(x => x.Store == store);
            var detail = !on ? "Not synced" : r is null ? "Not synced yet" : r.Ok ? $"{r.Count} installed games" : r.Error;
            yield return new($"store-{store}", "Library", store.Display(), detail, on ? "On" : "Off", () =>
            {
                var next = _settings with { EnabledStores = new(_settings.EnabledStores) { [store] = !on } };
                SettingsChanged?.Invoke(next);
            });
        }

        yield return new("startup", "System", "Start GameAtlas when Windows starts",
            _startWithWindows is null ? "Available when GameAtlas is installed as a package" : null,
            _startWithWindows switch { true => "On", false => "Off", null => null },
            _startWithWindows is null ? null : ToggleStartup);

        yield return new("home", "System", "Xbox full screen home app",
            SystemIntegration.SupportsFullScreenExperience
                ? "Choose GameAtlas in Settings › Gaming › Full screen experience › Home app."
                : "Needs Windows 11 version 24H2 or later.",
            SystemIntegration.SupportsFullScreenExperience ? "Available" : null, null);

        yield return new("exit", "System", "Exit GameAtlas", null, null, () => ExitRequested?.Invoke());

        yield return new("update", "About", _updateLabel, _updateDetail ?? $"GameAtlas {SystemIntegration.Version}", null,
            _busy ? null : CheckOrInstallUpdates);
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
                SystemIntegration.UpdateCheck.Available => ("Install update", $"GameAtlas {SystemIntegration.Version} · a new version is available"),
                SystemIntegration.UpdateCheck.UpToDate => ("Check for updates", $"GameAtlas {SystemIntegration.Version} · up to date"),
                SystemIntegration.UpdateCheck.NotFromStore => ("Check for updates", $"GameAtlas {SystemIntegration.Version} · updates arrive through the Microsoft Store"),
                _ => ("Check for updates", $"GameAtlas {SystemIntegration.Version} · couldn't reach the Microsoft Store"),
            };
        }
        _busy = false;
        Rebuild();
    }

    private void Rebuild()
    {
        Rows.Children.Clear();
        _rows.Clear();
        string? section = null;
        foreach (var row in BuildRows())
        {
            if (row.Section != section)
            {
                section = row.Section;
                Rows.Children.Add(new TextBlock
                {
                    Text = section.ToUpperInvariant(),
                    FontSize = 13,
                    CharacterSpacing = 100,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("MutedBrush"),
                    Margin = new Thickness(4, 24, 0, 8),
                });
            }
            var element = CreateRow(row);
            var index = _rows.Count;
            element.Tapped += (_, _) => { Select(index); row.Activate?.Invoke(); };
            _rows.Add((row, element));
            Rows.Children.Add(element);
        }
        Select(Math.Clamp(_index, 0, _rows.Count - 1), scroll: false);
    }

    private void Select(int index, bool scroll = true)
    {
        if (_rows.Count == 0) return;
        index = Math.Clamp(index, 0, _rows.Count - 1);
        for (var i = 0; i < _rows.Count; i++) Highlight(_rows[i].Element, i == index);
        _index = index;
        if (scroll)
            _rows[index].Element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
    }

    private static Border CreateRow(Row row)
    {
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = row.Label, FontSize = 19 };
        if (row.Activate is null && row.Value is null) label.Foreground = Brush("MutedBrush");
        text.Children.Add(label);
        if (row.Detail is not null)
            text.Children.Add(new TextBlock { Text = row.Detail, FontSize = 14, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap });

        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        if (row.Value is not null)
        {
            var value = new TextBlock
            {
                Text = row.Value,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush(row.Value == "Off" ? "MutedBrush" : "AccentBrush"),
            };
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
        }
        return new Border
        {
            Padding = new Thickness(20, 14, 20, 14),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = new CornerRadius(10),
            Background = Brush("SurfaceBrush"),
            BorderBrush = Brush("AccentBrush"),
            Child = grid,
        };
    }

    private static void Highlight(Border b, bool selected)
    {
        b.BorderThickness = new Thickness(selected ? 3 : 0);
        b.Background = Brush(selected ? "PanelBrush" : "SurfaceBrush");
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
