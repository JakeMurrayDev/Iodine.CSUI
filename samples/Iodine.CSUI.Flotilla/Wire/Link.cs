using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Iodine.CSUI.Flotilla;

/// <summary>Where a link leaves what the server says, on any thread, for the UI thread to take in the order it came.</summary>
/// <param name="ui">The UI thread's queue.</param>
/// <param name="take">Takes everything that came since the last time. It is called on the UI thread.</param>
sealed class Inbox(Dispatcher ui, Action<List<Event>> take)
{
    readonly Lock _putting = new();
    List<Event> _came = [], _taken = [];
    Action? _drain;
    bool _asked;

    public void Put(Event happened)
    {
        lock (_putting)
        {
            _came.Add(happened);
            if (_asked)
            {
                return;
            }

            _asked = true;
        }

        ui.Post(_drain ??= Drain);
    }

    void Drain()
    {
        lock (_putting)
        {
            (_came, _taken, _asked) = (_taken, _came, false);
        }

        take(_taken);
        _taken.Clear();
    }

    /// <summary>Puts what the server said, with a picture made of its file first. That is done on the thread pool, a few at a time.</summary>
    public void PutDecoded(Event happened)
    {
        if (happened is MediaFile file)
        {
            _files.Enqueue(file);
            if (Interlocked.Increment(ref _decoding) <= 3)
            {
                ThreadPool.UnsafeQueueUserWorkItem(static inbox => inbox.Decode(), this, preferLocal: false);
            }
            else
            {
                Interlocked.Decrement(ref _decoding);
            }
        }
        else
        {
            Put(happened);
        }
    }

    readonly ConcurrentQueue<MediaFile> _files = new();
    int _decoding;

    void Decode()
    {
        do
        {
            while (_files.TryDequeue(out var file))
            {
                ImageData? image = null;
                try
                {
                    image = ImageData.Decode(file.File);
                }
                catch (InvalidDataException)
                {
                    // one that can't be read stays blank
                }

                Put(new MediaCame(file.Media, image));
            }

            Interlocked.Decrement(ref _decoding);
        }
        // one that came after the last look, while this one still counted as decoding
        while (!_files.IsEmpty && Interlocked.Increment(ref _decoding) <= 3);
    }
}

/// <summary>The server as another process on this machine, spoken to over a WebSocket.</summary>
sealed class Link : ILink
{
    readonly Process _server;
    readonly Inbox _inbox;
    // only the two processes know it, so nothing else on the machine, a web page included, can speak to the server
    readonly string _word = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    readonly CancellationTokenSource _over = new();
    readonly Channel<Request> _asking = Channel.CreateUnbounded<Request>(new UnboundedChannelOptions { SingleReader = true });

    Link(Process server, Inbox inbox)
    {
        (_server, _inbox) = (server, inbox);
        // its own thread, as what it does until the first message shows is time the person waits
        new Thread(() => _ = Talk()) { IsBackground = true, Name = "link" }.Start();
    }

    /// <summary>Starts the server, which this program is too when told to be.</summary>
    /// <param name="inbox">Where to leave what it says.</param>
    /// <param name="seed">The seed of its world.</param>
    public static Link Start(Inbox inbox, int seed)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true };
        // under dotnet run or dotnet test the program is the host, and needs to be told which app to run
        if (Path.GetFileNameWithoutExtension(start.FileName) == "dotnet")
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Iodine.CSUI.Flotilla.dll"));
        }

        start.ArgumentList.Add("--serve");
        start.ArgumentList.Add("--seed");
        start.ArgumentList.Add(seed.ToString(CultureInfo.InvariantCulture));
        return new Link(Process.Start(start)!, inbox);
    }

    /// <summary>The server's process, whose memory and processor time aren't the app's.</summary>
    public Process Server => _server;

    async Task Talk()
    {
        try
        {
            await _server.StandardInput.WriteLineAsync(_word.AsMemory(), _over.Token).ConfigureAwait(false);
            await _server.StandardInput.FlushAsync(_over.Token).ConfigureAwait(false);
            string? ready = await _server.StandardOutput.ReadLineAsync(_over.Token).ConfigureAwait(false);
            if (ready is null || !ready.StartsWith(Serve.Ready, StringComparison.Ordinal))
            {
                throw new IOException("Iodine: The server didn't start.");
            }

            using var socket = new ClientWebSocket();
            socket.Options.Proxy = null;
            socket.Options.SetRequestHeader(Serve.Word, _word);
            await socket.ConnectAsync(new Uri("ws://127.0.0.1:" + ready[Serve.Ready.Length..]), _over.Token).ConfigureAwait(false);
            var sending = Send(socket);
            await Receive(socket).ConfigureAwait(false);
            await sending.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the app is closing
        }
        catch (Exception e) when (e is WebSocketException or IOException or InvalidDataException)
        {
            if (!_over.IsCancellationRequested)
            {
                _inbox.Put(new Dropped(e.Message));
            }
        }
    }

    async Task Send(ClientWebSocket socket)
    {
        var parcel = new Parcel();
        await foreach (var request in _asking.Reader.ReadAllAsync(_over.Token).ConfigureAwait(false))
        {
            parcel.Clear();
            Codec.Write(parcel.To, request);
            await socket.SendAsync(parcel.Written, WebSocketMessageType.Binary, true, _over.Token).ConfigureAwait(false);
        }
    }

    async Task Receive(ClientWebSocket socket)
    {
        var got = new MemoryStream(1 << 16);
        using var reader = new BinaryReader(got, Encoding.UTF8);
        while (true)
        {
            got.SetLength(0);
            ValueWebSocketReceiveResult part;
            do
            {
                // straight into the stream's own memory
                int at = (int)got.Length;
                got.SetLength(Math.Max(got.Capacity, at + 4096));
                part = await socket.ReceiveAsync(got.GetBuffer().AsMemory(at, (int)got.Length - at), _over.Token).ConfigureAwait(false);
                got.SetLength(at + part.Count);
                if (!part.EndOfMessage && got.Capacity - got.Length < 4096)
                {
                    got.Capacity *= 2;
                }
            }
            while (!part.EndOfMessage);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                throw new IOException("Iodine: The server closed the connection.");
            }

            got.Position = 0;
            _inbox.PutDecoded(Codec.ReadEvent(reader));
        }
    }

    void Ask(Request request) => _asking.Writer.TryWrite(request);

    public void LookAt(int channel) => Ask(new(RequestKind.LookAt, channel));

    public void AskPage(int channel, int page) => Ask(new(RequestKind.Page, channel, page));

    public void AskMembers(int community) => Ask(new(RequestKind.Members, community));

    public void AskMedia(Media media) => Ask(new(RequestKind.Media, (int)media.Kind, media.Number));

    public void Say(int channel, string words) => Ask(new(RequestKind.Say, channel, Words: words));

    public void React(int channel, int message, int emoji) => Ask(new(RequestKind.React, channel, message, emoji));

    public void Storm(int rate) => Ask(new(RequestKind.Storm, rate));

    public void Dispose()
    {
        _over.Cancel();
        _server.StandardInput.Close();
        _server.Dispose();
    }
}

/// <summary>A server in the same process, which answers at once and lets time pass only when told to: for tests, and for running offscreen.</summary>
sealed class NearLink : ILink
{
    public NearLink(Inbox inbox, World world, int seed)
    {
        Harbor = new Harbor(world, inbox.PutDecoded, seed);
        Harbor.Welcome();
    }

    public Harbor Harbor { get; }

    public void LookAt(int channel) => Harbor.Take(new(RequestKind.LookAt, channel));

    public void AskPage(int channel, int page) => Harbor.Take(new(RequestKind.Page, channel, page));

    public void AskMembers(int community) => Harbor.Take(new(RequestKind.Members, community));

    public void AskMedia(Media media) => ThreadPool.UnsafeQueueUserWorkItem(static x => x.Harbor.Take(new(RequestKind.Media, (int)x.media.Kind, x.media.Number)), (Harbor, media), preferLocal: false);

    public void Say(int channel, string words) => Harbor.Take(new(RequestKind.Say, channel, Words: words));

    public void React(int channel, int message, int emoji) => Harbor.Take(new(RequestKind.React, channel, message, emoji));

    public void Storm(int rate) => Harbor.Take(new(RequestKind.Storm, rate));

    public void Dispose()
    {
    }
}
