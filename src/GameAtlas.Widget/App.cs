using GameAtlas.Core.FrameGen;
using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.AppService;
using Windows.ApplicationModel.Background;
using Windows.ApplicationModel.Core;
using Windows.Foundation.Collections;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameAtlas.Widget;

public static class Program
{
    // A UWP app starts on a multi-threaded apartment: Windows.UI.Xaml makes its own UI thread for the window. With
    // [STAThread], Application.Start fails (0x8001010E) and Game Bar says the widget is "not playing nice".
    [MTAThread]
    public static void Main()
    {
        WidgetLog.Write($"Started, process {Environment.ProcessId}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WidgetLog.Write($"Process: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => { WidgetLog.Write($"Task: {e.Exception}"); e.SetObserved(); };
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(_ => new App());
        }
        catch (Exception ex) { WidgetLog.Write($"Stopped by {ex}"); throw; }
    }
}

/// <summary>
/// widget.log, next to Game Atlas's crash.txt and the broker's broker.log (one package, one LocalState), so a widget
/// that Game Bar reports as "not playing nice" says why. Kept under 256 KB.
/// </summary>
internal static class WidgetLog
{
    private static readonly Lock Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                var file = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "widget.log");
                if (File.Exists(file) && new FileInfo(file).Length > 256 * 1024) File.Delete(file);
                File.AppendAllText(file, $"[{DateTimeOffset.Now:u}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception) { }
    }
}

/// <summary>
/// The widget's app (#163). Game Bar starts it with an ms-gamebarwidget activation; it then starts the Atlas Broker,
/// which connects back to this app's in-process App Service (<see cref="OnBackgroundActivated"/>).
/// </summary>
public sealed partial class App : Application
{
    private XboxGameBarWidget? _widget;
    private XboxGameBarAppTargetTracker? _tracker;
    private WidgetPage? _page;
    private AppServiceConnection? _broker;
    private BackgroundTaskDeferral? _brokerDeferral;
    private DateTime _launchedAt;
    private CoreDispatcher? _dispatcher;

    public App()
    {
        RequestedTheme = ApplicationTheme.Dark;
        UnhandledException += (_, e) => { WidgetLog.Write($"UI: {e.Exception}"); e.Handled = true; };
    }

    protected override void OnActivated(IActivatedEventArgs args)
    {
        var uri = (args as IProtocolActivatedEventArgs)?.Uri;
        WidgetLog.Write($"Activated: {args.Kind}, {uri?.Scheme ?? "no uri"}");
        try
        {
            if (args.Kind == ActivationKind.Protocol && uri?.Scheme == "ms-gamebarwidget" && WidgetArgs(args) is { } w)
            {
                WidgetLog.Write($"Game Bar activation, first: {w.IsLaunchActivation}, widget {(_widget is null ? "not made yet" : "made")}");
                // #301: the first Game Bar activation in this process makes the widget, whether or not Game Bar marks
                // it as the launch: the process may already be running (the broker's App Service, an earlier
                // standalone window), and returning then left Game Bar's panel blank.
                if (_widget is null) StartInGameBar(w);
                else Window.Current.Activate();
                return;
            }
        }
        catch (Exception ex) { WidgetLog.Write($"Game Bar activation failed: {ex}"); }
        // Not Game Bar (or its activation couldn't be read): show the widget in its own window, so it never sits
        // there with nothing on screen, and the log says why.
        if (_page is null) StartStandalone();
    }

    /// <summary>Opened from its tile or by the build's checks: the same widget, in its own window, without Game Bar.</summary>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        WidgetLog.Write("Launched outside Game Bar");
        if (_page is null) StartStandalone();
        else Window.Current.Activate();
    }

    /// <summary>
    /// The SDK's activation args. C#/WinRT may hand them over wrapped as the system's protocol args, where a plain cast
    /// fails, so this also asks the object itself for the SDK's interface.
    /// </summary>
    private static XboxGameBarWidgetActivatedEventArgs? WidgetArgs(IActivatedEventArgs args)
    {
        if (args is XboxGameBarWidgetActivatedEventArgs direct) return direct;
        WidgetLog.Write($"Activation args are {args.GetType().FullName}; reading them as Game Bar's");
        try
        {
            if (args is WinRT.IWinRTObject o) return XboxGameBarWidgetActivatedEventArgs.FromAbi(o.NativeObject.ThisPtr);
        }
        catch (Exception ex) { WidgetLog.Write($"Not Game Bar's args: {ex.GetType().Name}: {ex.Message}"); }
        return null;
    }

    private Frame CreatePage()
    {
        _dispatcher = Window.Current.Dispatcher;
        // #301: one page per window; a Game Bar window after a standalone one gets its own page.
        _page = new WidgetPage(this);
        var frame = new Frame { Content = _page };
        Window.Current.Content = frame;
        return frame;
    }

    private void StartInGameBar(XboxGameBarWidgetActivatedEventArgs w)
    {
        var frame = CreatePage();
        var page = _page!;
        try
        {
            var widget = new XboxGameBarWidget(w, Window.Current.CoreWindow, frame);
            _widget = widget;
            widget.CompactModeEnabledChanged += (_, _) => RunOnUi(() => { page.Compact = widget.CompactModeEnabled; _ = FitWidthAsync(widget, "compact mode changed"); });
            widget.WindowBoundsChanged += (_, _) => WidgetLog.Write($"Window bounds: {widget.WindowBounds.Width:0}×{widget.WindowBounds.Height:0}");
            _ = FitWidthAsync(widget, "opened");
            widget.VisibleChanged += (_, _) => _ = SendAsync(widget.Visible ? WidgetProtocol.Shown : WidgetProtocol.Hidden);
            page.Compact = widget.CompactModeEnabled;
            // #215: the controller is read only while Game Bar is open over the game (never while pinned during play).
            void InFront() => RunOnUi(() => page.GameBarOpen = widget.Visible && widget.GameBarDisplayMode == XboxGameBarDisplayMode.Foreground);
            widget.VisibleChanged += (_, _) => InFront();
            widget.GameBarDisplayModeChanged += (_, _) => InFront();
            InFront();
            try
            {
                _tracker = new XboxGameBarAppTargetTracker(widget);
                _tracker.TargetChanged += (_, _) => _ = SendAsync(WidgetProtocol.Open);
            }
            catch (Exception ex) { _tracker = null; WidgetLog.Write($"No game tracking: {ex.GetType().Name}: {ex.Message}"); }
        }
        catch (Exception ex) { WidgetLog.Write($"Game Bar widget failed: {ex}"); }
        Window.Current.Activate();
        WidgetLog.Write("Window shown in Game Bar");
        _ = StartBrokerAsync();
    }

    /// <summary>
    /// #257: as wide as Game Bar's own widgets. Game Bar keeps the size the widget first had, so the manifest's width
    /// doesn't reach a widget that is already installed: ask for it here, and keep it from being made narrower.
    /// </summary>
    private static async Task FitWidthAsync(XboxGameBarWidget widget, string why)
    {
        try
        {
            var bounds = widget.WindowBounds;
            WidgetLog.Write($"Width check ({why}): {bounds.Width:0}×{bounds.Height:0}, compact {widget.CompactModeEnabled}");
            widget.MinWindowSize = new Windows.Foundation.Size(WidgetSizes.Width, WidgetSizes.MinHeight);
            if (!WidgetSizes.TooNarrow(bounds.Width)) return;
            var size = new Windows.Foundation.Size(WidgetSizes.Width, Math.Max(bounds.Height, WidgetSizes.MinHeight));
            var result = await widget.TryResizeWindowAsync(size);
            WidgetLog.Write($"Asked Game Bar for {WidgetSizes.Width:0} wide: {result}; now {widget.WindowBounds.Width:0}×{widget.WindowBounds.Height:0}");
        }
        catch (Exception ex) { WidgetLog.Write($"Width check failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private void StartStandalone()
    {
        CreatePage();
        Window.Current.Activate();
        WidgetLog.Write("Window shown on its own");
        _ = StartBrokerAsync();
    }

    /// <summary>Starts the broker (or asks the running one to connect again) and shows "Starting…" until it does.</summary>
    private async Task StartBrokerAsync()
    {
        // #301: the broker may already be connected (it started this process): ask it for the view at once.
        if (_broker is not null)
        {
            WidgetLog.Write("Broker already connected");
            await SendAsync(WidgetProtocol.Open);
            return;
        }
        _page?.ShowStarting();
        _launchedAt = DateTime.UtcNow;
        try
        {
            await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();
            WidgetLog.Write("Broker started");
        }
        catch (Exception ex) { WidgetLog.Write($"Broker didn't start: {ex.GetType().Name}: {ex.Message}"); }
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (_broker is null && DateTime.UtcNow - _launchedAt >= TimeSpan.FromSeconds(9.5))
        {
            WidgetLog.Write("Broker didn't connect within 10 s");
            RunOnUi(() => _page?.ShowCouldNotStart());
        }
    }

    public void RetryStart() => _ = StartBrokerAsync();

    protected override void OnBackgroundActivated(BackgroundActivatedEventArgs args)
    {
        base.OnBackgroundActivated(args);
        var trigger = args.TaskInstance.TriggerDetails;
        WidgetLog.Write($"Background activation: {trigger?.GetType().FullName ?? "no details"}");
        if (trigger is not AppServiceTriggerDetails details)
        {
            // C#/WinRT may hand the details over as a plain object; ask the object itself for the App Service details.
            try { details = trigger is WinRT.IWinRTObject o ? AppServiceTriggerDetails.FromAbi(o.NativeObject.ThisPtr) : null!; }
            catch (Exception ex) { WidgetLog.Write($"Not App Service details: {ex.GetType().Name}: {ex.Message}"); return; }
            if (details is null) return;
        }
        WidgetLog.Write($"App Service: {details.Name}, from {details.CallerPackageFamilyName}");
        if (details.Name != WidgetProtocol.ServiceName) return;
        _brokerDeferral?.Complete();
        _brokerDeferral = args.TaskInstance.GetDeferral();
        args.TaskInstance.Canceled += (_, _) => Disconnected();
        _broker = details.AppServiceConnection;
        _broker.RequestReceived += OnBrokerMessage;
        _broker.ServiceClosed += (_, _) => Disconnected();
        WidgetLog.Write("Broker connected");
        _ = SendAsync(WidgetProtocol.Open);
    }

    private void Disconnected()
    {
        if (_broker is not null) WidgetLog.Write("Broker disconnected");
        _broker = null;
        _brokerDeferral?.Complete();
        _brokerDeferral = null;
        if (_widget is { Visible: true }) _ = StartBrokerAsync();
    }

    /// <summary>A view the broker sent on its own: a write finished, a save failed, the game closed.</summary>
    private async void OnBrokerMessage(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            if (args.Request.Message.TryGetValue(WidgetProtocol.ViewKey, out var v) && v is string json
                && WidgetProtocol.Deserialize(json) is { } view)
                RunOnUi(() => _page?.Show(view));
            await args.Request.SendResponseAsync(new ValueSet());
        }
        catch (Exception) { }
        finally { deferral.Complete(); }
    }

    /// <summary>Sends one operation to the broker and draws the view it answers with.</summary>
    public async Task SendAsync(string op, string? row = null, int dir = 0, string? action = null)
    {
        if (_broker is not { } broker) return;
        var message = new ValueSet { [WidgetProtocol.OpKey] = op };
        if (row is not null) message[WidgetProtocol.RowKey] = row;
        if (dir != 0) message[WidgetProtocol.DirKey] = dir;
        if (action is not null) message[WidgetProtocol.ActionKey] = action;
        if (op == WidgetProtocol.Open && TargetOf() is { } target)
        {
            message[WidgetProtocol.HwndKey] = target.Hwnd;
            if (target.Name is not null) message[WidgetProtocol.TargetKey] = target.Name;
        }
        try
        {
            var response = await broker.SendMessageAsync(message);
            if (response.Status == AppServiceResponseStatus.Success
                && response.Message.TryGetValue(WidgetProtocol.ViewKey, out var v) && v is string json
                && WidgetProtocol.Deserialize(json) is { } view)
                RunOnUi(() => _page?.Show(view));
            else WidgetLog.Write($"{op}: broker answered {response.Status}");
        }
        catch (Exception ex) { WidgetLog.Write($"{op} failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private (long Hwnd, string? Name)? TargetOf()
    {
        try
        {
            if (_tracker?.GetTarget() is not { } t) return null;
            return ((long)t.Hwnd, t.DisplayName);
        }
        catch (Exception) { return null; }
    }

    private void RunOnUi(Action action)
    {
        var dispatcher = _dispatcher ?? CoreApplication.MainView?.CoreWindow?.Dispatcher;
        if (dispatcher is null || dispatcher.HasThreadAccess) { action(); return; }
        _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => action());
    }
}
