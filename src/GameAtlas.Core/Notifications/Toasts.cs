namespace GameAtlas.Core.Notifications;

/// <summary>What a toast is about, which picks its icon colour (#110).</summary>
public enum ToastKind { Info, Done, Attention, Error, Big }

/// <summary>Where toasts appear (Settings › Notifications › Position).</summary>
public enum ToastPosition { BottomCentre, BottomLeft, BottomRight, TopLeft, TopCentre, TopRight }

/// <summary>One notification. <paramref name="Store"/> shows that store's logo instead of a glyph.</summary>
public sealed record Toast(string Text, ToastKind Kind = ToastKind.Info, string? Detail = null, Models.StoreId? Store = null,
    bool HasAction = false, bool ShowDuringGame = false)
{
    /// <summary>How many identical toasts were merged into this one.</summary>
    public int Count { get; init; } = 1;

    /// <summary>The line shown: "Text" or "Text (3)" after merging repeats.</summary>
    public string Line => Count > 1 ? $"{Text} ({Count})" : Text;

    /// <summary>Second line: the detail, or "Hold View to open" for a toast with an action.</summary>
    public string? SecondLine => HasAction ? (Detail is { Length: > 0 } d ? $"{d} · Hold View to open" : "Hold View to open") : Detail;

    /// <summary>Hold time: 4 s, 6 s with an action.</summary>
    public TimeSpan Hold => HasAction ? TimeSpan.FromSeconds(6) : TimeSpan.FromSeconds(4);
}

/// <summary>
/// The toast queue (#110): one at a time, in order; a repeat of a toast that is still waiting merges into it
/// ("… (3)"); while a game runs nothing plays (toasts wait) unless it's meant for in-game.
/// </summary>
public sealed class ToastQueue
{
    public const int MaxWaiting = 20;
    /// <summary>Gap between one toast leaving and the next arriving.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(300);

    private readonly List<Toast> _waiting = [];

    public IReadOnlyList<Toast> Waiting => _waiting;

    /// <summary>The toast on screen, or null.</summary>
    public Toast? Showing { get; private set; }

    /// <summary>The most recent toast with an action, kept for the Device drawer.</summary>
    public Toast? LatestAction { get; private set; }

    public void Add(Toast toast)
    {
        if (toast.HasAction) LatestAction = toast;
        var same = _waiting.FindIndex(t => t.Text == toast.Text && t.Kind == toast.Kind && t.Store == toast.Store);
        if (same >= 0)
        {
            _waiting[same] = _waiting[same] with { Count = _waiting[same].Count + 1 };
            return;
        }
        _waiting.Add(toast);
        if (_waiting.Count > MaxWaiting) _waiting.RemoveAt(0); // the oldest gives way
    }

    /// <summary>The next toast to play, or null. While a game runs only in-game toasts are taken.</summary>
    public Toast? Next(bool gameRunning)
    {
        if (Showing is not null) return null;
        var i = _waiting.FindIndex(t => !gameRunning || t.ShowDuringGame);
        if (i < 0) return null;
        Showing = _waiting[i];
        _waiting.RemoveAt(i);
        return Showing;
    }

    /// <summary>The toast on screen has gone.</summary>
    public void Finished() => Showing = null;

    /// <summary>Guesses a kind from the message, for the many places that only pass text.</summary>
    public static ToastKind Classify(string text)
    {
        var t = text.TrimStart();
        if (t.StartsWith("Couldn't", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Can't", StringComparison.OrdinalIgnoreCase)
            || t.Contains("failed", StringComparison.OrdinalIgnoreCase) || t.Contains("went wrong", StringComparison.OrdinalIgnoreCase)
            || t.Contains("isn't installed", StringComparison.OrdinalIgnoreCase))
            return ToastKind.Error;
        if (t.StartsWith("Wait", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Tap ", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Turn on", StringComparison.OrdinalIgnoreCase) || t.Contains("needs", StringComparison.OrdinalIgnoreCase))
            return ToastKind.Attention;
        if (t.EndsWith("is out now", StringComparison.OrdinalIgnoreCase) || t.Contains("beaten", StringComparison.OrdinalIgnoreCase))
            return ToastKind.Big;
        if (t.EndsWith('…')) return ToastKind.Info;
        return ToastKind.Done;
    }
}
