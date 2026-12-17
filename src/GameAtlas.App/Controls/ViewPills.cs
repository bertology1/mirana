using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>One view pill: a label (or a store's logo, never its name), with an optional count.</summary>
public sealed record ViewPill(string Label, int? Count = null, StoreId? Store = null);

/// <summary>
/// Level 2 of the navigation (#152): the views of a section (Library: All / Installed / stores; For You: Highlights /
/// Your games / Your handheld / Expedition), the same control on every page. 44 px pills, radius 22, 12 px apart, with
/// LT and RT glyphs on both ends. Active: a white pill with dark text; inactive: #1C2330 with light text; no other
/// accent. Counts sit inside the pill in a lighter weight. Switched with LT/RT and by touch only: the pills are never
/// in the D-pad focus order, so focus can't get stuck on them.
/// </summary>
public sealed partial class ViewPills : StackPanel
{
    private static readonly Color ActiveFill = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);
    private static readonly Color ActiveInk = Color.FromArgb(255, 0x0B, 0x0F, 0x14);
    private static readonly Color IdleFill = Color.FromArgb(255, 0x1C, 0x23, 0x30);
    private static readonly Color IdleInk = Color.FromArgb(255, 0xE3, 0xE8, 0xEE);

    private IReadOnlyList<ViewPill> _items = [];
    private int _selected;

    /// <summary>A pill (or LT/RT) was tapped: the index of the view to show.</summary>
    public event Action<int>? Requested;

    public ViewPills()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 12;
        Height = PageLayout.PillHeight;
        VerticalAlignment = VerticalAlignment.Top;
        HorizontalAlignment = HorizontalAlignment.Left;
        ControllerGlyphs.Changed += Render;
        TypeScale.Changed += Render;
    }

    /// <summary>The buttons shown at the ends: LT/RT for a section's views; Tuning's goals use LB/RB.</summary>
    public (string Previous, string Next) Buttons { get; set; } = ("LT", "RT");

    public int Selected => _selected;
    public int Count => _items.Count;

    public void SetItems(IReadOnlyList<ViewPill> items, int selected)
    {
        _items = items;
        _selected = Math.Clamp(selected, 0, Math.Max(0, items.Count - 1));
        Render();
    }

    /// <summary>The index LT (-1) or RT (+1) moves to, or null at either end (no wrap).</summary>
    public int? Step(int direction)
    {
        var next = _selected + direction;
        return next < 0 || next >= _items.Count ? null : next;
    }

    private void Render()
    {
        Children.Clear();
        if (_items.Count == 0) return;
        Children.Add(Glyph(Buttons.Previous, -1));
        for (var i = 0; i < _items.Count; i++) Children.Add(Pill(_items[i], i == _selected, i));
        Children.Add(Glyph(Buttons.Next, +1));
    }

    private Border Pill(ViewPill item, bool active, int index)
    {
        var ink = active ? ActiveInk : IdleInk;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (item.Store is { } store)
        {
            var logo = StoreIcons.Logo(store, 24);
            logo.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(logo);
        }
        else content.Children.Add(Text(item.Label, ink, FontWeights.SemiBold));
        if (item.Count is { } count)
        {
            var c = Text(count.ToString(), ink, FontWeights.Medium);
            c.Opacity = 0.65;
            content.Children.Add(c);
        }
        var pill = new Border
        {
            Height = PageLayout.PillHeight,
            Padding = new Thickness(18, 0, 18, 0),
            CornerRadius = new CornerRadius(PageLayout.PillHeight / 2),
            Background = new SolidColorBrush(active ? ActiveFill : IdleFill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
        var name = item.Count is { } n ? $"{item.Label}, {n}" : item.Label;
        AutomationProperties.SetName(pill, active ? $"{name}, selected" : name);
        pill.Tapped += (_, e) => { e.Handled = true; if (index != _selected) Requested?.Invoke(index); };
        return pill;
    }

    private Border Glyph(string button, int direction)
    {
        var glyph = new Border
        {
            Height = 30,
            Padding = new Thickness(9, 0, 9, 0),
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromArgb(255, 0xE3, 0xE8, 0xEE)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = ControllerGlyphs.Label(button),
                FontFamily = TypeScale.UiFont,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ActiveInk),
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        AutomationProperties.SetName(glyph, direction < 0 ? "Previous" : "Next");
        glyph.Tapped += (_, e) => { e.Handled = true; if (Step(direction) is { } next) Requested?.Invoke(next); };
        return glyph;
    }

    private static TextBlock Text(string text, Color color, Windows.UI.Text.FontWeight weight)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(18),
            FontWeight = weight,
            Foreground = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
        };
        TypeScale.Tabular(t);
        return t;
    }
}
