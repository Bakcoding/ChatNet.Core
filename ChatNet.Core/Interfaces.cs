using System;
using System.Net;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace ChatNet.Core
{
    public interface INetConnection : IAsyncDisposable
    {
        EndPoint RemoteEndPoint { get; }
        Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default);
        Task DisconnectAsync();
    }

    public interface INetServer : IAsyncDisposable
    {
        Task StartAsync(IPEndPoint endPoint, CancellationToken ct = default);
        Task StopAsync();
        event Action<INetConnection>? ClientConnected;
        event Action<INetConnection>? ClientDisconnected;
    }

    public interface INetClient : IAsyncDisposable
    {
        Task ConnectAsync(IPEndPoint endPoint, CancellationToken ct = default);
        Task DisconnectAsync();
        Task SendAsync(string text, CancellationToken ct = default);
        event Action<string>? MessageReceived;
        event Action<Exception>? ReceiveFaulted;
    }
}
