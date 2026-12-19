using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #339: Library › Installed › Add a game. Three steps, "ADD A GAME · N OF 3": the program (.exe, with the controller
/// folder browser and recent folders), its details (name, program, start in, launch options) and the cover. Y moves on,
/// B steps back (on step 1 it leaves); nothing is saved until "Add". Also edits an added game (Game options › Edit
/// details) and finds a program that moved (Find it), as one Details page with Save.
/// </summary>
public sealed partial class AddGameView : UserControl, IInputView
{
    private static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB5, 0x44);
    private static readonly Color Dim = Color.FromArgb(255, 0x6B, 0x74, 0x82);

    private readonly TextBlock _crumb = TypeScale.Text("Library › Installed", TypeScale.SecondaryToken);
    private readonly TextBlock _title = TypeScale.Text("Add a game", TypeScale.TitleToken);
    private readonly TextBlock _progress = TypeScale.Text("", TypeScale.OverlineToken);
    private readonly TextBlock _question = TypeScale.Text("", TypeScale.SectionToken);
    private readonly TextBlock _help = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly OptionsList _list = new();
    private readonly TextBlock _disclaimer = TypeScale.Text(AddedGames.Disclaimer, TypeScale.SecondaryToken);
    private readonly HintsBar _hints = new();

    /// <summary>0 program, 1 details, 2 cover.</summary>
    private int _step;
    private bool _editing;
    private string _id = AddedGame.NewId();
    private string? _program;
    private string _name = "";
    private string? _startIn;
    private string _options = "";
    private bool _sgdbCover = true;
    private bool _browsing;
    private bool _browsingFolder;
    private string _browsePath = "";
    private IReadOnlyList<string> _recent = [];

    public event Action? BackRequested;
    /// <summary>"Add" or "Save": the game, and whether to choose its cover from SteamGridDB next.</summary>
    public event Action<AddedGame, bool>? Saved;
    /// <summary>The program picked is already a game in the library: go to it.</summary>
    public event Action<Game>? ShowExisting;
    public Func<string, string, string, Task<bool>>? Confirm { get; set; }
    public Func<string, string, string, Task<string?>>? EditText { get; set; }
    /// <summary>Every game now, to tell a program already in the library.</summary>
    public Func<IReadOnlyList<Game>>? Games { get; set; }
    /// <summary>Whether SteamGridDB can be searched (a key is set).</summary>
    public Func<bool>? HasSteamGridDb { get; set; }

    public AddGameView()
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
        var question = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 14) };
        question.Children.Add(_progress);
        question.Children.Add(_question);
        question.Children.Add(_help);
        var inner = new Grid { Padding = new Thickness(32, 24, 32, 12) };
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.Children.Add(question);
        Grid.SetRow(_list, 1);
        inner.Children.Add(_list);
        Grid.SetRow(_disclaimer, 2);
        inner.Children.Add(_disclaimer);
        var card = new Border
        {
            Margin = new Thickness(96, 0, 96, 24),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0x23, 0x2A, 0x35)),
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
            TypeScale.Style(_progress, TypeScale.OverlineToken);
            TypeScale.Style(_question, TypeScale.SectionToken);
            TypeScale.Style(_help, TypeScale.SecondaryToken);
            TypeScale.Style(_disclaimer, TypeScale.SecondaryToken);
            Render(resetFocus: false);
        };
    }

    /// <summary>A new game (null), or editing one; <paramref name="findProgram"/> opens the browser at once (Find it).</summary>
    public void Start(AddedGame? existing, IReadOnlyList<string> recentFolders, bool findProgram = false)
    {
        _recent = recentFolders;
        _editing = existing is not null;
        _id = existing?.Id ?? AddedGame.NewId();
        _program = existing?.ProgramPath;
        _name = existing?.Name ?? "";
        _startIn = existing?.StartIn;
        _options = existing?.LaunchOptions ?? "";
        _sgdbCover = HasSteamGridDb?.Invoke() ?? false;
        _step = _editing ? 1 : 0;
        _title.Text = _editing ? (findProgram ? "Find the program" : "Edit details") : "Add a game";
        _browsing = false;
        if (findProgram) OpenBrowser(folder: false, _program is null ? null : AddedGames.DirectoryOf(_program));
        Render(resetFocus: true);
    }

    public void OnShown() => Render(resetFocus: false);

    public async void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.B when _browsing:
                sounds.Play(UiSound.Back);
                if (_browsePath.Length == 0) _browsing = false;
                else _browsePath = FolderBrowser.Parent(_browsePath) ?? "";
                Render(resetFocus: true);
                return;
            case GameAction.Y when !_browsing && !_editing && _step < 2:
                if (Blocker() is { } why)
                {
                    sounds.Play(UiSound.Bump);
                    _help.Text = why;
                    _help.Foreground = new SolidColorBrush(Amber);
                    return;
                }
                sounds.Play(UiSound.Page);
                _step++;
                Render(resetFocus: true);
                return;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                if (!_editing && _step > 0) { _step--; Render(resetFocus: true); return; }
                var dirty = _program is not null;
                if (!dirty || Confirm is null || await Confirm(_editing ? "Leave without saving?" : "Leave Add a game?", "Nothing has been saved.", "Leave"))
                    BackRequested?.Invoke();
                return;
            default:
                _list.HandleAction(action);
                return;
        }
    }

    private string? Blocker() => _step switch
    {
        0 when _program is null => "Pick the game's program first.",
        1 when string.IsNullOrWhiteSpace(_name) => "Give the game a name.",
        _ => null,
    };

    // ------------------------------------------------------------ Rendering

    private void Render(bool resetFocus)
    {
        _progress.Text = _editing ? "" : $"ADD A GAME · {_step + 1} OF 3";
        _question.Text = _browsing ? (_browsingFolder ? "Start in" : "Pick the program") : _step switch
        {
            0 => "Which program starts the game?",
            1 => "Check the details",
            _ => "Pick a cover",
        };
        _help.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _help.Text = _browsing
            ? (_browsePath.Length == 0 ? "This PC" : _browsePath) + (_browsingFolder ? " · open the folder, then Use this folder" : " · pick the game's .exe")
            : _step switch
            {
                0 => "A game that isn't on any store: a standalone game or a PC port. Pick its .exe.",
                1 => "Everything can be changed later in Game options › Edit details.",
                _ => "Artwork from SteamGridDB by name, or a tile with the game's name.",
            };
        _disclaimer.Visibility = !_browsing && _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        _list.SetRows(_browsing ? BrowserRows() : _step switch { 0 => ProgramRows(), 1 => DetailRows(), _ => CoverRows() }, resetFocus);
        UpdateHints();
    }

    private IEnumerable<OptionRow> ProgramRows()
    {
        if (_program is { } path)
            yield return new OptionRow("program", OtherLaunch.FileName(path))
            {
                Glyph = "\uE756",
                Detail = File.Exists(path) ? path : $"Program not found · {path}",
                Value = File.Exists(path) ? "✓" : "!",
                ActivateHint = "Next",
                Activate = () => OnAction(GameAction.Y),
            };
        yield return new OptionRow("browse", "Browse for a program")
        {
            Glyph = "\uE8B7",
            Detail = "Folders and .exe files on this PC",
            Opens = true,
            ActivateHint = "Browse",
            Activate = () => { OpenBrowser(folder: false, null); Render(resetFocus: true); },
        };
        foreach (var f in _recent.Where(Directory.Exists))
        {
            var folder = f;
            var count = 0;
            try { count = Directory.EnumerateFiles(folder, "*.exe").Take(100).Count(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            yield return new OptionRow("recent-" + folder, folder)
            {
                Section = "Recent folders",
                Glyph = "\uE8B7",
                Detail = count == 1 ? "1 program" : $"{count} programs",
                Opens = true,
                ActivateHint = "Open",
                Activate = () => { OpenBrowser(folder: false, folder); Render(resetFocus: true); },
            };
        }
    }

    private IEnumerable<OptionRow> DetailRows()
    {
        yield return new OptionRow("name", "Name")
        {
            Value = _name,
            ActivateHint = "Edit",
            Activate = async () =>
            {
                if (EditText is null || await EditText("Name", "The game's name, as Game Atlas shows it.", _name) is not { } v || string.IsNullOrWhiteSpace(v)) return;
                _name = v.Trim();
                Render(resetFocus: false);
            },
        };
        yield return new OptionRow("program", "Program")
        {
            Detail = _program is { } p ? (File.Exists(p) ? p : $"Program not found · {p}") : "None yet",
            Value = _program is { } p2 && File.Exists(p2) ? null : "!",
            ActivateHint = "Change",
            Opens = true,
            Activate = () => { OpenBrowser(folder: false, _program is null ? null : AddedGames.DirectoryOf(_program)); Render(resetFocus: true); },
        };
        yield return new OptionRow("startin", "Start in")
        {
            Detail = string.IsNullOrWhiteSpace(_startIn) ? $"The program's folder{(_program is null ? "" : $" · {AddedGames.DirectoryOf(_program)}")}" : _startIn,
            ActivateHint = "Change",
            Opens = true,
            Activate = () => { OpenBrowser(folder: true, _startIn ?? (_program is null ? null : AddedGames.DirectoryOf(_program))); Render(resetFocus: true); },
            Secondary = string.IsNullOrWhiteSpace(_startIn) ? null : () => { _startIn = null; Render(resetFocus: false); },
            SecondaryHint = "Program's folder",
        };
        yield return new OptionRow("options", "Launch options")
        {
            Detail = string.IsNullOrWhiteSpace(_options) ? "None · text added after the program, passed as typed" : _options,
            ActivateHint = "Edit",
            Activate = async () =>
            {
                if (EditText is null || await EditText("Launch options", "Added after the program, exactly as typed (for example -fullscreen).", _options) is not { } v) return;
                _options = v.Trim();
                Render(resetFocus: false);
            },
        };
        if (_editing)
            yield return new OptionRow("save", "Save")
            {
                Primary = true,
                Glyph = "\uE74E",
                Enabled = _program is not null && !string.IsNullOrWhiteSpace(_name),
                ActivateHint = "Save",
                Activate = () => Save(chooseCover: false),
            };
    }

    private IEnumerable<OptionRow> CoverRows()
    {
        var sgdb = HasSteamGridDb?.Invoke() ?? false;
        yield return new OptionRow("cover-sgdb", "Choose from SteamGridDB")
        {
            Glyph = "\uE8B9",
            Detail = sgdb ? $"Posters found for \"{_name}\": pick one after adding" : "Needs SteamGridDB. Add your key in Settings › Artwork.",
            Value = _sgdbCover && sgdb ? "✓" : null,
            Enabled = sgdb,
            ActivateHint = "Choose",
            Activate = () => { _sgdbCover = true; Render(resetFocus: false); },
        };
        yield return new OptionRow("cover-title", "Title tile")
        {
            Glyph = "\uE8D2",
            Detail = "The game's name on a colour; SteamGridDB art fills in later when it finds some",
            Value = !_sgdbCover || !sgdb ? "✓" : null,
            ActivateHint = "Choose",
            Activate = () => { _sgdbCover = false; Render(resetFocus: false); },
        };
        yield return new OptionRow("add", $"Add {_name}")
        {
            Primary = true,
            Glyph = "\uE710",
            ActivateHint = "Add",
            Activate = () => Save(chooseCover: _sgdbCover && sgdb),
        };
    }

    private void Save(bool chooseCover)
    {
        if (_program is null || string.IsNullOrWhiteSpace(_name)) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Confirm);
        Saved?.Invoke(new AddedGame
        {
            Id = _id, Name = _name.Trim(), ProgramPath = _program,
            StartIn = string.IsNullOrWhiteSpace(_startIn) ? null : _startIn, LaunchOptions = _options,
        }, chooseCover);
    }

    // ------------------------------------------------------------ Browser

    private IEnumerable<OptionRow> BrowserRows()
    {
        foreach (var e in FolderBrowser.List(_browsePath, programs: !_browsingFolder))
        {
            var entry = e;
            yield return new OptionRow("browse-" + entry.Kind + entry.Path, entry.Label)
            {
                Glyph = entry.Kind switch
                {
                    BrowseKind.Up => "\uE74A",
                    BrowseKind.UseFolder => "\uE73E",
                    BrowseKind.Drive => "\uEDA2",
                    BrowseKind.Program => "\uE756",
                    _ => "\uE8B7",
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

    private void OpenBrowser(bool folder, string? at)
    {
        _browsing = true;
        _browsingFolder = folder;
        _browsePath = at is not null && Directory.Exists(at) ? at : "";
    }

    private async void Browse(BrowseEntry entry)
    {
        switch (entry.Kind)
        {
            case BrowseKind.Up or BrowseKind.Drive or BrowseKind.Folder:
                _browsePath = entry.Path;
                Render(resetFocus: true);
                break;
            case BrowseKind.UseFolder:
                _startIn = entry.Path;
                _browsing = false;
                Render(resetFocus: true);
                break;
            case BrowseKind.Program:
                if (AddedGames.Existing(Games?.Invoke() ?? [], entry.Path, _editing ? AddedGames.GameId(new AddedGame { Id = _id, Name = "", ProgramPath = "" }) : null) is { } existing)
                {
                    App.Services.Sounds.Play(UiSound.Bump);
                    if (Confirm is not null && await Confirm("Already in your library", $"{existing.Title} starts with this program.", "Go to it"))
                        ShowExisting?.Invoke(existing);
                    return;
                }
                string? product = null;
                try { product = FileVersionInfo.GetVersionInfo(entry.Path).ProductName; } catch (Exception) { }
                var moved = _program is not null;
                _program = entry.Path;
                if (!_editing || string.IsNullOrWhiteSpace(_name)) _name = AddedGames.SuggestName(entry.Path, product);
                CrashLog.Note("Add a game", $"Program {OtherLaunch.FileName(entry.Path)}{(moved ? " (changed)" : "")}");
                _browsing = false;
                if (!_editing && _step == 0) _step = 1; // straight on to the details
                Render(resetFocus: true);
                break;
        }
    }

    private void UpdateHints()
    {
        var row = _list.Focused;
        var hints = new List<(string, string)>();
        if (row is { Enabled: true } && (row.Activate is not null || row.Adjust is not null))
            hints.Add(("A", row.ActivateHint ?? "Select"));
        if (row is { Secondary: not null, SecondaryHint: { } sh }) hints.Add(("X", sh));
        if (_browsing) hints.Add(("B", _browsePath.Length == 0 ? "Close" : "Up a folder"));
        else
        {
            if (!_editing && _step < 2) hints.Add(("Y", "Next"));
            hints.Add(("B", _editing || _step == 0 ? "Leave" : "Previous step"));
        }
        _hints.SetHints(hints.ToArray());
    }
}
