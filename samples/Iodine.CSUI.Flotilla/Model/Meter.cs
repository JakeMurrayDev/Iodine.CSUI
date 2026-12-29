using System.Diagnostics;
using System.Runtime.InteropServices;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>What one frame took.</summary>
/// <param name="At">When it had been handed to the display.</param>
/// <param name="Gap">How long after the frame before it that was, in milliseconds.</param>
/// <param name="Work">How long the UI thread itself worked since then, in milliseconds: events, input and the frame.</param>
/// <param name="Wait">How much of it went by waiting for the system to give a surface to draw on.</param>
/// <param name="Allocated">How many bytes the UI thread allocated since the frame before.</param>
/// <param name="Events">How many things the server said that it shows.</param>
readonly record struct FrameNote(long At, double Gap, double Work, double Wait, long Allocated, int Events);

/// <summary>
/// Measures the app while it runs: every frame's work, wait and memory, and how long each thing the server says takes to
/// show. It costs a few clock reads a frame and allocates nothing, so what it says is true of the app without it too.
/// </summary>
sealed class Meter
{
    public const int Kept = 240;

    const int Buckets = 1000, Latencies = 4096;

    readonly FrameNote[] _frames = new FrameNote[Kept];
    readonly float[] _latencies = new float[Latencies];
    readonly int[] _buckets = new int[Buckets];
    readonly List<long> _sent = new(1024);
    long _last, _worked, _allocated, _said, _saidAtTick, _framesAtTick, _tickedAt;
    int _events, _latency;
    TimerHandle _timer;
    bool _shown, _ticking;

    /// <summary>The processor time the calling thread has used, in nanoseconds: its waits aren't in it.</summary>
    public static unsafe long Worked
    {
        get
        {
            if (OperatingSystem.IsMacOS())
            {
                return (long)ThreadTime(MacThreadProcessorTime);
            }

            if (OperatingSystem.IsWindows())
            {
                return (long)(Cycles / s_cyclesPerNanosecond);
            }

            TimeSpec time;
            _ = ThreadTime(LinuxThreadProcessorTime, &time);
            return (time.Seconds * 1_000_000_000L) + time.Nanoseconds;
        }
    }

    const int MacThreadProcessorTime = 16, LinuxThreadProcessorTime = 3;

    // GetThreadTimes would be in units of time already, but it moves on only at the system's clock ticks, 15.6 ms apart,
    // and a refresh at 120 Hz is 8.3. Cycles are fine enough, and how many there are to a nanosecond has to be measured.
    // Where the processor counts them faster as it speeds up, the time is only as steady as its speed.
    static readonly double s_cyclesPerNanosecond = OperatingSystem.IsWindows() ? MeasureCycles() : 1;

    /// <summary>
    /// How many cycles Windows counts for a thread in a nanosecond of work, which it doesn't say: the most in any of a few
    /// short spins, 2 ms in all, as one in which another thread had the processor has fewer.
    /// </summary>
    static double MeasureCycles()
    {
        double most = 0;
        for (int i = 0; i < 8; i++)
        {
            long from = Stopwatch.GetTimestamp();
            ulong before = Cycles;
            while (Stopwatch.GetElapsedTime(from).TotalMilliseconds < 0.25)
            {
            }

            ulong used = Cycles - before;
            most = Math.Max(most, used / Stopwatch.GetElapsedTime(from).TotalNanoseconds);
        }

        return most;
    }

    static unsafe ulong Cycles
    {
        get
        {
            ulong cycles;
            _ = QueryThreadCycleTime(GetCurrentThread(), &cycles);
            return cycles;
        }
    }

    /// <summary>C's <c>timespec</c>, whose two fields are each as wide as a pointer on Linux.</summary>
    struct TimeSpec
    {
        public nint Seconds, Nanoseconds;
    }

    [DllImport("/usr/lib/libSystem.dylib", EntryPoint = "clock_gettime_nsec_np")]
    static extern ulong ThreadTime(int clock);

    [DllImport("libc", EntryPoint = "clock_gettime")]
    static extern unsafe int ThreadTime(int clock, TimeSpec* time);

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentThread();

    [DllImport("kernel32.dll")]
    static extern unsafe int QueryThreadCycleTime(nint thread, ulong* cycles);

    /// <summary>Told of every frame, once it has been handed to the display.</summary>
    public Action<FrameNote>? Watch { get; set; }

    /// <summary>Told how long each thing the server said took to show, in milliseconds.</summary>
    public Action<double>? WatchEvent { get; set; }

    /// <summary>Changes four times a second while the numbers show and there is something new to say.</summary>
    public Signal<int> Tick { get; } = new(0);

    public long Frames { get; private set; }

    /// <summary>How many things the server has said.</summary>
    public long Said => _said;

    /// <summary>How many refreshes of the display went by without a frame because the UI thread was working.</summary>
    public long Missed { get; private set; }

    /// <summary>How many went by for any other reason, such as the system having no surface to draw on.</summary>
    public long Late { get; private set; }

    // what the panel says, worked out at each tick
    public int EventsPerSecond { get; private set; }

    public double WorkMedian { get; private set; }

    public double WorkWorst { get; private set; }

    public double EventToScreen { get; private set; }

    public long BytesPerFrame { get; private set; }

    public long Resident { get; private set; }

    /// <summary>How long a refresh of the display lasts, in milliseconds.</summary>
    public double Refresh { get; set; } = 1000 / 60.0;

    /// <summary>One of the last frames, the newest first.</summary>
    public FrameNote this[int back] => _frames[(int)((Frames - 1 - back) % Kept)];

    /// <summary>Something the server said has been taken in, and shows with the next frame. An answer has no time.</summary>
    public void Took(long sent)
    {
        if (sent != 0)
        {
            _said++;
            _events++;
            _sent.Add(sent);
        }
    }

    /// <summary>What was taken in changes nothing that shows.</summary>
    public void Nothing()
    {
        _sent.Clear();
    }

    /// <summary>A frame has been handed to the display.</summary>
    public void Drew(double wait)
    {
        long now = Stopwatch.GetTimestamp(), worked = Worked, allocated = GC.GetAllocatedBytesForCurrentThread();
        var note = new FrameNote(now, _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds, (worked - _worked) / 1e6, wait, allocated - _allocated, _events);
        _frames[Frames % Kept] = note;
        Frames++;
        // after a rest the frame before is long gone, and no refresh was missed
        if (note.Gap > Refresh * 1.5 && note.Gap < Refresh * 8)
        {
            int missed = (int)Math.Round(note.Gap / Refresh) - 1;
            (Missed, Late) = note.Work > Refresh ? (Missed + missed, Late) : (Missed, Late + missed);
        }

        foreach (long sent in _sent)
        {
            double took = Stopwatch.GetElapsedTime(sent, now).TotalMilliseconds;
            _latencies[_latency++ % Latencies] = (float)took;
            WatchEvent?.Invoke(took);
        }

        _sent.Clear();
        _events = 0;
        Watch?.Invoke(note);
        if (_shown && !_ticking)
        {
            Start();
        }

        (_last, _worked, _allocated) = (now, Worked, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>Whether the numbers show, and so have to be worked out.</summary>
    public void Show(bool shown)
    {
        _shown = shown;
        if (shown && !_ticking)
        {
            Start();
        }
    }

    void Start()
    {
        _ticking = true;
        (_framesAtTick, _saidAtTick, _tickedAt) = (Frames, _said, Stopwatch.GetTimestamp());
        _timer = Every(TimeSpan.FromMilliseconds(250), Count);
    }

    void Count()
    {
        // the frame that showed the numbers last isn't news
        if (!_shown || Frames - _framesAtTick <= 1)
        {
            _timer.Cancel();
            _ticking = false;
            if (!_shown || EventsPerSecond == 0)
            {
                return;
            }
        }

        long now = Stopwatch.GetTimestamp();
        EventsPerSecond = (int)Math.Round((_said - _saidAtTick) / Stopwatch.GetElapsedTime(_tickedAt, now).TotalSeconds);
        (_framesAtTick, _saidAtTick, _tickedAt) = (Frames, _said, now);
        int frames = (int)Math.Min(Frames, Kept);
        if (frames > 0)
        {
            Array.Clear(_buckets);
            long bytes = 0;
            double worst = 0;
            for (int i = 0; i < frames; i++)
            {
                _buckets[Math.Clamp((int)(_frames[i].Work * 20), 0, Buckets - 1)]++;
                bytes += _frames[i].Allocated;
                worst = Math.Max(worst, _frames[i].Work);
            }

            (WorkMedian, WorkWorst, BytesPerFrame) = (Share(frames, 0.5) / 20.0, worst, bytes / frames);
        }

        int seen = Math.Min(_latency, Latencies);
        if (seen > 0)
        {
            Array.Clear(_buckets);
            for (int i = 0; i < seen; i++)
            {
                _buckets[Math.Clamp((int)(_latencies[i] * 5), 0, Buckets - 1)]++;
            }

            EventToScreen = Share(seen, 0.95) / 5.0;
        }

        Resident = Environment.WorkingSet;
        Tick.Value++;
    }

    /// <summary>The bucket that a share of what was counted is in or below.</summary>
    int Share(int counted, double share)
    {
        int left = (int)(counted * share);
        for (int i = 0; i < Buckets; i++)
        {
            left -= _buckets[i];
            if (left < 0)
            {
                return i;
            }
        }

        return Buckets - 1;
    }
}
