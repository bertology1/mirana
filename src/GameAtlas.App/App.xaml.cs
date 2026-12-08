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
        Resources.MergedDictionaries.Insert(0, new Microsoft.UI.Xaml.Controls.XamlControlsResources());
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
