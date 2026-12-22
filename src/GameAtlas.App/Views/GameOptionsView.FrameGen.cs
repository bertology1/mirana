using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using Microsoft.UI.Xaml;

namespace GameAtlas.App.Views;

/// <summary>What Game options needs to show a game's frame generation (#128, #129), worked out by MainWindow.</summary>
public sealed record FrameGenInfo(
    LsStatus Status,
    FrameGenSettings Settings,
    ResolvedExe? Exe,
    string? AntiCheatFound,
    LsProfile? Followed,
    string? Note,
    bool Busy,
    DateTime? RestoreFrom,
    string? Filter = null);

/// <summary>
/// The Frame generation row under Play and its sub-panel (#128); the availability cards in their place (#129); and the
/// game exe pick list (#127). Changes are kept at once and written to Lossless Scaling when the panel closes.
/// </summary>
public sealed partial class GameOptionsView
{
    private enum Page { Main, FrameGen, ExePick, ManualSetup, Collections }

    public const string AntiCheatWarning = "Lossless Scaling may not work with this game's anti-cheat, and its safety can't be guaranteed.";
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);

    private Page _page = Page.Main;
    private DispatcherTimer? _holdTimer;
    private DateTime _holdStarted;
    private double? _holdProgress;

    /// <summary>The game's frame generation state; null hides the row (no LS, or a demo without it).</summary>
    public Func<Game, FrameGenInfo?>? FrameGenInfoFor { get; set; }
    /// <summary>The exes in the game's folder for "Game exe · Change".</summary>
    public Func<Game, IReadOnlyList<string>>? ExeChoicesFor { get; set; }
    public event Action<Game, FrameGenSettings>? FrameGenChanged;
    /// <summary>The sub-panel closed (or the drawer did): write what changed (#125 batching).</summary>
    public event Action? FrameGenDone;
    public event Action? LsSetupRequested;
    public event Action? LsRestoreRequested;
    /// <summary>#253: open Lossless Scaling so the player can set the profile up by hand.</summary>
    public event Action? LsOpenRequested;
    /// <summary>Y on an untested LS version: check for a Game Atlas update.</summary>
    public event Action? UpdateCheckRequested;
    /// <summary>A chosen exe, or null to work it out again at the next launch.</summary>
    public event Action<Game, string?>? GameExeChosen;

    /// <summary>Opens straight on the frame generation panel (demo screenshots, and the QAM later).</summary>
    public void OpenFrameGen(Game game)
    {
        Open(game);
        ShowPage(Page.FrameGen, resetFocus: true);
    }

    private void ShowPage(Page page, bool resetFocus)
    {
        var left = _page;
        _page = page;
        if (left == Page.FrameGen && page == Page.Main) FrameGenDone?.Invoke();
        CancelHold();
        (string, string)[] hints = page switch
        {
            Page.FrameGen => [("A", "Select"), ("◀▶", "Change"), ("Y", "Reset"), ("B", "Back")],
            Page.ExePick => [("A", "Select"), ("B", "Back")],
            Page.Collections => [("A", "Add or remove"), ("B", "Back")], // #372
            _ => MainHints, // #279
        };
        Hints.SetHints(hints);
        if (_game is { } game) ShowHeader(game);
        Rebuild(resetFocus);
        if (page == Page.Main && left != Page.Main) List.FocusKey(left == Page.Collections ? "collections" : "frameGen");
    }

    /// <summary>B inside a sub-page goes back one level; true when it did.</summary>
    private bool BackFromPage()
    {
        if (_page == Page.Main) return false;
        App.Services.Sounds.Play(UiSound.Back);
        ShowPage(_page == Page.ExePick ? Page.FrameGen : Page.Main, resetFocus: false);
        return true;
    }

    private string Overline() => _page switch
    {
        Page.FrameGen => "Frame generation",
        Page.ExePick => "Game exe",
        Page.ManualSetup => "Set up auto scale",
        Page.Collections => "Add to collection",
        _ => "",
    };

    private FrameGenInfo? Info(Game game) => game.IsInstalled ? FrameGenInfoFor?.Invoke(game) : null;

    private void Change(Game game, FrameGenSettings next) => FrameGenChanged?.Invoke(game, next.Normalized());

    // ---- The row under Play, or the card in its place (#129) -----------------------------------------------------------

    private IEnumerable<OptionRow> FrameGenRows(Game game)
    {
        if (Info(game) is not { } info) yield break;
        var status = info.Status;
        if (status.Corrupt)
        {
            yield return new OptionRow("lsRestore", info.RestoreFrom is { } when
                ? $"Lossless Scaling's settings file is damaged. Restore the copy from {when:d MMM, HH:mm}?"
                : "Lossless Scaling's settings file is damaged.")
            {
                Glyph = "", Value = info.RestoreFrom is null ? null : "Restore", Enabled = info.RestoreFrom is not null,
                Reason = info.RestoreFrom is null ? "No backup copy yet. Open Lossless Scaling once to reset it." : null,
                Activate = () => LsRestoreRequested?.Invoke(),
            };
            yield break;
        }
        switch (status.Availability)
        {
            case LsAvailability.NotInstalled:
                yield break; // the store card is in Settings only
            case LsAvailability.SetupNeeded:
                yield return new OptionRow("lsSetup", "Set up Lossless Scaling so it runs hidden in the background. Windows will ask for permission once.")
                {
                    Glyph = "", Value = info.Busy ? null : "Set up", Busy = info.Busy, Activate = () => LsSetupRequested?.Invoke(),
                };
                yield break;
        }

        var fg = info.Settings;
        var readOnly = status.Availability == LsAvailability.UnsupportedVersion;
        var notRecommended = fg.State == FrameGenState.NotRecommended;
        var detail = info.Note;
        if (readOnly) detail = $"Game Atlas hasn't been tested with this Lossless Scaling version ({status.Version}) yet. Your settings are shown read-only.";
        else if (notRecommended) detail = _holdProgress is null ? AntiCheatWarning + " Hold A to turn it on anyway." : "Keep holding A…";
        else if (fg.State == FrameGenState.FollowLsProfile && info.Followed is { } theirs) detail = $"Using your Lossless Scaling profile '{theirs.Title}'";
        yield return new OptionRow("frameGen", "Frame generation")
        {
            Glyph = "",
            Value = fg.Summary,
            Detail = detail,
            Opens = true,
            Busy = info.Busy,
            HoldProgress = notRecommended ? _holdProgress ?? 0 : null,
            Help = readOnly ? "Y  Check for a Game Atlas update" : notRecommended ? null : "X  Turn on or off",
            Activate = () =>
            {
                if (notRecommended && !readOnly) StartHold(game);
                else ShowPage(Page.FrameGen, resetFocus: true);
            },
            Secondary = readOnly || notRecommended || fg.State == FrameGenState.FollowLsProfile ? null : () =>
                Change(game, fg with { State = fg.IsOn ? FrameGenState.Off : FrameGenState.On }),
        };
        if (readOnly)
        {
            // #253: an untested LS version: Game Atlas writes nothing, but the player can set auto scale up in LS by hand.
            var (state, profile) = LsManualSetup.Check(status.Read?.Settings, info.Filter);
            yield return new OptionRow("lsManual", "Set up auto scale in Lossless Scaling")
            {
                Glyph = state == LsManualState.Done ? "\uE73E" : "\uE90F",
                Value = LsManualSetup.Value(state),
                Detail = LsManualSetup.Summary(state, profile),
                Opens = true,
                Activate = () => ShowPage(Page.ManualSetup, resetFocus: true),
            };
        }
    }

    // ---- Upscaling (#258) ----------------------------------------------------------------------------------------------

    /// <summary>LS's Scaling panel for this game: Type, Sharpness and Performance where the type has them, Mode, Aspect ratio.</summary>
    private IEnumerable<OptionRow> ScalingRows(Game game, FrameGenInfo info, FrameGenSettings fg, bool tune, string? tuneReason)
    {
        var settings = info.Status.Read?.Settings;
        var choices = LsScaling.ChoicesFrom(settings);
        var shown = LsScaling.Fill(fg, LsScaling.ForGame(settings, game.Id)).Normalized();
        var type = shown.ScalingType ?? LsScaling.Off;
        void Step(LsScalingField field, int d, bool wrap) => Change(game, LsScaling.Change(shown, field, d, wrap, choices));
        OptionRow Pick(string key, string label, IReadOnlyList<string> all, string value, LsScalingField field, string? detail, string? section = null)
        {
            var list = LsScaling.With(all, value);
            var canChange = tune && list.Count > 1;
            return new OptionRow(key, label)
            {
                Section = section,
                Choices = list.Select(LsScaling.Label).ToList(),
                ChoiceIndex = Math.Max(0, list.ToList().IndexOf(value)),
                Detail = detail,
                Enabled = canChange,
                Reason = tune ? "Only this value has been seen in your Lossless Scaling settings" : tuneReason,
                Adjust = d => Step(field, d, wrap: false),
            };
        }
        yield return Pick("fgScaling", "Scaling type", choices.Types, type, LsScalingField.Type,
            "Upscales the game while Lossless Scaling runs. LS1 is Lossless Scaling's own", "Scaling");
        if (LsScaling.HasSharpness(type))
        {
            var sharp = shown.Sharpness ?? LsScaling.DefaultSharpness(type);
            yield return new OptionRow("fgSharpness", "Sharpness")
            {
                Value = sharp.ToString(),
                Fraction = (sharp - LsScaling.SharpnessMin) / (double)(LsScaling.SharpnessMax - LsScaling.SharpnessMin),
                Detail = "Higher is crisper; too high can look grainy",
                Enabled = tune, Reason = tuneReason,
                Adjust = d => Step(LsScalingField.Sharpness, d, wrap: false),
            };
        }
        if (LsScaling.HasPerformance(type))
            yield return new OptionRow("fgScalePerf", "Scaling performance")
            {
                Value = shown.ScalingPerformance == true ? "On" : "Off",
                Detail = "A lighter LS1: faster, slightly softer",
                Enabled = tune, Reason = tuneReason,
                Activate = () => Step(LsScalingField.Performance, +1, wrap: true),
                Adjust = d => Step(LsScalingField.Performance, d, wrap: false),
            };
        if (type == LsScaling.Off) yield break;
        yield return Pick("fgScaleMode", "Scaling mode", choices.Modes, shown.ScalingMode ?? choices.Modes[0], LsScalingField.Mode,
            "Auto picks the scale from the game's window and the screen");
        yield return Pick("fgScaleFit", "Aspect ratio", choices.Fits, shown.ScalingFit ?? choices.Fits[0], LsScalingField.Fit,
            "How the picture fills the screen");
    }

    // ---- Set up by hand (#253) ----------------------------------------------------------------------------------------

    private List<OptionRow> ManualSetupRows(Game game)
    {
        var rows = new List<OptionRow>();
        if (Info(game) is not { } info) return rows;
        var (state, profile) = LsManualSetup.Check(info.Status.Read?.Settings, info.Filter);
        rows.Add(new OptionRow("manualState", "Lossless Scaling")
        {
            Glyph = state == LsManualState.Done ? "\uE73E" : "\uE946",
            Value = LsManualSetup.Value(state),
            Detail = LsManualSetup.Summary(state, profile) + ". Game Atlas only reads LS's settings on this version; it never changes them.",
        });
        if (info.Filter is { } filter)
        {
            var steps = LsManualSetup.Steps(filter, info.Settings);
            for (var i = 0; i < steps.Count; i++)
                rows.Add(new OptionRow($"step{i}", $"{i + 1}.  {steps[i]}") { Section = i == 0 ? "Steps" : null, Activate = () => { } });
            rows.Add(new OptionRow("openLs", "Open Lossless Scaling")
            {
                Glyph = "\uE8A7", Activate = () => LsOpenRequested?.Invoke(),
                Detail = "Then come back to Game Atlas: the check above updates by itself",
            });
        }
        else
        {
            rows.Add(new OptionRow("exeFirst", "Start the game once from Game Atlas")
            {
                Glyph = "\uE768", Detail = "Game Atlas then knows the exe to put in LS's application filter",
            });
        }
        return rows;
    }

    // ---- Hold A (#128, #135) -----------------------------------------------------------------------------------------

    private void StartHold(Game game)
    {
        CancelHold();
        _holdStarted = DateTime.UtcNow;
        _holdProgress = 0;
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _holdTimer.Tick += (_, _) =>
        {
            if (InputRouter.Current is { } input && !input.IsDown(GameAction.A))
            {
                CancelHold();
                Rebuild();
                return;
            }
            _holdProgress = Math.Min(1, (DateTime.UtcNow - _holdStarted) / HoldFor);
            if (_holdProgress >= 1)
            {
                CancelHold();
                App.Services.Sounds.Play(UiSound.Confirm);
                if (Info(game) is { } info) Change(game, info.Settings with { State = FrameGenState.On });
                ShowPage(Page.FrameGen, resetFocus: true);
                return;
            }
            Rebuild();
        };
        _holdTimer.Start();
        Rebuild();
    }

    private void CancelHold()
    {
        _holdTimer?.Stop();
        _holdTimer = null;
        _holdProgress = null;
    }

    // ---- The sub-panel ----------------------------------------------------------------------------------------------

    private List<OptionRow> FrameGenPanelRows(Game game)
    {
        var rows = new List<OptionRow>();
        if (Info(game) is not { } info) return rows;
        var fg = info.Settings;
        var unsupported = info.Status.Availability == LsAvailability.UnsupportedVersion;
        var following = fg.State == FrameGenState.FollowLsProfile;
        // Following the player's own profile: show its values, read-only.
        var shown = following && info.Followed is { } p
            ? fg with
            {
                Mode = p.Adaptive ? FrameGenMode.Adaptive : FrameGenMode.Fixed,
                Multiplier = (int)Math.Round(p.Multiplier),
                AdaptiveTargetFps = p.TargetFps,
                FlowScale = p.FlowScale,
                PerformanceMode = p.PerformanceMode,
                AutoScaleDelay = p.AutoScaleDelay,
            }
            : fg;
        var locked = unsupported || following;
        var reason = unsupported
            ? $"Read-only: Lossless Scaling {info.Status.Version} hasn't been tested with Game Atlas yet"
            : following ? $"Set in your Lossless Scaling profile '{info.Followed?.Title}'" : null;
        var tune = locked ? false : fg.IsOn;
        string? tuneReason = locked ? reason : fg.IsOn ? null : "Turn on frame generation first";

        var stateDetail = info.Note;
        if (fg.State == FrameGenState.NotRecommended) stateDetail = AntiCheatWarning;
        rows.Add(new OptionRow("fgState", "Frame generation")
        {
            Value = following ? "Your LS profile" : fg.IsOn ? "On" : "Off",
            Detail = stateDetail,
            Busy = info.Busy,
            Enabled = !locked && fg.State != FrameGenState.NotRecommended,
            Reason = locked ? reason : fg.State == FrameGenState.NotRecommended ? "Hold A on the Frame generation row to turn it on" : null,
            Activate = () => Change(game, fg with { State = fg.IsOn ? FrameGenState.Off : FrameGenState.On }),
            Adjust = _ => Change(game, fg with { State = fg.IsOn ? FrameGenState.Off : FrameGenState.On }),
        });
        rows.Add(new OptionRow("fgMode", "Mode")
        {
            Choices = ["Fixed", "Adaptive"],
            ChoiceIndex = shown.Mode == FrameGenMode.Adaptive ? 1 : 0,
            Detail = shown.Mode == FrameGenMode.Adaptive ? "Generates frames to reach a target frame rate" : "Multiplies every frame by the same amount",
            Enabled = tune, Reason = tuneReason,
            Adjust = _ => Change(game, fg with { Mode = fg.Mode == FrameGenMode.Fixed ? FrameGenMode.Adaptive : FrameGenMode.Fixed }),
            Modified = tune && fg.Mode != FrameGenSettings.Defaults.Mode,
            Reset = () => Change(game, fg with { Mode = FrameGenSettings.Defaults.Mode }),
        });
        if (shown.Mode == FrameGenMode.Fixed)
        {
            var i = Math.Max(0, FrameGenSettings.Multipliers.ToList().IndexOf(shown.Multiplier));
            rows.Add(new OptionRow("fgMultiplier", "Multiplier")
            {
                Choices = FrameGenSettings.Multipliers.Select(m => $"{m}x").ToList(),
                ChoiceIndex = i,
                Enabled = tune, Reason = tuneReason,
                Adjust = d => Change(game, fg with { Multiplier = Step(FrameGenSettings.Multipliers, fg.Multiplier, d) }),
                Modified = tune && fg.Multiplier != FrameGenSettings.Defaults.Multiplier,
                Reset = () => Change(game, fg with { Multiplier = FrameGenSettings.Defaults.Multiplier }),
            });
        }
        else
        {
            rows.Add(new OptionRow("fgTarget", "Target fps")
            {
                Value = $"{shown.AdaptiveTargetFps} fps",
                Enabled = tune, Reason = tuneReason,
                Adjust = d => Change(game, fg with { AdaptiveTargetFps = Step(FrameGenSettings.TargetFpsChoices, fg.AdaptiveTargetFps, d) }),
                Modified = tune && fg.AdaptiveTargetFps != FrameGenSettings.Defaults.AdaptiveTargetFps,
                Reset = () => Change(game, fg with { AdaptiveTargetFps = FrameGenSettings.Defaults.AdaptiveTargetFps }),
            });
        }
        rows.Add(new OptionRow("fgFlow", "Flow scale")
        {
            Value = $"{shown.FlowScale}%",
            Fraction = (shown.FlowScale - FrameGenSettings.FlowScaleMin) / (double)(FrameGenSettings.FlowScaleMax - FrameGenSettings.FlowScaleMin),
            Detail = "Lower is lighter on the GPU; higher tracks motion better",
            Enabled = tune, Reason = tuneReason,
            Adjust = d => Change(game, fg with
            {
                FlowScale = Math.Clamp(fg.FlowScale + Math.Sign(d) * FrameGenSettings.FlowScaleStep, FrameGenSettings.FlowScaleMin, FrameGenSettings.FlowScaleMax),
            }),
            Modified = tune && fg.FlowScale != FrameGenSettings.Defaults.FlowScale,
            Reset = () => Change(game, fg with { FlowScale = FrameGenSettings.Defaults.FlowScale }),
        });
        rows.Add(new OptionRow("fgPerformance", "Performance mode")
        {
            Value = shown.PerformanceMode ? "On" : "Off",
            Detail = "Lighter on the GPU, slightly lower quality",
            Enabled = tune, Reason = tuneReason,
            Activate = () => Change(game, fg with { PerformanceMode = !fg.PerformanceMode }),
            Adjust = _ => Change(game, fg with { PerformanceMode = !fg.PerformanceMode }),
            Modified = tune && fg.PerformanceMode != FrameGenSettings.Defaults.PerformanceMode,
            Reset = () => Change(game, fg with { PerformanceMode = FrameGenSettings.Defaults.PerformanceMode }),
        });
        rows.Add(new OptionRow("fgDelay", "Start delay")
        {
            Value = shown.AutoScaleDelay == 1 ? "1 second" : $"{shown.AutoScaleDelay} seconds",
            Detail = "How long after the game is in front before frame generation starts",
            Enabled = tune, Reason = tuneReason,
            Adjust = d => Change(game, fg with { AutoScaleDelay = Math.Clamp(fg.AutoScaleDelay + Math.Sign(d), FrameGenSettings.DelayMin, FrameGenSettings.DelayMax) }),
            Modified = tune && fg.AutoScaleDelay != FrameGenSettings.Defaults.AutoScaleDelay,
            Reset = () => Change(game, fg with { AutoScaleDelay = FrameGenSettings.Defaults.AutoScaleDelay }),
        });
        rows.AddRange(ScalingRows(game, info, fg, tune, tuneReason));
        rows.Add(new OptionRow("fgExe", info.Exe is { } exe ? $"Game exe: {exe.Name}" : "Game exe: not known yet")
        {
            Section = "This game",
            Glyph = "",
            Value = "Change",
            Opens = true,
            Detail = info.Exe?.Source switch
            {
                ExeSource.Guessed => "Guessed from the game's files; confirmed at the next launch",
                ExeSource.Chosen => "Chosen by you",
                ExeSource.Launched => "Seen at the last launch",
                _ => "Worked out the next time you play",
            },
            Activate = () => ShowPage(Page.ExePick, resetFocus: true),
        });
        var acChoice = (int)fg.AntiCheat;
        rows.Add(new OptionRow("fgAntiCheat", "This game uses anti-cheat")
        {
            Section = "This game",
            Choices = ["Auto", "Yes", "No"],
            ChoiceIndex = acChoice,
            Detail = info.AntiCheatFound is { } found ? $"Auto: found {found}" : "Auto: none found in the game's folder",
            Enabled = !unsupported,
            Reason = unsupported ? reason : null,
            Adjust = d => Change(game, WithAntiCheat(fg, (AntiCheatSetting)(((acChoice + Math.Sign(d)) % 3 + 3) % 3), info.AntiCheatFound)),
        });
        rows.Add(new OptionRow("fgReset", "Reset to defaults")
        {
            Glyph = "",
            Detail = "Fixed 2x, flow scale 100%, Performance mode on, 5 second delay",
            Enabled = !locked,
            Reason = locked ? reason : null,
            Activate = () => Change(game, fg.ResetTuning()),
        });
        return rows;
    }

    /// <summary>The anti-cheat choice, and the state that follows from it (#135).</summary>
    private static FrameGenSettings WithAntiCheat(FrameGenSettings fg, AntiCheatSetting choice, string? found)
    {
        var uses = AntiCheat.Uses(choice, found);
        var state = fg.State switch
        {
            FrameGenState.Off when uses => FrameGenState.NotRecommended,
            FrameGenState.NotRecommended when !uses => FrameGenState.Off,
            var s => s,
        };
        return fg with { AntiCheat = choice, State = state };
    }

    private static int Step(IReadOnlyList<int> choices, int current, int delta)
    {
        var i = choices.ToList().IndexOf(current);
        if (i < 0) i = 0;
        return choices[Math.Clamp(i + Math.Sign(delta), 0, choices.Count - 1)]; // no wrap
    }

    // ---- Game exe pick list (#127) ----------------------------------------------------------------------------------

    private List<OptionRow> ExePickRows(Game game)
    {
        var rows = new List<OptionRow>();
        var current = Info(game)?.Exe;
        foreach (var path in ExeChoicesFor?.Invoke(game) ?? [])
        {
            var name = Path.GetFileName(path);
            var relative = game.InstallDir is { } dir ? Path.GetRelativePath(dir, path) : path;
            rows.Add(new OptionRow("exe:" + path, name)
            {
                Glyph = "",
                Detail = relative == name ? null : relative,
                Value = current is not null && current.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ? "Current" : null,
                Activate = () => { GameExeChosen?.Invoke(game, path); ShowPage(Page.FrameGen, resetFocus: false); },
            });
        }
        if (rows.Count == 0)
            rows.Add(new OptionRow("exe:none", "No programs found in the game's folder") { Enabled = false, Reason = "Play the game once and Game Atlas works it out" });
        rows.Add(new OptionRow("exe:auto", "Work it out at the next launch")
        {
            Glyph = "",
            Detail = "Game Atlas watches which program comes to the front when you play",
            Activate = () => { GameExeChosen?.Invoke(game, null); ShowPage(Page.FrameGen, resetFocus: false); },
        });
        return rows;
    }
}
