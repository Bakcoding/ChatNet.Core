using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ChatNet.Core
{
    public sealed class TcpServer : INetServer
    {
        private readonly ConcurrentDictionary<Guid, TcpConnection> _clients = new();
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private Task? _acceptLoop;

        public event Action<INetConnection>? ClientConnected;
        public event Action<INetConnection>? ClientDisconnected;

        public async Task StartAsync(IPEndPoint endPoint, CancellationToken ct = default)
        {
            if (_listener is not null) return;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _listener = new TcpListener(endPoint);
            _listener.Start();

            _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
            await Task.CompletedTask;
        }

        public async Task StopAsync()
        {
            _cts?.Cancel();
            try { _listener?.Stop(); } catch { }
            if (_acceptLoop is not null) await Task.WhenAny(_acceptLoop, Task.Delay(500));
            foreach (var kv in _clients) await kv.Value.DisconnectAsync();
            _clients.Clear();
            _listener = null;
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient? client = null;
                try
                {
                    client = await _listener!.AcceptTcpClientAsync(ct);
                    var conn = new TcpConnection(client);
                    var id = Guid.NewGuid();
                    _clients[id] = conn;
                    ClientConnected?.Invoke(conn);

                    _ = Task.Run(() => ClientReceiveLoopAsync(id, conn, ct), ct);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception)
                {
                    try { client?.Close(); } catch { }
                }
            }
        }

        private async Task ClientReceiveLoopAsync(Guid id, TcpConnection conn, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var msg = await LengthPrefixedProtocol.ReadMessageAsync(conn.Stream, ct);
                    if (msg is null) break;

                    ServerMessageReceived?.Invoke(conn, msg);
                }
            }
            catch { }
            finally
            {
                _clients.TryRemove(id, out _);
                ClientDisconnected?.Invoke(conn);
                await conn.DisconnectAsync();
            }
        }

        public event Action<INetConnection, string>? ServerMessageReceived;
        public async Task BroadcastAsync(string text, CancellationToken ct = default)
        {
            var ms = new MemoryStream();
            await LengthPrefixedProtocol.WriteMessageAsync(ms, text, ct);
            var packet = ms.ToArray();
            var tasks = _clients.Values.Select(c => c.SendAsync(packet, ct)).ToArray();
            try { await Task.WhenAll(tasks); } catch { }
        }

        public async Task SendToAsync(INetConnection target, string text, CancellationToken ct = default)
        {
            var ms = new MemoryStream();
            await LengthPrefixedProtocol.WriteMessageAsync(ms, text, ct);
            var packet = ms.ToArray();

            if (target is TcpConnection tcp)
                await tcp.SendAsync(packet, ct);
            else
                await target.SendAsync(packet, ct);
        }

        public async Task BroadcastExceptAsync(INetConnection except, string text, CancellationToken ct = default)
        {
            var ms = new MemoryStream();
            await LengthPrefixedProtocol.WriteMessageAsync(ms, text, ct);
            var packet = ms.ToArray();

            var tasks = _clients.Values
                .Where(c => !ReferenceEquals(c, except))
                .Select(c => c.SendAsync(packet, ct))
                .ToArray();

            try { await Task.WhenAll(tasks); } catch { }
        }

        public async ValueTask DisposeAsync() => await StopAsync();
    }
}
