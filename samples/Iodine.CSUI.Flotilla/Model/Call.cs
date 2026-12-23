using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>
/// A call with nine people on camera. There are no cameras: a thread makes each picture from a portrait that sways, and
/// writes it as a decoder would, thirty times a second.
/// </summary>
sealed class Call(Fleet fleet)
{
    public const int Width = 640, Height = 360, Rate = 30, Most = 9;

    readonly Signal<ChannelState?> _in = Signal<ChannelState?>(null);
    CancellationTokenSource? _over;
    Effect _portraits;

    /// <summary>The channel whose call the person is in.</summary>
    public ChannelState? In => _in.Value;

    /// <summary>What each camera shows, in the order of the channel's people: 17 MB for nine, so there are none until there is a call.</summary>
    public ImageStream[] Cameras { get; private set; } = [];

    public void Join(ChannelState channel)
    {
        Leave();
        var portraits = new ImageData?[Math.Min(Most, channel.People.Length)];
        ImageStream[] cameras = Cameras = [.. portraits.Select(static _ => new ImageStream(Width, Height))];
        _in.Value = channel;
        _over = new CancellationTokenSource();
        var over = _over.Token;
        var link = fleet.Pictures;
        // made by a click, it belongs to nothing that goes when the call does, so leaving ends it
        _portraits = Effect(() =>
        {
            for (int i = 0; i < portraits.Length; i++)
            {
                Volatile.Write(ref portraits[i], link.Of(new Media(MediaKind.Portrait, channel.People[i].Person)));
            }
        });
        new Thread(() => Play(portraits, cameras, over)) { IsBackground = true, Name = "cameras" }.Start();
    }

    public void Leave()
    {
        if (_over is null)
        {
            return;
        }

        _over.Cancel();
        _over = null;
        _portraits.Dispose();
        _in.Value = null;
        Cameras = [];
    }

    static void Play(ImageData?[] portraits, ImageStream[] cameras, CancellationToken over)
    {
        var frame = new byte[Width * Height * 4];
        long began = Stopwatch.GetTimestamp();
        for (long at = 0; !over.IsCancellationRequested; at++)
        {
            // the cameras aren't in step with each other, so each has its own part of the time a picture lasts
            for (int i = 0; i < portraits.Length; i++)
            {
                var due = TimeSpan.FromSeconds(((at * portraits.Length) + i) / (double)(Rate * portraits.Length)) - Stopwatch.GetElapsedTime(began);
                if (due > TimeSpan.Zero && over.WaitHandle.WaitOne(due))
                {
                    return;
                }

                if (Volatile.Read(ref portraits[i]) is { } portrait)
                {
                    Expose(portrait, frame, (at / (float)Rate) + (i * 1.7f));
                    cameras[i].Write(frame);
                }
            }
        }
    }

    /// <summary>Makes a picture: the part of a portrait that is in front of a camera held by hand.</summary>
    static void Expose(ImageData portrait, byte[] frame, float time)
    {
        const int Margin = Artist.PortraitMargin;
        int left = Margin + (int)(MathF.Sin(time * 1.3f) * (Margin - 2)), top = Margin + (int)(MathF.Sin(time * 2.1f) * (Margin - 2) * 0.6f);
        var from = portrait.Pixels.Span;
        for (int y = 0; y < Height; y++)
        {
            from.Slice((((top + y) * portrait.Width) + left) * 4, Width * 4).CopyTo(frame.AsSpan(y * Width * 4));
        }
    }
}
