using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.LosslessScaling;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>Lossless Scaling options for one game, or the defaults new games start from.</summary>
public sealed partial class LosslessView : UserControl, IInputView
{
    private Game? _game;
    private LsOptions _options = new();
    private LsOptions? _defaults;
    private LsEnvironment _env = new(26100, false, 60, 1080);
    private string? _exe;
    private bool _exeLooked;

    public event Action? BackRequested;
    /// <summary>(game id or null for the defaults, new options)</summary>
    public event Action<string?, LsOptions>? OptionsChanged;

    public LosslessView()
    {
        InitializeComponent();
        Hints.SetHints(("◀▶", "Change"), ("Y", "Reset to default"), ("B", "Back"));
    }

    /// <summary>Edit a game's profile (game set) or the defaults (game null).</summary>
    public async void Edit(Game? game, LosslessSettings settings, LsEnvironment env)
    {
        _game = game;
        _env = env;
        _options = game is null ? settings.Defaults : settings.For(game.Id);
        _defaults = game is null ? null : settings.Defaults;
        _exe = null;
        _exeLooked = game is null;
        SubtitleText.Text = game is null ? "Defaults for games" : game.Title;
        Rebuild(resetFocus: true);
        if (game is not null)
        {
            var options = _options;
            _exe = await Task.Run(() => GameExecutables.For(game, options));
            _exeLooked = true;
            if (ReferenceEquals(game, _game)) Rebuild();
        }
    }

    public void OnShown() => Rebuild();

    public void OnAction(GameAction action)
    {
        if (List.HandleAction(action)) return;
        if (action is GameAction.B)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }

    private void Set(LsOptions next)
    {
        _options = LsForm.Normalize(next);
        OptionsChanged?.Invoke(_game?.Id, _options);
        Rebuild();
    }

    private void Rebuild(bool resetFocus = false) =>
        List.SetRows(LosslessRows.Build(_game, _options, _defaults, _env, _exe, _exeLooked, Set), resetFocus);
}

/// <summary>The Lossless Scaling rows, shared by the full page and the Game drawer.</summary>
public static class LosslessRows
{
    /// <summary>
    /// The rows for one game (or the defaults when <paramref name="game"/> is null). With <paramref name="defaults"/>
    /// each changed field shows "Modified" and Y resets it (#23); a disabled field says why. When the game's program
    /// can't be found, a warning row is followed by its fix, "Choose program file" (when <paramref name="chooseProgram"/>
    /// is given).
    /// </summary>
    public static List<OptionRow> Build(Game? game, LsOptions options, LsOptions? defaults, LsEnvironment env, string? exe, bool exeLooked,
        Action<LsOptions> set, Action? chooseProgram = null)
    {
        var rows = new List<OptionRow>();
        var modified = game is not null && defaults is not null ? LsForm.Modified(options, defaults, env) : new HashSet<string>();
        if (game is not null)
        {
            var on = options.Enabled;
            var chosen = !string.IsNullOrWhiteSpace(options.ProgramFile);
            rows.Add(new OptionRow("enabled", "Use Lossless Scaling with this game")
            {
                Glyph = "\uE740",
                Value = on ? "On" : "Off",
                Detail = !exeLooked ? "Finding the game's program file…"
                    : exe is null ? null
                    : $"Scales {exe} when the game starts",
                Help = "Lossless Scaling starts minimised when you launch the game and scales it automatically.",
                Activate = () => set(options with { Enabled = !on }),
                Adjust = _ => set(options with { Enabled = !on }),
            });
            if (exeLooked && exe is null)
            {
                rows.Add(new OptionRow("exeMissing", "Couldn't find this game's program file")
                {
                    Warning = true,
                    Detail = "Lossless Scaling needs it to know which window to scale",
                });
            }
            if (chooseProgram is not null && exeLooked && (exe is null || chosen))
            {
                rows.Add(new OptionRow("chooseExe", "Choose program file")
                {
                    Glyph = "\uE8E5",
                    Opens = !chosen,
                    Value = chosen ? System.IO.Path.GetFileName(options.ProgramFile) : null,
                    Modified = chosen,
                    Detail = chosen ? "You chose this file" : "Pick the game's .exe",
                    Help = chosen ? "A picks another file · Y goes back to finding it automatically" : null,
                    Activate = chooseProgram,
                    Reset = () => set(options with { ProgramFile = null }),
                });
            }
        }
        string? section = null;
        foreach (var field in LsForm.Fields(options, env))
        {
            if (field.IsHeader) { section = field.Label; continue; }
            var f = field;
            var isModified = modified.Contains(f.Key);
            rows.Add(new OptionRow(f.Key, f.Label)
            {
                Section = section,
                Value = f.Value,
                Help = f.Help,
                Enabled = f.Enabled,
                Detail = f.Enabled ? null : f.Reason,
                Modified = isModified,
                Reset = isModified && defaults is not null ? () => set(LsForm.Reset(options, defaults, f.Key)) : null,
                Adjust = f.Adjust is { } adjust ? d => set(adjust(options, d)) : null,
                Activate = f.Activate is { } activate ? () => set(activate(options)) : null,
            });
        }
        if (game is not null && defaults is not null)
        {
            rows.Add(new OptionRow("reset", "Reset all to default")
            {
                Section = "Profile",
                Glyph = "\uE777",
                Enabled = modified.Count > 0,
                Detail = modified.Count > 0 ? $"{modified.Count} {(modified.Count == 1 ? "setting differs" : "settings differ")} from your defaults" : "Nothing changed from your defaults",
                Activate = () => set(defaults with { Enabled = options.Enabled, ProgramFile = options.ProgramFile }),
            });
        }
        return rows;
    }
}
