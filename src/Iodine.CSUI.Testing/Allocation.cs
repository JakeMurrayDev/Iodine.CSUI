using System.Diagnostics;

namespace Iodine.CSUI.Testing;

/// <summary>
/// What steady steps allocate on the thread running them, for <see cref="TestWindow.CheckAllocations"/> and the
/// framework's own allocation tests: warmed up first, then measured over a window of steps.
/// </summary>
/// <remarks>
/// <see cref="GC.GetAllocatedBytesForCurrentThread"/> is exact for a thread working alone, but not while other threads
/// make large arrays, as the framework's tests running side by side do (10,000-row windows, decoded images). Now and then it
/// counts a step up to the 8 KB the GC hands a thread at a time, though the step allocated nothing more. A probe with
/// one thread making 24-byte strings and sixteen others making arrays found steps counted over, with no collection
/// during them, only while the others made large ones (up to 2 MB): by 40 B, and in some runs by over 7 KB. With the
/// sixteen making only small arrays, every step of 60 million counted 24 B. In the full suite a combo box typing "a"
/// was counted 2 to 8 KB over on about one step in 300,000, at any time, and the sizes never repeated. A window of
/// steps over its budget is therefore measured again, up to twice, and the least is kept: a step that allocates goes
/// over in every window, and the miscount, rare, doesn't come back in the next.
/// </remarks>
internal static class Allocation
{
    /// <summary>How many of the measured steps allocated, and how many bytes the first of them did.</summary>
    public readonly record struct Allocating(int Steps, long First);

    static readonly TimeSpan WarmUpTime = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Run <paramref name="step"/> at least <paramref name="count"/> times and for at least 400 ms, and return the
    /// index of the next step. Tiered compilation starts counting calls only after 100 ms without new tier-0 code,
    /// and the move to optimized code once allocated about 4.6 KB on the thread running the steps. Restyle frames
    /// take microseconds, so 120 of them finished before that and the gate counted it; with tiering off, or that
    /// delay set to 0, the bytes did not appear. Native AOT has no JIT, so an AOT app never sees them.
    /// </summary>
    public static int WarmUp(Action<int> step, int count)
    {
        long start = Stopwatch.GetTimestamp();
        int n = 0;
        while (n < count || Stopwatch.GetElapsedTime(start) < WarmUpTime)
        {
            step(n++);
        }

        return n;
    }

    /// <summary>
    /// What <paramref name="steps"/> steps from index <paramref name="from"/> allocate: measured again over the next
    /// steps, up to twice, while over <paramref name="budget"/>, and the least kept. The indices go on from window to
    /// window, so a step that alternates keeps alternating. Each window starts with a full collection and the finalizers
    /// after it. So what a collection lets go, such as the shared array pool's arrays when memory is short, is made again
    /// in every window and counted, and not only in a run where a collection happens to fall in all three.
    /// </summary>
    public static long Measure(Action<int> step, int from, int steps, long budget = 0) => Measure(step, from, steps, budget, out _);

    /// <summary>As <see cref="Measure(Action{int}, int, int, long)"/>, saying how many of the steps allocated.</summary>
    public static long Measure(Action<int> step, int from, int steps, long budget, out Allocating allocating)
    {
        long least = long.MaxValue;
        allocating = default;
        for (int window = 0; window < 3 && least > budget; window++, from += steps)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var found = default(Allocating);
            long start = GC.GetAllocatedBytesForCurrentThread(), before = start;
            for (int i = from; i < from + steps; i++)
            {
                step(i);
                long now = GC.GetAllocatedBytesForCurrentThread();
                if (now != before)
                {
                    found = found.Steps == 0 ? new Allocating(1, now - before) : found with { Steps = found.Steps + 1 };
                    before = now;
                }
            }

            if (before - start < least)
            {
                least = before - start;
                allocating = found;
            }
        }

        return least;
    }

    /// <summary>Warm up for <paramref name="warmUp"/> steps, then measure <paramref name="steps"/> steps.</summary>
    public static long Steady(Action<int> step, int warmUp, int steps, long budget = 0) =>
        Measure(step, WarmUp(step, warmUp), steps, budget);
}
