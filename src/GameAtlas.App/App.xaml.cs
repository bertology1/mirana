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
        CrashLog.StartExceptionLog();
        InitializeComponent();
        // Never vanish silently: log anything unexpected to crash.txt in the app's data folder.
        UnhandledException += (_, e) =>
        {
            CrashLog.Write("UI", e.Exception);
            CrashReporter.Flush();
            e.Handled = true; // keep running; the log says what went wrong
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            CrashLog.Write("Process", e.ExceptionObject as Exception);
            CrashReporter.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { CrashLog.Write("Task", e.Exception); e.SetObserved(); };
    }

    private static AppServices? _services;

    /// <summary>Created on first use (inside the logged startup path), not during type initialization.</summary>
    public static AppServices Services => _services ??= new();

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

        CrashReporter.StartSession(); // #36: notes whether the last session ended cleanly
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        main.Activated += (_, _) => dispatcher.TryEnqueue(() => _window?.BringToFront());

        try
        {
            // WinUI's control styles, added here rather than in App.xaml: Windows' own XAML also reads App.xaml when it
            // starts the Game Bar widget in this package (#170), and that type doesn't exist there.
            Resources.MergedDictionaries.Add(new Microsoft.UI.Xaml.Controls.XamlControlsResources());
        }
        catch (Exception ex) { CrashLog.Write("Control styles", ex); }
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            CrashLog.Write("Startup", ex);
            throw;
        }
    }
}
