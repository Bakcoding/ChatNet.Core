using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ChatNet.Core;

static class Program
{
    private sealed record ClientInfo(Guid Id, string Name);

    private static readonly ConcurrentDictionary<INetConnection, ClientInfo> _clients = new();
    private static readonly Regex _validName = new(@"^[\p{L}\p{Nd}_\-]{1,16}$", RegexOptions.Compiled); // 한글/영문/숫자/_- 1~16자

    public static async Task Main(string[] args)
    {
        Console.WriteLine("=== Chat Server ===");
        var ip = IPAddress.Any;
        int port = 5000;

        await using var server = new TcpServer();

        server.ClientConnected += c =>
        {
            var id = Guid.NewGuid();
            _clients[c] = new ClientInfo(id, "(unnamed)");

            Console.WriteLine($"[+] Connected: {c.RemoteEndPoint} -> Id={ShortId(id)}");
            //_ = server.SendToAsync(c, "[System] Use /enter [name] to join. (If you skip the name, the server will assign one automatically)");
            //_ = server.SendToAsync(c, "[System] Connected.");
        };

        server.ClientDisconnected += c =>
        {
            if (_clients.TryRemove(c, out var info))
            {
                if (!IsUnnamed(info.Name))
                {
                    Console.WriteLine($"[-] Disconnected: {FormatName(info)}");
                    _ = server.BroadcastAsync($"[System] {FormatName(info)} left.");
                }
                else
                {
                    Console.WriteLine($"[-] Disconnected (unnamed): Id={ShortId(info.Id)}");
                }
            }
        };


        server.ServerMessageReceived += async (c, msg) =>
        {
            // 아직 없는 연결 키는 방어
            if (!_clients.TryGetValue(c, out var info))
            {
                await server.SendToAsync(c, "[System] Internal error: your connection record is missing.");
                return;
            }

            if (msg.StartsWith("/enter", StringComparison.OrdinalIgnoreCase))
            {
                var parts = msg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                var requested = parts.Length > 1 ? parts[1].Trim() : null;

                var autoAssigned = string.IsNullOrWhiteSpace(requested);
                // 닉네임 규칙:
                // - 비었거나 유효하지 않으면 자동 부여: 익명_<고정ID짧은표기>
                // - 중복 허용 (검사 안 함)
                var name = NormalizeOrAuto(requested, info.Id);
                _clients[c] = info = info with { Name = name };

                Console.WriteLine($"[ENTER] Id={ShortId(info.Id)} -> Name='{name}'");
                if (autoAssigned)
                    await server.SendToAsync(c, "[System] No name provided. The server assigned a nickname automatically.");

                await server.SendToAsync(c, $"[System] You have joined! Nickname: {FormatName(info)}");
                await server.BroadcastExceptAsync(c, $"[System] {FormatName(info)} joined.");

                return;
            }

            if (msg.Equals("/who", StringComparison.OrdinalIgnoreCase))
            {
                var list = string.Join(", ",
                    _clients.Values
                            .Select(v => IsUnnamed(v.Name) ? $"(unnamed:{ShortId(v.Id)})" : FormatName(v))
                            .OrderBy(x => x));
                await server.SendToAsync(c, $"[System] Users: {list}");
                return;
            }

            // 일반 채팅: 입장 전이면 거부
            if (IsUnnamed(info.Name))
            {
                await server.SendToAsync(c, "[System] You need to join first with /enter [name].");
                return;
            }

            // 보낸 당사자/타인 포맷 분리
            Console.WriteLine($"[{FormatName(info)}] {msg}");
            await server.SendToAsync(c, $"[Me] {FormatName(info)}: {msg}");
            await server.BroadcastExceptAsync(c, $"{FormatName(info)}: {msg}");
        };

        await server.StartAsync(new IPEndPoint(ip, port));
        Console.WriteLine($"Listening on {ip}:{port}");
        Console.WriteLine("Type '/quit' to stop server. Type to broadcast as [Server].");

        while (true)
        {
            var line = Console.ReadLine();
            if (line is null) continue;
            if (line.Equals("/quit", StringComparison.OrdinalIgnoreCase)) 
            {
                await server.BroadcastAsync("[System] Server is shutting down. You will be disconnected shortly.");
                await Task.Delay(500);

                break; 
            }
            if (line.StartsWith("/kick", StringComparison.OrdinalIgnoreCase))
            {
                var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                {
                    Console.WriteLine("Usage: /kick <id>");
                    continue;
                }

                var idToKick = parts[1].Trim().ToLowerInvariant();
                var target = _clients.FirstOrDefault(p => ShortId(p.Value.Id) == idToKick);

                if (target.Key is not null)
                {
                    Console.WriteLine($"[KICK] {FormatName(target.Value)}");
                    _ = server.SendToAsync(target.Key, "[System] You have been kicked by the server.");
                    _ = target.Key.DisconnectAsync();
                }
                else
                {
                    Console.WriteLine($"No client with id={idToKick}");
                }
                continue;
            }
            await server.BroadcastAsync($"[Server] {line}");
        }

        await server.StopAsync();
        Console.WriteLine("Server stopped.");
    }

    private static bool IsUnnamed(string name) => name == "(unnamed)";

    private static string NormalizeOrAuto(string? requested, Guid id)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return "Anon"; // ShortId는 출력 단계에서만 붙임

        var cleaned = requested.Trim();
        if (!_validName.IsMatch(cleaned))
            cleaned = SanitizeName(cleaned);

        if (string.IsNullOrEmpty(cleaned))
            return "Anon";

        return cleaned;
    }


    private static string SanitizeName(string s)
    {
        // 허용 문자만 추출 + 1~16자로 제한
        var filtered = new string(s.Where(ch =>
            char.IsLetterOrDigit(ch) || ch == '_' || ch == '-').ToArray());

        if (filtered.Length == 0) return "";
        return filtered.Length <= 16 ? filtered : filtered[..16];
    }

    private static string ShortId(Guid id)
    {
        // Guid → 상위 2바이트만 4자리 hex로 표시(고정, 세션 중 안정적)
        // (충돌 가능성은 매우 낮고, 표시는 짧게)
        var bytes = id.ToByteArray();
        return $"{bytes[0]:x2}{bytes[1]:x2}";
    }

    private static string FormatName(ClientInfo info) => $"{info.Name}_{ShortId(info.Id)}";
}