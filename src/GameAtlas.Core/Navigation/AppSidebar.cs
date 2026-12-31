namespace GameAtlas.Core.Navigation;

/// <summary>#382: what the sidebar holds, top to bottom. The first five are pages; the profile picture is an action.</summary>
public enum SidebarItem { Home, Library, Apps, ForYou, Settings, Profile }

/// <summary>
/// #382: the sidebar on every main page: its order and its sizes in design px. Always icons only, with 56 px on every
/// side. The first four sit at the top, Settings and the profile picture at the bottom.
/// </summary>
public static class AppSidebar
{
    public const double Width = 128, Item = 96, Icon = 40, Gap = 12, Padding = 18;
    /// <summary>In the board's units: the clear ring round a button's fill, which shows only with the focus.</summary>
    public const double Ring = 7;
    /// <summary>#469: the height of the bar with the prompts.</summary>
    public const double Prompts = 60;
    /// <summary>From the window's top, and from its bottom: the prompts, then the same 56. Its middle is 570 on the board.</summary>
    public const double Top = PageSides.Space, Bottom = Prompts + PageSides.Space;

    /// <summary>#457: the pages the player can sort and hide, in the order of a new install. A page a later version adds goes here.</summary>
    public static readonly IReadOnlyList<SidebarItem> Movable = [SidebarItem.Library, SidebarItem.Apps, SidebarItem.ForYou];

    /// <summary>The bottom two, always there.</summary>
    public const int BottomItems = 2;

    /// <summary>
    /// #457: the player's order: what's saved, without names this version doesn't know, then the pages it doesn't name (added
    /// in a later version, or never sorted).
    /// </summary>
    public static IReadOnlyList<SidebarItem> Order(IEnumerable<string> saved)
    {
        var known = saved.Select(n => Movable.Where(m => m.ToString() == n).Cast<SidebarItem?>().FirstOrDefault()).OfType<SidebarItem>().Distinct().ToList();
        return [.. known, .. Movable.Except(known)];
    }

    /// <summary>What the sidebar shows, top to bottom: Home first, the pages that aren't hidden, then Settings and the profile picture.</summary>
    public static IReadOnlyList<SidebarItem> Items(IEnumerable<string> order, IReadOnlyCollection<string> hidden) =>
        [SidebarItem.Home, .. Order(order).Where(i => !hidden.Contains(i.ToString())), SidebarItem.Settings, SidebarItem.Profile];

    /// <summary>
    /// #473: the time in the sidebar, as Windows shows it. With a 12-hour clock AM or PM is apart, for its own line; null with 24 hours.
    /// </summary>
    public static (string Time, string? Half) Clock(DateTime now, System.Globalization.CultureInfo culture)
    {
        var pattern = culture.DateTimeFormat.ShortTimePattern;
        var half = pattern.Contains('t') ? now.ToString("tt", culture).Trim() : "";
        return (now.ToString(pattern.Replace("t", "").Trim(), culture).Trim(), half.Length > 0 ? half : null);
    }

    public static string Name(SidebarItem item) => item == SidebarItem.ForYou ? "For You" : item.ToString();

    /// <summary>What the prompt calls opening it.</summary>
    public static string Opens(SidebarItem item) => $"Open {Name(item)}";

    /// <summary>
    /// LB/RB: the page before or after among the ones at the top; null at either end and on Settings. From a page that's
    /// hidden (opened from a message) it goes Home.
    /// </summary>
    public static SidebarItem? StepPage(IReadOnlyList<SidebarItem> items, SidebarItem page, int by)
    {
        if (page is SidebarItem.Settings or SidebarItem.Profile) return null;
        var at = items.ToList().IndexOf(page);
        if (at < 0) return SidebarItem.Home;
        var next = at + by;
        return next < 0 || next >= items.Count - BottomItems ? null : items[next];
    }

    /// <summary>▲▼ with the focus in the sidebar: stops at either end.</summary>
    public static SidebarItem Move(IReadOnlyList<SidebarItem> items, SidebarItem from, int by) =>
        items[Math.Clamp(Math.Max(0, items.ToList().IndexOf(from)) + by, 0, items.Count - 1)];
}

/// <summary>#457: the Sidebar window: A shows or hides a page, X picks one up, ▲▼ move it, A drops it and B puts it back.</summary>
public sealed class SidebarEditor(IEnumerable<string> order, IEnumerable<string> hidden)
{
    private readonly List<SidebarItem> _order = [.. AppSidebar.Order(order)];
    private readonly HashSet<string> _hidden = [.. hidden];
    private List<SidebarItem>? _before;

    public IReadOnlyList<SidebarItem> Order => _order;
    /// <summary>The page that's picked up.</summary>
    public SidebarItem? Held { get; private set; }
    public bool IsHidden(SidebarItem item) => _hidden.Contains(item.ToString());

    public List<string> SavedOrder => [.. _order.Select(i => i.ToString())];
    /// <summary>Names this version doesn't know stay hidden, for the version that does.</summary>
    public List<string> SavedHidden => [.. _hidden];

    public void Toggle(SidebarItem item)
    {
        if (!_hidden.Remove(item.ToString())) _hidden.Add(item.ToString());
    }

    public void PickUp(SidebarItem item) => (Held, _before) = (item, [.. _order]);

    /// <summary>False at either end.</summary>
    public bool Move(int by) => Held is { } held && MoveTo(_order.IndexOf(held) + by);

    public bool MoveTo(int index)
    {
        if (Held is not { } held || index < 0 || index >= _order.Count || index == _order.IndexOf(held)) return false;
        _order.Remove(held);
        _order.Insert(index, held);
        return true;
    }

    public void Drop() => (Held, _before) = (null, null);

    public void Cancel()
    {
        if (_before is { } before) { _order.Clear(); _order.AddRange(before); }
        Drop();
    }
}
