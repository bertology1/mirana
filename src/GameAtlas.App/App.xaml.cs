using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using GameAtlas.App.Services;

namespace GameAtlas.App;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    public static AppServices Services { get; } = new();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Single instance: a second launch (e.g. from the Xbox shell) brings the first window forward.
        var main = AppInstance.FindOrRegisterForKey("main");
        if (!main.IsCurrent)
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            await Task.Run(() => main.RedirectActivationToAsync(activation).AsTask());
            Exit();
            return;
        }

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        main.Activated += (_, _) => dispatcher.TryEnqueue(() => _window?.BringToFront());

        _window = new MainWindow();
        _window.Activate();
    }
}
