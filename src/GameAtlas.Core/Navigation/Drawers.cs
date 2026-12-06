namespace GameAtlas.Core.Navigation;

public enum DrawerSide { None, Left, Right }

/// <summary>
/// Which drawer is open and how deep the user is in its menus. One drawer at a time; B goes back a level,
/// then closes. Pure state, so navigation can be tested without the UI.
/// </summary>
public sealed class DrawerState
{
    private readonly Stack<string> _pages = new();

    public DrawerSide Open { get; private set; }
    public bool IsOpen => Open != DrawerSide.None;
    /// <summary>The page shown: the drawer's root ("root") or a submenu key.</summary>
    public string Page => _pages.Count > 0 ? _pages.Peek() : "root";
    public int Depth => _pages.Count;

    public event Action? Changed;

    /// <summary>Opens a drawer at its root, or closes it when it's already open (the same button toggles).</summary>
    public void Toggle(DrawerSide side)
    {
        if (Open == side) Close();
        else
        {
            Open = side;
            _pages.Clear();
            Changed?.Invoke();
        }
    }

    public void Push(string page)
    {
        if (!IsOpen) return;
        _pages.Push(page);
        Changed?.Invoke();
    }

    /// <summary>B: up one level, or closes the drawer from its root. Returns false when nothing was open.</summary>
    public bool Back()
    {
        if (!IsOpen) return false;
        if (_pages.Count > 0) _pages.Pop();
        else Open = DrawerSide.None;
        Changed?.Invoke();
        return true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        Open = DrawerSide.None;
        _pages.Clear();
        Changed?.Invoke();
    }
}
