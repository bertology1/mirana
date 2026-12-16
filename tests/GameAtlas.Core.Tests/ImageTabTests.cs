using GameAtlas.Core.Display;
using GameAtlas.Core.FrameGen;
using Xunit;

namespace GameAtlas.Core.Tests;

/// <summary>#304/#305: the widget's tabs and its Image tab (AMD saturation and Radeon sharpening).</summary>
public class ImageTabTests
{
    private static readonly ImageState Amd = new()
    {
        SaturationSupported = true, Saturation = 100, SaturationRange = new(0, 200, 1),
        SharpeningSupported = true, SharpeningOn = false, Sharpness = 80, SharpnessRange = new(0, 100, 1),
        SharpenDesktopSupported = true, SharpenDesktopOn = false,
    };

    [Fact]
    public void Rows_in_order_with_groups_and_reset()
    {
        var rows = ImageTab.Rows(Amd);
        Assert.Equal([ImageTab.SaturationId, ImageTab.SharpeningId, ImageTab.StrengthId, ImageTab.ResetId], rows.Select(r => r.Id));
        Assert.Equal("100%", rows[0].Value);
        Assert.Equal("Picture", rows[0].Group);
        Assert.Equal("Sharpening", rows[1].Group);
        Assert.Equal("Off", rows[1].Value);
        Assert.True(rows[2].Dimmed); // focusable but dimmed while sharpening is off
        Assert.False(rows[2].ReadOnly);
        Assert.Equal("80%", rows[2].Value);
    }

    [Fact]
    public void Only_supported_rows_and_no_tab_when_nothing_is_supported()
    {
        var noSaturation = Amd with { SaturationSupported = false }; // e.g. an HDR display
        Assert.DoesNotContain(ImageTab.Rows(noSaturation), r => r.Id == ImageTab.SaturationId);
        var none = new ImageState();
        Assert.False(none.AnySupported);
        Assert.Empty(ImageTab.Rows(none));
        Assert.Equal([WidgetTabs.LosslessScaling], WidgetTabs.Available(none.AnySupported));
        Assert.Equal([WidgetTabs.LosslessScaling, WidgetTabs.Image], WidgetTabs.Available(Amd.AnySupported));
    }

    [Fact]
    public void Saturation_steps_five_percent_and_stops_at_the_ends()
    {
        Assert.Equal(105, ImageTab.Adjust(Amd, ImageTab.SaturationId, 1)!.Saturation);
        Assert.Equal(95, ImageTab.Adjust(Amd, ImageTab.SaturationId, -1)!.Saturation);
        Assert.Null(ImageTab.Adjust(Amd with { Saturation = 200 }, ImageTab.SaturationId, 1));
        Assert.Equal(105, ImageTab.Adjust(Amd with { Saturation = 103 }, ImageTab.SaturationId, 1)!.Saturation); // to the next step
        Assert.Equal(100, ImageTab.Adjust(Amd with { Saturation = 103 }, ImageTab.SaturationId, -1)!.Saturation);
    }

    [Fact]
    public void Turning_sharpening_on_also_turns_on_sharpen_desktop_and_off_leaves_it()
    {
        var on = ImageTab.Press(Amd, ImageTab.SharpeningId)!;
        Assert.True(on.Sharpening);
        Assert.True(on.SharpenDesktop);
        var off = ImageTab.Press(Amd with { SharpeningOn = true, SharpenDesktopOn = true }, ImageTab.SharpeningId)!;
        Assert.False(off.Sharpening);
        Assert.Null(off.SharpenDesktop);
        Assert.Equal(true, ImageTab.Adjust(Amd, ImageTab.SharpeningId, 1)!.Sharpening);
        Assert.Null(ImageTab.Adjust(Amd, ImageTab.SharpeningId, -1)); // already off
    }

    [Fact]
    public void Strength_changes_even_while_off_and_reset_restores_the_defaults()
    {
        Assert.Equal(85, ImageTab.Adjust(Amd, ImageTab.StrengthId, 1)!.Sharpness);
        var changed = Amd with { Saturation = 140, SharpeningOn = true, Sharpness = 30 };
        var reset = ImageTab.Press(changed, ImageTab.ResetId)!;
        var after = ImageTab.Apply(changed, reset);
        Assert.Equal(100, after.Saturation);
        Assert.False(after.SharpeningOn);
        Assert.Equal(ImageTab.DefaultSharpness, after.Sharpness);
    }

    [Theory]
    [InlineData("FSR", true, true)]
    [InlineData("LS1", true, true)]
    [InlineData("Off", true, false)]
    [InlineData("FSR", false, false)]
    [InlineData(null, true, false)]
    public void Double_sharpening_note(string? lsType, bool sharpening, bool shown)
    {
        var note = ImageTab.DoubleSharpening(Amd with { SharpeningOn = sharpening }, "Ashen Meridian", lsType);
        Assert.Equal(shown, note is not null);
        if (shown) Assert.Equal($"Lossless Scaling is also sharpening Ashen Meridian ({lsType}). Turn one of them off so the picture isn't sharpened twice.", note);
        Assert.Null(ImageTab.DoubleSharpening(Amd with { SharpeningOn = true }, null, "FSR")); // no game running
    }

    [Fact]
    public void Write_sends_each_part_to_the_driver()
    {
        var driver = new FakeDriver();
        Assert.True(ImageTab.Write(driver, new ImageChange(Saturation: 120, Sharpening: true, SharpenDesktop: true)));
        Assert.Equal(["sat 120", "sharp True", "desktop True"], driver.Calls);
        driver.Refuse = true;
        Assert.False(ImageTab.Write(driver, new ImageChange(Sharpness: 50)));
    }

    [Fact]
    public void Tabs_open_on_the_last_one_and_LT_RT_stop_at_the_ends()
    {
        var both = WidgetTabs.Available(true);
        Assert.Equal(WidgetTabs.Image, WidgetTabs.Open(both, "image"));
        Assert.Equal(WidgetTabs.LosslessScaling, WidgetTabs.Open(WidgetTabs.Available(false), "image")); // Image gone (Intel)
        Assert.Equal(WidgetTabs.LosslessScaling, WidgetTabs.Open(both, null));
        Assert.Equal(WidgetTabs.Image, WidgetTabs.Move(both, WidgetTabs.LosslessScaling, 1));
        Assert.Equal(WidgetTabs.Image, WidgetTabs.Move(both, WidgetTabs.Image, 1));
        Assert.Equal(WidgetTabs.LosslessScaling, WidgetTabs.Move(both, WidgetTabs.Image, -1));
    }

    [Fact]
    public void The_view_carries_tabs_and_image_rows_over_the_wire()
    {
        var view = new WidgetView
        {
            Tabs = [new WidgetTabView("ls", "Lossless Scaling"), new WidgetTabView("image", "Image")],
            Tab = "image", ImageTopLine = ImageTab.TopLine, ImageRows = ImageTab.Rows(Amd),
        };
        var back = WidgetProtocol.Deserialize(WidgetProtocol.Serialize(view))!;
        Assert.Equal("image", back.Tab);
        Assert.Equal(2, back.Tabs.Count);
        Assert.Equal("Picture", back.ImageRows[0].Group);
        Assert.Equal(4, back.ImageRows.Count);
    }

    private static readonly ImageState Picture = Amd with
    {
        BrightnessSupported = true, Brightness = 0, BrightnessRange = new(-100, 100, 1),
        ContrastSupported = true, Contrast = 100, ContrastRange = new(0, 200, 1),
        GammaSupported = true, Gamma = 100,
    };

    [Fact]
    public void Picture_group_has_brightness_contrast_gamma_then_saturation()
    {
        var rows = ImageTab.Rows(Picture);
        Assert.Equal([ImageTab.BrightnessId, ImageTab.ContrastId, ImageTab.GammaId, ImageTab.SaturationId, ImageTab.SharpeningId, ImageTab.StrengthId, ImageTab.ResetId], rows.Select(r => r.Id));
        Assert.Equal(["0", "100%", "1.00", "100%"], rows.Take(4).Select(r => r.Value));
        Assert.Equal("Picture", rows[0].Group);
        Assert.All(rows.Skip(1).Take(3), r => Assert.Null(r.Group));
        Assert.Equal("Black level, not the screen backlight. 0 is the default.", rows[0].Help);
        Assert.Equal("Higher lifts dark areas. 1.00 is the default.", rows[2].Help);
    }

    [Fact]
    public void In_HDR_unsupported_rows_are_left_out_and_the_group_moves_up()
    {
        var hdr = Picture with { GammaSupported = false, SaturationSupported = false, BrightnessSupported = false };
        var rows = ImageTab.Rows(hdr);
        Assert.Equal([ImageTab.ContrastId, ImageTab.SharpeningId, ImageTab.StrengthId, ImageTab.ResetId], rows.Select(r => r.Id));
        Assert.Equal("Picture", rows[0].Group);
        Assert.True(new ImageState { ContrastSupported = true }.AnySupported);
    }

    [Fact]
    public void Brightness_steps_as_an_offset_across_the_drivers_range()
    {
        var up = ImageTab.Adjust(Picture, ImageTab.BrightnessId, 1)!;
        Assert.Equal(10, up.Brightness);
        Assert.Equal("+1", ImageTab.Rows(ImageTab.Apply(Picture, up))[0].Value);
        Assert.Equal(-10, ImageTab.Adjust(Picture, ImageTab.BrightnessId, -1)!.Brightness);
        Assert.Equal("−3", ImageTab.Rows(Picture with { Brightness = -30 })[0].Value);
        Assert.Null(ImageTab.Adjust(Picture with { Brightness = 100 }, ImageTab.BrightnessId, 1)); // +10 is the end
        Assert.Equal(1, ImageTab.Adjust(Picture with { BrightnessRange = new(-5, 5, 1) }, ImageTab.BrightnessId, 1)!.Brightness);
    }

    [Fact]
    public void Contrast_and_gamma_step_and_stop_at_their_ends()
    {
        Assert.Equal(105, ImageTab.Adjust(Picture, ImageTab.ContrastId, 1)!.Contrast);
        Assert.Null(ImageTab.Adjust(Picture with { Contrast = 0 }, ImageTab.ContrastId, -1));
        Assert.Equal(105, ImageTab.Adjust(Picture, ImageTab.GammaId, 1)!.Gamma);
        Assert.Equal(95, ImageTab.Adjust(Picture, ImageTab.GammaId, -1)!.Gamma);
        Assert.Null(ImageTab.Adjust(Picture with { Gamma = 150 }, ImageTab.GammaId, 1));
        Assert.Null(ImageTab.Adjust(Picture with { Gamma = 70 }, ImageTab.GammaId, -1));
        Assert.Equal("1.35", ImageTab.Rows(Picture with { Gamma = 135 })[2].Value);
    }

    [Fact]
    public void Reset_puts_all_four_back_and_gamma_on_the_standard_curve()
    {
        var changed = Picture with { Brightness = 30, Contrast = 120, Gamma = 125, Saturation = 140, SharpeningOn = true, Sharpness = 40 };
        var reset = ImageTab.Press(changed, ImageTab.ResetId)!;
        Assert.Equal(new ImageChange(Saturation: 100, Sharpening: false, Sharpness: 80, Brightness: 0, Contrast: 100, Gamma: 100), reset);
        var driver = new FakeDriver();
        Assert.True(ImageTab.Write(driver, reset));
        Assert.Equal(["brightness 0", "contrast 100", "gamma 100", "sat 100", "strength 80", "sharp False"], driver.Calls);
        // Rows the driver doesn't support aren't reset either.
        Assert.Null(ImageTab.Defaults(Amd).Gamma);
    }

    private sealed class FakeDriver : IImageDriver
    {
        public List<string> Calls { get; } = [];
        public bool Refuse { get; set; }
        public ImageState? Read() => Amd;
        public bool SetSaturation(int value) { Calls.Add($"sat {value}"); return !Refuse; }
        public bool SetBrightness(int value) { Calls.Add($"brightness {value}"); return !Refuse; }
        public bool SetContrast(int value) { Calls.Add($"contrast {value}"); return !Refuse; }
        public bool SetGamma(int hundredths) { Calls.Add($"gamma {hundredths}"); return !Refuse; }
        public bool SetSharpening(bool on) { Calls.Add($"sharp {on}"); return !Refuse; }
        public bool SetSharpness(int value) { Calls.Add($"strength {value}"); return !Refuse; }
        public bool SetSharpenDesktop(bool on) { Calls.Add($"desktop {on}"); return !Refuse; }
    }
}
