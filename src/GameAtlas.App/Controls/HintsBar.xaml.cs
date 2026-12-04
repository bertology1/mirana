using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>Bottom bar showing which controller buttons do what on the current screen.</summary>
public sealed partial class HintsBar : UserControl
{
    public HintsBar() => InitializeComponent();

    public string Status
    {
        get => LeftText.Text;
        set => LeftText.Text = value;
    }

    public void SetHints(params (string Button, string Label)[] hints)
    {
        Hints.Children.Clear();
        foreach (var (button, label) in hints)
        {
            var glyph = new Border
            {
                MinWidth = 24,
                Height = 24,
                Padding = new Thickness(4, 0, 4, 0),
                CornerRadius = new CornerRadius(button.Length > 1 ? 6 : 12),
                Background = new SolidColorBrush(ButtonColor(button)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = button,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 17, 17, 17)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            item.Children.Add(glyph);
            item.Children.Add(new TextBlock { Text = label, FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
            Hints.Children.Add(item);
        }
    }

    private static Color ButtonColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x6F, 0xD2, 0x6F),
        "B" => Color.FromArgb(255, 0xFF, 0x6B, 0x6B),
        "X" => Color.FromArgb(255, 0x3A, 0xA8, 0xFF),
        "Y" => Color.FromArgb(255, 0xFF, 0xD1, 0x66),
        _ => Color.FromArgb(255, 0xE9, 0xED, 0xF3),
    };
}
