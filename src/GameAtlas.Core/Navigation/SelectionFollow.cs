namespace GameAtlas.Core.Navigation;

/// <summary>
/// Keeps the highlight on the same game when a list is rebuilt (#119): filtered, re-sorted, synced or re-ordered after
/// a game is played. The index is looked up by game id, never kept as a number into a list that has changed. When the
/// game has left the list, the highlight goes to the nearest game after it that is still there (else the nearest
/// before it), so it never lands on an unrelated game that happens to sit at the old position.
/// </summary>
public static class SelectionFollow
{
    /// <summary>The new index of the selection, or -1 when <paramref name="after"/> is empty.</summary>
    public static int IndexAfter(IReadOnlyList<string> before, int index, IReadOnlyList<string> after)
    {
        if (after.Count == 0) return -1;
        if (index < 0 || index >= before.Count) return 0;
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < after.Count; i++) positions.TryAdd(after[i], i);
        if (positions.TryGetValue(before[index], out var same)) return same;
        for (var i = index + 1; i < before.Count; i++)
            if (positions.TryGetValue(before[i], out var next)) return next;
        for (var i = index - 1; i >= 0; i--)
            if (positions.TryGetValue(before[i], out var previous)) return previous;
        return 0;
    }

    /// <summary>The game at <paramref name="index"/>, or null when it's out of range.</summary>
    public static T? At<T>(IReadOnlyList<T> list, int index) where T : class =>
        index >= 0 && index < list.Count ? list[index] : null;
}
