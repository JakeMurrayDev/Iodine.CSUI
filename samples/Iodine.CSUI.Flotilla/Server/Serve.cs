using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Iodine.CSUI.Flotilla;

/// <summary>The server as a process of its own. It listens on this machine only, for one client, and ends with it.</summary>
static class Serve
{
    /// <summary>What it writes first, followed by the port it listens on.</summary>
    public const string Ready = "listening on ";

    /// <summary>The header with the word that the app gave the server when it started it.</summary>
    public const string Word = "X-Flotilla-Word";

    static readonly TimeSpan s_patience = TimeSpan.FromSeconds(5);

    public static async Task<int> Run(int seed, WorldSize size)
    {
        if (await Console.In.ReadLineAsync() is not { Length: > 0 } word)
        {
            await Console.Error.WriteLineAsync("the app starts this, and says a word to it first");
            return 1;
        }

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);
        Console.WriteLine(Ready + ((IPEndPoint)listener.LocalEndpoint).Port);
        // the app holds the other end of this input, so it ends when the app does, however that happens
        _ = Task.Run(static () =>
        {
            while (Console.In.Read() >= 0)
            {
            }

            Environment.Exit(0);
        });
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync();
            client.NoDelay = true;
            if (await Shake(client.GetStream(), word) is { } socket)
            {
                listener.Stop();
                using (socket)
                {
                    await Talk(socket, new World(seed, size), seed);
                }

                return 0;
            }
        }
    }

    /// <summary>Answers the request a WebSocket starts with, or nothing to one that isn't the app's.</summary>
    internal static async Task<WebSocket?> Shake(Stream stream, string word)
    {
        var said = new StringBuilder();
        var one = new byte[1];
        using var late = new CancellationTokenSource(s_patience);
        try
        {
            while (said.Length < 8192 && !said.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(one, late.Token) > 0)
            {
                said.Append((char)one[0]);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException)
        {
            return null;
        }

        string[] lines = said.ToString().Split("\r\n");
        string? Header(string name) => lines.FirstOrDefault(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();
        // a browser says which page is asking, and no page has any business here
        if (Header("Sec-WebSocket-Key") is not { } key || Header("Origin") is not null || Header(Word) is not { } told
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(told), Encoding.UTF8.GetBytes(word)))
        {
            return null;
        }

        string answer = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + answer + "\r\n\r\n"));
        return WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
    }

    static async Task Talk(WebSocket socket, World world, int seed)
    {
        var saying = Channel.CreateUnbounded<Event>(new UnboundedChannelOptions { SingleReader = true });
        var harbor = new Harbor(world, e => saying.Writer.TryWrite(e), seed);
        harbor.Welcome();
        var sending = Send(socket, saying.Reader);
        using var over = new CancellationTokenSource();
        var clock = new Thread(() => Keep(harbor, over.Token)) { IsBackground = true, Name = "events" };
        clock.Start();
        try
        {
            using var got = new MemoryStream();
            var buffer = new byte[4096];
            while (true)
            {
                got.SetLength(0);
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(buffer.AsMemory(), CancellationToken.None);
                    got.Write(buffer, 0, part.Count);
                }
                while (!part.EndOfMessage);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                got.Position = 0;
                using var reader = new BinaryReader(got, Encoding.UTF8, leaveOpen: true);
                var request = Codec.ReadRequest(reader);
                if (request.Kind == RequestKind.Media)
                {
                    _ = Task.Run(() => harbor.Take(request));
                }
                else
                {
                    harbor.Take(request);
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or IOException)
        {
            // the app has gone
        }

        await over.CancelAsync();
        saying.Writer.TryComplete();
        await sending;
    }

    /// <summary>Lets time pass a millisecond or so at a time, so that events come evenly rather than in heaps.</summary>
    static void Keep(Harbor harbor, CancellationToken over)
    {
        long last = Stopwatch.GetTimestamp();
        while (!over.IsCancellationRequested)
        {
            Thread.Sleep(harbor.Rate > 0 ? 1 : 20);
            long now = Stopwatch.GetTimestamp();
            harbor.Pass(Stopwatch.GetElapsedTime(last, now));
            last = now;
        }
    }

    static async Task Send(WebSocket socket, ChannelReader<Event> events)
    {
        var parcel = new Parcel();
        try
        {
            await foreach (var happened in events.ReadAllAsync())
            {
                parcel.Clear();
                Codec.Write(parcel.To, happened, Stopwatch.GetTimestamp());
                await socket.SendAsync(parcel.Written, WebSocketMessageType.Binary, true, CancellationToken.None);
            }
        }
        catch (Exception e) when (e is WebSocketException or IOException)
        {
            // the app has gone
        }
    }
}
