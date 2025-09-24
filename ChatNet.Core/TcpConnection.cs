using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ChatNet.Core
{
    public sealed class TcpConnection : INetConnection
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly EndPoint _remoteEndPoint;
        private volatile bool _closed;

        public TcpConnection(TcpClient client)
        {
            _client = client;
            _client.NoDelay = true;
            _stream = _client.GetStream();
            _remoteEndPoint = _client.Client.RemoteEndPoint!;
        }

        public EndPoint RemoteEndPoint => _remoteEndPoint;

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
            => await _stream.WriteAsync(data, ct);

        public NetworkStream Stream => _stream;

        public async Task DisconnectAsync()
        {
            if (_closed) return;
            _closed = true;
            try { _stream.Close(); } catch { }
            try { _client.Close(); } catch { }
            await Task.CompletedTask;
        }

        public async ValueTask DisposeAsync() => await DisconnectAsync();
    }
}
