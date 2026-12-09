using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#168: the Game Bar widget's Lossless Scaling list, per-game profile, save and undo. #169: its states.</summary>
public class WidgetModelTests
{
    private static FrameGenSettings OnAt2 => new() { State = FrameGenState.On, Multiplier = 2 };

    [Fact]
    public void A_game_without_a_profile_shows_the_defaults_with_the_teal_chip()
    {
        var m = new WidgetModel("Tidewright", saved: null, antiCheat: false);
        Assert.Equal(WidgetChip.NoProfile, m.Chip);
        Assert.Equal("No profile yet · default settings", m.ChipText);
        Assert.Equal(FrameGenState.Off, m.Current.State);
        Assert.Equal("Off", m.Status(paused: true));
        Assert.Contains("Tidewright has no Lossless Scaling profile yet", m.FirstTimeNote);
        Assert.Null(m.Save());
    }

    [Fact]
    public void Rows_come_in_the_mockup_order_and_dim_below_frame_generation_when_off()
    {
        var m = new WidgetModel("Tidewright", null, false);
        Assert.Equal(["framegen", "mode", "multiplier", "flow", "performance", "scaling", "save", "tuning"], m.Rows.Select(r => r.Id));
        Assert.All(m.Rows.Skip(1).Take(5), r => Assert.True(r.Dimmed));
        Assert.False(m.Rows[0].Dimmed);
        Assert.Equal("Profile saved ✓", m.Rows[6].Label);
    }

    [Fact]
    public void A_then_X_turns_frame_generation_on_and_saves_it_in_two_presses()
    {
        var m = new WidgetModel("Ashen Meridian", null, false);
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.FrameGenId));
        Assert.Equal(WidgetChip.Unsaved, m.Chip);
        Assert.Equal("Save profile", m.Rows.Single(r => r.Id == "save").Label);
        Assert.Equal("On · 2x · paused while Game Bar is open", m.Status(paused: true));
        var stored = m.Save();
        Assert.NotNull(stored);
        m.MarkSaved(stored!);
        Assert.Equal(WidgetChip.Saved, m.Chip);
        Assert.Equal("Profile saved", m.ChipText);
    }

    [Fact]
    public void Adaptive_puts_target_fps_in_the_multiplier_row_position()
    {
        var m = new WidgetModel("Ashen Meridian", OnAt2, false);
        Assert.True(m.Adjust(WidgetModel.ModeId, +1));
        var ids = m.Rows.Select(r => r.Id).ToList();
        Assert.Equal(2, ids.IndexOf("target"));
        Assert.DoesNotContain("multiplier", ids);
        Assert.Equal("Adaptive 60 · paused while Game Bar is open", m.Status(true));
        Assert.True(m.Adjust(WidgetModel.TargetId, +1));
        Assert.Equal(72, m.Current.AdaptiveTargetFps);
    }

    [Fact]
    public void Values_step_inside_their_ranges()
    {
        var m = new WidgetModel("G", OnAt2, false);
        Assert.False(m.Adjust(WidgetModel.MultiplierId, -1));
        Assert.True(m.Adjust(WidgetModel.MultiplierId, +1));
        Assert.True(m.Adjust(WidgetModel.MultiplierId, +1));
        Assert.False(m.Adjust(WidgetModel.MultiplierId, +1));
        Assert.Equal(4, m.Current.Multiplier);
        Assert.False(m.Adjust(WidgetModel.FlowId, +1));
        Assert.True(m.Adjust(WidgetModel.FlowId, -1));
        Assert.Equal(95, m.Current.FlowScale);
    }

    [Fact]
    public void Y_undoes_back_to_the_saved_profile_or_the_defaults()
    {
        var saved = OnAt2 with { FlowScale = 75 };
        var m = new WidgetModel("G", saved, false);
        m.Adjust(WidgetModel.MultiplierId, +1);
        m.Adjust(WidgetModel.FlowId, -1);
        Assert.True(m.Undo());
        Assert.Equal(2, m.Current.Multiplier);
        Assert.Equal(75, m.Current.FlowScale);
        Assert.Equal(WidgetChip.Saved, m.Chip);
        Assert.False(m.Undo());

        var fresh = new WidgetModel("H", null, false);
        fresh.Press(WidgetModel.FrameGenId);
        fresh.Undo();
        Assert.Equal(WidgetChip.NoProfile, fresh.Chip);
    }

    [Fact]
    public void Changing_a_value_back_by_hand_clears_unsaved()
    {
        var m = new WidgetModel("G", OnAt2, false);
        m.Adjust(WidgetModel.FlowId, -1);
        m.Adjust(WidgetModel.FlowId, +1);
        Assert.Equal(WidgetChip.Saved, m.Chip);
    }

    [Fact]
    public void Anti_cheat_games_need_A_held_to_turn_on()
    {
        var m = new WidgetModel("Vanguard Run", null, antiCheat: true);
        Assert.Equal("Off · not recommended", m.Status(true));
        Assert.True(m.Rows[0].HoldToTurnOn);
        Assert.Equal(WidgetPress.NeedsHold, m.Press(WidgetModel.FrameGenId));
        Assert.False(m.Adjust(WidgetModel.FrameGenId, +1));
        Assert.True(m.ConfirmHold());
        Assert.True(m.Current.IsOn);
        // Off again goes back behind the hold.
        m.Press(WidgetModel.FrameGenId);
        Assert.Equal(FrameGenState.NotRecommended, m.Current.State);
        Assert.Equal(WidgetChip.NoProfile, m.Chip);
    }

    [Fact]
    public void Read_only_changes_nothing_but_on_off_and_has_no_save_row()
    {
        var m = new WidgetModel("G", OnAt2, false, readOnly: true);
        Assert.False(m.Adjust(WidgetModel.MultiplierId, +1));
        // #202: On/Off is LS's Scale hotkey, which writes nothing, so it still works.
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.FrameGenId));
        Assert.DoesNotContain(m.Rows, r => r.Id == "save");
        Assert.Equal(WidgetPress.OpenTuning, m.Press(WidgetModel.TuningId));
    }

    private static WidgetFacts Ready => new(false, true, true, LsAvailability.Ready, false, "3.2.2.0", null, true);

    [Fact]
    public void States_resolve_in_priority_order()
    {
        Assert.Equal(WidgetState.Controls, WidgetStates.Resolve(Ready).State);
        Assert.Equal(WidgetState.Starting, WidgetStates.Resolve(Ready with { BrokerStarting = true }).State);
        Assert.Equal(WidgetState.ControlsOff, WidgetStates.Resolve(Ready with { ControlsEnabled = false }).State);
        Assert.Equal(WidgetState.NoGame, WidgetStates.Resolve(Ready with { GameRunning = false }).State);
        Assert.Equal(WidgetState.NeedsSetup, WidgetStates.Resolve(Ready with { Availability = LsAvailability.SetupNeeded }).State);
        Assert.Equal(WidgetState.SettingsDamaged, WidgetStates.Resolve(Ready with { SettingsDamaged = true }).State);
        Assert.Equal(WidgetState.UserProfile, WidgetStates.Resolve(Ready with { UserProfileName = "Ally 60" }).State);
        Assert.Equal(WidgetState.CouldNotSave, WidgetStates.Resolve(Ready with { SaveFailed = true }).State);
        Assert.Equal(WidgetState.ExeUnknown, WidgetStates.Resolve(Ready with { ExeKnown = false }).State);
        Assert.Equal(WidgetState.BorderlessHint, WidgetStates.Resolve(Ready with { BorderlessHintDue = true }).State);
    }

    [Fact]
    public void Not_installed_links_to_steam_by_logo_and_unsupported_is_read_only()
    {
        var n = WidgetStates.Resolve(Ready with { Availability = LsAvailability.NotInstalled });
        Assert.Equal("steam", n.StoreLogo);
        Assert.Equal("Get it on", n.ActionLabel);
        Assert.DoesNotContain("Steam", n.Text + n.ActionLabel);

        var u = WidgetStates.Resolve(Ready with { Availability = LsAvailability.UnsupportedVersion, LsVersion = "3.3.0.0" });
        Assert.Equal(WidgetState.UnsupportedVersion, u.State);
        Assert.True(u.ShowsControls);
        Assert.Contains("3.3.0.0", u.Text);
        Assert.Equal(WidgetAction.None, u.Action);
    }

    [Fact]
    public void Could_not_save_retries_with_X()
    {
        var s = WidgetStates.Resolve(Ready with { SaveFailed = true });
        Assert.Equal("X", s.Button);
        Assert.Equal(WidgetAction.RetrySave, s.Action);
    }
}
