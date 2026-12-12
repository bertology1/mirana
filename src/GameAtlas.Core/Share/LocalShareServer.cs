using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace GameAtlas.Core.Share;

/// <summary>
/// "Send to my phone" (#81): serves one image on the local network at an unguessable address, for as long as the
/// share sheet is open. The phone scans a QR code of the link. Nothing goes through the internet; any other request
/// gets 404. Stopped (and the port closed) when the sheet closes.
/// </summary>
public sealed class LocalShareServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly byte[] _image;
    private readonly string _path;
    private readonly CancellationTokenSource _stop = new();

    public Uri Link { get; }

    private LocalShareServer(byte[] image, IPAddress address, string? token = null)
    {
        _image = image;
        _path = "/" + (token ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()) + ".png";
        _listener = new TcpListener(IPAddress.Any, 0);
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Link = new Uri($"http://{address}:{port}{_path}");
        _ = AcceptLoopAsync();
    }

    /// <summary>Starts on the address the phone can reach (the Wi-Fi or Ethernet one); null when offline.</summary>
    public static LocalShareServer? Start(byte[] png, IPAddress? address = null)
    {
        address ??= LanAddress();
        return address is null ? null : new LocalShareServer(png, address);
    }

    /// <summary>This PC's IPv4 address on its active network: an interface that's up, has a gateway, isn't loopback.</summary>
    public static IPAddress? LanAddress() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => n.GetIPProperties())
            .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception) { return; }
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = client.SendTimeout = 10000;
                var stream = client.GetStream();
                var buffer = new byte[2048];
                var read = await stream.ReadAsync(buffer, _stop.Token);
                var line = Encoding.ASCII.GetString(buffer, 0, read).Split("\r\n")[0];
                var parts = line.Split(' ');
                var ok = parts.Length >= 2 && parts[0] is "GET" or "HEAD" && parts[1] == _path;
                var body = ok && parts[0] == "GET" ? _image : [];
                var head = ok
                    ? $"HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: {_image.Length}\r\nContent-Disposition: inline; filename=\"game-atlas.png\"\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
                if (body.Length > 0) await stream.WriteAsync(body, _stop.Token);
            }
            catch (Exception) { }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listener.Stop(); } catch (SocketException) { }
        _stop.Dispose();
    }

    /// <summary>For tests: a server on loopback.</summary>
    public static LocalShareServer StartOnLoopback(byte[] png) => new(png, IPAddress.Loopback);
}
