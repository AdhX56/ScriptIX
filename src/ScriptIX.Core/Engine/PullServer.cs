using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ScriptIX;

/// <summary>
/// A small web server for a few minutes, for servers that can reach this PC but that this PC cannot ssh into.
/// It serves only the files it was given, under a random token in the path, and stops after the time limit.
/// Plain http: use it on a network you trust.
/// </summary>
public static class PullServer
{
    public static string NewToken() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    /// <summary>The IPv4 addresses of this PC, for telling the server where to download from.</summary>
    public static List<string> LocalAddresses() =>
        Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
           .Select(a => a.ToString()).Distinct().ToList();

    /// <summary>Serves until the limit or the token is cancelled. log gets one line per request.</summary>
    public static async Task Serve(IPAddress bind, int port, string token, IReadOnlyDictionary<string, byte[]> files,
                                   TimeSpan limit, Action<string> log, CancellationToken ct)
    {
        var listener = new TcpListener(bind, port);
        listener.Start();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(limit);
        using var reg = stop.Token.Register(() => { try { listener.Stop(); } catch (ObjectDisposedException) { } });
        try
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await listener.AcceptTcpClientAsync(stop.Token); }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { break; }
                _ = Task.Run(() => Handle(c, token, files, log, stop.Token));
            }
        }
        finally { try { listener.Stop(); } catch (ObjectDisposedException) { } }
    }

    static async Task Handle(TcpClient c, string token, IReadOnlyDictionary<string, byte[]> files, Action<string> log, CancellationToken ct)
    {
        using var client = c;
        var who = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var stream = client.GetStream();
            var head = new StringBuilder();
            var buf = new byte[1024];
            while (head.Length < 8192 && !head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal) && !head.ToString().Contains("\n\n", StringComparison.Ordinal))
            {
                var n = await stream.ReadAsync(buf.AsMemory(0, buf.Length), timeout.Token);
                if (n == 0) break;
                head.Append(Encoding.ASCII.GetString(buf, 0, n));
            }
            var first = head.ToString().Split('\n')[0].Trim().Split(' ');
            byte[]? body = null;
            if (first.Length >= 2 && first[0] == "GET")
            {
                var parts = first[1].Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[0] == token && files.TryGetValue(parts[1], out var data)) body = data;
            }
            if (body == null)
            {
                var nf = Encoding.ASCII.GetBytes("HTTP/1.0 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(nf, timeout.Token);
                log($"{who}  refused: {(first.Length >= 2 ? first[1] : "?")}");
                return;
            }
            var hdr = Encoding.ASCII.GetBytes($"HTTP/1.0 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(hdr, timeout.Token);
            await stream.WriteAsync(body, timeout.Token);
            await stream.FlushAsync(timeout.Token);
            log($"{who}  downloaded {first[1].Split('/').Last()} ({body.Length} bytes)");
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
        {
            log($"{who}  connection lost");
        }
    }
}
