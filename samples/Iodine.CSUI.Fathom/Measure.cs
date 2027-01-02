using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// What a person would notice of a repository in a real window: <c>--measure FOLDER</c>. How long it takes to show, from
/// the start of the process; how long the diff of the newest commit takes once it is chosen; how many refreshes of the
/// display go by without a frame while the history and that diff scroll; and how long an input takes to reach the screen.
/// A time is taken once the frame that shows it has been handed to the display.
/// </summary>
/// <param name="app">The app.</param>
/// <param name="opening">The repository.</param>
/// <param name="each">How long to scroll the history, scroll the diff, and give input.</param>
sealed class Measure(App app, Opening opening, TimeSpan each)
{
    const int Choices = 5;

    readonly List<(string What, long At)> _times = [];
    readonly Queue<(string What, Func<bool> Shown)> _wanted = new();
    AppWindow _window = null!;
    IEnumerator<bool> _script = null!;

    /// <summary>What the process returns: 0 once everything has been measured.</summary>
    public int Result { get; private set; } = 1;

    History History => _window.Workspace!.History;

    public bool Start()
    {
        if (DisplayAsleep)
        {
            Console.Error.WriteLine("the display is asleep, and would take frames when it likes: wake it and keep it awake, with caffeinate -d for one");
            return false;
        }

        if (app.Open(opening) is { } problem)
        {
            Console.Error.WriteLine(problem);
            return false;
        }

        _window = app.Windows[0];
        var diff = History.Diff;
        _wanted.Enqueue(("the window shows", static () => true));
        _wanted.Enqueue(("the first commits show", () => History.Read > 0));
        _wanted.Enqueue(("the newest commit's diff shows its first lines", () => diff.Read > 0));
        _wanted.Enqueue(("the diff is whole", () => diff.Read > 0 && !diff.Reading.Peek()));
        _wanted.Enqueue(("the history is whole", () => History.Read > 0 && !History.Reading.Peek()));
        _script = Script().GetEnumerator();
        _window.Platform.Frame += () =>
        {
            for (int left = _wanted.Count; left > 0; left--)
            {
                var (what, shown) = _wanted.Dequeue();
                if (shown())
                {
                    _times.Add((what, Stopwatch.GetTimestamp()));
                }
                else
                {
                    _wanted.Enqueue((what, shown));
                }
            }

            if (_wanted.Count == 0 && !_script.MoveNext())
            {
                Platform.Quit();
            }
        };
        return true;
    }

    /// <summary>What is done after the launch. It goes on once a frame, after the frame has been handed to the display.</summary>
    IEnumerable<bool> Script()
    {
        SayLaunch();
        if (each <= TimeSpan.Zero)
        {
            Result = 0;
            yield break;
        }

        // the diff of the newest commit, from the moment it is chosen
        var waits = new List<double>();
        for (int i = 0; i < Choices; i++)
        {
            foreach (int row in new[] { i + 3, 0 })
            {
                long chosen = Stopwatch.GetTimestamp();
                string hash = History.Log.HashOf(row);
                History.GoTo(hash);
                while (History.Details?.Hash != hash || (History.Files.Files.Count > 0 && (History.Diff.Commit != hash || History.Diff.Read == 0)))
                {
                    yield return Soon();
                }

                if (row == 0)
                {
                    waits.Add(Stopwatch.GetElapsedTime(chosen).TotalMilliseconds);
                }

                while (History.Diff.Reading.Peek())
                {
                    yield return Soon();
                }
            }
        }

        waits.Sort();
        Say($"{waits[Choices / 2],8:N0} ms  from choosing the newest commit to the first lines of its diff, the longest of {Choices} {waits[^1]:N0}");
        foreach (bool more in Scroll("the history", (VirtualList<int>)History.Table.Layout!))
        {
            yield return more;
        }

        foreach (bool more in Scroll("the diff", (VirtualList<int>)History.Diff.Selection.Layout!))
        {
            yield return more;
        }

        foreach (bool more in Input((VirtualList<int>)History.Table.Layout!, (VirtualList<int>)History.Diff.Selection.Layout!))
        {
            yield return more;
        }

        SayMemory();
        if (DisplayAsleep)
        {
            Say($"the display went to sleep meanwhile: none of this counts");
            yield break;
        }

        Result = 0;
    }

    /// <summary>The processor time this thread has used, in nanoseconds: its waits for the display aren't in it.</summary>
    static long Worked => OperatingSystem.IsMacOS() ? (long)ThreadTime(ClockThreadProcessorTime) : 0;

    const int ClockThreadProcessorTime = 16;

    [DllImport("/usr/lib/libSystem.dylib", EntryPoint = "clock_gettime_nsec_np")]
    static extern ulong ThreadTime(int clock);

    static bool DisplayAsleep => OperatingSystem.IsMacOS() && CGDisplayIsAsleep(CGMainDisplayID()) != 0;

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern uint CGMainDisplayID();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    static extern int CGDisplayIsAsleep(uint display);

    /// <summary>Goes on at the next pass of the loop, whether or not anything changes what shows until then.</summary>
    bool Soon()
    {
        _window.Platform.RequestFrame();
        return true;
    }

    static Point Middle(Node view)
    {
        var (at, box) = (view.WindowPosition, view.Layout);
        return new Point(at.X + (box.Width / 2), at.Y + (box.Height / 2));
    }

    void Wheel(Point at, float by) => _window.Page.Dispatch(new ScrollWheelEvent(at, new Point(0, by), Precise: true));

    /// <summary>Scrolls at every frame, slowly and up to 600 points a frame, down and up again, as a finger that keeps flinging does.</summary>
    IEnumerable<bool> Scroll(string what, VirtualList<int> list)
    {
        var at = Middle(list);
        list.ScrollToIndex(list.Rendered.End + 200, ScrollAlign.Center);
        long began = Stopwatch.GetTimestamp(), start = 0, allocated = 0, last = 0;
        int collected = 0;
        var gaps = new List<double>((int)(each.TotalSeconds * 260) + 1024);
        // what this thread spent on each frame tells a frame that took long from one the system took late
        var spent = new List<double>(gaps.Capacity);
        long worked = Worked;
        // its first second reaches every speed once, which is when what is reused grows to its size
        for (int i = 0; start == 0 || Stopwatch.GetElapsedTime(start) < each; i++)
        {
            if (start == 0 && Stopwatch.GetElapsedTime(began) > TimeSpan.FromSeconds(4))
            {
                (start, allocated, collected) = (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread(), GC.CollectionCount(0));
                (last, worked) = (start, Worked);
            }

            Wheel(at, 300 * (1 - MathF.Cos(i / 60f)) * (i / 377 % 2 == 0 ? -1 : 1));
            yield return Soon();
            if (start != 0)
            {
                long now = Stopwatch.GetTimestamp();
                gaps.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
                last = now;
                long until = Worked;
                spent.Add((until - worked) / 1e6);
                worked = until;
            }
        }

        long used = GC.GetAllocatedBytesForCurrentThread() - allocated;
        collected = GC.CollectionCount(0) - collected;
        double period = gaps.Order().ElementAt(gaps.Count / 2);
        int missed = gaps.Sum(gap => gap > period * 1.5 ? (int)Math.Round(gap / period) - 1 : 0);
        Say($"scrolling {what} for {each.TotalSeconds:N0} s at {1000 / period:N0} Hz: {gaps.Count:N0} frames, {missed} missed, the longest wait {gaps.Max():N1} ms, {used:N0} bytes allocated, {collected} collections");
        if (OperatingSystem.IsMacOS())
        {
            string late = string.Join(", ", gaps.Zip(spent).Where(x => x.First > period * 1.5).Select(static x => string.Create(CultureInfo.InvariantCulture, $"{x.First:N1} ({x.Second:N1})")));
            Say($"  a frame took {spent.Order().ElementAt(spent.Count / 2):N1} ms of this thread's time at the median, {spent.Max():N1} at most; the waits over a refresh and a half, with the time spent in them: {(late.Length == 0 ? "none" : late)}");
        }
    }

    /// <summary>
    /// Gives an input every 30 to 70 ms from another thread, a wheel turn or an arrow key, each of which changes what shows.
    /// The diff moves at every frame meanwhile, so that an input waits for the display as it does in a window that is busy:
    /// one at rest hands its frame over at once, whenever the display then shows it.
    /// </summary>
    IEnumerable<bool> Input(VirtualList<int> list, VirtualList<int> moving)
    {
        var (at, beside) = (Middle(list), Middle(moving));
        History.GoTo(History.Log.HashOf(10));
        list.ScrollToIndex(0);
        ((Node)list).Focus();
        yield return Soon();
        var given = new List<long>(64);
        var waits = new List<double>((int)(each.TotalSeconds * 40));
        var ended = new CancellationTokenSource(each);
        var giver = new Thread(() =>
        {
            var random = new Random(11);
            for (int i = 0; !ended.IsCancellationRequested; i++)
            {
                Thread.Sleep(30 + random.Next(41));
                long now = Stopwatch.GetTimestamp();
                int step = i;
                Platform.Post(() =>
                {
                    given.Add(now);
                    if (step % 2 == 0)
                    {
                        Wheel(at, step % 4 == 0 ? -40 : 40);
                    }
                    else
                    {
                        _window.Page.Dispatch(new KeyDownEvent(step % 4 == 1 ? Key.Down : Key.Up, Modifiers.None));
                    }
                });
            }

            Platform.Post(_window.Platform.RequestFrame);
        }) { IsBackground = true };
        giver.Start();
        long drawn = UI.FramesDrawn;
        for (int i = 0; !ended.IsCancellationRequested; i++)
        {
            Wheel(beside, i % 60 < 30 ? -2 : 2);
            yield return Soon();
            if (UI.FramesDrawn != drawn)
            {
                drawn = UI.FramesDrawn;
                waits.AddRange(given.Select(static t => Stopwatch.GetElapsedTime(t).TotalMilliseconds));
                given.Clear();
            }
        }

        giver.Join();
        ended.Dispose();
        waits.Sort();
        double At(double share) => waits[(int)(share * (waits.Count - 1))];
        Say($"{waits.Count:N0} inputs in {each.TotalSeconds:N0} s reached the screen in {At(0.5):N1} ms at the median, {At(0.95):N1} at the 95th percentile, {At(1):N1} at most");
    }

    void SayLaunch()
    {
        // the clock of the day is asked only now: its first answer takes 10 ms, for the time zone
        var sinceStart = DateTime.Now - Process.GetCurrentProcess().StartTime;
        long now = Stopwatch.GetTimestamp();
        foreach (var (what, at) in _times.OrderBy(static t => t.At))
        {
            Say($"{(sinceStart - Stopwatch.GetElapsedTime(at, now)).TotalMilliseconds,8:N0} ms  {what}");
        }

        Say($"{History.Read:N0} commits, {History.Diff.Read:N0} lines of diff");
    }

    static void SayMemory()
    {
        GC.Collect();
        Say($"{GC.GetTotalMemory(true) / 1e6:N1} MB of objects, {Environment.WorkingSet / 1e6:N0} MB resident");
    }

    static void Say(FormattableString what) => Console.WriteLine(what.ToString(CultureInfo.InvariantCulture));
}
