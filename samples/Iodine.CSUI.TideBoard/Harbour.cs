using static Iodine.CSUI.UI;

namespace Iodine.CSUI.TideBoard;

/// <summary>What a gauge reads, a minute at a time. The oldest reading makes room for the latest.</summary>
public sealed class Readings(int keeps)
{
    readonly float[] _kept = new float[keeps];
    readonly Signal<int> _next = Signal(0);

    /// <summary>The minute that the next reading will be of.</summary>
    public int Next => _next.Value;

    /// <summary>The first minute that is still kept.</summary>
    public int First => Math.Max(0, Next - _kept.Length);

    /// <summary>What was read at a minute from <see cref="First"/> to before <see cref="Next"/>.</summary>
    public float this[int minute] => _kept[minute % _kept.Length];

    internal void Add(float value)
    {
        int at = _next.Peek();
        _kept[at % _kept.Length] = value;
        _next.Value = at + 1;
    }
}

/// <summary>How a reading stands against its gauge's limits.</summary>
public enum Standing
{
    /// <summary>Nothing to do.</summary>
    Calm,

    /// <summary>Worth keeping an eye on.</summary>
    Watch,

    /// <summary>Something has to be done.</summary>
    Act,
}

/// <summary>A value from which a gauge stands differently, and what that is called.</summary>
/// <param name="At">The value.</param>
/// <param name="Standing">How it stands from there.</param>
/// <param name="Name">What is the matter then.</param>
/// <param name="Below">Whether it is the matter below the value, where it is above it otherwise.</param>
public sealed record Limit(float At, Standing Standing, string Name, bool Below = false);

/// <summary>One gauge: what it reads now, what it has read, and the limits it is held to.</summary>
public sealed class Gauge
{
    /// <summary>How far back past a limit a reading has to go before the limit counts as left, in parts of the limit.</summary>
    const float Slack = 0.1f;

    readonly Func<double, float> _reads;
    readonly Signal<float> _now;
    readonly Signal<int> _limit = Signal(-1);

    internal Gauge(string name, string unit, int decimals, Func<double, float> reads, params Limit[] limits)
    {
        (Name, Unit, Decimals, _reads, Limits) = (name, unit, decimals, reads, limits);
        string number = decimals == 0 ? "0" : "0." + new string('0', decimals);
        (Format, ChangeFormat) = (number, $"+{number};−{number};{number}");
        _now = Signal(0f);
    }

    /// <summary>What it measures.</summary>
    public string Name { get; }

    /// <summary>What it measures in.</summary>
    public string Unit { get; }

    /// <summary>How many decimals are worth showing.</summary>
    public int Decimals { get; }

    /// <summary>How a reading is written.</summary>
    public string Format { get; }

    /// <summary>How a change is written: with a sign, unless it is nothing.</summary>
    public string ChangeFormat { get; }

    /// <summary>The limits, the mildest first.</summary>
    public IReadOnlyList<Limit> Limits { get; }

    /// <summary>What it reads now.</summary>
    public float Now => _now.Value;

    /// <summary>What it has read, a minute at a time.</summary>
    public Readings Past { get; } = new(Harbour.Day + 1);

    /// <summary>The limit it is past, if any. A reading that trembles about a limit doesn't come and go.</summary>
    public Limit? Over => _limit.Value is >= 0 and var i ? Limits[i] : null;

    /// <summary>How it stands.</summary>
    public Standing Standing => Over?.Standing ?? Standing.Calm;

    /// <summary>What it read an hour ago, or at first.</summary>
    public float HourAgo => Past[Math.Max(Past.First, Past.Next - 60)];

    internal void Read(double minute)
    {
        while (Past.Next <= minute)
        {
            Past.Add(_reads(Past.Next));
        }

        float now = _reads(minute);
        _now.Value = now;
        int over = -1;
        for (int i = 0; i < Limits.Count; i++)
        {
            var limit = Limits[i];
            float at = i <= _limit.Peek() ? limit.At * (limit.Below ? 1 + Slack : 1 - Slack) : limit.At;
            if (limit.Below ? now < at : now >= at)
            {
                over = i;
            }
        }

        _limit.Value = over;
    }
}

/// <summary>One of the harbour's basins, and how many of its berths are taken.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Berths">How many berths it has.</param>
/// <param name="Usual">How many are taken on most days.</param>
/// <param name="Taken">How many are taken now.</param>
public sealed record Basin(string Name, int Berths, int Usual, Signal<int> Taken);

/// <summary>When the water next stops rising, or falling.</summary>
/// <param name="Minute">When.</param>
/// <param name="Height">How high it stands then.</param>
/// <param name="High">Whether it is high water; it is low water otherwise.</param>
public readonly record struct Turn(int Minute, float Height, bool High);

/// <summary>
/// A made-up harbour. What its gauges read depends on the time alone, so a day looks the same whenever it is looked at.
/// </summary>
public sealed class Harbour
{
    /// <summary>The minutes in a day, which is how far back the gauges go.</summary>
    public const int Day = 24 * 60;

    readonly Signal<double> _minute = Signal(0.0);
    readonly Action _read;
    double _now;

    /// <summary>Open the harbour with a day behind it.</summary>
    public Harbour()
    {
        Gauges = [Tide, Wind, Gust, Pressure, Visibility, Water];
        _read = Read;
        Pass(Day);
    }

    /// <summary>The day that the first reading was taken on.</summary>
    public static DateTime Opened { get; } = new(2026, 6, 12, 9, 40, 0);

    /// <summary>The minutes since the first reading.</summary>
    public double Minute => _minute.Value;

    /// <summary>How high the water stands.</summary>
    public Gauge Tide { get; } = new("Tide", "m", 2, Height,
        new Limit(1.4f, Standing.Watch, "Shallow at the bar", Below: true));

    /// <summary>How fast the wind is.</summary>
    public Gauge Wind { get; } = new("Wind", "kn", 0, static m => Blow(m),
        new Limit(22, Standing.Watch, "Strong breeze"), new Limit(28, Standing.Act, "Gale"));

    /// <summary>How fast the strongest gusts are.</summary>
    public Gauge Gust { get; } = new("Gusts", "kn", 0, static m => Blow(m) * (1.24f + 0.1f * Rough(m / 12, 3)),
        new Limit(30, Standing.Watch, "Small boats stay in"), new Limit(36, Standing.Act, "Cranes stop"));

    /// <summary>The weight of the air.</summary>
    public Gauge Pressure { get; } = new("Pressure", "hPa", 0, static m => 1009 + 7 * MathF.Sin((float)m / 820) + 0.4f * Rough(m / 60, 5),
        new Limit(1003, Standing.Watch, "Low", Below: true));

    /// <summary>How far one can see.</summary>
    public Gauge Visibility { get; } = new("Visibility", "nm", 1, static m => 5.2f + 4.4f * MathF.Sin((float)m / 310 + 1) + 0.3f * Rough(m / 25, 7),
        new Limit(2, Standing.Watch, "Mist", Below: true), new Limit(0.9f, Standing.Act, "Fog", Below: true));

    /// <summary>How warm the water is.</summary>
    public Gauge Water { get; } = new("Water", "°C", 1, static m => 13.4f + 0.9f * MathF.Sin((float)(m * Math.Tau / Day) - 1.2f) + 0.1f * Rough(m / 40, 11));

    /// <summary>All of them.</summary>
    public IReadOnlyList<Gauge> Gauges { get; }

    /// <summary>The basins.</summary>
    public IReadOnlyList<Basin> Basins { get; } = [Basin("North basin", 24, 17), Basin("Fish quay", 12, 10), Basin("Yacht pier", 60, 38), Basin("Outer wall", 8, 2)];

    /// <summary>Whether every gauge is within its limits.</summary>
    public bool Calm
    {
        get
        {
            for (int i = 0; i < Gauges.Count; i++)
            {
                if (Gauges[i].Standing != Standing.Calm)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>When the tide turns next.</summary>
    public Turn NextTurn
    {
        get
        {
            int minute = (int)Minute;
            bool rising = Height(minute + 1) > Height(minute);
            while (Height(minute + 1) > Height(minute) == rising)
            {
                minute++;
            }

            return new Turn(minute, Height(minute), rising);
        }
    }

    /// <summary>The time of day at a minute.</summary>
    public static DateTime At(double minute) => Opened.AddMinutes(minute);

    /// <summary>Some time passes. It happens ten times a second, so it makes nothing.</summary>
    public void Pass(double minutes)
    {
        _now += minutes;
        Batch(_read);
    }

    void Read()
    {
        _minute.Value = _now;
        for (int i = 0; i < Gauges.Count; i++)
        {
            Gauges[i].Read(_now);
        }

        for (int i = 0; i < Basins.Count; i++)
        {
            var basin = Basins[i];
            basin.Taken.Value = Math.Clamp((int)MathF.Round(basin.Usual + basin.Berths * 0.12f * Rough(_now / 90, 20 + i)), 0, basin.Berths);
        }
    }

    static Basin Basin(string name, int berths, int usual) => new(name, berths, usual, Signal(usual));

    static float Height(double m) => (float)(2.7 + 1.55 * Math.Sin(m * Math.Tau / 745.2 + 0.6) + 0.35 * Math.Sin(m * Math.Tau / 720 + 2));

    /// <summary>The wind at a minute: slow weather with a rough edge.</summary>
    static float Blow(double m) => 17 + 8 * MathF.Sin((float)m / 260 + 0.4f) + 3.5f * Rough(m / 22, 1) + 1.5f * Rough(m / 3, 2);

    /// <summary>A rough line between -1 and 1 that runs smoothly from one whole number to the next.</summary>
    static float Rough(double at, int seed)
    {
        int whole = (int)Math.Floor(at);
        float part = (float)(at - whole), ease = part * part * (3 - 2 * part);
        return float.Lerp(Any(whole, seed), Any(whole + 1, seed), ease);

        static float Any(int n, int seed)
        {
            uint h = (uint)(n * 374761393 + seed * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xFFFF) / 32767.5f - 1;
        }
    }
}
