using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ChatNet.Core
{
    public sealed class TcpClientEx : INetClient
    {
        private TcpClient? _client;
        private NetworkStream? _stream;
        private CancellationTokenSource? _cts;
        private Task? _recvLoop;

        public event Action<string>? MessageReceived;
        public event Action<Exception>? ReceiveFaulted;

        public async Task ConnectAsync(IPEndPoint endPoint, CancellationToken ct = default)
        {
            _client = new TcpClient();
            await _client.ConnectAsync(endPoint, ct);
            _client.NoDelay = true;
            _stream = _client.GetStream();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _recvLoop = Task.Run(() => ReceiveLoopAsync(_cts.Token));
        }

        private async Task ReceiveLoopAsync(CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var msg = await LengthPrefixedProtocol.ReadMessageAsync(_stream!, ct);
                    if (msg is null) break;
                    MessageReceived?.Invoke(msg);
                }
            }
            catch (Exception ex)
            {
                ReceiveFaulted?.Invoke(ex);
            }
        }

        public async Task SendAsync(string text, CancellationToken ct = default)
            => await LengthPrefixedProtocol.WriteMessageAsync(_stream, text, ct);

        public async Task DisconnectAsync()
        {
            try { _cts?.Cancel(); } catch { }
            try { _stream?.Close(); } catch { }
            try{ _client?.Close(); } catch { }
            await Task.CompletedTask;
        }

        public async ValueTask DisposeAsync() => await DisconnectAsync();
    }
}
