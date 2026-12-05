namespace GameAtlas.Core.Navigation;

/// <summary>What the PC can do, from GetPwrCapabilities.</summary>
public sealed record PowerCapabilities(bool SleepS3, bool ModernStandby, bool HibernateS4, bool HiberFilePresent)
{
    public bool CanSleep => SleepS3 || ModernStandby;
    public bool CanHibernate => HibernateS4 && HiberFilePresent;

    /// <summary>Reads the SYSTEM_POWER_CAPABILITIES fields Game Atlas needs from the raw structure.</summary>
    public static PowerCapabilities FromRaw(ReadOnlySpan<byte> s) =>
        s.Length < 21 ? new(true, false, false, false) : new(s[5] != 0, s[20] != 0, s[6] != 0, s[8] != 0);
}

public enum PowerAction { Restart, Sleep, Hibernate, DesktopMode, ShutDown }

public sealed record PowerEntry(PowerAction Action, string Label, string Glyph, bool Confirm, string? Warning);

public static class PowerMenu
{
    /// <summary>
    /// The Power submenu: Restart (confirmed), Sleep, Hibernate (only when available), Desktop Mode.
    /// While a game is running, Restart and Hibernate warn that unsaved progress may be lost.
    /// </summary>
    public static IReadOnlyList<PowerEntry> Entries(PowerCapabilities caps, string? runningGame)
    {
        var warning = runningGame is null ? null : $"{runningGame} is running. Unsaved progress may be lost.";
        var list = new List<PowerEntry>
        {
            new(PowerAction.Restart, "Restart", "", Confirm: true, warning),
        };
        if (caps.CanSleep) list.Add(new(PowerAction.Sleep, "Sleep", "", Confirm: false, null));
        if (caps.CanHibernate) list.Add(new(PowerAction.Hibernate, "Hibernate", "", Confirm: warning is not null, warning));
        list.Add(new(PowerAction.DesktopMode, "Desktop Mode", "", Confirm: false, null));
        return list;
    }
}
