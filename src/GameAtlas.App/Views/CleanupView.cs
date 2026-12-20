using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Handheld;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #344/#345: For You › Your handheld › Clean up &amp; get ready to play. Free up space: the system drive, and the kinds of
/// files that are safe to remove, each measured and ticked or not; holding A removes the ticked ones, by #267's safety
/// rules. Get ready to play: Windows settings that matter for games, each opening its Windows Settings page, and
/// Close before games. Nothing changes until the user says so.
/// </summary>
public sealed partial class CleanupView : UserControl, IInputView
{
    private static readonly Color Good = Color.FromArgb(255, 0x4C, 0xC3, 0x8A);
    private static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB5, 0x44);
    private static readonly Color Dim = Color.FromArgb(255, 0x6B, 0x74, 0x82);
    private static readonly Color Track = Color.FromArgb(255, 0x23, 0x2A, 0x35);
    private static readonly Color Used = Color.FromArgb(255, 0x8A, 0x93, 0xA3);
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);

    private readonly TextBlock _crumb = TypeScale.Text("For You › Your handheld", TypeScale.SecondaryToken);
    private readonly TextBlock _title = TypeScale.Text("Clean up & get ready to play", TypeScale.TitleToken);
    private readonly TextBlock _drive = TypeScale.Text("", TypeScale.SectionToken);
    private readonly TextBlock _driveDetail = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly Grid _bar = new() { Height = 14, CornerRadius = new CornerRadius(7) };
    private readonly OptionsList _list = new();
    private readonly HintsBar _hints = new();

    private CleanupRoots? _roots;
    private IReadOnlyList<string> _protected = [];
    private IReadOnlyList<CleanupCategory>? _categories;
    private readonly HashSet<CleanupKind> _ticked = [];
    private (string Name, long Total, long Free)? _systemDrive;
    private ReadyFacts? _facts;
    private bool _scanning, _cleaning;
    private CancellationTokenSource? _scan;
    private DispatcherTimer? _holdTimer;
    private DateTime _holdStarted;
    private double? _holdProgress;

    public event Action? BackRequested;
    public event Action<string>? Toast;
    /// <summary>A change to the settings (Close before games), saved by the window.</summary>
    public event Action<Func<GameAtlasSettings, GameAtlasSettings>>? SettingsChange;
    public Func<GameAtlasSettings>? Settings { get; set; }

    public CleanupView()
    {
        _crumb.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _driveDetail.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _list.UsePaneLayout();
        _list.FocusVisible = true;
        _list.FocusChanged += UpdateHints;

        var head = new StackPanel { Spacing = 6, Margin = new Thickness(96, 40, 96, 24) };
        head.Children.Add(_crumb);
        head.Children.Add(_title);

        var drive = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 18) };
        drive.Children.Add(_drive);
        drive.Children.Add(_bar);
        drive.Children.Add(_driveDetail);
        var inner = new Grid { Padding = new Thickness(32, 24, 32, 12) };
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        inner.Children.Add(drive);
        Grid.SetRow(_list, 1);
        inner.Children.Add(_list);
        var card = new Border
        {
            Margin = new Thickness(96, 0, 96, 24),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Track),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
            Child = inner,
        };
        var page = new Grid { Background = new SolidColorBrush(Color.FromArgb(255, 0x10, 0x14, 0x1B)) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(head);
        Grid.SetRow(card, 1);
        page.Children.Add(card);
        Grid.SetRow(_hints, 2);
        page.Children.Add(_hints);
        Content = page;

        TypeScale.Changed += () =>
        {
            TypeScale.Style(_crumb, TypeScale.SecondaryToken);
            TypeScale.Style(_title, TypeScale.TitleToken);
            TypeScale.Style(_drive, TypeScale.SectionToken);
            TypeScale.Style(_driveDetail, TypeScale.SecondaryToken);
            Render(resetFocus: false);
        };
    }

    /// <summary>Opens the page: measures everything again in the background.</summary>
    public void Start()
    {
        _categories = null;
        _facts = null;
        _ticked.Clear();
        Render(resetFocus: true);
        _ = ScanAsync();
    }

    public void OnShown() => Render(resetFocus: false);

    private async Task ScanAsync()
    {
        _scan?.Cancel();
        var cts = _scan = new CancellationTokenSource();
        _scanning = true;
        Render(resetFocus: false);
        var dataDir = App.Services.DataDir;
        try
        {
            var (roots, categories, facts, drive) = await Task.Run(() =>
            {
                var roots = ReadyReader.Roots(dataDir);
                var categories = Cleanup.Scan(roots, CleanupDisk.Instance, DateTime.UtcNow, cts.Token);
                ReadyFacts? facts = null;
                try { facts = ReadyReader.Facts(); } catch (Exception ex) { CrashLog.Write("Get ready to play", ex); }
                return (roots, categories, facts, ReadyReader.SystemDrive());
            }, cts.Token);
            if (cts.IsCancellationRequested) return;
            _roots = roots;
            // Game Atlas's own data folder is protected; its art cache inside it is a category of its own.
            _protected = UninstallSafety.ProtectedFolders([dataDir]);
            _categories = categories;
            _facts = facts;
            _systemDrive = drive;
            _ticked.Clear();
            foreach (var c in categories) if (c.TickedAtFirst && c.Bytes > 0) _ticked.Add(c.Kind);
            CrashLog.Note("Clean up", string.Join(", ", categories.Select(c => $"{c.Kind} {c.Items.Count} ({Cleanup.Size(c.Bytes)})")));
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { CrashLog.Write("Clean up · scan", ex); }
        finally { if (_scan == cts) _scanning = false; }
        Render(resetFocus: false);
    }

    private long TickedBytes => _categories?.Where(c => _ticked.Contains(c.Kind)).Sum(c => c.Bytes) ?? 0;

    // ------------------------------------------------------------ Rendering

    private void Render(bool resetFocus)
    {
        RenderDrive();
        _list.SetRows(Rows(), resetFocus);
        UpdateHints();
    }

    private void RenderDrive()
    {
        _bar.Children.Clear();
        _bar.ColumnDefinitions.Clear();
        _bar.Background = new SolidColorBrush(Track);
        if (_systemDrive is not { } d || d.Total <= 0)
        {
            _drive.Text = "Free up space";
            _driveDetail.Text = _scanning ? "Measuring…" : "";
            return;
        }
        var used = d.Total - d.Free;
        var freeing = Math.Min(TickedBytes, used);
        _drive.Text = $"Free up space · {d.Name} drive";
        _driveDetail.Text = $"{Cleanup.Size(used)} used of {Cleanup.Size(d.Total)} · {Cleanup.Size(d.Free)} free"
            + (_scanning ? " · Measuring…" : freeing > 0 ? $" · Found {Cleanup.Size(TickedBytes)} that's safe to remove" : "");
        double total = d.Total;
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((used - freeing) / total, GridUnitType.Star) });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(freeing / total, GridUnitType.Star) });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(d.Free / total, GridUnitType.Star) });
        var usedPart = new Rectangle { Fill = new SolidColorBrush(Used) };
        var freeingPart = new Rectangle { Fill = new SolidColorBrush(Accent.Fill) };
        Grid.SetColumn(freeingPart, 1);
        _bar.Children.Add(usedPart);
        _bar.Children.Add(freeingPart);
    }

    private IEnumerable<OptionRow> Rows()
    {
        // Free up space
        if (_categories is null)
            yield return new OptionRow("measuring", "Measuring what's safe to remove…") { Section = "Free up space", Busy = true, Enabled = false, Reason = "This takes a moment" };
        else
        {
            foreach (var c in _categories)
            {
                var ticked = _ticked.Contains(c.Kind);
                var empty = c.Items.Count == 0 || c.Bytes == 0 && c.Kind != CleanupKind.Leftovers;
                yield return new OptionRow("clean." + c.Kind, c.Title)
                {
                    Section = "Free up space",
                    Glyph = ticked ? "\uE73A" : "\uE739",
                    GlyphColor = ticked ? Accent.Line : null,
                    Detail = c.Note is null ? c.Explanation : $"{c.Explanation} {c.Note}.",
                    Value = empty ? "Nothing to remove" : Cleanup.Size(c.Bytes),
                    Enabled = !empty && !_cleaning,
                    Reason = empty ? "Nothing to remove" : null,
                    ActivateHint = ticked ? "Untick" : "Tick",
                    Help = c.Kind == CleanupKind.Leftovers && c.Items.Count > 0
                        ? "Folders: " + string.Join(", ", c.Items.Take(8).Select(i => OtherFileName(i.Path))) + (c.Items.Count > 8 ? $" and {c.Items.Count - 8} more" : "")
                        : null,
                    Activate = () =>
                    {
                        App.Services.Sounds.Play(UiSound.Move);
                        if (!_ticked.Remove(c.Kind)) _ticked.Add(c.Kind);
                        Render(resetFocus: false);
                    },
                };
            }
            var bytes = TickedBytes;
            yield return new OptionRow("clean.run", _cleaning ? "Cleaning up…" : bytes > 0 ? $"Hold A to clean up {Cleanup.Size(bytes)}" : "Tick what to remove")
            {
                Section = "Free up space",
                Primary = true,
                Glyph = "\uE74D",
                Enabled = bytes > 0 && !_cleaning,
                Reason = bytes > 0 || _cleaning ? null : "Nothing ticked",
                Busy = _cleaning,
                HoldProgress = _holdProgress,
                ActivateHint = "Hold to clean up",
                Help = "Only the kinds of files listed here. Never your saves, screenshots or personal files. Anything in use is kept.",
                Activate = StartHold,
            };
        }

        // Get ready to play
        if (_facts is null)
        {
            yield return new OptionRow("ready.measuring", "Checking Windows settings…") { Section = "Get ready to play", Busy = _scanning, Enabled = false, Reason = _scanning ? "This takes a moment" : "Couldn't read Windows settings" };
            yield break;
        }
        var settings = Settings?.Invoke() ?? new GameAtlasSettings();
        foreach (var row in ReadyToPlay.Rows(_facts, settings.CloseBeforeGames, settings.CloseBeforeGamesApps))
        {
            var r = row;
            yield return new OptionRow("ready." + r.Key, r.Title)
            {
                Section = "Get ready to play",
                Glyph = "\uEA3B",
                GlyphColor = r.Status switch { ReadyStatus.Good => Good, ReadyStatus.Look => Amber, _ => Dim },
                Detail = r.Value,
                Value = r.Key == ReadyToPlay.BackgroundKey ? (settings.CloseBeforeGames ? "On" : "Off") : null,
                ActivateHint = r.Key == ReadyToPlay.BackgroundKey ? "Close before games" : r.Action,
                Help = r.Key switch
                {
                    ReadyToPlay.BackgroundKey => "Close before games: when a game starts, Game Atlas asks whether to close the apps you pick below. Apps are asked to close the way their own close button does.",
                    ReadyToPlay.DriverKey => "Graphics drivers come from your device maker. Their app checks for updates.",
                    _ => "Opens the matching Windows Settings page. Nothing is changed here.",
                },
                Opens = r.SettingsUri is not null,
                Activate = () => Activate(r),
            };
        }
        if (settings.CloseBeforeGames)
            foreach (var app in _facts.Background.Take(10))
            {
                var a = app;
                var picked = settings.CloseBeforeGamesApps.Contains(a.ProcessName, StringComparer.OrdinalIgnoreCase);
                yield return new OptionRow("close." + a.ProcessName, a.Name)
                {
                    Section = "Close before games",
                    Glyph = picked ? "\uE73A" : "\uE739",
                    GlyphColor = picked ? Accent.Line : null,
                    Value = Cleanup.Size(a.Bytes),
                    ActivateHint = picked ? "Don't ask" : "Ask to close",
                    Activate = () =>
                    {
                        App.Services.Sounds.Play(UiSound.Move);
                        SettingsChange?.Invoke(s =>
                        {
                            var apps = s.CloseBeforeGamesApps.Where(n => !n.Equals(a.ProcessName, StringComparison.OrdinalIgnoreCase)).ToList();
                            if (!picked) apps.Add(a.ProcessName);
                            return s with { CloseBeforeGamesApps = apps };
                        });
                    },
                };
            }
    }

    private static string OtherFileName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }

    private void Activate(ReadyRow row)
    {
        App.Services.Sounds.Play(UiSound.Open);
        if (row.Key == ReadyToPlay.BackgroundKey)
        {
            SettingsChange?.Invoke(s => s with { CloseBeforeGames = !s.CloseBeforeGames });
            return;
        }
        if (row.Key == ReadyToPlay.DriverKey)
        {
            _ = OpenDriverAsync();
            return;
        }
        if (row.SettingsUri is { } uri) _ = Windows.System.Launcher.LaunchUriAsync(new Uri(uri));
        CrashLog.Note("Get ready to play", $"Opened {row.Key}");
    }

    private async Task OpenDriverAsync()
    {
        if (await ReadyReader.OpenMakerAppAsync()) return;
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:windowsupdate-optionalupdates"));
        Toast?.Invoke("Your device maker's app wasn't found, so Windows Update's optional updates are open.");
    }

    /// <summary>Called by the window after a settings change, to show it.</summary>
    public void Refresh() => Render(resetFocus: false);

    // ------------------------------------------------------------ Hold A to clean up

    private void StartHold()
    {
        if (_cleaning || TickedBytes <= 0) return;
        CancelHold();
        _holdStarted = DateTime.UtcNow;
        _holdProgress = 0;
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _holdTimer.Tick += (_, _) =>
        {
            if (InputRouter.Current is { } input && !input.IsDown(GameAction.A))
            {
                CancelHold();
                Render(resetFocus: false);
                return;
            }
            _holdProgress = Math.Min(1, (DateTime.UtcNow - _holdStarted) / HoldFor);
            if (_holdProgress >= 1)
            {
                CancelHold();
                _ = CleanAsync();
                return;
            }
            Render(resetFocus: false);
        };
        _holdTimer.Start();
        Render(resetFocus: false);
    }

    private void CancelHold()
    {
        _holdTimer?.Stop();
        _holdTimer = null;
        _holdProgress = null;
    }

    private async Task CleanAsync()
    {
        if (_roots is not { } roots || _categories is null) return;
        var ticked = _categories.Where(c => _ticked.Contains(c.Kind)).ToList();
        _cleaning = true;
        Render(resetFocus: false);
        var protectedFolders = _protected;
        CleanupResult? result = null;
        try
        {
            result = await Task.Run(() => Cleanup.Run(ticked, roots, protectedFolders, CleanupDisk.Instance,
                (verdict, folder) => folder ? SafeDelete.Folder(verdict) : SafeDelete.File(verdict)));
            foreach (var line in result.Log.Take(200)) CrashLog.Note("Clean up", line);
            CrashLog.Note("Clean up", $"Freed {result.Bytes} bytes; {result.Removed} removed, {result.Skipped} kept");
        }
        catch (Exception ex) { CrashLog.Write("Clean up · run", ex); }
        _cleaning = false;
        App.Services.Sounds.Play(UiSound.Open);
        Toast?.Invoke(result is null ? "Clean up stopped. Nothing else was removed."
            : result.Skipped > 0 ? $"Freed {Cleanup.Size(result.Bytes)} · {result.Skipped} item{(result.Skipped == 1 ? "" : "s")} in use were kept"
            : $"Freed {Cleanup.Size(result.Bytes)}");
        await ScanAsync();
    }

    // ------------------------------------------------------------ Input

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.B:
                App.Services.Sounds.Play(UiSound.Back);
                CancelHold();
                _scan?.Cancel();
                BackRequested?.Invoke();
                return;
            case GameAction.Y:
                if (_cleaning || _scanning) { App.Services.Sounds.Play(UiSound.Bump); return; }
                App.Services.Sounds.Play(UiSound.Move);
                _ = ScanAsync();
                return;
            default:
                _list.HandleAction(action);
                return;
        }
    }

    private void UpdateHints()
    {
        var row = _list.Focused;
        var hints = new List<(string, string)>();
        if (row is { Enabled: true, Activate: not null }) hints.Add(("A", row.ActivateHint ?? "Select"));
        if (!_scanning && !_cleaning) hints.Add(("Y", "Measure again"));
        hints.Add(("B", "Back"));
        _hints.SetHints(hints.ToArray());
    }
}
