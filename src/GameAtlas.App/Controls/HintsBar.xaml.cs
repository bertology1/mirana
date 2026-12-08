using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Bottom bar showing what the controller buttons do on the current screen (#19): 30 px button glyphs in the
/// controller's own colours and labels (Xbox letters or PlayStation shapes), labels in Inter 19/500. A label is
/// shown once even if two buttons are given it.
/// </summary>
public sealed partial class HintsBar : UserControl
{
    private (string Button, string Label)[] _hints = [];

    /// <summary>Library sync progress (#64), shared by every screen's hint bar. Null when no sync is running.</summary>
    public sealed record SyncState(string? Game, int Done, int Total);

    private static SyncState? _sync;
    private static event Action? SyncChanged;

    /// <summary>Shows (or, with null, hides) the sync progress on the left of every hint bar. UI thread only.</summary>
    public static void SetSync(SyncState? state)
    {
        _sync = state;
        SyncChanged?.Invoke();
    }

    private static bool _covered;
    private static event Action? CoveredChanged;

    /// <summary>
    /// #149: the bar has no fill, so while a drawer or Game options (each with its own hints) is open over a section,
    /// the section's prompts would show through under them. Sections' bars set <see cref="HidesWhenCovered"/>; while
    /// <see cref="SetCovered"/> is on, their prompts fade out and only the soft scrim stays.
    /// </summary>
    public static void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        CoveredChanged?.Invoke();
    }

    /// <summary>A section's own bar: its prompts hide while a drawer's hints are shown over it (#149).</summary>
    public bool HidesWhenCovered { get; set; }

    private void ApplyCovered()
    {
        var hide = HidesWhenCovered && _covered;
        Bar.Opacity = hide ? 0 : 1;
        AutomationProperties.SetAccessibilityView(Bar, hide ? Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw : Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content);
    }

    public HintsBar()
    {
        InitializeComponent();
        Loaded += (_, _) => { CoveredChanged -= ApplyCovered; CoveredChanged += ApplyCovered; ApplyCovered(); };
        Unloaded += (_, _) => CoveredChanged -= ApplyCovered;
        LeftText.FontFamily = TypeScale.UiFont;
        TypeScale.Tabular(LeftText);
        ControllerGlyphs.Changed += Render;
        TypeScale.Changed += Render;
        SyncText.FontFamily = SyncCount.FontFamily = TypeScale.UiFont;
        TypeScale.Tabular(SyncCount);
        SyncChanged += ShowSync;
        SyncTrack.SizeChanged += (_, _) => ShowSync();
        SizeChanged += (_, e) => SyncPanel.Width = Math.Round(Math.Clamp(e.NewSize.Width * 0.32, 280, 620));
        ShowSync();
    }

    /// <summary>"Syncing library · artwork for <b>Game</b>" with "3 of 10" and the bar; just "Syncing library…" before the artwork pass.</summary>
    private void ShowSync()
    {
        var s = _sync;
        SyncPanel.Visibility = s is null ? Visibility.Collapsed : Visibility.Visible;
        LeftText.Visibility = s is null ? Visibility.Visible : Visibility.Collapsed;
        if (s is null) return;
        SyncText.Inlines.Clear();
        if (s.Game is null) SyncText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Syncing library…" });
        else
        {
            SyncText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "Syncing library · artwork for " });
            SyncText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = s.Game, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(TypeScale.Primary) });
        }
        SyncCount.Text = s.Total > 0 ? $"{s.Done} of {s.Total}" : "";
        SyncFill.Width = s.Total > 0 ? Math.Max(0, SyncTrack.ActualWidth * Math.Clamp((double)s.Done / s.Total, 0, 1)) : 0;
        AutomationProperties.SetName(SyncPanel, s.Game is null ? "Syncing library" : $"Syncing library, artwork for {s.Game}, {s.Done} of {s.Total}");
    }

    public string Status
    {
        get => LeftText.Text;
        set => LeftText.Text = value;
    }

    public void SetHints(params (string Button, string Label)[] hints)
    {
        _hints = hints.DistinctBy(h => h.Label).ToArray();
        Render();
    }

    private void Render()
    {
        LeftText.FontSize = TypeScale.Scaled(16);
        Bar.MinHeight = Math.Round(64 * Math.Max(1, TypeScale.Factor * 0.9));
        Hints.Children.Clear();
        foreach (var (button, label) in _hints.Select(ControllerGlyphs.ForDevice))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            item.Children.Add(Glyph(button));
            item.Children.Add(TypeScale.Text(label, TypeScale.HintToken));
            ((TextBlock)item.Children[1]).VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(item, $"{ControllerGlyphs.Spoken(button)}: {label}");
            Hints.Children.Add(item);
        }
    }

    /// <summary>A 30 px button: a filled circle for face buttons, a pill for bumpers, View, Menu and the d-pad.</summary>
    private static Border Glyph(string button)
    {
        var face = button is "A" or "B" or "X" or "Y";
        var ps = ControllerGlyphs.Kind == ControllerKind.PlayStation;
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var (fill, ink) = face
            ? ps ? (Color.FromArgb(255, 0x1E, 0x23, 0x2C), PlayStationColor(button)) : (ButtonColor(button), Color.FromArgb(255, 0x0B, 0x0E, 0x13))
            : (Color.FromArgb(255, 0xE3, 0xE8, 0xEE), Color.FromArgb(255, 0x0B, 0x0E, 0x13));
        var icon = button switch { "⧉" => "", "☰" or "≡" => "", ControllerGlyphs.LibraryButton => "\uE8F1", _ => null };
        UIElement content = icon is not null
            ? new FontIcon { Glyph = icon, FontSize = Math.Round(size * 0.5), Foreground = new SolidColorBrush(ink) }
            : new TextBlock
            {
                Text = face ? ControllerGlyphs.Label(button) : button,
                FontFamily = TypeScale.UiFont,
                FontSize = Math.Round(size * (face ? 0.56 : 0.46)),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
            };
        return new Border
        {
            MinWidth = size,
            Height = size,
            Padding = new Thickness(face ? 0 : 9, 0, face ? 0 : 9, 0),
            CornerRadius = new CornerRadius(face ? size / 2 : 8),
            Background = new SolidColorBrush(fill),
            BorderBrush = ps && face ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) : null,
            BorderThickness = new Thickness(ps && face ? 1 : 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    /// <summary>Xbox face-button colours (#19).</summary>
    private static Color ButtonColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
        "B" => Color.FromArgb(255, 0xE5, 0x53, 0x3D),
        "X" => Color.FromArgb(255, 0x3A, 0x8D, 0xDE),
        "Y" => Color.FromArgb(255, 0xE8, 0xB9, 0x31),
        _ => Color.FromArgb(255, 0xE3, 0xE8, 0xEE),
    };

    /// <summary>PlayStation shape colours: cross blue, circle red, square pink, triangle green.</summary>
    private static Color PlayStationColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x8C, 0xB4, 0xF0),
        "B" => Color.FromArgb(255, 0xF0, 0x6E, 0x6E),
        "X" => Color.FromArgb(255, 0xE9, 0x9B, 0xD6),
        _ => Color.FromArgb(255, 0x5F, 0xD6, 0xB4),
    };
}
