namespace Iodine.CSUI.Chandlery;

/// <summary>What sort of thing a ware is.</summary>
public enum Kind
{
    /// <summary>Rope, by the coil.</summary>
    Rope,

    /// <summary>Buoys and fenders.</summary>
    Float,

    /// <summary>Shackles.</summary>
    Shackle,

    /// <summary>Paint, by the tin.</summary>
    Paint,

    /// <summary>Lamps.</summary>
    Lamp,

    /// <summary>Bells.</summary>
    Bell,
}

/// <summary>Something for sale.</summary>
/// <param name="Id">Its number in the catalogue, from 1.</param>
/// <param name="Kind">What sort of thing it is.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Maker">Who makes it.</param>
/// <param name="Price">What it costs.</param>
/// <param name="Left">How many there are.</param>
/// <param name="Colour">Which of its kind's colours it has.</param>
/// <param name="Size">Its size among its kind, from 0 to 1.</param>
public sealed record Ware(int Id, Kind Kind, string Name, string Maker, decimal Price, int Left, int Colour, float Size);

/// <summary>Where wares and their photos come from.</summary>
public interface IStore
{
    /// <summary>Everything for sale.</summary>
    IReadOnlyList<Ware> Wares { get; }

    /// <summary>Fetches a ware's photo, as wide as asked for. All of them are four wide to three high.</summary>
    Task<ImageData> Fetch(Ware ware, int width, CancellationToken cancel);
}

/// <summary>A made-up store: the same wares every time, with photos that take a moment to come.</summary>
public sealed class QuayStore : IStore
{
    /// <summary>What costs most costs less than this.</summary>
    public const int Dearest = 240;

    static readonly string[] Makers = ["Harrow & Pike", "Oyster Quay", "Tern Works", "Lindqvist", "Saltmarsh"];

    static readonly string[] Ropes = ["Manila rope", "Hemp rope", "Tarred marline", "Braided halyard", "Floating line"];

    static readonly string[] Metals = ["Steel", "Bronze", "Brass", "Blackened"];

    static readonly string[] Colours = ["Red", "White", "Blue", "Green", "Yellow", "Orange"];

    static readonly string[] Lamps = ["Port lamp", "Starboard lamp", "Anchor lamp", "Deck lamp"];

    readonly TimeSpan _delay;

    /// <summary>Open a store.</summary>
    public QuayStore(TimeSpan delay, int wares = 5000)
    {
        _delay = delay;
        Wares = [.. Enumerable.Range(1, wares).Select(Make)];
    }

    /// <inheritdoc/>
    public IReadOnlyList<Ware> Wares { get; }

    /// <summary>The ware with a number.</summary>
    public static Ware Make(int id)
    {
        uint mixed = (uint)id * 2654435761;
        var kind = (Kind)(mixed / 7919 % 6);
        int pick = (int)(mixed / 65536 % 60), step = (int)(mixed / 4096 % 8);
        float size = step / 7f;
        (string name, int colour) = kind switch
        {
            Kind.Rope => ($"{Ropes[pick % 5]}, {6 + step * 2}\u00A0mm", pick % 5),
            Kind.Float => ($"{Colours[pick % 6]} {(pick % 2 == 0 ? "mooring buoy" : "fender")}, {20 + step * 5}\u00A0cm", pick % 6),
            Kind.Shackle => ($"{Metals[pick % 4]} {(pick % 3 == 0 ? "bow" : "dee")} shackle, {5 + step * 2}\u00A0mm", pick % 4),
            Kind.Paint => ($"{Colours[pick % 6]} {(pick % 2 == 0 ? "topside" : "bottom")} paint, {(step + 1) * 0.5f:0.#}\u00A0l", pick % 6),
            Kind.Lamp => (Lamps[pick % 4], pick % 4),
            _ => ($"{Metals[1 + pick % 2]} bell, {10 + step * 2}\u00A0cm", 1 + pick % 2),
        };
        decimal price = Math.Round((decimal)(4 + Math.Pow(mixed / 256 % 1000 / 1000.0, 2.2) * (Dearest - 10) * (0.4 + 0.6 * size)), 1);
        return new Ware(id, kind, name, Makers[mixed / 1024 % 5], price, mixed / 512 % 9 == 0 ? 0 : (int)(mixed / 128 % 40) + 1, colour, size);
    }

    /// <inheritdoc/>
    public async Task<ImageData> Fetch(Ware ware, int width, CancellationToken cancel)
    {
        await Task.Delay(_delay, cancel).ConfigureAwait(false);
        return await Task.Run(() => Painter.Paint(ware, width), cancel).ConfigureAwait(false);
    }
}
