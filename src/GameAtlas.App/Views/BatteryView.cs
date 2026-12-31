using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using Windows.UI;
using static GameAtlas.App.Controls.CardParts;

namespace GameAtlas.App.Views;

/// <summary>
/// #450: battery details, from A on Device health in For You › You (was a tab of its own, #79): battery health from Windows' own battery
/// report, this week's battery use, and drain by game from the sessions Game Atlas records. No drivers, no WinRing0-based libraries.
/// </summary>
public sealed partial class BatteryView : UserControl, IInputView
{
    private readonly TextBlock _title = new() { Text = "Battery details", VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _content = new();
    private readonly HintsBar _hints = new();
    private AnalyticsInput? _input;

    public event Action? BackRequested;
    public event Action<string>? Toast;

    public BatteryView()
    {
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(_title);
        Grid.SetRow(_content, 1);
        page.Children.Add(_content);
        Grid.SetRow(_hints, 2);
        page.Children.Add(_hints);
        Content = page;
        PageLayout.Changed += () => { if (Visibility == Visibility.Visible) Render(); };
        TypeScale.Changed += () => { if (Visibility == Visibility.Visible) Render(); };
    }

    internal void SetData(AnalyticsInput input)
    {
        _input = input;
        if (Visibility == Visibility.Visible) Render();
    }

    public void OnShown() => Render();

    private void Render()
    {
        _title.FontFamily = TypeScale.TitleFont;
        _title.FontSize = TypeScale.Scaled(44 * PageLayout.Scale);
        _title.Foreground = new SolidColorBrush(TypeScale.Primary);
        _title.Margin = new Thickness(PageLayout.Margin, Px(8), 0, Px(24));
        _content.Margin = new Thickness(PageLayout.Margin, 0, PageLayout.Margin, Px(24));
        _content.Children.Clear();
        if (_input is null) return;
        ClearEntrance();
        _content.Children.Add(BuildHealth());
        _hints.SetHints(_chargeTip ? [("X", "Sort"), ("B", "Back"), ("A", "Open device settings")] : [("X", "Sort"), ("B", "Back")]);
        if (Motion.FirstVisit("battery")) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    private int _drainSort; // 0: drain, 1: name, 2: hours played on battery
    private bool _chargeTip;

    private UIElement BuildHealth()
    {
        var input = _input!;
        // #153: on the page grid: battery health (1 column) and this week (3) on top, drain by game (4) below.
        var page = PageGrid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Battery health
        var bh = new StackPanel { Spacing = 10 };
        bh.Children.Add(Heading("Battery health"));
        if (input.Battery is { } b)
        {
            bh.Children.Add(Big($"{Math.Round(b.Health * 100):0}%", 72, Blue));
            bh.Children.Add(Plain($"Holds {b.FullChargeCapacity / 1000.0:0.#} Wh of its original {b.DesignCapacity / 1000.0:0.#} Wh", 18));
            if (b.CycleCount is { } cc) bh.Children.Add(Plain($"{cc} charge cycles", 18));
            if (b.ByMonth.Count > 1)
            {
                var bars = new Grid { ColumnSpacing = 8, Height = 90, Margin = new Thickness(0, 10, 0, 0) };
                var min = Math.Max(0, b.ByMonth.Min(m => m.Health) - 0.1);
                for (var i = 0; i < b.ByMonth.Count; i++)
                {
                    bars.ColumnDefinitions.Add(new ColumnDefinition());
                    var last = i == b.ByMonth.Count - 1;
                    var r = new Rectangle
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Height = Math.Max(4, 90 * (b.ByMonth[i].Health - min) / Math.Max(0.01, 1 - min)),
                        Fill = new SolidColorBrush(last ? Blue : Color.FromArgb(255, 0x2F, 0x6E, 0x96)),
                    };
                    Grid.SetColumn(r, i);
                    bars.Children.Add(r);
                    AnimUpBars.Add(r);
                }
                bh.Children.Add(bars);
                var axis = new Grid();
                axis.Children.Add(Muted(b.ByMonth[0].Month.ToDateTime(TimeOnly.MinValue).ToString("MMM"), 15));
                var mid = Muted("Capacity by month", 15);
                mid.HorizontalAlignment = HorizontalAlignment.Center;
                axis.Children.Add(mid);
                var end = Muted(b.ByMonth[^1].Month.ToDateTime(TimeOnly.MinValue).ToString("MMM"), 15);
                end.HorizontalAlignment = HorizontalAlignment.Right;
                axis.Children.Add(end);
                bh.Children.Add(axis);
            }
        }
        else bh.Children.Add(Muted("No battery here. These details are for handhelds and laptops."));
        Place(page, Card(bh), 0);

        // This week
        var weekStart = input.Now.AddDays(-7);
        var week = new StackPanel { Spacing = 22 };
        var weekHead = new Grid();
        weekHead.Children.Add(Heading("This week"));
        var source = Muted("From Windows battery data · no extra drivers installed", 16);
        source.HorizontalAlignment = HorizontalAlignment.Right;
        source.VerticalAlignment = VerticalAlignment.Center;
        weekHead.Children.Add(source);
        week.Children.Add(weekHead);
        var stats = new Grid { ColumnSpacing = 24 };
        for (var i = 0; i < 3; i++) stats.ColumnDefinitions.Add(new ColumnDefinition());
        var onBattery = input.Sessions.Where(s => s.OnBattery && s.End > weekStart).Sum(s => s.Length.TotalHours);
        var avg = AnalyticsCalculator.AverageDrain(input);
        var full = input.Battery is { } hb ? BatteryReport.HoursPluggedInFull(hb, weekStart) : 0;
        (string, string, Color)[] cells =
        [
            (Hours(onBattery), "played on battery", TypeScale.Primary),
            (avg is { } a ? $"{Math.Round(a):0}%/h" : "—", "average drain while gaming", TypeScale.Primary),
            (Hours(full), "plugged in at 100%", full >= 8 ? Amber : TypeScale.Primary),
        ];
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = new StackPanel { Spacing = 4 };
            cell.Children.Add(Big(cells[i].Item1, 56, cells[i].Item3));
            cell.Children.Add(Plain(cells[i].Item2, 18));
            Grid.SetColumn(cell, i);
            stats.Children.Add(cell);
        }
        week.Children.Add(stats);
        // The charge-limit tip (#79): sitting at 100 % while plugged in wears the battery.
        _chargeTip = full >= 8;
        if (_chargeTip)
        {
            var tip = new Grid { ColumnSpacing = 24 };
            tip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tip.Children.Add(Plain("Your handheld sits at 100% while docked. Turning on its charge limit (80%) can slow battery wear.", 18));
            var open = HintChip("A", "Open device settings");
            open.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(open, 1);
            tip.Children.Add(open);
            week.Children.Add(new Border
            {
                Child = tip, Padding = new Thickness(24, 18, 24, 18), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(255, 0x2A, 0x22, 0x12)), BorderBrush = new SolidColorBrush(Amber), BorderThickness = new Thickness(2),
            });
        }
        Place(page, Card(week), 1, span: 3);

        // Drain by game
        var drains = AnalyticsCalculator.DrainByGame(input);
        drains = _drainSort switch
        {
            1 => drains.OrderBy(d => d.Game.Title, StringComparer.CurrentCultureIgnoreCase).ToList(),
            2 => drains.OrderByDescending(d => d.Hours).ToList(),
            _ => drains,
        };
        var table = new StackPanel();
        var head = new Grid();
        head.Children.Add(Heading("Drain by game"));
        var sortLabel = Muted(_drainSort switch { 1 => "By name", 2 => "By time on battery", _ => "By drain" }, 16);
        sortLabel.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(sortLabel);
        table.Children.Add(head);
        table.Children.Add(TableRow(["Game", "Avg drain", "Full charge lasts", "Power mode"], header: true));
        foreach (var d in drains.Take(6))
            table.Children.Add(TableRow([d.Game.Title, $"{Math.Round(d.PercentPerHour):0}% / h", AnalyticsCalculator.Duration(d.FullCharge), d.Profile ?? "—"]));
        if (drains.Count == 0)
            table.Children.Add(Muted("Play a game on battery for 10 minutes or more from Game Atlas and its drain shows here.", 18));
        var drainCard = Place(page, Card(table), 0, 1, span: 4);
        drainCard.VerticalAlignment = VerticalAlignment.Top;
        return page;
    }

    private static Grid TableRow(string[] cells, bool header = false)
    {
        var g = new Grid
        {
            Padding = new Thickness(0, header ? 22 : 12, 0, header ? 10 : 12),
            BorderBrush = new SolidColorBrush(CardLine), BorderThickness = new Thickness(0, 0, 0, 1),
        };
        double[] widths = [1, 0.5, 0.85, 1];
        for (var i = 0; i < cells.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i], GridUnitType.Star) });
            var t = header ? Muted(cells[i], 16) : Plain(cells[i], 19);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.TextWrapping = TextWrapping.NoWrap;
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return g;
    }

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.X:
                App.Services.Sounds.Play(UiSound.Move);
                _drainSort = (_drainSort + 1) % 3;
                Render();
                break;
            case GameAction.A when _chargeTip:
                App.Services.Sounds.Play(UiSound.Open);
                _ = OpenMakerAppAsync();
                break;
            case GameAction.B:
                App.Services.Sounds.Play(UiSound.Back);
                BackRequested?.Invoke();
                break;
            default: App.Services.Sounds.Play(UiSound.Bump); break;
        }
    }

    /// <summary>The device maker's app, where the charge limit lives: Armoury Crate, Legion Space, MSI Center M.</summary>
    private async Task OpenMakerAppAsync()
    {
        if (await ReadyReader.OpenMakerAppAsync()) return;
        // Not installed (or not a handheld): Windows' battery settings instead.
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:batterysaver"));
        Toast?.Invoke("Your device maker's app wasn't found, so Windows' battery settings are open.");
    }
}
