using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Diagnostics;

namespace GameAtlas.App.Views;

public enum CrashReportChoice { Send, AlwaysSend, DontSend }

/// <summary>
/// Asks once, after a crash, whether to send a report (#36). A sends it, X sends it and every later one, Y shows
/// exactly what would be sent (scrollable), B doesn't send. Nothing leaves the PC without A or X.
/// </summary>
public sealed partial class CrashReportView : UserControl, IInputView
{
    private readonly TextBlock _overline = TypeScale.Text("Crash report", TypeScale.OverlineToken);
    private readonly TextBlock _title = TypeScale.Text("", TypeScale.TitleToken);
    private readonly TextBlock _body = TypeScale.Text(
        "Sending a report helps fix it. It says what went wrong and on which device: no names, accounts, game titles, " +
        "folders or keys. Press Y to see exactly what would be sent.", TypeScale.BodyToken);
    private readonly TextBlock _summary = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly TextBlock _full = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = false };
    private readonly ScrollViewer _scroller;
    private readonly HintsBar _hints = new();
    private bool _viewing;

    public event Action<CrashReportChoice>? Decided;

    public CrashReport? Report { get; private set; }

    public CrashReportView()
    {
        _title.TextWrapping = TextWrapping.WrapWholeWords;
        _body.TextWrapping = TextWrapping.WrapWholeWords;
        _body.MaxWidth = 980;
        _body.HorizontalAlignment = HorizontalAlignment.Left;
        _summary.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _summary.TextWrapping = TextWrapping.Wrap;
        _full.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        _full.FontSize = TypeScale.Scaled(15);
        _full.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);

        _scroller = new ScrollViewer
        {
            Content = new Border
            {
                Child = _full,
                Padding = new Thickness(24),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x10, 0x16, 0x1E)),
            },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 24, 0, 0),
        };
        EdgeFade.Attach(_scroller); // soft edges instead of hard cuts (#108)

        var header = new StackPanel { Spacing = 14 };
        header.Children.Add(_overline);
        header.Children.Add(_title);
        header.Children.Add(_body);
        header.Children.Add(_summary);

        var page = new Grid { Padding = new Thickness(80, 24, 80, 16) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(header);
        Grid.SetRow(_scroller, 1);
        page.Children.Add(_scroller);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(page);
        Grid.SetRow(_hints, 1);
        root.Children.Add(_hints);
        Content = root;

        TypeScale.Changed += () =>
        {
            TypeScale.Style(_overline, TypeScale.OverlineToken);
            TypeScale.Style(_title, TypeScale.TitleToken);
            TypeScale.Style(_body, TypeScale.BodyToken);
            TypeScale.Style(_summary, TypeScale.SecondaryToken);
            _full.FontSize = TypeScale.Scaled(15);
        };
    }

    public void SetReport(CrashReport report)
    {
        Report = report;
        _viewing = false;
        _title.Text = report.ClosedTheApp ? "Game Atlas closed unexpectedly last time" : "Game Atlas ran into a problem last time";
        _summary.Text = report.Summary;
        _full.Text = report.ToText();
        Render();
    }

    public void OnShown() => Render();

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.A: Decided?.Invoke(CrashReportChoice.Send); break;
            case GameAction.X: Decided?.Invoke(CrashReportChoice.AlwaysSend); break;
            case GameAction.B:
                if (_viewing) { _viewing = false; Render(); }
                else Decided?.Invoke(CrashReportChoice.DontSend);
                break;
            case GameAction.Y: _viewing = !_viewing; Render(); break;
            case GameAction.Up when _viewing: _scroller.ChangeView(null, Math.Max(0, _scroller.VerticalOffset - 160), null); break;
            case GameAction.Down when _viewing: _scroller.ChangeView(null, _scroller.VerticalOffset + 160, null); break;
            case GameAction.LT when _viewing: _scroller.ChangeView(null, Math.Max(0, _scroller.VerticalOffset - _scroller.ViewportHeight), null); break;
            case GameAction.RT when _viewing: _scroller.ChangeView(null, _scroller.VerticalOffset + _scroller.ViewportHeight, null); break;
        }
    }

    private void Render()
    {
        _scroller.Visibility = _viewing ? Visibility.Visible : Visibility.Collapsed;
        _body.Visibility = _viewing ? Visibility.Collapsed : Visibility.Visible;
        if (_viewing)
            _hints.SetHints(("A", "Send"), ("X", "Always send"), ("Y", "Hide report"), ("B", "Back"));
        else
            _hints.SetHints(("A", "Send"), ("X", "Always send"), ("Y", "View report"), ("B", "Don't send"));
    }
}
