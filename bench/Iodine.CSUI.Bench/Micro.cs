using System.Diagnostics;

namespace Iodine.CSUI.Bench;

/// <summary>Shared pieces of the micro-benchmarks: a timer of single operations and a host with no GPU.</summary>
static class Micro
{
    /// <summary>Runs the CPU side of a frame (layout, paint, scene sort) and skips the GPU.</summary>
    public sealed class CpuHost(TextSystem text) : IRenderHost
    {
        public Size LogicalSize => new(1280, 800);
        public float ScaleFactor => 2f;
        public TextSystem Text => text;
        public Iodine.CSUI.Rendering.GpuFrameStats Present(Scene scene) => default;
    }

    /// <summary>
    /// Median µs per call over batches, and bytes allocated per call once warm. Warm-up runs at least
    /// <paramref name="warmup"/> calls and at least half a second: tiered compilation optimizes a method only after
    /// 30 calls and 100 ms without new unoptimized code, so a few dozen calls of a slow operation would be timed
    /// before it is. (A 1,000-node accessibility tree measured 467 µs with count-only warm-up, 169 µs warm.)
    /// </summary>
    /// <summary>
    /// The last <see cref="Time"/>'s bytes over all its timed calls, and how many calls: an allocation check needs the
    /// total, since bytes per call round down (one 24 B array every 100 calls shows as 0 B per call).
    /// </summary>
    public static long LastTotalBytes, LastOps;

    public static (double Us, long Bytes) Time(Action op, int iterations, int warmup = 200)
    {
        WarmUp(op, warmup);
        Cpu.SpinUp();
        const int Batches = 21;
        int perBatch = Math.Max(1, iterations / Batches);
        var samples = new double[Batches];
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int b = 0; b < Batches; b++)
        {
            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < perBatch; i++)
            {
                op();
            }

            samples[b] = Stopwatch.GetElapsedTime(t0).TotalMicroseconds / perBatch;
        }
        long total = GC.GetAllocatedBytesForCurrentThread() - a0;
        LastTotalBytes = total;
        LastOps = Batches * perBatch;
        long bytes = total / (Batches * perBatch);
        Array.Sort(samples);
        return (samples[Batches / 2], bytes);
    }

    /// <summary>Run <paramref name="op"/> at least <paramref name="calls"/> times and for at least half a second.</summary>
    public static void WarmUp(Action op, int calls)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < calls || Stopwatch.GetElapsedTime(start).TotalMilliseconds < 500; i++)
        {
            op();
        }
    }
}
