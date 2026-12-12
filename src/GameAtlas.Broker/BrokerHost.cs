using GameAtlas.Core.FrameGen;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.Foundation.Collections;

namespace GameAtlas.Broker;

/// <summary>
/// The broker's link to the widget (#170): it connects to the widget's in-process App Service, answers each request
/// with the widget's view, and exits 30 s after the widget goes away, unless a game it changed for this session is
/// still running (its unsaved changes are put back when that game closes, #168).
/// </summary>
public sealed class BrokerHost(BrokerSession session, EventWaitHandle connectSignal)
{
    public static readonly TimeSpan IdleExit = TimeSpan.FromSeconds(30);

    private AppServiceConnection? _connection;
    private DateTime _lostAt = DateTime.UtcNow;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RunAsync()
    {
        session.Pushed += view => _ = PushAsync(view);
        await ConnectAsync();
        while (true)
        {
            // Wake on a reconnect request, or every 2 s to check the game and the idle timer.
            var signalled = await Task.Run(() => connectSignal.WaitOne(TimeSpan.FromSeconds(2)));
            if (signalled)
            {
                // The widget started the broker again: it has no connection, even if this side still thinks it has
                // (Try again in the widget, or a widget that never received the first one). Connect afresh.
                if (_connection is { } old)
                {
                    Log.Write("Widget asked again: reconnecting");
                    _connection = null;
                    try { old.Dispose(); } catch (Exception) { }
                }
                await ConnectAsync();
            }
            await session.TickAsync();
            if (_connection is null && DateTime.UtcNow - _lostAt > IdleExit && !session.KeepAlive)
            {
                await session.EndAsync();
                return;
            }
        }
    }

    private async Task ConnectAsync()
    {
        try
        {
            var connection = new AppServiceConnection
            {
                AppServiceName = WidgetProtocol.ServiceName,
                PackageFamilyName = Package.Current.Id.FamilyName,
            };
            connection.RequestReceived += OnRequest;
            connection.ServiceClosed += (_, e) =>
            {
                Log.Write($"Widget connection closed ({e.Status})");
                _connection = null;
                _lostAt = DateTime.UtcNow;
            };
            var status = await connection.OpenAsync();
            Log.Write($"Connect to the widget: {status}");
            if (status == AppServiceConnectionStatus.Success) _connection = connection;
            else { connection.Dispose(); _lostAt = DateTime.UtcNow; }
        }
        catch (Exception ex) { Log.Write($"Connect failed: {ex.Message}"); _lostAt = DateTime.UtcNow; }
    }

    private async void OnRequest(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            var m = args.Request.Message;
            var op = m.TryGetValue(WidgetProtocol.OpKey, out var o) ? o as string : null;
            var row = m.TryGetValue(WidgetProtocol.RowKey, out var r) ? r as string : null;
            var dir = m.TryGetValue(WidgetProtocol.DirKey, out var d) && d is int i ? i : 0;
            var hwnd = m.TryGetValue(WidgetProtocol.HwndKey, out var h) && h is long l ? l : 0;
            var target = m.TryGetValue(WidgetProtocol.TargetKey, out var t) ? t as string : null;
            var action = m.TryGetValue(WidgetProtocol.ActionKey, out var a) ? a as string : null;
            WidgetView view;
            await _gate.WaitAsync();
            try { view = await session.HandleAsync(op ?? "", row, dir, hwnd, target, action); }
            finally { _gate.Release(); }
            await args.Request.SendResponseAsync(new ValueSet { [WidgetProtocol.ViewKey] = WidgetProtocol.Serialize(view) });
        }
        catch (Exception ex) { Log.Write($"Request failed: {ex}"); }
        finally { deferral.Complete(); }
    }

    /// <summary>A view the widget didn't ask for: a write finished, or a save failed.</summary>
    private async Task PushAsync(WidgetView view)
    {
        if (_connection is not { } c) return;
        try { await c.SendMessageAsync(new ValueSet { [WidgetProtocol.OpKey] = WidgetProtocol.Update, [WidgetProtocol.ViewKey] = WidgetProtocol.Serialize(view) }); }
        catch (Exception ex) { Log.Write($"Push failed: {ex.Message}"); }
    }
}
