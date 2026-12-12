using System.Xml.Linq;
using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>#258: Lossless Scaling's upscaling fields in the widget and Game options.</summary>
public class LsScalingTests
{
    private static XDocument Doc() => XDocument.Parse(LsSettingsReaderTests.FixtureText(), LoadOptions.PreserveWhitespace);
    private static LsSettingsSnapshot Snap(XDocument doc) => LsSettingsReader.Snapshot(doc);
    private static FrameGenSettings On => new() { State = FrameGenState.On };
    private static FrameGenTarget Dota(FrameGenSettings fg) => new("steam:570", "Dota 2", "dota2.exe", fg);
    private static XElement Last(XDocument doc) => doc.Root!.Element("GameProfiles")!.Elements("Profile").Last();

    [Fact]
    public void The_reader_takes_each_profiles_scaling_keys()
    {
        var s = Snap(Doc());
        Assert.Equal(new LsScalingValues("Off", "BALANCED", 1, 5, "Auto", "AspectRatio"), s.Profiles[0].Scaling);
        Assert.Equal("FSR", s.Profiles[1].Scaling!.ScalingType);
        Assert.Equal(4, s.Profiles[1].Scaling!.Sharpness);
    }

    [Fact]
    public void Choices_are_the_known_values_plus_what_the_players_file_holds()
    {
        Assert.Equal(["Off", "LS1", "FSR"], LsScaling.ChoicesFrom(Snap(Doc())).Types);
        var text = LsSettingsReaderTests.FixtureText().Replace("<ScalingType>FSR</ScalingType>", "<ScalingType>NIS</ScalingType>")
            .Replace("<ScalingFitMode>AspectRatio</ScalingFitMode>\r\n", "<ScalingFitMode>Stretch</ScalingFitMode>\r\n");
        var doc = XDocument.Parse(text.Replace("<ScalingFitMode>AspectRatio</ScalingFitMode>", "<ScalingFitMode>Stretch</ScalingFitMode>"));
        var choices = LsScaling.ChoicesFrom(Snap(doc));
        Assert.Equal(["Off", "LS1", "FSR", "NIS"], choices.Types);
        Assert.Equal(["AspectRatio", "Stretch"], choices.Fits);
        Assert.Equal(["Auto"], choices.Modes);
        Assert.Equal(LsScalingChoices.Known.Types, LsScaling.ChoicesFrom(null).Types);
    }

    [Fact]
    public void On_writes_ls1_with_its_own_sharpness_and_performance_keys()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { ScalingType = "LS1", Sharpness = 7, ScalingPerformance = true }), out var changed);
        Assert.True(changed);
        var p = Last(doc);
        Assert.Equal("LS1", (string?)p.Element("ScalingType"));
        Assert.Equal("7", (string?)p.Element("LS1Sharpness"));
        Assert.Equal("5", (string?)p.Element("Sharpness"));
        Assert.Equal("PERFORMANCE", (string?)p.Element("LS1Type"));
        Assert.Equal(LsWriteGate.Writable, LsSettingsReader.Parse(doc.ToString(), LsSettingsReaderTests.Tested).Gate);
    }

    [Fact]
    public void On_writes_fsr_sharpness_to_the_shared_key_and_leaves_ls1_alone()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { ScalingType = "FSR", Sharpness = 9, ScalingPerformance = true }), out _);
        var p = Last(doc);
        Assert.Equal("FSR", (string?)p.Element("ScalingType"));
        Assert.Equal("9", (string?)p.Element("Sharpness"));
        Assert.Equal("1", (string?)p.Element("LS1Sharpness"));
        Assert.Equal("BALANCED", (string?)p.Element("LS1Type"));
    }

    [Fact]
    public void Spellings_ls_has_not_written_are_never_written()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { ScalingType = "XeSS", ScalingMode = "Custom", ScalingFit = "Stretch" }), out _);
        var p = Last(doc);
        Assert.Equal("Off", (string?)p.Element("ScalingType"));
        Assert.Equal("Auto", (string?)p.Element("ScalingMode"));
        Assert.Equal("AspectRatio", (string?)p.Element("ScalingFitMode"));
    }

    [Fact]
    public void Fields_the_game_has_not_set_keep_what_ls_has()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On), out _);
        var p = Last(doc);
        Assert.Equal("Off", (string?)p.Element("ScalingType"));
        Assert.Equal("BALANCED", (string?)p.Element("LS1Type"));
    }

    [Fact]
    public void Change_cycles_on_a_and_stops_at_the_ends_on_the_d_pad()
    {
        var k = LsScalingChoices.Known;
        var fg = On with { ScalingType = "FSR", Sharpness = 10 };
        Assert.Equal("Off", LsScaling.Change(fg, LsScalingField.Type, +1, wrap: true, k).ScalingType);
        Assert.Equal("FSR", LsScaling.Change(fg, LsScalingField.Type, +1, wrap: false, k).ScalingType);
        Assert.Equal(1, LsScaling.Change(fg, LsScalingField.Sharpness, +1, wrap: true, k).Sharpness);
        Assert.Equal(10, LsScaling.Change(fg, LsScalingField.Sharpness, +1, wrap: false, k).Sharpness);
        Assert.Equal(9, LsScaling.Change(fg, LsScalingField.Sharpness, -1, wrap: false, k).Sharpness);
        Assert.True(LsScaling.Change(fg, LsScalingField.Performance, +1, wrap: true, k).ScalingPerformance);
        Assert.Equal("Auto", LsScaling.Change(fg, LsScalingField.Mode, +1, wrap: true, k).ScalingMode);
    }

    [Fact]
    public void Fill_takes_the_sharpness_key_of_the_type()
    {
        var ls = new LsScalingValues("LS1", "PERFORMANCE", 3, 6, "Auto", "AspectRatio");
        var filled = LsScaling.Fill(On, ls);
        Assert.Equal("LS1", filled.ScalingType);
        Assert.Equal(3, filled.Sharpness);
        Assert.True(filled.ScalingPerformance);
        Assert.Equal(6, LsScaling.Fill(On with { ScalingType = "FSR" }, ls).Sharpness);
        Assert.Equal(8, LsScaling.Fill(On with { Sharpness = 8 }, ls).Sharpness);
    }

    [Fact]
    public void For_game_prefers_its_atlas_profile_over_the_default()
    {
        var doc = Doc();
        LsProfileSync.Sync(doc, Dota(On with { ScalingType = "FSR", Sharpness = 2 }), out _);
        Assert.Equal("FSR", LsScaling.ForGame(Snap(doc), "steam:570")!.ScalingType);
        Assert.Equal("Off", LsScaling.ForGame(Snap(doc), "steam:1")!.ScalingType);
        Assert.Null(LsScaling.ForGame(null, "steam:570"));
    }

    [Fact]
    public void Sharpness_is_kept_between_1_and_10()
    {
        Assert.Equal(10, (On with { Sharpness = 40 }).Normalized().Sharpness);
        Assert.Equal(1, (On with { Sharpness = 0 }).Normalized().Sharpness);
        Assert.Equal("FSR · sharpness 4", (On with { ScalingType = "FSR", Sharpness = 4 }).ScalingSummary);
        Assert.Equal("Off", On.ScalingSummary);
    }

    [Fact]
    public void Widget_shows_only_the_rows_the_type_has()
    {
        var off = new WidgetModel("Dota 2", On, false, lsScaling: new LsScalingValues("Off", "BALANCED", 1, 5, "Auto", "AspectRatio"));
        Assert.Contains("scaling", off.Rows.Select(r => r.Id));
        Assert.DoesNotContain("sharpness", off.Rows.Select(r => r.Id));
        Assert.DoesNotContain("scalemode", off.Rows.Select(r => r.Id));

        var m = new WidgetModel("Dota 2", On with { ScalingType = "LS1", Sharpness = 10 }, false);
        var ids = m.Rows.Select(r => r.Id).ToList();
        Assert.Equal(["framegen", "mode", "multiplier", "flow", "performance", "scaling", "sharpness", "scaleperf", "scalemode", "scalefit", "save", "tuning"], ids);
        Assert.Equal("Aspect ratio", m.Rows.Single(r => r.Id == "scalefit").Value);
        // Only one known spelling: shown, not changeable.
        Assert.True(m.Rows.Single(r => r.Id == "scalemode").ReadOnly);
        Assert.False(m.Rows.Single(r => r.Id == "scaling").ReadOnly);
    }

    [Fact]
    public void Widget_a_and_d_pad_change_the_scaling_rows()
    {
        var m = new WidgetModel("Dota 2", On with { ScalingType = "LS1", Sharpness = 10 }, false);
        Assert.Equal(WidgetPress.Changed, m.Press(WidgetModel.SharpnessId));
        Assert.Equal(1, m.Current.Sharpness);
        Assert.True(m.Adjust(WidgetModel.SharpnessId, +1));
        Assert.Equal(2, m.Current.Sharpness);
        Assert.True(m.Adjust(WidgetModel.ScalingId, +1));
        Assert.Equal("FSR", m.Current.ScalingType);
        Assert.Equal(WidgetChip.Unsaved, m.Chip);
        Assert.Equal("FSR", m.Save()!.ScalingType);
    }

    [Fact]
    public void Widget_fills_what_ls_has_so_an_untouched_game_has_no_changes()
    {
        var m = new WidgetModel("Dota 2", On, false, lsScaling: new LsScalingValues("FSR", "BALANCED", 1, 4, "Auto", "AspectRatio"));
        Assert.Equal("FSR", m.Current.ScalingType);
        Assert.Equal(4, m.Current.Sharpness);
        Assert.Null(m.Save());
    }
}
