using System;
using System.Net;
using System.Threading.Tasks;
using ChatNet.Core;

static class Program
{
    // ==== env ====
    private static readonly string Host = "127.0.0.1";
    private static readonly int Port = 5000;

    // === state ===
    private static TcpClientEx? _client;
    private static bool _connected;

    public static async Task Main(string[] args)
    {
        Console.Title = "ChatClient";
        Console.WriteLine("=== Chat Client ===");
        ShowCommand();

        await MainLoop();
    }

    private static void ShowCommand()
    {
        Console.WriteLine("Commands");
        Console.WriteLine("  /enter [name?] : Connect and enter the room (omit name to let server auto-assign)");
        Console.WriteLine("  /who           : Show user list");
        Console.WriteLine("  /leave         : Leave the room (disconnect)");
        Console.WriteLine("  /quit          : Quit program");
        Console.WriteLine();
    }

    private static async Task MainLoop()
    {
        while (true)
        {
            string? line = Console.ReadLine();
            if (line is null) continue;

            ErasePreviousInputLine();

            if (line.Equals("/quit", StringComparison.OrdinalIgnoreCase))
                break;

            if (line.StartsWith("/enter", StringComparison.OrdinalIgnoreCase))
            {
                if (_connected)
                {
                    WriteColored("[System] Already connected. Use /leave first.", ConsoleColor.Yellow);
                    continue;
                }

                try
                {
                    _client = new TcpClientEx();
                    HookClientEvents(_client);

                    await _client.ConnectAsync(new IPEndPoint(IPAddress.Parse(Host), Port));
                    _connected = true;

                    await _client.SendAsync(line);

                    WriteColored($"[System] Connected to {Host}:{Port}", ConsoleColor.Yellow);
                }
                catch (Exception ex)
                {
                    _connected = false;
                    _client = null;
                    WriteColored($"[System] Connect failed: {ex.Message}", ConsoleColor.Yellow);
                }
                continue;
            }

            if (line.Equals("/leave", StringComparison.OrdinalIgnoreCase))
            {
                await DisconnectAsync();
                WriteColored("[System] Disconnected.", ConsoleColor.Yellow);
                continue;
            }

            if (line.Equals("/who", StringComparison.OrdinalIgnoreCase))
            {
                if (!_connected || _client is null)
                {
                    WriteColored("[System] Not connected. Use /enter first.", ConsoleColor.Yellow);
                    continue;
                }

                try { await _client.SendAsync(line); }
                catch (Exception ex) { WriteColored($"[Send Error] {ex.Message}", ConsoleColor.Yellow); }
                continue;
            }

            if (!_connected || _client is null)
            {
                WriteColored("[System] Not connected to any room. Use /enter [name?].", ConsoleColor.Yellow);
                continue;
            }

            try
            {
                await _client.SendAsync(line);
            }
            catch (Exception ex)
            {
                WriteColored($"[Send Error] {ex.Message}", ConsoleColor.Yellow);
            }
        }
        await DisconnectAsync();
        WriteColored("Bye.", ConsoleColor.Yellow);
    }

    private static void HookClientEvents(TcpClientEx client)
    {
        client.MessageReceived += msg =>
        {
            if (msg.StartsWith("[System]"))
                WriteColored(msg, ConsoleColor.Yellow);
            else if (msg.StartsWith("[Me]"))
                WriteColored(msg, ConsoleColor.Green);
            else
                WriteColored(msg, ConsoleColor.Cyan);
        };
        client.ReceiveFaulted += ex =>
        {
            WriteColored($"[Error] Receive loop faulted: {ex.Message}", ConsoleColor.Yellow);
        };
    }

    private static async Task DisconnectAsync()
    {
        if (_client is not null)
        {
            try { await _client.DisconnectAsync(); } catch { }
            try { await _client.DisposeAsync(); } catch { }
            _client = null;
        }
        _connected = false;
    }

    private static void WriteColored(string text, ConsoleColor color)
    {
        var prev = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = prev;
    }

    private static void ErasePreviousInputLine()
    {
        int lineIndex = Console.CursorTop - 1;
        if (lineIndex >= 0)
        {
            try
            {
                Console.SetCursorPosition(0, lineIndex);
                Console.Write(new string(' ', Console.WindowWidth));
                Console.SetCursorPosition(0, lineIndex);
            }
            catch { }
        }
    }
}

