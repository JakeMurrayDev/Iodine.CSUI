namespace Iodine.CSUI.Channel16;

/// <summary>A picture sent in a message, by what it takes to fetch it.</summary>
/// <param name="Number">The picture's number.</param>
/// <param name="Shows">What it shows, in words.</param>
public sealed record Snapshot(int Number, string Shows);

/// <summary>Something said on a channel.</summary>
/// <param name="Id">Its number in the channel, from 1.</param>
/// <param name="From">Who said it.</param>
/// <param name="Words">What was said.</param>
/// <param name="At">When.</param>
/// <param name="Rogers">How many others have marked it as understood.</param>
/// <param name="Picture">The picture sent with it, if one was.</param>
public sealed record Message(int Id, string From, string Words, DateTime At, int Rogers = 0, Snapshot? Picture = null);

/// <summary>A channel there is.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Use">What it is used for.</param>
/// <param name="Said">How many messages have been sent on it so far.</param>
public sealed record Station(string Name, string Use, int Said);

/// <summary>Where messages and pictures come from.</summary>
public interface IRadio
{
    /// <summary>The channels there are.</summary>
    IReadOnlyList<Station> Stations { get; }

    /// <summary>Fetches the messages of a channel before one of them, the latest last.</summary>
    Task<IReadOnlyList<Message>> Before(string station, int id, int count, CancellationToken cancel);

    /// <summary>Fetches a picture.</summary>
    Task<ImageData> Fetch(Snapshot picture, CancellationToken cancel);
}

/// <summary>A made-up sea area: the same talk every time, as slow to fetch as a radio link is.</summary>
public sealed class SeaRadio(TimeSpan delay) : IRadio
{
    static readonly string[] Boats = ["Amber Petrel", "Quiet Heron", "Silver Wake", "Northern Tern", "Harbour Control"];

    static readonly string[] Lines =
    [
        "Copied.",
        "Radio check, please.",
        "Loud and clear.",
        "We are a quarter of a mile south of the breakwater, making five knots, and will pass you port to port.",
        "Wind north-west four, gusting six off the headland. Sea state moderate.",
        "שלום, אנחנו בכניסה לנמל ונעגון ליד המזח הדרומי.",
        "Berth 12 is free from noon.",
        "Has anyone seen a yellow tender adrift near the east cardinal? Four metres, no engine, \"Pip\" painted on the transom. It parted its line some time after six this morning.",
        "Thank you, standing by on sixteen.",
        "Fuel barge is alongside until three.",
        "مرحبا، نحن على بعد ميلين من المدخل.",
        "Going to seventy-two.",
        "The swing bridge opens at ten past. Please hold off at the waiting pontoon until the lights change.",
    ];

    static readonly string[] Views = ["The harbour mouth at dusk", "Swell breaking on the bar", "Fog over the moorings"];

    /// <inheritdoc/>
    public IReadOnlyList<Station> Stations { get; } =
    [
        new("Channel 16", "Distress and calling", 2400),
        new("Channel 9", "Harbour office", 640),
        new("Channel 72", "Between boats", 180),
        new("Channel 80", "Marinas", 3),
    ];

    /// <summary>When the last message before the app opened was sent.</summary>
    public static DateTime Opened { get; } = new(2026, 6, 14, 17, 42, 0);

    /// <summary>The message with a number on a channel.</summary>
    public Message Say(string station, int id)
    {
        int said = Stations.First(s => s.Name == station).Said;
        uint mixed = (uint)(id * 31 + station.Length) * 2654435761;
        var at = Opened - TimeSpan.FromMinutes((said - id) * 11.0);
        var picture = mixed / 4096 % 9 == 0 ? new Snapshot((int)(mixed % 1000), Views[mixed / 65536 % (uint)Views.Length]) : null;
        return new Message(id, mixed / 128 % 6 is var who && who < Boats.Length ? Boats[who] : Channel16App.Me, Lines[mixed / 1024 % (uint)Lines.Length], at, (int)(mixed / 32768 % 4), picture);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Message>> Before(string station, int id, int count, CancellationToken cancel)
    {
        await Task.Delay(delay, cancel).ConfigureAwait(false);
        int first = Math.Max(1, id - count);
        return [.. Enumerable.Range(first, Math.Max(0, id - first)).Select(i => Say(station, i))];
    }

    /// <inheritdoc/>
    public async Task<ImageData> Fetch(Snapshot picture, CancellationToken cancel)
    {
        await Task.Delay(delay, cancel).ConfigureAwait(false);
        return Paint(picture.Number);
    }

    /// <summary>Paint a sea under a sky, differently for each number.</summary>
    public static ImageData Paint(int number)
    {
        int width = 480, height = number % 3 == 0 ? 480 : 300;
        byte[] pixels = new byte[width * height * 4];
        float horizon = height * (0.35f + number % 5 * 0.06f), hue = number % 7 / 7f;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool sky = y < horizon;
                float wave = sky ? 0 : MathF.Sin(x * 0.05f + y * 0.35f + number) * 0.08f * (y - horizon) / height;
                float light = sky ? 0.55f + 0.4f * y / horizon : 0.28f + 0.2f * (y - horizon) / height + wave;
                int at = (y * width + x) * 4;
                pixels[at] = Level(light * (sky ? 0.75f + hue * 0.3f : 0.35f));
                pixels[at + 1] = Level(light * (sky ? 0.78f : 0.75f));
                pixels[at + 2] = Level(light * (sky ? 1 - hue * 0.3f : 0.95f));
                pixels[at + 3] = 255;
            }
        }

        return ImageData.FromRgba(width, height, pixels, premultiplied: true);

        static byte Level(float v) => (byte)(Math.Clamp(v, 0, 1) * 255);
    }
}
