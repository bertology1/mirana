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
    [STAThread]
    public static void Main() => Application.Start(_ => new App());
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
        UnhandledException += (_, e) => e.Handled = true;
    }

    protected override void OnActivated(IActivatedEventArgs args)
    {
        if (args.Kind != ActivationKind.Protocol || args is not XboxGameBarWidgetActivatedEventArgs w || !w.IsLaunchActivation)
            return;
        _dispatcher = Window.Current.Dispatcher;
        _page = new WidgetPage(this);
        var frame = new Frame { Content = _page };
        Window.Current.Content = frame;
        _widget = new XboxGameBarWidget(w, Window.Current.CoreWindow, frame);
        _widget.CompactModeEnabledChanged += (_, _) => RunOnUi(() => _page.Compact = _widget.CompactModeEnabled);
        _widget.VisibleChanged += (_, _) => _ = SendAsync(_widget.Visible ? WidgetProtocol.Shown : WidgetProtocol.Hidden);
        _page.Compact = _widget.CompactModeEnabled;
        try
        {
            _tracker = new XboxGameBarAppTargetTracker(_widget);
            _tracker.TargetChanged += (_, _) => _ = SendAsync(WidgetProtocol.Open);
        }
        catch (Exception) { _tracker = null; }
        Window.Current.Activate();
        _ = StartBrokerAsync();
    }

    /// <summary>Starts the broker (or asks the running one to connect again) and shows "Starting…" until it does.</summary>
    private async Task StartBrokerAsync()
    {
        _page?.ShowStarting();
        _launchedAt = DateTime.UtcNow;
        try { await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync(); }
        catch (Exception) { }
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (_broker is null && DateTime.UtcNow - _launchedAt >= TimeSpan.FromSeconds(9.5))
            RunOnUi(() => _page?.ShowCouldNotStart());
    }

    public void RetryStart() => _ = StartBrokerAsync();

    protected override void OnBackgroundActivated(BackgroundActivatedEventArgs args)
    {
        base.OnBackgroundActivated(args);
        if (args.TaskInstance.TriggerDetails is not AppServiceTriggerDetails details
            || details.Name != WidgetProtocol.ServiceName)
            return;
        _brokerDeferral?.Complete();
        _brokerDeferral = args.TaskInstance.GetDeferral();
        args.TaskInstance.Canceled += (_, _) => Disconnected();
        _broker = details.AppServiceConnection;
        _broker.RequestReceived += OnBrokerMessage;
        _broker.ServiceClosed += (_, _) => Disconnected();
        _ = SendAsync(WidgetProtocol.Open);
    }

    private void Disconnected()
    {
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
        }
        catch (Exception) { }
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
