using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace WidgetClassic
{
    public sealed class App : Application
    {
        private XboxGameBarWidget _widget;

        public static void Main(string[] args) => Start(_ => new App());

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

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            Window.Current.Content = new TextBlock { Text = "Open Game Bar to use this widget." };
            Window.Current.Activate();
        }
    }
}
