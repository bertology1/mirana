using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Ui;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>Which face-button symbols to show: the connected controller's own (#19).</summary>
public enum ControllerStyle { Xbox, PlayStation }

/// <summary>
/// Bottom bar showing which controller buttons do what on the current screen (#19): 30 px glyphs in the
/// controller's own colours and symbols, Inter 19/500 labels, A always rightmost. Hints are given as
/// (button, label) with Xbox names ("A", "B", "X", "Y", "LB", "⧉", "☰", "◀▶"); they're drawn for the
/// connected controller.
/// </summary>
public sealed partial class HintsBar : UserControl
{
    private static readonly List<WeakReference<HintsBar>> Bars = [];
    private (string Button, string Label)[] _hints = [];

    public HintsBar()
    {
        InitializeComponent();
        lock (Bars) Bars.Add(new WeakReference<HintsBar>(this));
    }

    /// <summary>The connected controller's style; every bar redraws when it changes.</summary>
    public static ControllerStyle Style { get; private set; } = ControllerStyle.Xbox;

    public static void SetStyle(ControllerStyle style)
    {
        if (style == Style) return;
        Style = style;
        RefreshAll();
    }

    /// <summary>Redraws every bar (controller or text size changed).</summary>
    public static void RefreshAll()
    {
        lock (Bars)
        {
            Bars.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (var w in Bars) if (w.TryGetTarget(out var bar)) bar.Refresh();
        }
    }

    public string Status
    {
        get => LeftText.Text;
        set => LeftText.Text = value;
    }

    public void Refresh() => SetHints(_hints);

    public void SetHints(params (string Button, string Label)[] hints)
    {
        _hints = hints;
        LeftText.FontSize = UiStyle.Size(TextRole.Secondary);
        Hints.Children.Clear();
        var size = Math.Round(30 * UiStyle.TextScale / 100.0);
        foreach (var (button, label) in hints)
        {
            var (symbol, color, round) = Glyph(button);
            var glyph = new Border
            {
                MinWidth = size,
                Height = size,
                Padding = new Thickness(round ? 0 : 7, 0, round ? 0 : 7, 0),
                CornerRadius = new CornerRadius(round ? size / 2 : 8),
                Background = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = symbol,
                    FontSize = Math.Round(size * (symbol.Length > 1 ? 0.5 : 0.56)),
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 17, 17, 17)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            item.Children.Add(glyph);
            item.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = UiStyle.Size(TextRole.Hint),
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
            });
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, $"{SpokenName(button)}: {label}");
            Hints.Children.Add(item);
        }
    }

    /// <summary>
    /// The symbol and colour for a button. Xbox face buttons: A #3FBF5A, B #E5533D, X #3A8DDE, Y #E8B931, all at
    /// least 5:1 against the dark letter. PlayStation: cross, circle, square, triangle in the same positions.
    /// </summary>
    private static (string Symbol, Color Color, bool Round) Glyph(string button)
    {
        var face = button is "A" or "B" or "X" or "Y";
        var symbol = !face || Style == ControllerStyle.Xbox ? button : button switch
        {
            "A" => "✕",
            "B" => "○",
            "X" => "□",
            _ => "△",
        };
        var color = button switch
        {
            "A" => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
            "B" => Color.FromArgb(255, 0xE5, 0x53, 0x3D),
            "X" => Color.FromArgb(255, 0x3A, 0x8D, 0xDE),
            "Y" => Color.FromArgb(255, 0xE8, 0xB9, 0x31),
            _ => Color.FromArgb(255, 0xE9, 0xED, 0xF3),
        };
        return (symbol, color, face || button.Length == 1);
    }

    private static string SpokenName(string button) => button switch
    {
        "⧉" => "View",
        "☰" => "Menu",
        "◀▶" => "Left and right",
        _ => button,
    };
}
