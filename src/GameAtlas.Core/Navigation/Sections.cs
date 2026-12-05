namespace GameAtlas.Core.Navigation;

/// <summary>Top-level sections, switched with LB/RB and shown as tabs in the top bar (#20).</summary>
public enum Section { Home, Library }

public static class Sections
{
    public static readonly Section[] All = [Section.Home, Section.Library];

    public static string Label(this Section s) => s switch
    {
        Section.Library => "Library",
        _ => "Home",
    };

    /// <summary>The section LB (-1) or RB (+1) goes to, or null at either end (no wrap: a bump instead).</summary>
    public static Section? Step(Section current, int delta)
    {
        var i = Array.IndexOf(All, current) + Math.Sign(delta);
        return i < 0 || i >= All.Length ? null : All[i];
    }
}
