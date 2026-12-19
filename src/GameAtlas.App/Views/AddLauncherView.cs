using System.Diagnostics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.OtherPlatforms;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// Settings › Other platforms › Add launcher (#306): six steps with a step tracker on the left, one question each.
/// Y moves on, B steps back (on the first step it asks before leaving); nothing is saved until "Scan and add" on the
/// last step. The program and the game folder are picked with a controller-friendly browser (drives, folders, .exe
/// files). Also edits a launcher, starting from its values.
/// </summary>
public sealed partial class AddLauncherView : UserControl, IInputView
{
    private static readonly Color Green = Color.FromArgb(255, 0x3F, 0xBF, 0x5A);
    private static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB5, 0x44);
    private static readonly Color Dim = Color.FromArgb(255, 0x6B, 0x74, 0x82);

    private readonly TextBlock _crumb = TypeScale.Text("Settings › Library › Other platforms", TypeScale.SecondaryToken);
    private readonly TextBlock _title = TypeScale.Text("Add launcher", TypeScale.TitleToken);
    private readonly StackPanel _tracker = new() { Spacing = 18, Padding = new Thickness(22, 26, 16, 26) };
    private readonly TextBlock _progress = TypeScale.Text("", TypeScale.OverlineToken);
    private readonly TextBlock _question = TypeScale.Text("", TypeScale.SectionToken);
    private readonly TextBlock _help = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly OptionsList _list = new();
    private readonly TextBlock _disclaimer = TypeScale.Text(AddLauncherFlow.Disclaimer, TypeScale.SecondaryToken);
    private readonly HintsBar _hints = new();

    private AddLauncherFlow _flow = new();
    /// <summary>The browser is open: picking the program (true) or the game folder (false). Null: the step's own rows.</summary>
    private bool? _browsing;
    /// <summary>The folder the browser shows; empty for the drives.</summary>
    private string _browsePath = "";
    private bool _advanced;
    private int _run;
    private int? _folderCount;
    private GameFileScan? _scan;
    private OtherPlatformsTester.Outcome? _test;
    private bool _testing;

    public event Action? BackRequested;
    /// <summary>"Scan and add": the launcher to save (new, or the edited one with the same id).</summary>
    public event Action<Launcher>? Added;
    /// <summary>Asks the user a yes/no question (title, text, yes button).</summary>
    public Func<string, string, string, Task<bool>>? Confirm { get; set; }
    /// <summary>Edits a line of text with the keyboard (title, help, current value); null when cancelled.</summary>
    public Func<string, string, string, Task<string?>>? EditText { get; set; }
    /// <summary>Brings Game Atlas back in front after the test launch closed the program.</summary>
    public Action? BringToFront { get; set; }

    public AddLauncherView()
    {
        _crumb.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _help.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _help.TextWrapping = TextWrapping.WrapWholeWords;
        _question.TextWrapping = TextWrapping.WrapWholeWords;
        _disclaimer.Foreground = new SolidColorBrush(Dim);
        _disclaimer.TextWrapping = TextWrapping.WrapWholeWords;
        _disclaimer.Margin = new Thickness(0, 12, 0, 8);
        _list.UsePaneLayout();
        _list.FocusVisible = true;
        _list.FocusChanged += UpdateHints;

        var head = new StackPanel { Spacing = 6, Margin = new Thickness(96, 40, 96, 24) };
        head.Children.Add(_crumb);
        head.Children.Add(_title);

        var trackerBox = new Border
        {
            Width = 230,
            CornerRadius = new CornerRadius(14, 0, 0, 14),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x14, 0x18, 0x20)),
            Child = _tracker,
        };
        var question = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 14) };
        question.Children.Add(_progress);
        question.Children.Add(_question);
        question.Children.Add(_help);
        var right = new Grid { Padding = new Thickness(28, 24, 28, 12) };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.Children.Add(question);
        Grid.SetRow(_list, 1);
        right.Children.Add(_list);
        Grid.SetRow(_disclaimer, 2);
        right.Children.Add(_disclaimer);

        var card = new Grid { Margin = new Thickness(96, 0, 96, 24) };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var frame = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0x23, 0x2A, 0x35)),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
        };
        Grid.SetColumnSpan(frame, 2);
        card.Children.Add(frame);
        card.Children.Add(trackerBox);
        Grid.SetColumn(right, 1);
        card.Children.Add(right);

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
            TypeScale.Style(_progress, TypeScale.OverlineToken);
            TypeScale.Style(_question, TypeScale.SectionToken);
            TypeScale.Style(_help, TypeScale.SecondaryToken);
            TypeScale.Style(_disclaimer, TypeScale.SecondaryToken);
            Render(resetFocus: false);
        };
    }

    /// <summary>A new launcher (null), or editing one; <paramref name="findProgram"/> opens the program browser at once.</summary>
    public void Start(Launcher? existing, bool findProgram = false)
    {
        _flow = existing is null ? new AddLauncherFlow() : new AddLauncherFlow(existing);
        _title.Text = existing is null ? "Add launcher" : "Edit launcher";
        _run++;
        _browsing = null;
        _advanced = false;
        _scan = null;
        _test = null;
        _testing = false;
        _folderCount = null;
        if (findProgram) OpenBrowser(program: true, existing?.ProgramPath is { } p ? FolderBrowser.Parent(p) : null);
        Render(resetFocus: true);
        CountFolder();
    }

    public void OnShown() => Render(resetFocus: false);

    public async void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Y when _browsing is null && !_flow.IsLast:
                var blocker = _flow.Blocker(File.Exists, Directory.Exists);
                if (blocker is not null || !_flow.Next(File.Exists, Directory.Exists))
                {
                    sounds.Play(UiSound.Bump);
                    _help.Text = blocker ?? AddLauncherFlow.Help(_flow.Step);
                    _help.Foreground = new SolidColorBrush(Amber);
                    return;
                }
                sounds.Play(UiSound.Page);
                EnterStep();
                return;
            case GameAction.B when _browsing is not null:
                sounds.Play(UiSound.Back);
                if (_browsePath.Length == 0) _browsing = null;
                else _browsePath = FolderBrowser.Parent(_browsePath) ?? "";
                Render(resetFocus: true);
                return;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                if (_flow.Back()) { _run++; _testing = false; Render(resetFocus: true); return; }
                // Step 1: nothing is saved yet; ask before throwing the answers away.
                var leave = Confirm is null || await Confirm(_flow.EditingId is null ? "Leave Add launcher?" : "Leave without saving?",
                    "Nothing has been saved.", "Leave");
                if (leave) { _run++; BackRequested?.Invoke(); }
                return;
            default:
                _list.HandleAction(action);
                return;
        }
    }

    /// <summary>Moving onto a step: the last step scans the folder and runs the test launch.</summary>
    private void EnterStep()
    {
        _browsing = null;
        Render(resetFocus: true);
        if (_flow.IsLast) _ = TestAndScanAsync();
        else if (_flow.Step == AddLauncherStep.GameFolder) CountFolder();
    }

    // ------------------------------------------------------------ Rendering

    private void Render(bool resetFocus)
    {
        RenderTracker();
        _progress.Text = _flow.Progress;
        _question.Text = AddLauncherFlow.Question(_flow.Step);
        _help.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _help.Text = _browsing is { } program
            ? (_browsePath.Length == 0 ? "This PC" : _browsePath) + (program ? " · pick the program's .exe" : " · open the folder, then Use this folder")
            : AddLauncherFlow.Help(_flow.Step);
        _list.SetRows(_browsing is { } p2 ? BrowserRows(p2) : StepRows(), resetFocus);
        UpdateHints();
    }

    private void RenderTracker()
    {
        _tracker.Children.Clear();
        foreach (var step in AddLauncherFlow.Steps)
        {
            var done = step < _flow.Step;
            var current = step == _flow.Step;
            var number = new TextBlock
            {
                Text = done ? "✓" : ((int)step + 1).ToString(),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var circle = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(done || current ? Accent.Line : Color.FromArgb(255, 0x3A, 0x42, 0x52)),
                Background = new SolidColorBrush(done ? Accent.Fill : Microsoft.UI.Colors.Transparent),
                Child = number,
            };
            var label = TypeScale.Text(AddLauncherFlow.Title(step), TypeScale.SecondaryToken);
            label.Foreground = new SolidColorBrush(done ? Accent.Line : current ? TypeScale.Primary : Dim);
            label.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(circle);
            row.Children.Add(label);
            AutomationProperties.SetName(row, $"{AddLauncherFlow.Title(step)}{(done ? ", done" : current ? ", current step" : "")}");
            if (done)
            {
                var target = step;
                row.Tapped += (_, _) => { _flow.GoTo(target); _run++; _testing = false; EnterStep(); };
            }
            _tracker.Children.Add(row);
        }
    }

    private IEnumerable<OptionRow> StepRows() => _flow.Step switch
    {
        AddLauncherStep.Program => ProgramRows(),
        AddLauncherStep.Platform => PlatformRows(),
        AddLauncherStep.ProgramSetup => SetupRows(),
        AddLauncherStep.GameFolder => FolderRows(),
        AddLauncherStep.FileTypes => FileTypeRows(),
        AddLauncherStep.LaunchOptions => LaunchRows(),
        _ => TestRows(),
    };

    private IEnumerable<OptionRow> ProgramRows()
    {
        if (_flow.ProgramPath is { } path)
        {
            var there = File.Exists(path);
            yield return new OptionRow("program", _flow.ProgramName ?? OtherLaunch.FileName(path))
            {
                Glyph = "",
                Detail = there ? path : $"Program not found · {path}",
                Value = there ? "✓" : "!",
                ActivateHint = "Choose another",
                Activate = () => { OpenBrowser(program: true, FolderBrowser.Parent(path)); Render(resetFocus: true); },
            };
        }
        yield return new OptionRow("browse", _flow.ProgramPath is null ? "Find the program" : "Choose another program")
        {
            Glyph = "",
            Detail = "Browse this PC for the program's .exe",
            Opens = true,
            ActivateHint = "Browse",
            Activate = () => { OpenBrowser(program: true, null); Render(resetFocus: true); },
        };
    }

    private IEnumerable<OptionRow> PlatformRows()
    {
        var suggested = LaunchPresets.For(_flow.ProgramPath)?.Platforms ?? [];
        foreach (var p in Platforms.All.OrderBy(p => suggested.Contains(p.Name) ? 0 : 1))
        {
            var name = p.Name;
            yield return new OptionRow("platform-" + name, name)
            {
                Value = string.Equals(_flow.Platform, name, StringComparison.OrdinalIgnoreCase) ? "✓" : null,
                Detail = suggested.Contains(name) ? $"Works with {_flow.ProgramName}" : null,
                ActivateHint = "Choose",
                Activate = () => { _flow.SetPlatform(name); Render(resetFocus: false); },
            };
        }
    }

    /// <summary>
    /// #322: Program setup. For a program Game Atlas knows needs system files (DuckStation, PCSX2) it says whether they're
    /// in place; for any program it can open the program on its own, so the user finishes its first-time setup there.
    /// Never blocks: Y (or Continue) moves on.
    /// </summary>
    private IEnumerable<OptionRow> SetupRows()
    {
        var path = _flow.ProgramPath;
        var name = _flow.ProgramName ?? "the program";
        SetupState state;
        try { state = ProgramSetup.Check(path, ProgramSetup.Real()); }
        catch (Exception) { state = SetupState.Unknown; }
        var (title, detail) = ProgramSetup.Status(name, path, state);
        var notReady = state is SetupState.Missing or SetupState.NotOpenedYet;
        yield return new OptionRow("setup-status", title)
        {
            Glyph = state == SetupState.Ready ? "\uE73E" : "\uE7BA",
            Detail = detail,
            Value = state switch { SetupState.Ready => "✓", SetupState.Unknown => null, _ => "!" },
        };
        yield return new OptionRow("setup-open", $"Open {name}")
        {
            Primary = notReady,
            Glyph = "\uE8A7",
            Detail = "Opens the program on its own, without a game. Finish its setup, close it, and Game Atlas checks again.",
            Opens = true,
            ActivateHint = "Open",
            Activate = OpenProgramForSetup,
        };
        if (state != SetupState.Unknown)
            yield return new OptionRow("setup-check", "Check again")
            {
                Glyph = "\uE72C",
                Detail = "After finishing the setup in the program",
                ActivateHint = "Check",
                Activate = () => { App.Services.Sounds.Play(UiSound.Confirm); Render(resetFocus: false); },
            };
        yield return new OptionRow("setup-next", notReady ? "Continue anyway" : "Continue")
        {
            Primary = !notReady,
            Glyph = "\uE72A",
            Detail = notReady ? "Games won't open until the program is set up" : null,
            ActivateHint = "Next",
            Activate = () => OnAction(GameAction.Y),
        };
    }

    private void OpenProgramForSetup()
    {
        if (_flow.ProgramPath is not { } path) return;
        try
        {
            var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            });
            CrashLog.Note("Other platforms", $"Program setup: opened {OtherLaunch.FileName(path)}");
            if (process is not null) _ = RecheckWhenClosedAsync(process, _run);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Other platforms program setup", ex);
            App.Services.Sounds.Play(UiSound.Bump);
            _help.Text = $"Couldn't open {_flow.ProgramName}: {ex.Message}";
            _help.Foreground = new SolidColorBrush(Amber);
        }
    }

    /// <summary>When the program closes again, the step checks the setup again (if the user is still on it).</summary>
    private async Task RecheckWhenClosedAsync(Process process, int run)
    {
        using (process)
        {
            try { await process.WaitForExitAsync(); }
            catch (Exception) { return; }
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            if (run == _run && _browsing is null && _flow.Step == AddLauncherStep.ProgramSetup) Render(resetFocus: false);
        });
    }

    private IEnumerable<OptionRow> FolderRows()
    {
        if (_flow.Folder is { } folder)
            yield return new OptionRow("folder", folder)
            {
                Glyph = "",
                Detail = !Directory.Exists(folder) ? "Can't be reached" : _folderCount is { } n ? FolderBrowser.FolderDetail(folder, n) : "Counting game files…",
                Value = "✓",
                ActivateHint = "Choose folder",
                Activate = () => { OpenBrowser(program: false, folder); Render(resetFocus: true); },
            };
        yield return new OptionRow("choose-folder", _flow.Folder is null ? "Choose the folder" : "Choose another folder")
        {
            Glyph = "",
            Opens = true,
            ActivateHint = "Choose folder",
            Activate = () => { OpenBrowser(program: false, _flow.Folder is null ? null : FolderBrowser.Parent(_flow.Folder)); Render(resetFocus: true); },
        };
    }

    private IEnumerable<OptionRow> FileTypeRows()
    {
        foreach (var type in _flow.FileTypeChoices())
        {
            var t = type;
            var on = _flow.FileTypes.Contains(t, StringComparer.OrdinalIgnoreCase);
            void Flip() { _flow.ToggleFileType(t); Render(resetFocus: false); }
            yield return new OptionRow("type-" + t, t)
            {
                Value = on ? "On" : "Off",
                ActivateHint = on ? "Turn off" : "Turn on",
                Activate = Flip,
                Adjust = _ => Flip(),
            };
        }
    }

    private IEnumerable<OptionRow> LaunchRows()
    {
        var preset = LaunchPresets.For(_flow.ProgramPath);
        var standard = LaunchPresets.Defaults(_flow.ProgramPath, _flow.Platform).Arguments;
        var changed = !string.Equals(_flow.Arguments, standard, StringComparison.Ordinal);
        yield return new OptionRow("launch-summary", changed ? "Your own launch options" : preset is null ? "Open the game file" : $"{preset.Name}'s usual options")
        {
            Glyph = "",
            Detail = changed ? "Changed under Advanced." : "Most programs need nothing else. Change it under Advanced if a test launch doesn't work.",
        };
        yield return new OptionRow("advanced", "Advanced")
        {
            Value = _advanced ? "Hide" : "Show",
            ActivateHint = _advanced ? "Hide" : "Show",
            Activate = () => { _advanced = !_advanced; Render(resetFocus: false); },
        };
        if (!_advanced) yield break;
        yield return new OptionRow("command-line", "Command line")
        {
            Glyph = "",
            Detail = $"\"{OtherLaunch.FileName(_flow.ProgramPath ?? "")}\" {_flow.Arguments}",
            Help = "{file} is replaced by the game file. A keyboard is needed to edit it.",
            ActivateHint = "Edit",
            Activate = EditArguments,
        };
        if (changed)
            yield return new OptionRow("command-reset", "Back to the usual options")
            {
                Glyph = "",
                Detail = standard,
                Activate = () => { _flow.SetArguments(standard); Render(resetFocus: false); },
            };
    }

    private async void EditArguments()
    {
        if (EditText is null) return;
        var text = await EditText("Command line", "Use {file} where the game file goes.", _flow.Arguments);
        if (text is null) return;
        _flow.SetArguments(text);
        Render(resetFocus: false);
    }

    private string? SetupHint()
    {
        try { return ProgramSetup.FailureHint(_flow.ProgramName ?? "The program", ProgramSetup.Check(_flow.ProgramPath, ProgramSetup.Real())); }
        catch (Exception) { return null; }
    }

    private IEnumerable<OptionRow> TestRows()
    {
        var scan = _scan;
        if (_testing || scan is null)
        {
            yield return new OptionRow("test", scan is null ? "Looking for games…" : "Testing…")
            {
                Glyph = "",
                Detail = scan is null ? _flow.Folder : $"Opening \"{scan.Games.FirstOrDefault()?.Title}\" with {_flow.ProgramName}, then closing it again.",
                Busy = true,
            };
        }
        else if (scan.Games.Count == 0)
        {
            yield return new OptionRow("test", "No games found")
            {
                Glyph = "",
                Detail = scan.FolderMissing ? "The folder can't be reached." : "No file in the folder is a listed file type. Go back and check Game folder and File types.",
                Enabled = false,
                Reason = "Nothing to add",
            };
        }
        else if (_test is { } t)
        {
            // #322: a failed test with the program not set up says that, not just "closed straight away".
            var setupHint = t.Ok ? null : SetupHint();
            yield return new OptionRow("test", setupHint is null ? t.Title : "The program isn't set up yet")
            {
                Glyph = t.Ok ? "" : "",
                Detail = setupHint ?? t.Detail,
                Value = t.Ok ? "✓" : "!",
            };
        }
        if (scan is not null && !_testing && scan.Games.Count > 0)
        {
            var failed = _test is { Ok: false };
            var add = new OptionRow("add", TestLaunch.AddLabel(failed, scan, _flow.EditingId is not null))
            {
                // #311: after a failed test, adding is the second choice, never the accent fill.
                Primary = !failed,
                Glyph = failed ? "\uE710" : null,
                Detail = string.Join(" · ", AddLauncherFlow.Summary(scan)),
                ActivateHint = "Add",
                Activate = Add,
            };
            var retest = new OptionRow("retest", "Test launch again")
            {
                Primary = failed,
                Glyph = "\uE768",
                Detail = failed ? "Opens the game again, then closes it" : null,
                ActivateHint = "Test",
                Activate = () => _ = TestAndScanAsync(),
            };
            if (failed)
            {
                yield return retest;
                yield return add;
                // #311: what was run, so it's clear what to change in Launch options.
                yield return new OptionRow("command", "Advanced") { Glyph = "\uE756", Detail = _test!.Command };
            }
            else
            {
                yield return add;
                yield return retest;
            }
        }
    }

    private void Add()
    {
        var launcher = _flow.Build();
        _run++;
        Added?.Invoke(launcher);
    }

    private IEnumerable<OptionRow> BrowserRows(bool program)
    {
        foreach (var e in FolderBrowser.List(_browsePath, program))
        {
            var entry = e;
            yield return new OptionRow("browse-" + entry.Kind + entry.Path, entry.Label)
            {
                Glyph = entry.Kind switch
                {
                    BrowseKind.Up => "",
                    BrowseKind.UseFolder => "",
                    BrowseKind.Drive => "",
                    BrowseKind.Program => "",
                    _ => "",
                },
                Primary = entry.Kind == BrowseKind.UseFolder,
                Detail = entry.Kind == BrowseKind.UseFolder ? entry.Path : null,
                ActivateHint = entry.Kind switch
                {
                    BrowseKind.Program => "Pick",
                    BrowseKind.UseFolder => "Use this folder",
                    BrowseKind.Up => "Up",
                    _ => "Open",
                },
                Activate = () => Browse(entry),
            };
        }
    }

    private void OpenBrowser(bool program, string? at)
    {
        _browsing = program;
        _browsePath = at is not null && Directory.Exists(at) ? at : "";
    }

    private void Browse(BrowseEntry entry)
    {
        switch (entry.Kind)
        {
            case BrowseKind.Up or BrowseKind.Drive or BrowseKind.Folder:
                _browsePath = entry.Path;
                Render(resetFocus: true);
                break;
            case BrowseKind.Program:
                string? product = null;
                try { product = FileVersionInfo.GetVersionInfo(entry.Path).ProductName; } catch (Exception) { }
                _flow.SetProgram(entry.Path, product);
                CrashLog.Note("Other platforms", $"Add launcher: program {OtherLaunch.FileName(entry.Path)}");
                _browsing = null;
                Render(resetFocus: true);
                break;
            case BrowseKind.UseFolder:
                _flow.Folder = entry.Path;
                _browsing = null;
                Render(resetFocus: true);
                CountFolder();
                break;
        }
    }

    /// <summary>The Game folder step's "44 files found", counted off the UI thread.</summary>
    private async void CountFolder()
    {
        _folderCount = null;
        if (_flow.Folder is not { } folder || _flow.FileTypes.Count == 0 && Platforms.Find(_flow.Platform) is null) return;
        var run = _run;
        var types = _flow.FileTypes.Count > 0 ? _flow.FileTypes.ToList() : Platforms.Find(_flow.Platform)!.FileTypes.ToList();
        var scan = await Task.Run(() => GameFiles.Scan(folder, types));
        if (run != _run || _flow.Folder != folder) return;
        _folderCount = scan.Matching;
        if (_flow.Step == AddLauncherStep.GameFolder && _browsing is null) Render(resetFocus: false);
    }

    /// <summary>The last step: find the games, then open one with the program and close it again.</summary>
    private async Task TestAndScanAsync()
    {
        var run = ++_run;
        _testing = true;
        _test = null;
        _scan = null;
        Render(resetFocus: true);
        var launcher = _flow.Build();
        var scan = await Task.Run(() => GameFiles.Scan(launcher.Folder, launcher.FileTypes));
        if (run != _run) return;
        _scan = scan;
        Render(resetFocus: false);
        if (scan.Games.Count > 0)
        {
            var result = await OtherPlatformsTester.RunAsync(launcher, scan.Games[0]);
            if (run != _run) return;
            _test = result;
            BringToFront?.Invoke();
        }
        _testing = false;
        Render(resetFocus: true);
        if (_scan?.Games.Count > 0) _list.FocusKey(_test is { Ok: false } ? "retest" : "add"); // #311
    }

    private void UpdateHints()
    {
        var row = _list.Focused;
        var hints = new List<(string, string)>();
        if (row is { Enabled: true } && (row.Activate is not null || row.Adjust is not null))
            hints.Add(("A", row.ActivateHint ?? "Select"));
        if (_browsing is not null) hints.Add(("B", _browsePath.Length == 0 ? "Close" : "Up a folder"));
        else
        {
            if (!_flow.IsLast) hints.Add(("Y", "Next"));
            hints.Add(("B", _flow.Step == AddLauncherStep.Program ? "Leave" : "Previous step"));
        }
        _hints.SetHints(hints.ToArray());
    }
}
