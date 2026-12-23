using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>
/// What a person would notice, in a real window with the server in its own process: <c>--measure PART</c>. A time is taken
/// once the frame that shows a thing has been handed to the display. Each part is a run of its own, so that none of them
/// starts with what another left behind.
/// </summary>
/// <param name="app">The app, just started.</param>
/// <param name="done">Called when it is over.</param>
/// <param name="part">What to measure.</param>
/// <param name="each">How long the parts that go on for a while do.</param>
sealed class Measure(IStage app, Action done, string part, TimeSpan each)
{
    public const string Parts = "launch, channels, storm, calm, call, memory or rest";

    IEnumerator<bool> _script = null!;
    long _shown;

    /// <summary>What the process returns: 0 once it has been measured, whether or not the limit held.</summary>
    public int Result { get; private set; } = 1;

    readonly Dispatcher _ui = Dispatcher.Current;

    /// <summary>Whether it is a window on a display, which has to be awake and in view.</summary>
    bool Seen => app is App;

    Fleet Fleet => app.Fleet;

    VirtualList<Spot> List => app.Shell.Talk.List;

    public bool Start()
    {
        if (Seen && Unseen is { } why)
        {
            Console.Error.WriteLine("the display is " + why + ", and would take frames when it likes: wake or unlock it and keep it awake, with caffeinate -d for one");
            return false;
        }

        IEnumerable<bool>? script = part switch
        {
            "launch" => Launch(),
            "channels" => Channels(),
            "storm" => Storm(),
            "calm" => Calm(),
            "call" => InCall(),
            "memory" => Memory(),
            "rest" => Rest(),
            _ => null,
        };
        if (script is null)
        {
            Console.Error.WriteLine("measure one of " + Parts);
            return false;
        }

        _script = Whole(script).GetEnumerator();
        app.Drawn += () =>
        {
            if (!_script.MoveNext())
            {
                app.Drawn = null;
                done();
            }
        };
        return true;
    }

    IEnumerable<bool> Whole(IEnumerable<bool> script)
    {
        while (!HasMessages())
        {
            yield return true;
        }

        _shown = Stopwatch.GetTimestamp();
        // the refresh of the display, from the time between frames that nothing holds up
        var gaps = new List<double>();
        for (long last = 0; gaps.Count < 60;)
        {
            app.Page.InvalidatePaint();
            yield return Soon();
            long now = Stopwatch.GetTimestamp();
            if (last != 0)
            {
                gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            }

            last = now;
        }

        Fleet.Meter.Refresh = Of(gaps, 0.5);
        foreach (bool more in script)
        {
            yield return more;
        }

        if (Seen && Unseen is not null)
        {
            Say($"the display went to sleep meanwhile: none of this counts");
            yield break;
        }

        Result = 0;
    }

    /// <summary>Whether every message in view of the open channel is here.</summary>
    bool HasMessages() => Untrack(() =>
    {
        if (Fleet.Open?.Log is not { Count: > 0 } log || List.Count != log.Count)
        {
            return false;
        }

        var (first, end) = List.Rendered;
        for (int i = first; i < end; i++)
        {
            if (log.At(i) is null)
            {
                return false;
            }
        }

        return end == log.Count;
    });

    /// <summary>Goes on at the next pass of the loop, whether or not anything changes what shows until then.</summary>
    bool Soon()
    {
        app.RequestFrame();
        return true;
    }

    IEnumerable<bool> Launch()
    {
        if (!Seen)
        {
            Say($"offscreen there is no window to open, so this isn't what a person waits");
        }

        // the clock of the day is asked only now, as its first answer takes a while
        var since = DateTime.Now - Process.GetCurrentProcess().StartTime - Stopwatch.GetElapsedTime(_shown);
        Say($"{since.TotalMilliseconds,8:N0} ms  from the start of the process to the first messages (limit 400)");
        yield break;
    }

    IEnumerable<bool> Channels()
    {
        const int Visits = 60;
        var (fresh, again) = (new List<double>(Visits), new List<double>(Visits));
        // channels of every community, those to write in
        static int Nth(int i) => (i * 7 % 100 * 20) + 1 + (i * 5 % 17);
        foreach (var times in new[] { fresh, again })
        {
            for (int i = 0; i < Visits; i++)
            {
                var channel = Fleet.ChannelOf(Nth(i));
                long asked = Stopwatch.GetTimestamp();
                Fleet.LookAt(channel);
                do
                {
                    yield return Soon();
                }
                while (!HasMessages());
                times.Add(Stopwatch.GetElapsedTime(asked).TotalMilliseconds);
                foreach (bool more in Pause(0.12))
                {
                    yield return more;
                }
            }
        }

        Say($"{Of(fresh, 0.95),8:N1} ms  to a channel not seen before, at the 95th percentile of {Visits} (limit 100); {Of(fresh, 0.5):N1} at the median, {Of(fresh, 1):N1} at most");
        Say($"{Of(again, 0.95),8:N1} ms  to a channel seen before, at the 95th percentile (limit 25); {Of(again, 0.5):N1} at the median, {Of(again, 1):N1} at most");
    }

    IEnumerable<bool> Pause(double seconds)
    {
        long from = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(from).TotalSeconds < seconds)
        {
            yield return Soon();
        }
    }

    /// <summary>Scrolls the messages at every frame, slowly and up to 600 points a frame, up and down again, as a finger that keeps flinging does.</summary>
    void Scroll(int frame)
    {
        Node view = List;
        var (at, box) = (view.WindowPosition, view.Layout);
        float by = 300 * (1 - MathF.Cos(frame / 60f)) * (frame / 377 % 2 == 0 ? 1 : -1);
        app.Page.Dispatch(new ScrollWheelEvent(new Point(at.X + (box.Width / 2), at.Y + (box.Height / 2)), new Point(0, by), Precise: true));
    }

    IEnumerable<bool> Storm()
    {
        app.Shell.Storm.Value = 1_000;
        int frame = 0;
        // its first seconds reach every speed, which is when what is reused grows to its size
        for (long from = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(from).TotalSeconds < 5; frame++)
        {
            Scroll(frame);
            yield return Soon();
        }

        var meter = Fleet.Meter;
        int expected = (int)(each.TotalSeconds * 260) + 1024;
        var notes = new List<FrameNote>(expected);
        var showed = new List<double>((int)(each.TotalSeconds * 1_200) + 1024);
        var keys = new List<double>((int)(each.TotalSeconds * 25) + 64);
        var given = new List<long>(64);
        (meter.Watch, meter.WatchEvent) = (notes.Add, showed.Add);
        long missed = meter.Missed, late = meter.Late;
        int collected = GC.CollectionCount(0), fuller = GC.CollectionCount(1);
        app.Shell.Talk.Field.Focus();
        using var ended = new CancellationTokenSource(each);
        var typist = Every(ended.Token, 30, 70, i => given.Add(i), "abcdefg hijklm nopq ");
        while (!ended.IsCancellationRequested)
        {
            Scroll(frame++);
            yield return Soon();
            foreach (long at in given)
            {
                keys.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            }

            given.Clear();
        }

        typist.Join();
        (meter.Watch, meter.WatchEvent) = (null, null);
        collected = GC.CollectionCount(0) - collected;
        fuller = GC.CollectionCount(1) - fuller;
        List<double> work = [.. notes.Select(static n => n.Work)], gaps = [.. notes.Select(static n => n.Gap)];
        long events = notes.Sum(static n => (long)n.Events), bytes = notes.Sum(static n => n.Allocated);
        Say($"scrolling in {events / each.TotalSeconds:N0} events a second for {each.TotalSeconds:N0} s at {1000 / meter.Refresh:N0} Hz: {notes.Count:N0} frames, {collected} collections, {fuller} of them of more than the newest objects");
        Say($"{Of(work, 0.99),8:N2} ms  of the UI thread's own work a frame, at the 99th percentile (limit 4); {Of(work, 0.5):N2} at the median, {Of(work, 1):N2} at most");
        Say($"{meter.Missed - missed,8:N0}     refreshes missed because of that work (limit 0); {meter.Late - late:N0} late for other reasons, the longest gap {gaps.Max():N1} ms");
        Say($"{Of(showed, 0.95),8:N1} ms  from an event leaving the server to its frame, at the 95th percentile of {showed.Count:N0} (limit 25); {Of(showed, 0.5):N1} at the median, {Of(showed, 1):N1} at most");
        Say($"{Of(keys, 0.95),8:N1} ms  from a key to its letter, at the 95th percentile of {keys.Count:N0} (limit 17); {Of(keys, 0.5):N1} at the median, {Of(keys, 1):N1} at most");
        Say($"{bytes / Math.Max(1, events),8:N0} B   allocated on the UI thread for each event (limit 512)");
        foreach (var (at, note) in notes.Index().OrderByDescending(static n => n.Item.Work).Take(5))
        {
            Say($"            a frame of {note.Work:N1} ms of work: {note.Events} events, {note.Allocated:N0} B, {note.Gap:N1} ms after the one before it, {note.Wait:N1} waited, frame {at}");
        }
    }

    /// <summary>Types from another thread, as the system does, at times that keep no step with the display.</summary>
    Thread Every(CancellationToken over, int least, int most, Action<long> typed, string words)
    {
        var thread = new Thread(() =>
        {
            var random = new Random(11);
            for (int i = 0; !over.WaitHandle.WaitOne(least + random.Next(most - least)); i++)
            {
                long now = Stopwatch.GetTimestamp();
                var letter = new System.Text.Rune(words[i % words.Length]);
                _ui.Post(() =>
                {
                    app.Page.Dispatch(new TextInputEvent(letter));
                    typed(now);
                });
            }

            _ui.Post(app.RequestFrame);
        }) { IsBackground = true };
        thread.Start();
        return thread;
    }

    IEnumerable<bool> Calm()
    {
        // up and down until what is reused has its size, and then again to measure: a short way, whose pictures are all kept, and a long one,
        // on which those from its other end have been let go of and the server is asked for them again
        foreach (int turn in new[] { 47, 377 })
        {
            int way = turn * 2, frames = Math.Max(way, 754);
            void Move(int frame)
            {
                Node view = List;
                float by = 300 * (1 - MathF.Cos(frame % turn * MathF.Tau / turn)) * (frame / turn % 2 == 0 ? 1 : -1);
                app.Page.Dispatch(new ScrollWheelEvent(new Point(view.WindowPosition.X + 300, view.WindowPosition.Y + 300), new Point(0, by), Precise: true));
            }

            for (int i = 0; i < Math.Max(way * 2, 1_128); i++)
            {
                Move(i);
                yield return Soon();
            }

            foreach (bool more in Pause(1))
            {
                yield return more;
            }

            var notes = new List<FrameNote>(frames + 16);
            Fleet.Meter.Watch = notes.Add;
            // the list just made isn't a frame's
            yield return Soon();
            notes.Clear();
            long before = GC.GetAllocatedBytesForCurrentThread(), told = Fleet.Now;
            for (int i = 0; i < frames; i++)
            {
                Move(i);
                yield return Soon();
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            told = Fleet.Now - told;
            Fleet.Meter.Watch = null;
            List<double> work = [.. notes.Select(static n => n.Work)];
            Say($"{bytes,8:N0} B   allocated on the UI thread scrolling {frames:N0} frames, {turn * 300:N0} points up and down again{(told == 0 ? ", with no events (limit 0)" : "")}, in {notes.Count(static n => n.Allocated > 0)} of them; {told} times the server sent something meanwhile");
            Say($"{Of(work, 0.99),8:N2} ms  of the UI thread's own work a frame, at the 99th percentile; {Of(work, 0.5):N2} at the median, {Of(work, 1):N2} at most");
        }
    }

    IEnumerable<bool> InCall()
    {
        var channel = Untrack(() => Fleet.Open)!.Community.Channels.First(static c => c.Shape.Voice);
        Fleet.Call.Join(channel);
        foreach (bool more in Pause(3))
        {
            yield return more;
        }

        long written = Fleet.Call.Cameras.Sum(static c => c.FramesWritten), shown = Fleet.Call.Cameras.Sum(static c => c.FramesShown), missed = Fleet.Meter.Missed, late = Fleet.Meter.Late;
        var process = Process.GetCurrentProcess();
        var (busy, from) = (process.TotalProcessorTime, Stopwatch.GetTimestamp());
        // nothing asks for a frame but the pictures
        var over = Signal(false);
        After(each, () =>
        {
            over.Value = true;
            app.RequestFrame();
        });
        while (!over.Peek())
        {
            yield return true;
        }

        var took = Stopwatch.GetElapsedTime(from);
        process.Refresh();
        busy = process.TotalProcessorTime - busy;
        written = Fleet.Call.Cameras.Sum(static c => c.FramesWritten) - written;
        shown = Fleet.Call.Cameras.Sum(static c => c.FramesShown) - shown;
        Say($"{(written - shown) * 100.0 / written,8:N2} %   of a call's pictures never shown (limit 1): {written - shown:N0} of {written:N0}, {written / took.TotalSeconds:N0} a second");
        Say($"{busy / took * 100,8:N1} %   of a core in the call (limit 25), the making of its pictures included");
        Say($"{Fleet.Meter.Missed - missed,8:N0}     refreshes missed because of the UI thread's work, {Fleet.Meter.Late - late:N0} late for other reasons");
    }

    IEnumerable<bool> Memory()
    {
        const int Visits = 50;
        Say($"{Footprint / 1e6,8:N0} MB  as the first channel shows, as the system counts it; {Environment.WorkingSet / 1e6:N0} resident");
        for (int i = 0; i < Visits; i++)
        {
            Fleet.LookAt(Fleet.ChannelOf((i % 25 * 20) + 1 + (i % 17)));
            do
            {
                yield return Soon();
            }
            while (!HasMessages());
            // up through a few screens, so that their pictures are asked for and shown too
            for (int frame = 0; frame < 40; frame++)
            {
                Node view = List;
                app.Page.Dispatch(new ScrollWheelEvent(new Point(view.WindowPosition.X + 200, view.WindowPosition.Y + 200), new Point(0, 90), Precise: true));
                yield return Soon();
            }
        }

        foreach (bool more in Pause(3))
        {
            yield return more;
        }

        Say($"{Footprint / 1e6,8:N0} MB  after {Visits} channels with their pictures (limit 290), as the system counts it; {Environment.WorkingSet / 1e6:N0} resident");
        // the graphics driver gives most of what it holds back some seconds after the last frame, so whether anything moves decides what is counted
        app.Page.Dispatch(new MouseMoveEvent(new Point(-10, -10)));
        foreach (bool still in new[] { false, true })
        {
            if (still)
            {
                Fleet.LookAt(Still());
            }

            long frames = 0;
            foreach (double seconds in new[] { 2.0, 10.0 })
            {
                frames = FramesDrawn;
                foreach (bool more in Pause(seconds))
                {
                    yield return more;
                }
            }

            Say($"{Footprint / 1e6,8:N0} MB  ten seconds later, {(still ? "in a channel where nothing moves" : "in the same channel")}; {FramesDrawn - frames} frames in that time");
        }

        var info = GC.GetGCMemoryInfo();
        Say($"            {GC.GetTotalMemory(false) / 1e6:N0} MB of objects, {info.TotalCommittedBytes / 1e6:N0} MB held for them; {Fleet.Pictures.Count} pictures of {Fleet.Pictures.Bytes / 1e6:N0} MB");
        foreach (int generation in new[] { 0, 1, 2, 3, 4 })
        {
            var of = info.GenerationInfo[generation];
            Say($"            {(generation < 3 ? "generation " + generation : generation == 3 ? "large objects" : "pinned objects")}: {of.SizeAfterBytes / 1e6:N0} MB, {of.FragmentationAfterBytes / 1e6:N0} of them gaps");
        }

        GC.Collect();
        Say($"            {GC.GetTotalMemory(true) / 1e6:N0} MB of objects once collected");
    }

    IEnumerable<bool> Rest()
    {
        foreach (bool moving in new[] { true, false })
        {
            if (!moving)
            {
                // nobody has said anything with a moving picture where its last messages are few and only words
                Fleet.LookAt(Still());
            }

            // a message under the pointer shows its buttons, and one of their emoji moves
            app.Page.Dispatch(new MouseMoveEvent(new Point(-10, -10)));

            foreach (bool more in Pause(4))
            {
                yield return more;
            }

            var process = Process.GetCurrentProcess();
            long frames = FramesDrawn, from = Stopwatch.GetTimestamp();
            var busy = process.TotalProcessorTime;
            var over = Signal(false);
            After(each, () =>
            {
                over.Value = true;
                app.RequestFrame();
            });
            while (!over.Peek())
            {
                yield return true;
            }

            var took = Stopwatch.GetElapsedTime(from);
            process.Refresh();
            Say($"{(process.TotalProcessorTime - busy) / took * 100,8:N2} %   of a core at rest for {took.TotalSeconds:N0} s, {(moving ? "with the channel's moving emoji in view" : "with nothing in view that moves (limit 0)")}; {FramesDrawn - frames} frames");
        }
    }

    /// <summary>The channel that goes on longest, from its last message back, without anything that moves. The frames drawn tell whether that fills the window.</summary>
    ChannelState Still()
    {
        var world = new World(1, WorldSize.Full);
        int StillFor(ChannelState channel)
        {
            int count = channel.Shape.Count, still = 0;
            while (still < Math.Min(count, 60) && !Moves(world.Message(channel.Shape.Id, count - 1 - still, default)))
            {
                still++;
            }

            return still;
        }

        var stillest = Enumerable.Range(1, world.Channels - 1).Select(Fleet.ChannelOf).Where(static c => !c.Shape.Voice).MaxBy(StillFor)!;
        Say($"            {stillest.Shape.Name} of community {stillest.Community.Shape.Id}: nothing moves in its last {StillFor(stillest)} messages");
        return stillest;

        static bool Moves(Message m) => m.Picture is { Media.Kind: not MediaKind.Photo }
            || m.Pieces.Any(static p => p.Kind == PieceKind.Emoji && World.IsAnimated(p.Id)) || m.Reactions.Any(static r => World.IsAnimated(r.Emoji));
    }

    /// <summary>What Activity Monitor calls the process's memory: with what the GPU holds for it, and without what it shares.</summary>
    public static unsafe long Footprint
    {
        get
        {
            if (!OperatingSystem.IsMacOS())
            {
                return Environment.WorkingSet;
            }

            // rusage_info_v2, whose tenth number, after a UUID of two, is ri_phys_footprint
            ulong* usage = stackalloc ulong[64];
            return proc_pid_rusage(Environment.ProcessId, 2, usage) == 0 ? (long)usage[9] : 0;
        }
    }

    [DllImport("/usr/lib/libproc.dylib")]
    static extern unsafe int proc_pid_rusage(int pid, int flavor, ulong* usage);

    /// <summary>Why nobody could see a window on the display now, if nobody could.</summary>
    static string? Unseen => !OperatingSystem.IsMacOS() ? null : CGDisplayIsAsleep(CGMainDisplayID()) != 0 ? "asleep" : Locked ? "locked" : null;

    static bool Locked
    {
        get
        {
            nint session = CGSessionCopyCurrentDictionary();
            if (session == 0)
            {
                return true;
            }

            const uint Ascii = 0x0600;
            nint key = CFStringCreateWithCString(0, "CGSSessionScreenIsLocked", Ascii);
            // there only while it is locked
            bool locked = CFDictionaryContainsKey(session, key) != 0;
            CFRelease(key);
            CFRelease(session);
            return locked;
        }
    }

    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern nint CGSessionCopyCurrentDictionary();

    [DllImport(CoreFoundation, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPStr)] string text, uint encoding);

    [DllImport(CoreFoundation)]
    static extern byte CFDictionaryContainsKey(nint dictionary, nint key);

    [DllImport(CoreFoundation)]
    static extern void CFRelease(nint thing);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern uint CGMainDisplayID();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern int CGDisplayIsAsleep(uint display);

    /// <summary>The value that a share of all are at or below.</summary>
    static double Of(List<double> all, double share)
    {
        if (all.Count == 0)
        {
            return double.NaN;
        }

        double[] sorted = [.. all.Order()];
        return sorted[Math.Max(0, (int)Math.Ceiling(share * sorted.Length) - 1)];
    }

    static void Say(FormattableString what) => Console.WriteLine(what.ToString(CultureInfo.InvariantCulture));
}
