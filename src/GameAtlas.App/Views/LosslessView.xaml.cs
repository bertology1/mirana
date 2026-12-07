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
    private LsEnvironment _env = new(26100, false, 60, 1080);
    private string? _exe;
    private bool _exeLooked;

    public event Action? BackRequested;
    /// <summary>(game id or null for the defaults, new options)</summary>
    public event Action<string?, LsOptions>? OptionsChanged;

    public LosslessView()
    {
        InitializeComponent();
        Hints.SetHints(("◀▶", "Change"), ("LB/RB", "Big step"), ("B", "Back"));
        HeaderHost.Children.Add(_art);
        SizeChanged += (_, e) => { if (_game is not null) Panel.Width = Math.Round(Math.Clamp(e.NewSize.Width / 3, 420, 640)); };
    }

    private readonly GameArtHeader _art = new(Windows.UI.Color.FromArgb(0xFF, 0x14, 0x17, 0x1E));

    /// <summary>#118: a game's page is a game drawer with its art; the defaults page stays plain and full width.</summary>
    private void ShowHeader(Game? game)
    {
        var drawer = game is not null;
        _art.Visibility = drawer ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
        PlainHeader.Visibility = drawer ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
        Panel.HorizontalAlignment = drawer ? Microsoft.UI.Xaml.HorizontalAlignment.Right : Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
        Panel.Width = drawer ? Math.Round(Math.Clamp(ActualWidth > 0 ? ActualWidth / 3 : 640, 420, 640)) : double.NaN;
        Panel.Background = drawer ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x14, 0x17, 0x1E)) : null;
        Panel.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
        Panel.BorderThickness = drawer ? new Microsoft.UI.Xaml.Thickness(1, 0, 0, 0) : new Microsoft.UI.Xaml.Thickness(0);
        if (game is null) return;
        _art.SetOverline("Lossless Scaling", submenu: true);
        _art.SetMeta(GameArtHeader.Played(game));
        _art.Show(game);
    }

    /// <summary>Edit a game's profile (game set) or the defaults (game null).</summary>
    public async void Edit(Game? game, LosslessSettings settings, LsEnvironment env)
    {
        _game = game;
        _env = env;
        _options = game is null ? settings.Defaults : settings.For(game.Id);
        _exe = null;
        _exeLooked = game is null;
        SubtitleText.Text = game is null ? "Defaults for games" : game.Title;
        ShowHeader(game);
        Rebuild(resetFocus: true);
        if (game is not null)
        {
            _exe = await Task.Run(() => GameExecutables.Guess(game));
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
        List.SetRows(LosslessRows.Build(_game, _options, _env, _exe, _exeLooked, Set), resetFocus);
}

/// <summary>The Lossless Scaling rows, shared by the full page and the Game drawer.</summary>
public static class LosslessRows
{
    public static List<OptionRow> Build(Game? game, LsOptions options, LsEnvironment env, string? exe, bool exeLooked, Action<LsOptions> set)
    {
        var rows = new List<OptionRow>();
        if (game is not null)
        {
            var on = options.Enabled;
            // #23: when the game's program can't be found the switch is unavailable, and says why
            // (unless it is already on, so it can still be turned off).
            var usable = on || (exeLooked && exe is not null);
            rows.Add(new OptionRow("enabled", "Use Lossless Scaling with this game")
            {
                Glyph = "\uE740",
                Value = on ? "On" : "Off",
                Enabled = usable,
                Reason = !exeLooked ? "Finding the game's program…"
                    : exe is null ? "Couldn't find this game's program, so Lossless Scaling can't match it to the game." : null,
                Detail = usable && exe is not null
                    ? $"Matches {Path.GetFileName(exe)} · runs in the background and scales the game automatically"
                    : null,
                Activate = () => set(options with { Enabled = !on }),
                Adjust = _ => set(options with { Enabled = !on }),
            });
        }
        // Modified (#23): against the user's defaults for a game, against Lossless Scaling's own for the defaults.
        var baseline = game is null ? new LsOptions() : App.Services.CurrentSettings.Lossless.Defaults;
        var modified = LsForm.Modified(options, baseline, env);
        string? section = null;
        foreach (var field in LsForm.Fields(options, env))
        {
            if (field.IsHeader) { section = field.Label; continue; }
            var f = field;
            rows.Add(new OptionRow(f.Key, f.Label)
            {
                Section = section,
                Value = f.Value,
                Help = f.Enabled ? f.Help : null,
                Enabled = f.Enabled,
                Reason = f.Enabled ? null : f.Help,
                Modified = modified.Contains(f.Key),
                Reset = () => set(LsForm.ResetField(f.Key, options, baseline)),
                Adjust = f.Adjust is { } adjust ? d => set(adjust(options, d)) : null,
                Activate = f.Activate is { } activate ? () => set(activate(options)) : null,
            });
        }
        if (game is not null)
        {
            rows.Add(new OptionRow("reset", "Reset to the default settings")
            {
                Section = "Profile",
                Glyph = "\uE777",
                Activate = () => set(App.Services.CurrentSettings.Lossless.Defaults with { Enabled = options.Enabled }),
            });
        }
        return rows;
    }
}
