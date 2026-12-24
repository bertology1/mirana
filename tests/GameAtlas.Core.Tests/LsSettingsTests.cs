using System.Xml.Linq;
using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

internal sealed class FakeLs : ILsProcess
{
    public bool Running { get; set; }
    public bool RefusesToStop { get; set; }
    public int Starts { get; private set; }
    public int Stops { get; private set; }
    public bool IsRunning() => Running;
    public Task<bool> StopAsync(TimeSpan grace, CancellationToken ct)
    {
        Stops++;
        if (!RefusesToStop) Running = false;
        return Task.FromResult(!Running);
    }
    public Task StartAsync(CancellationToken ct) { Starts++; Running = true; return Task.CompletedTask; }
}

/// <summary>#124: reading Settings.xml, its schema and the version gate.</summary>
public class LsSettingsReaderTests
{
    internal static readonly Version Tested = new(3, 2, 2, 0);
    internal static string FixtureText() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "LosslessScaling-Settings.xml"));

    [Fact]
    public void Reads_every_profile_with_filter_auto_scale_and_frame_gen()
    {
        var read = LsSettingsReader.Parse(FixtureText(), Tested);
        Assert.Equal(LsWriteGate.Writable, read.Gate);
        var s = read.Settings!;
        Assert.Equal("S", s.Hotkey);
        Assert.Equal("Alt Control", s.HotkeyModifierKeys);
        Assert.False(s.CloseToTray);
        Assert.Equal(2, s.Profiles.Count);
        Assert.True(s.Profiles[0].IsDefault);
        Assert.Null(s.Profiles[0].Filter);
        var mine = s.Profiles[1];
        Assert.Equal("My own profile", mine.Title);
        Assert.Equal(["mygame.exe"], mine.FilterParts);
        Assert.False(mine.AutoScale);
        Assert.Equal("LSFG3", mine.FrameGeneration);
        Assert.False(mine.Adaptive);
        Assert.Equal(2, mine.Multiplier);
        Assert.Equal(120, mine.TargetFps);
        Assert.Equal(100, mine.FlowScale);
        Assert.True(mine.PerformanceMode);
    }

    [Fact]
    public void Unknown_elements_and_values_do_not_throw()
    {
        var text = FixtureText()
            .Replace("<LSFG3Mode1>FIXED</LSFG3Mode1>", "<LSFG3Mode1>TURBO</LSFG3Mode1><LSFG4Thing>7</LSFG4Thing>")
            .Replace("<Theme>System</Theme>", "<Theme>System</Theme><NewGlobal a=\"1\"><Child /></NewGlobal>");
        var read = LsSettingsReader.Parse(text, Tested);
        Assert.Equal(LsWriteGate.Writable, read.Gate);
        Assert.Equal("TURBO", read.Settings!.Profiles[0].Mode);
    }

    [Fact]
    public void An_untested_version_is_read_only_unless_allowed()
    {
        Assert.Equal(LsWriteGate.ReadOnly, LsSettingsReader.Parse(FixtureText(), new Version(3, 3, 0, 0)).Gate);
        Assert.NotNull(LsSettingsReader.Parse(FixtureText(), new Version(3, 3, 0, 0)).Settings);
        Assert.Equal(LsWriteGate.Writable, LsSettingsReader.Parse(FixtureText(), new Version(3, 3, 0, 0), allowUntested: true).Gate);
    }

    [Fact]
    public void A_missing_element_makes_it_read_only_and_names_the_path()
    {
        var read = LsSettingsReader.Parse(FixtureText().Replace("<LSFG3Target>120</LSFG3Target>", ""), Tested);
        Assert.Equal(LsWriteGate.ReadOnly, read.Gate);
        Assert.Contains("Settings/GameProfiles/Profile[1]/LSFG3Target", read.Missing);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Settings>\n  <Hotkey>S</Hot")]
    public void Empty_and_truncated_files_are_corrupt(string text) =>
        Assert.Equal(LsWriteGate.Corrupt, LsSettingsReader.Parse(text, Tested).Gate);

    [Fact]
    public void A_missing_file_says_so()
    {
        using var t = new TempDir();
        Assert.Equal(LsWriteGate.Missing, LsSettingsReader.Read(Path.Combine(t.Path, "Settings.xml"), Tested).Gate);
    }
}

/// <summary>#125: every write is safe to fail at any step.</summary>
public class LsSettingsWriterTests
{
    private static (TempDir T, string Path, LsSettingsWriter W, FakeLs Ls) Setup(string? text = null, bool bom = true)
    {
        var t = new TempDir();
        var path = Path.Combine(t.Path, "Lossless Scaling", "Settings.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var body = System.Text.Encoding.UTF8.GetBytes(text ?? LsSettingsReaderTests.FixtureText());
        File.WriteAllBytes(path, bom ? [0xEF, 0xBB, 0xBF, .. body] : body);
        var ls = new FakeLs();
        var w = new LsSettingsWriter(path, Path.Combine(t.Path, "GameAtlas", "ls-backups"), () => LsSettingsReaderTests.Tested, ls)
        {
            StopGrace = TimeSpan.Zero, RetryDelay = TimeSpan.FromMilliseconds(5),
        };
        return (t, path, w, ls);
    }

    private static bool SetTray(XDocument d)
    {
        d.Root!.Element("CloseToTray")!.Value = "true";
        return true;
    }

    [Fact]
    public async Task Untouched_parts_stay_byte_for_byte()
    {
        var (t, path, w, _) = Setup();
        using (t)
        {
            var before = File.ReadAllBytes(path);
            Assert.Equal(LsWriteResult.Applied, await w.ApplyAsync(SetTray));
            var after = File.ReadAllBytes(path);
            Assert.Equal(before.Length, after.Length + 1); // "false" → "true"
            Assert.Equal(System.Text.Encoding.UTF8.GetString(before).Replace("<CloseToTray>false</CloseToTray>", "<CloseToTray>true</CloseToTray>"),
                System.Text.Encoding.UTF8.GetString(after));
            Assert.Equal([0xEF, 0xBB, 0xBF], after[..3]);
        }
    }

    [Fact]
    public async Task Without_a_bom_it_stays_without_one()
    {
        var (t, path, w, _) = Setup(bom: false);
        using (t)
        {
            await w.ApplyAsync(SetTray);
            Assert.Equal((byte)'<', File.ReadAllBytes(path)[0]);
        }
    }

    [Fact]
    public async Task User_profiles_and_unknown_elements_survive()
    {
        var text = LsSettingsReaderTests.FixtureText().Replace("<Theme>System</Theme>", "<Theme>System</Theme><FutureThing x=\"1\">keep</FutureThing>");
        var (t, path, w, _) = Setup(text);
        using (t)
        {
            await w.ApplyAsync(SetTray);
            var after = File.ReadAllText(path);
            Assert.Contains("<FutureThing x=\"1\">keep</FutureThing>", after);
            var before = XDocument.Parse(text).Root!.Element("GameProfiles")!.ToString();
            Assert.Equal(before, XDocument.Parse(after).Root!.Element("GameProfiles")!.ToString());
        }
    }

    [Fact]
    public async Task Nothing_to_change_leaves_ls_running_and_writes_nothing()
    {
        var (t, path, w, ls) = Setup();
        using (t)
        {
            ls.Running = true;
            var stamp = File.GetLastWriteTimeUtc(path);
            Assert.Equal(LsWriteResult.NoChange, await w.ApplyAsync(_ => false));
            Assert.Equal(0, ls.Stops);
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
            Assert.Empty(w.Backups());
        }
    }

    [Fact]
    public async Task Ls_is_stopped_for_the_write_and_started_again()
    {
        var (t, _, w, ls) = Setup();
        using (t)
        {
            ls.Running = true;
            Assert.Equal(LsWriteResult.Applied, await w.ApplyAsync(SetTray));
            Assert.Equal(1, ls.Stops);
            Assert.Equal(1, ls.Starts);
            Assert.True(ls.Running);
            Assert.Single(w.Backups());
        }
    }

    [Fact]
    public async Task Ls_that_will_not_stop_means_busy_and_no_write()
    {
        var (t, path, w, ls) = Setup();
        using (t)
        {
            ls.Running = true;
            ls.RefusesToStop = true;
            var before = File.ReadAllText(path);
            Assert.Equal(LsWriteResult.LsBusy, await w.ApplyAsync(SetTray));
            Assert.Equal(before, File.ReadAllText(path));
        }
    }

    [Fact]
    public async Task Stopping_at_any_step_never_leaves_the_file_missing_empty_or_invalid()
    {
        foreach (var step in Enum.GetValues<LsWriteStep>())
        {
            var (t, path, w, ls) = Setup();
            using (t)
            {
                ls.Running = true;
                w.Step = s => { if (s == step) throw new OperationCanceledException($"killed at {s}"); };
                try { await w.ApplyAsync(SetTray); } catch (OperationCanceledException) { }
                Assert.True(File.Exists(path), $"missing after {step}");
                Assert.Equal(LsWriteGate.Writable, LsSettingsReader.Read(path, LsSettingsReaderTests.Tested).Gate);
                Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!)); // #374: never another file beside it
            }
        }
    }

    [Fact]
    public async Task A_locked_file_is_retried_then_fails_with_the_original_untouched()
    {
        if (!OperatingSystem.IsWindows()) return; // file locks that block a replace are a Windows thing
        var (t, path, w, _) = Setup();
        using (t)
        {
            var before = File.ReadAllText(path);
            await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Equal(LsWriteResult.Failed, await w.ApplyAsync(SetTray));
            Assert.Equal(before, File.ReadAllText(path));
        }
    }

    [Fact]
    public async Task A_failed_check_puts_the_backup_back()
    {
        var (t, path, w, _) = Setup();
        using (t)
        {
            var before = File.ReadAllText(path);
            var logs = new List<string>();
            w.Log = logs.Add;
            // An edit that drops an element the schema needs: the write happens, the check fails, the backup returns.
            Assert.Equal(LsWriteResult.Failed, await w.ApplyAsync(d => { d.Root!.Element("Hotkey")!.Remove(); return true; }));
            Assert.Equal(before, File.ReadAllText(path));
            Assert.Contains(logs, l => l.StartsWith("Verification failed"));
        }
    }

    [Fact]
    public async Task Read_only_files_are_never_written()
    {
        var (t, path, w, ls) = Setup(LsSettingsReaderTests.FixtureText().Replace("<Hotkey>S</Hotkey>", ""));
        using (t)
        {
            ls.Running = true;
            Assert.Equal(LsWriteResult.NotWritable, await w.ApplyAsync(SetTray));
            Assert.Equal(0, ls.Stops);
        }
    }

    [Fact]
    public async Task Keeps_the_newest_ten_backups_and_offers_the_newest_valid_one()
    {
        var (t, path, w, _) = Setup();
        using (t)
        {
            var clock = new DateTime(2026, 12, 8, 10, 0, 0);
            w.Now = () => clock = clock.AddMinutes(1);
            for (var i = 0; i < 12; i++) await w.ApplyAsync(d => { d.Root!.Element("WindowHeight")!.Value = i.ToString(); return true; });
            Assert.Equal(10, w.Backups().Count);
            File.WriteAllText(path, "");
            Assert.Equal(LsWriteGate.Corrupt, LsSettingsReader.Read(path, LsSettingsReaderTests.Tested).Gate);
            var candidate = w.RestoreCandidate(DateTime.MinValue);
            Assert.NotNull(candidate);
            Assert.Equal(LsWriteResult.Applied, await w.RestoreAsync(candidate.Value.Path));
            Assert.Equal(LsWriteGate.Writable, LsSettingsReader.Read(path, LsSettingsReaderTests.Tested).Gate);
            Assert.Null(w.RestoreCandidate(DateTime.MaxValue)); // nothing newer than LS's last update
        }
    }

    [Fact]
    public async Task The_file_is_overwritten_in_place_and_never_created()
    {
        var (t, path, w, _) = Setup();
        using (t)
        {
            var backup = Path.Combine(t.Path, "copy.xml");
            File.Copy(path, backup);
            // Another handle on the same file sees the change: it wasn't swapped for a new one.
            using var open = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Assert.Equal(LsWriteResult.Applied, await w.ApplyAsync(SetTray));
            Assert.Contains("<CloseToTray>true</CloseToTray>", new StreamReader(open).ReadToEnd());
            File.Delete(path);
            Assert.Equal(LsWriteResult.Failed, await w.RestoreAsync(backup));
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public async Task A_private_copy_is_noticed_and_set_aside()
    {
        using var t = new TempDir();
        var state = Path.Combine(t.Path, "Packages", "mshroom.GameAtlas_x", "LocalState");
        var copy = LsSettingsWriter.PrivateCopyFor(state)!;
        Assert.EndsWith(Path.Combine("LocalCache", "Local", "Lossless Scaling", "Settings.xml"), copy);
        Assert.Null(LsSettingsWriter.PrivateCopyFor(t.Path));
        var real = Path.Combine(t.Path, "Lossless Scaling", "Settings.xml");
        foreach (var f in new[] { real, copy })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, LsSettingsReaderTests.FixtureText());
        }
        var logs = new List<string>();
        var w = new LsSettingsWriter(real, Path.Combine(state, "ls-backups"), () => LsSettingsReaderTests.Tested, new FakeLs()) { PrivateCopy = copy, Log = logs.Add };
        Assert.Equal(LsWriteResult.PrivateCopy, await w.ApplyAsync(SetTray));
        Assert.False(File.Exists(copy));
        Assert.Contains(logs, l => l.Contains("private copy"));
        Assert.Equal(LsWriteResult.Applied, await w.ApplyAsync(d => { d.Root!.Element("WindowHeight")!.Value = "7"; return true; }));
    }

    [Fact]
    public async Task A_batch_writes_queued_changes_in_one_transaction_last_change_wins()
    {
        var (t, path, w, ls) = Setup();
        using (t)
        {
            ls.Running = true;
            var batch = new LsChangeBatch();
            batch.Queue("tray", SetTray);
            batch.Queue("height", d => { d.Root!.Element("WindowHeight")!.Value = "1"; return true; });
            batch.Queue("height", d => { d.Root!.Element("WindowHeight")!.Value = "2"; return true; });
            Assert.Equal(LsWriteResult.Applied, await batch.FlushAsync(w));
            Assert.Equal(1, ls.Stops);
            Assert.True(batch.IsEmpty);
            var doc = XDocument.Load(path);
            Assert.Equal("2", doc.Root!.Element("WindowHeight")!.Value);
            Assert.Equal("true", doc.Root!.Element("CloseToTray")!.Value);
        }
    }
}
