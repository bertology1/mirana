namespace GameAtlas.Core.InGame;

/// <summary>
/// The Library button on the ROG Xbox Ally and Ally X. It isn't a controller button, so games never see it: ASUS's own
/// input device sends report 0x5A with code 147 for a press (what G-Helper and Handheld Companion read too).
/// Armoury Crate SE sees the same press and does whatever it's set to there.
/// </summary>
public sealed class LibraryButton
{
    public const int AsusVendor = 0x0B05;
    private const byte ButtonReport = 0x5A, Library = 147;

    /// <summary>Repeats of one press closer together than this count once.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(400);
    private DateTimeOffset? _last;

    /// <summary>The button code in a report, or null when it isn't a press (0 is a release).</summary>
    public static byte? Code(ReadOnlySpan<byte> report) => report.Length > 1 && report[0] == ButtonReport && report[1] != 0 ? report[1] : null;

    /// <summary>True for a new press of the Library button.</summary>
    public bool Pressed(ReadOnlySpan<byte> report, DateTimeOffset now)
    {
        if (Code(report) != Library) return false;
        var again = _last is { } last && now - last < Settle;
        _last = now;
        return !again;
    }

    /// <summary>A maker's own collection on an ASUS device: where its buttons report.</summary>
    public static bool IsButtonDevice(int vendor, ushort page) => vendor == AsusVendor && page >= 0xFF00;
}
