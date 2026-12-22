using GameAtlas.Core.FrameGen;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.Core.Tests;

/// <summary>#366-#370: the in-game drawer's rules.</summary>
public class InGameTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(double seconds) => T.AddSeconds(seconds);

    [Fact]
    public void The_hold_fires_once_after_half_a_second()
    {
        var h = new MenuHold();
        Assert.False(h.Update(true, At(0)));
        Assert.False(h.Update(true, At(0.4)));
        Assert.True(h.Update(true, At(0.5)));
        Assert.False(h.Update(true, At(5)));
        Assert.False(h.Update(false, At(5.1)));
        Assert.False(h.Update(true, At(5.2)));
        Assert.True(h.Update(true, At(5.8)));
    }

    [Fact]
    public void A_short_press_never_fires()
    {
        var h = new MenuHold();
        h.Update(true, At(0));
        h.Update(false, At(0.3));
        Assert.False(h.Update(true, At(0.6)));
    }

    [Theory]
    [InlineData(0x01, 64, true, 9)]   // DualSense, USB
    [InlineData(0x01, 10, true, 6)]   // DualSense, Bluetooth, short report
    [InlineData(0x01, 78, true, 6)]   // the same, padded by Windows
    [InlineData(0x31, 78, true, 10)]  // DualSense, Bluetooth, full report
    [InlineData(0x01, 64, false, 6)]  // DualShock 4, USB
    [InlineData(0x11, 78, false, 8)]  // DualShock 4, Bluetooth, full report
    public void Create_and_Options_are_read_from_each_report(byte id, int length, bool dualSense, int at)
    {
        var report = new byte[length];
        report[0] = id;
        Assert.False(SonyReport.BothDown(report, dualSense));
        report[at] = 0x10;
        Assert.False(SonyReport.BothDown(report, dualSense));
        report[at] = 0x30;
        Assert.True(SonyReport.BothDown(report, dualSense));
    }

    [Fact]
    public void The_shortcuts_need_exactly_their_two_buttons()
    {
        const PadButtons view = PadButtons.View;
        static InGameShortcut? Held(params PadButtons[] pads)
        {
            var s = new ShortcutHold();
            Assert.Null(s.Update(pads, At(0)));
            Assert.Null(s.Update(pads, At(0.4)));
            var fired = s.Update(pads, At(0.5));
            Assert.Null(s.Update(pads, At(3))); // once per hold
            return fired;
        }
        Assert.Equal(InGameShortcut.FrameGeneration, Held(view | PadButtons.RB));
        Assert.Equal(InGameShortcut.Mute, Held(PadButtons.None, view | PadButtons.LB));
        Assert.Null(Held(view));
        Assert.Null(Held(PadButtons.LB | PadButtons.RB));
        Assert.Null(Held(view | PadButtons.LB | PadButtons.RB));
        Assert.Null(Held(view | PadButtons.Menu | PadButtons.RB)); // the pause screen's hold
        Assert.Null(Held(view, PadButtons.RB));                    // on two controllers
    }

    [Fact]
    public void The_shortcuts_buttons_are_read_from_each_controller()
    {
        Assert.Equal(PadButtons.View | PadButtons.RB, XboxReport.Buttons([6, 7]));
        Assert.Equal(PadButtons.View | PadButtons.LB, XboxReport.Buttons([1, 5, 7]));
        Assert.Equal(PadButtons.None, XboxReport.Buttons([1, 2, 9]));
        var report = new byte[64];
        report[0] = 0x01;
        report[9] = 0x12;
        Assert.Equal(PadButtons.View | PadButtons.RB, SonyReport.Buttons(report, dualSense: true));
        report[9] = 0x11;
        Assert.Equal(PadButtons.View | PadButtons.LB, SonyReport.Buttons(report, dualSense: true));
        Assert.Null(SonyReport.Buttons([0x05, 0, 0, 0, 0, 0, 0, 0x12], dualSense: true));
    }

    [Theory]
    [InlineData(20, "just started")]
    [InlineData(12 * 60 + 5, "12 min")]
    [InlineData(72 * 60, "1 h 12 min")]
    [InlineData(26 * 3600, "26 h 0 min")]
    public void The_pause_screen_says_how_long_in_words(int seconds, string words) =>
        Assert.Equal(words, SessionClock.Words(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void View_and_Menu_on_an_Xbox_class_controller()
    {
        Assert.True(XboxReport.BothDown([1, 7, 8]));
        Assert.False(XboxReport.BothDown([7]));
        Assert.False(XboxReport.BothDown([8, 9]));
        Assert.False(XboxReport.BothDown([]));
        const string ally = @"\\?\HID#VID_0B05&PID_1b4c&IG_00#9&1a2b3c&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";
        Assert.True(XboxReport.IsXbox(ally));
        Assert.Equal("0B05:1B4C", XboxReport.Id(ally));
        Assert.False(XboxReport.IsXbox(@"\\?\HID#VID_054C&PID_0CE6&MI_03#8&1&0&0000#{4d1e55b2}"));
        Assert.Equal("unknown", XboxReport.Id("nothing"));
    }

    [Fact]
    public void What_the_Library_button_opens_by_itself_goes_away_only_after_the_drawer_used_it()
    {
        var t = DateTimeOffset.UnixEpoch;
        var take = new LibraryTakeover();
        Assert.Equal(TakeoverStep.Nothing, take.Front("XboxPcApp", t)); // no game: the button is its own
        take.Pressed(t);
        Assert.Equal(TakeoverStep.SendAway, take.Front("XboxPcApp", t.AddSeconds(5)));
        Assert.Equal(TakeoverStep.SendAway, take.Front("ArmouryCrateSE", t.AddSeconds(5)));
        Assert.Equal(TakeoverStep.TakeFrontBack, take.Front("explorer", t.AddSeconds(1)));
        Assert.Equal(TakeoverStep.Nothing, take.Front("explorer", t.AddSeconds(3)));
        Assert.Equal(TakeoverStep.Nothing, take.Front("XboxPcApp", t.AddSeconds(9))); // opened by the player
        Assert.Equal(TakeoverStep.Nothing, take.Front(null, t));
        take.End();
        Assert.Equal(TakeoverStep.Nothing, take.Front("XboxPcApp", t.AddSeconds(1)));
    }

    [Fact]
    public void It_never_fights_over_the_front_forever()
    {
        var take = new LibraryTakeover();
        take.Pressed(DateTimeOffset.UnixEpoch);
        Assert.Equal(6, Enumerable.Range(0, 20).Count(_ => take.Front("XboxPcApp", DateTimeOffset.UnixEpoch) != TakeoverStep.Nothing));
    }

    [Fact]
    public void One_press_of_the_Library_button_counts_once()
    {
        var b = new LibraryButton();
        var t = DateTimeOffset.UnixEpoch;
        Assert.True(b.Pressed([0x5A, 147, 0, 0], t));
        Assert.False(b.Pressed([0x5A, 0, 0, 0], t.AddMilliseconds(50)));   // let go
        Assert.False(b.Pressed([0x5A, 147, 0, 0], t.AddMilliseconds(100))); // the same press again
        Assert.True(b.Pressed([0x5A, 147, 0, 0], t.AddSeconds(1)));
    }

    [Theory]
    [InlineData(0x5A, 56)]  // Armoury Crate
    [InlineData(0x5A, 166)] // Command Center
    [InlineData(0x5D, 147)] // another report
    public void The_handhelds_other_buttons_open_nothing(byte report, byte code) =>
        Assert.False(new LibraryButton().Pressed([report, code, 0], DateTimeOffset.UnixEpoch));

    [Fact]
    public void Only_ASUSs_own_collection_is_listened_to()
    {
        Assert.True(LibraryButton.IsButtonDevice(0x0B05, 0xFF31));
        Assert.False(LibraryButton.IsButtonDevice(0x0B05, 1));      // its controller
        Assert.False(LibraryButton.IsButtonDevice(0x046D, 0xFF31)); // someone else's
        Assert.Null(LibraryButton.Code([0x5A]));
    }

    [Theory]
    [InlineData(false, 1920, 1080, GameScreenMode.Borderless, false)]
    [InlineData(false, 1936, 1096, GameScreenMode.Borderless, false)] // maximised, a little over the edges
    [InlineData(false, 1280, 720, GameScreenMode.Windowed, true)]
    [InlineData(false, 1920, 1032, GameScreenMode.Windowed, true)]    // the taskbar is there
    [InlineData(true, 1920, 1080, GameScreenMode.Exclusive, true)]
    [InlineData(true, 1280, 720, GameScreenMode.Exclusive, true)]     // its own resolution
    public void Only_a_borderless_game_stays_visible_behind_the_drawer(bool exclusive, int w, int h, GameScreenMode mode, bool cover)
    {
        Assert.Equal(mode, GameScreen.Mode(exclusive, w, h, 1920, 1080));
        Assert.Equal(cover, GameScreen.NeedsCover(mode, minimisedBefore: false));
        Assert.True(GameScreen.NeedsCover(mode, minimisedBefore: true));
    }

    [Fact]
    public void Other_reports_say_nothing()
    {
        Assert.Null(SonyReport.BothDown(new byte[] { 0x05, 0, 0, 0, 0, 0, 0xFF, 0xFF }, true));
        Assert.Null(SonyReport.BothDown(new byte[] { 0x01, 0 }, true));
    }

    [Fact]
    public void The_clock_counts_hours_past_a_day()
    {
        Assert.Equal("0:00:07", SessionClock.Text(TimeSpan.FromSeconds(7)));
        Assert.Equal("1:24:09", SessionClock.Text(new TimeSpan(1, 24, 9)));
        Assert.Equal("26:00:00", SessionClock.Text(TimeSpan.FromHours(26)));
        Assert.Equal("0:00:00", SessionClock.Text(TimeSpan.FromSeconds(-3)));
    }

    // ---- What a launch started ------------------------------------------------------------------------------------------

    private static ProcessEntry P(int id, int parent, string name, double? at = null) => new(id, parent, name, at is { } s ? At(s) : null);

    private static readonly ProcessEntry[] Before = [P(100, 1, "explorer", -900), P(200, 100, "steam", -800), P(300, 100, "chrome", -700)];

    private static int[] Ids(LaunchedProcesses l, ProcessEntry[] now, string? game) => l.Running(now, game).Select(p => p.Id).ToArray();

    [Fact]
    public void A_store_game_closes_with_its_launcher_and_children_but_never_the_store()
    {
        var l = new LaunchedProcesses("g", Before, T);
        ProcessEntry[] now = [.. Before, P(210, 200, "steamwebhelper", 1), P(400, 200, "GameLauncher", 2), P(401, 400, "Game", 5), P(402, 401, "UnityCrashHandler64", 6)];
        Assert.Equal([402, 401, 400], Ids(l, now, "Game")); // children first
    }

    [Fact]
    public void A_store_started_by_the_launch_is_left_open()
    {
        var l = new LaunchedProcesses("g", [Before[0]], T);
        ProcessEntry[] now = [Before[0], P(200, 100, "steam", 1), P(400, 200, "Game", 5)];
        Assert.Equal([400], Ids(l, now, "Game"));
    }

    [Fact]
    public void Something_already_running_is_never_closed()
    {
        ProcessEntry[] before = [.. Before, P(500, 100, "Game", -60)];
        var l = new LaunchedProcesses("g", before, T);
        l.AddFront(500);
        l.AddFront(300);
        Assert.Empty(l.Running(before, "Game"));
        Assert.True(l.WasRunning(before, "Game"));
        // A new process that got the old number is the launch's own.
        Assert.Equal([500], Ids(l, [.. Before, P(500, 200, "Game", 4)], "Game"));
    }

    [Fact]
    public void A_program_that_ended_leaves_its_children_to_close()
    {
        var l = new LaunchedProcesses("g", Before, T);
        l.AddStarted(600);
        Assert.Equal([601], Ids(l, [.. Before, P(601, 600, "duck", 3)], null));
    }

    [Fact]
    public void An_unrelated_program_opened_during_play_stays()
    {
        var l = new LaunchedProcesses("g", Before, T);
        l.AddStarted(600);
        ProcessEntry[] now = [.. Before, P(600, 100, "duck", 1), P(700, 100, "notepad", 30), P(701, 300, "chrome", 40)];
        Assert.Equal([600], Ids(l, now, "duck"));
    }

    [Fact]
    public void A_reused_parent_number_is_not_a_parent()
    {
        var l = new LaunchedProcesses("g", Before, T);
        ProcessEntry[] now = [.. Before, P(700, 1, "other", 50), P(400, 700, "Game", 5)];
        Assert.Equal([400], Ids(l, now, "Game"));
    }

    // ---- Messages -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Force_quit_needs_the_hold_and_isnt_focused()
    {
        var m = QuitMessage.For(QuitResult.StillRunning, "Hades")!;
        Assert.Equal("Hades didn’t close", m.Title);
        Assert.Equal(QuitAnswer.Keep, m.Press());
        Assert.True(m.Move(1));
        Assert.Null(m.Press());
        Assert.Null(m.Tick(TimeSpan.FromSeconds(0.5), true));
        Assert.Null(m.Tick(TimeSpan.FromSeconds(0.6), false));
        Assert.Null(m.Tick(TimeSpan.FromSeconds(2), true)); // let go: the hold starts over
        m.Press();
        Assert.Equal(QuitAnswer.Force, m.Tick(TimeSpan.FromSeconds(1), true));
    }

    [Fact]
    public void Only_a_closed_game_is_called_closed()
    {
        Assert.Null(QuitMessage.For(QuitResult.Closed, "Hades"));
        Assert.Equal(QuitAnswer.Keep, QuitMessage.For(QuitResult.Elevated, "Hades")!.Focused.Answer);
        Assert.DoesNotContain(QuitMessage.For(QuitResult.Elevated, "Hades")!.Buttons, b => b.Answer == QuitAnswer.Force);
        foreach (var r in Enum.GetValues<QuitResult>())
            Assert.Equal(r == QuitResult.Closed, QuitMessage.Line(r, "Hades") == "Hades closed");
    }

    [Fact]
    public void Leaving_on_purpose_counts_before_the_game_settles()
    {
        var f = new GameFrontTracker();
        f.Start(T);
        f.Foreground(true, At(1));
        Assert.False(f.Settled(At(2)));
        f.PlayerLeft();
        Assert.True(f.Settled(At(2)));
    }

    // ---- Improvements ---------------------------------------------------------------------------------------------------

    [Fact]
    public void Improvements_are_the_widgets_rows_without_save_and_tuning()
    {
        var model = new WidgetModel("Hades", null, antiCheat: false);
        var rows = DrawerImprovements.Rows(model);
        Assert.Equal(model.Rows.Select(r => r.Id).Where(i => i is not ("save" or "tuning")), rows.Select(r => r.Row.Id));
        Assert.Equal(DrawerImprovements.FrameGeneration, rows[0].Section);
        Assert.Contains(rows, r => r.Section == DrawerImprovements.Scaling);
    }

    [Fact]
    public void A_change_keeps_the_anti_cheat_answer_and_delay()
    {
        var previous = FrameGenSettings.Defaults with { AntiCheat = AntiCheatSetting.No, AutoScaleDelay = 4 };
        var model = new WidgetModel("Hades", previous, antiCheat: false);
        model.Press(WidgetModel.FrameGenId);
        var stored = DrawerImprovements.ToStore(model, previous);
        Assert.True(stored.IsOn);
        Assert.Equal((AntiCheatSetting.No, 4), (stored.AntiCheat, stored.AutoScaleDelay));
    }
}
