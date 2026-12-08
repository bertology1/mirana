using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>LS's Scale hotkey, read from Settings.xml each time (the player can change it in LS at any time) (#190).</summary>
public class LsHotkeyTests
{
    [Fact]
    public void Reads_the_chord_LS_saves()
    {
        Assert.Equal(new ushort[] { 0x11, 0x12, 0x53 }, LsHotkey.ParseChord("S", "Alt Control"));
        Assert.Equal("Ctrl + Alt + S", LsHotkey.Describe(LsHotkey.ParseChord("S", "Alt Control")!));
        Assert.Equal(new ushort[] { 0x10, 0x7A }, LsHotkey.ParseChord("F11", "Shift"));
        Assert.Equal(new ushort[] { 0x35 }, LsHotkey.ParseChord("D5", ""));
        Assert.Equal(new ushort[] { 0x11, 0x2D }, LsHotkey.ParseChord("Insert", "Control"));
        Assert.Equal(new ushort[] { 0x12, 0xC0 }, LsHotkey.ParseChord("OemTilde", "Alt, Alt"));
        Assert.Null(LsHotkey.ParseChord("None", "Alt"));
        Assert.Null(LsHotkey.ParseChord(null, null));
        Assert.Null(LsHotkey.ParseChord("BrowserBack", "Alt"));
    }

    [Fact]
    public void Reads_the_file_afresh_every_time()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "Settings.xml");
        File.WriteAllText(file, "<Settings><Hotkey>S</Hotkey><HotkeyModifierKeys>Alt Control</HotkeyModifierKeys></Settings>");
        Assert.Equal("Ctrl + Alt + S", LsHotkey.Describe(LsHotkey.ReadChord(file)!));
        // Changed in LS: the next read sees the new chord.
        File.WriteAllText(file, "<Settings><Hotkey>F9</Hotkey><HotkeyModifierKeys>Shift</HotkeyModifierKeys></Settings>");
        Assert.Equal("Shift + F9", LsHotkey.Describe(LsHotkey.ReadChord(file)!));
        Assert.Null(LsHotkey.ReadChord(Path.Combine(t.Path, "missing.xml")));
        File.WriteAllText(file, "<Sett");
        Assert.Null(LsHotkey.ReadChord(file));
    }

    [Fact]
    public void The_fixture_from_a_real_LS_3_2_has_Ctrl_Alt_S()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "LosslessScaling-Settings.xml");
        Assert.Equal("Ctrl + Alt + S", LsHotkey.Describe(LsHotkey.ReadChord(file)!));
    }
}
