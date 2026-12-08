using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace WidgetNet;

public static class Program
{
    [STAThread]
    public static void Main() => Application.Start(_ => new App());
}

public sealed partial class App : Application
{
    private XboxGameBarWidget? _widget;

    protected override void OnActivated(IActivatedEventArgs args)
    {
        if (args.Kind == ActivationKind.Protocol && args is XboxGameBarWidgetActivatedEventArgs w && w.IsLaunchActivation)
        {
            var frame = new Frame { Content = new TextBlock { Text = "Game Atlas widget spike", FontSize = 20 } };
            Window.Current.Content = frame;
            _widget = new XboxGameBarWidget(w, Window.Current.CoreWindow, frame);
            _widget.CompactModeEnabledChanged += (s, e) => { };
            Window.Current.Activate();
        }
    }
}
