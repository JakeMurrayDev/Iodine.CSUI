using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Channels;

using Iodine.CSUI;

namespace Harbor.Probes;

/// <summary>
/// Two pieces of the framework's machinery, each as it is now, as plain .NET would do it and as a specialized
/// structure would, held to one contract and then timed. Nothing here is proposed for the product by being here.
/// </summary>
public static class Profiles
{
    public static int Run(string[] args)
    {
        string only = args.Length > 0 ? args[0] : "";
        int broken = 0;
        if (only is "" or "contract") { broken = Contracts(); }
        if (only is "" or "collections") { Collections(); }
        if (only is "" or "posts") { Posts(); }
        return broken;
    }

    // ---- Temporary layout storage: nested runs of items, taken and given back in stack order --------------------

    [StructLayout(LayoutKind.Sequential, Size = 88)]
    struct Item
    {
        public float Main, Grow;
        public int Node;
    }

    interface IScratch : IDisposable
    {
        Span<Item> Take(int count, out int mark);
        void Give(int mark);
    }

    /// <summary>What FlexLayout does: one array with a top, doubled when it is full.</summary>
    sealed class GrowingStack : IScratch
    {
        Item[] _items = new Item[64];
        int _top;

        public Span<Item> Take(int count, out int mark)
        {
            mark = _top;
            if (_top + count > _items.Length)
            {
                Array.Resize(ref _items, Math.Max(_top + count, _items.Length * 2));
            }

            _top += count;
            return _items.AsSpan(mark, count);
        }

        public void Give(int mark) => _top = mark;
        public void Dispose() { }
    }

    /// <summary>Plain .NET: a rented array for each run.</summary>
    sealed class Pooled : IScratch
    {
        readonly Stack<Item[]> _rented = new();

        public Span<Item> Take(int count, out int mark)
        {
            mark = _rented.Count;
            var array = ArrayPool<Item>.Shared.Rent(count);
            _rented.Push(array);
            return array.AsSpan(0, count);
        }

        public void Give(int mark)
        {
            while (_rented.Count > mark)
            {
                ArrayPool<Item>.Shared.Return(_rented.Pop());
            }
        }

        public void Dispose() => Give(0);
    }

    /// <summary>Plain .NET without care: a new array for each run.</summary>
    sealed class Fresh : IScratch
    {
        public Span<Item> Take(int count, out int mark) { mark = 0; return new Item[count]; }
        public void Give(int mark) { }
        public void Dispose() { }
    }

    /// <summary>Specialized: one native block of a fixed size that refuses when it is full.</summary>
    sealed unsafe class FixedArena(int capacity) : IScratch
    {
        readonly Item* _items = (Item*)NativeMemory.Alloc((nuint)capacity, (nuint)sizeof(Item));
        int _top;

        public Span<Item> Take(int count, out int mark)
        {
            mark = _top;
            if (_top + count > capacity)
            {
                throw new InsufficientExecutionStackException($"the arena holds {capacity} items");
            }

            _top += count;
            return new Span<Item>(_items + mark, count);
        }

        public void Give(int mark) => _top = mark;
        public void Dispose() => NativeMemory.Free(_items);
    }

    static float Walk(IScratch scratch, int depth, int fan)
    {
        var items = scratch.Take(fan, out int mark);
        try
        {
            for (int i = 0; i < fan; i++)
            {
                items[i] = new Item { Node = i, Grow = 1, Main = depth > 0 ? Walk(scratch, depth - 1, fan) : i };
            }

            float sum = 0;
            foreach (ref var item in items)
            {
                sum += item.Main / fan + item.Node * item.Grow;
            }

            return sum;
        }
        finally { scratch.Give(mark); }
    }

    // ---- Posts from other threads -------------------------------------------------------------------------------

    /// <summary>Takes a run of a random length, lets random ones inside it come, go and throw, then checks its own.</summary>
    static bool Replayed(IScratch scratch, Random random, int depth)
    {
        var run = scratch.Take(random.Next(1, 64), out int mark);
        try
        {
            int key = random.Next();
            for (int i = 0; i < run.Length; i++) { run[i] = new Item { Node = key + i }; }
            for (int inside = depth == 6 ? 0 : random.Next(0, 4); inside > 0; inside--)
            {
                try
                {
                    if (!Replayed(scratch, random, depth + 1)) { return false; }
                }
                catch (FormatException) { }
            }

            for (int i = 0; i < run.Length; i++)
            {
                if (run[i].Node != key + i) { return false; }
            }

            return depth == 0 || random.Next(10) > 0 ? true : throw new FormatException();
        }
        finally { scratch.Give(mark); }
    }

    readonly record struct Work(SendOrPostCallback Callback, object? State);

    /// <summary>Posts, posts made by posts, and passes, in a random order, against a list that does the same in plain sight.</summary>
    static bool Replayed(IQueue queue, Random random)
    {
        List<int> ran = [], expected = [];
        var model = new Queue<(int Id, int Children)>();
        int next = 0;
        void Post(int children)
        {
            int id = next++;
            queue.Post(_ => { ran.Add(id); for (int i = 0; i < children; i++) { Post(0); } }, null);
        }

        int modelNext = 0;
        void Pass()
        {
            queue.Drain();
            for (int n = model.Count; n > 0; n--)
            {
                var (id, children) = model.Dequeue();
                expected.Add(id);
                for (int i = 0; i < children; i++) { model.Enqueue((modelNext++, 0)); }
            }
        }

        for (int step = 0; step < 200; step++)
        {
            if (random.Next(5) == 0) { Pass(); continue; }
            int children = random.Next(4) == 0 ? random.Next(1, 4) : 0;
            Post(children);
            model.Enqueue((modelNext++, children));
        }

        Pass();
        Pass();
        return model.Count == 0 && ran.SequenceEqual(expected);
    }

    interface IQueue
    {
        bool Post(SendOrPostCallback callback, object? state);
        int Drain();
    }

    /// <summary>The framework's own dispatcher, through its public API.</summary>
    sealed class Current : IQueue
    {
        readonly Dispatcher _dispatcher = Dispatcher.Current;
        public bool Post(SendOrPostCallback callback, object? state) { _dispatcher.Post(callback, state); return true; }
        public int Drain() => _dispatcher.RunDue();
    }

    /// <summary>
    /// Plain .NET: an unbounded channel. Declaring its one reader would make it faster, but that kind cannot count what
    /// it holds, and a pass has to know where it ends so that work posted by work waits for the next one.
    /// </summary>
    sealed class Channeled : IQueue
    {
        readonly Channel<Work> _channel = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = false });
        public bool Post(SendOrPostCallback callback, object? state) => _channel.Writer.TryWrite(new Work(callback, state));

        public int Drain()
        {
            int n = _channel.Reader.Count, ran = 0;
            for (; ran < n && _channel.Reader.TryRead(out var w); ran++)
            {
                w.Callback(w.State);
            }

            return ran;
        }
    }

    /// <summary>Specialized: a bounded ring for many writers and one reader, which refuses when it is full.</summary>
    sealed class Ring : IQueue
    {
        struct Cell { public long Turn; public Work Work; }

        readonly Cell[] _cells;
        readonly int _mask;
        long _tail;
        long _head;

        public Ring(int capacity)
        {
            _cells = new Cell[capacity];
            _mask = capacity - 1;
            for (int i = 0; i < capacity; i++)
            {
                _cells[i].Turn = i;
            }
        }

        public bool Post(SendOrPostCallback callback, object? state)
        {
            long at = Volatile.Read(ref _tail);
            while (true)
            {
                ref var cell = ref _cells[at & _mask];
                long behind = Volatile.Read(ref cell.Turn) - at;
                if (behind < 0)
                {
                    return false;
                }

                if (behind == 0 && Interlocked.CompareExchange(ref _tail, at + 1, at) == at)
                {
                    cell.Work = new Work(callback, state);
                    Volatile.Write(ref cell.Turn, at + 1);
                    return true;
                }

                at = Volatile.Read(ref _tail);
            }
        }

        public int Drain()
        {
            long end = Volatile.Read(ref _tail);
            int ran = 0;
            while (_head < end)
            {
                ref var cell = ref _cells[_head & _mask];
                if (Volatile.Read(ref cell.Turn) != _head + 1)
                {
                    break;
                }

                var work = cell.Work;
                cell.Work = default;
                Volatile.Write(ref cell.Turn, _head + _cells.Length);
                _head++;
                ran++;
                work.Callback(work.State);
            }

            return ran;
        }
    }

    // ---- One contract for each kind -----------------------------------------------------------------------------

    static int Contracts()
    {
        int broken = 0;
        (string, Func<IScratch>)[] scratches = [("growing stack (now)", static () => new GrowingStack()), ("ArrayPool", static () => new Pooled()), ("new array", static () => new Fresh()), ("fixed arena, 4096", static () => new FixedArena(4096))];
        (string, Func<IQueue>)[] queues = [("Dispatcher (now)", static () => new Current()), ("Channel", static () => new Channeled()), ("ring, 1024", static () => new Ring(1024))];
        Console.WriteLine("\nContract: temporary layout storage");
        foreach (var (name, make) in scratches)
        {
            Check(name, "a nested run leaves the run around it as it was", () => { using var s = make(); return Nested(s, 4); });
            Check(name, "a run keeps its values when one inside it makes the store grow", () => { using var s = make(); return Nested(s, 3000); });
            Check(name, "an exception part-way gives every run back", () =>
            {
                using var s = make();
                for (int i = 0; i < 2000; i++)
                {
                    s.Take(8, out int mark);
                    try { throw new FormatException(); }
                    catch (FormatException) { s.Give(mark); }
                }

                return Nested(s, 4);
            });
            Check(name, "1,000 seeded trees of takes, returns and throws leave every run's values alone", () =>
            {
                for (int seed = 0; seed < 1000; seed++)
                {
                    using var s = make();
                    if (!Replayed(s, new Random(seed), 0)) { Console.WriteLine($"       seed {seed}"); return false; }
                }

                return true;
            });
            Check(name, "a window of any size lays out", () => { using var s = make(); return Nested(s, 100_000); });
        }

        Console.WriteLine("\nContract: posts from other threads");
        foreach (var (name, make) in queues)
        {
            Check(name, "each thread's posts run in order, none lost, none twice", () => Ordered(make(), threads: 4, posts: 20_000, retry: true));
            Check(name, "work posted by work waits for the next pass", () =>
            {
                var q = make();
                int ran = 0;
                q.Post(_ => { ran++; q.Post(_ => ran++, null); }, null);
                q.Drain();
                int first = ran;
                q.Drain();
                return first == 1 && ran == 2;
            });
            Check(name, "500 seeded runs of posts, nested posts and passes match a plain list", () =>
            {
                for (int seed = 0; seed < 500; seed++)
                {
                    if (!Replayed(make(), new Random(seed))) { Console.WriteLine($"       seed {seed}"); return false; }
                }

                return true;
            });
            Check(name, "a burst with the window busy is kept whole without the caller checking", () => Ordered(make(), threads: 1, posts: 50_000, retry: false));
        }

        return broken;

        void Check(string name, string claim, Func<bool> test)
        {
            bool ok;
            string why = "";
            try { ok = test(); }
            catch (Exception e) { ok = false; why = " (" + e.GetType().Name + ": " + e.Message + ")"; }
            Console.WriteLine($"{(ok ? "holds" : "FAILS")}  {name,-22} {claim}{why}");
            broken += !ok && name.Contains("now", StringComparison.Ordinal) ? 1 : 0;
        }

        static bool Nested(IScratch s, int inner)
        {
            var outer = s.Take(3, out int mark);
            outer[0].Node = 7;
            outer[2].Node = 9;
            var run = s.Take(inner, out int within);
            run.Fill(new Item { Node = -1 });
            s.Give(within);
            bool kept = outer[0].Node == 7 && outer[2].Node == 9;
            outer[1].Node = 8;
            kept &= outer[0].Node + outer[1].Node + outer[2].Node == 24;
            s.Give(mark);
            return kept;
        }

        static bool Ordered(IQueue q, int threads, int posts, bool retry)
        {
            int[] last = new int[threads];
            bool right = true;
            int done = 0;
            SendOrPostCallback run = state =>
            {
                var (thread, n) = ((int, int))state!;
                right &= n == last[thread] + 1;
                last[thread] = n;
            };
            var writers = Enumerable.Range(0, threads).Select(t => new Thread(() =>
            {
                for (int i = 1; i <= posts; i++)
                {
                    object state = (t, i);
                    while (!q.Post(run, state) && retry)
                    {
                        Thread.Yield();
                    }
                }

                Interlocked.Increment(ref done);
            })).ToList();
            writers.ForEach(static w => w.Start());
            if (!retry)
            {
                writers.ForEach(static w => w.Join());
            }

            while (Volatile.Read(ref done) < threads)
            {
                q.Drain();
            }

            while (q.Drain() > 0) { }
            return right && last.All(n => n == posts);
        }
    }

    // ---- Timings ------------------------------------------------------------------------------------------------

    static void Collections()
    {
        Console.WriteLine("\nTemporary layout storage: 4,681 nested runs of 8 items a pass (each warmed for a second, then 400 samples taken in turn)");
        Console.WriteLine($"{"how",-24} {"median",8} {"p95",8} {"worst",11} {"B a pass",10} {"B to warm",11}");
        var all = new (string Name, IScratch Scratch, List<double> Us, long[] Bytes)[] { ("growing stack (now)", new GrowingStack(), [], new long[2]), ("ArrayPool", new Pooled(), [], new long[2]), ("new array", new Fresh(), [], new long[2]), ("fixed arena", new FixedArena(4096), [], new long[2]) };
        foreach (var (_, scratch, _, bytes) in all)
        {
            long cold = GC.GetAllocatedBytesForCurrentThread();
            Walk(scratch, 4, 8);
            bytes[0] = GC.GetAllocatedBytesForCurrentThread() - cold;
            long end = Environment.TickCount64 + 1000;
            while (Environment.TickCount64 < end)
            {
                Walk(scratch, 4, 8);
            }
        }

        for (int i = 0; i < 400; i++)
        {
            foreach (var (_, scratch, us, bytes) in all)
            {
                long before = GC.GetAllocatedBytesForCurrentThread(), clock = Stopwatch.GetTimestamp();
                Walk(scratch, 4, 8);
                double took = Stopwatch.GetElapsedTime(clock).TotalMicroseconds;
                bytes[1] += GC.GetAllocatedBytesForCurrentThread() - before;
                us.Add(took);
            }
        }

        foreach (var (name, scratch, us, bytes) in all)
        {
            Console.WriteLine($"{name,-24} {Measure.Spread(us, "µs")} {bytes[1] / 400,10:n0} {bytes[0],11:n0}");
            scratch.Dispose();
        }
    }

    static void Posts()
    {
        Console.WriteLine("\nPosts of a cached callback with its state, drained by this thread as they come (40 warm-ups, 60 samples of 100,000 posts)");
        Console.WriteLine($"{"how",-24} {"threads",7} {"median",8} {"p95",8} {"worst",14} {"B a post",9} {"refused",9}");
        foreach (int threads in new[] { 1, 4 })
        {
            foreach (var (name, make) in new (string, Func<IQueue>)[] { ("Dispatcher (now)", static () => new Current()), ("Channel", static () => new Channeled()), ("ring, 1024", static () => new Ring(1024)) })
            {
                var q = make();
                var ns = new List<double>();
                long bytes = 0, refused = 0;
                for (int sample = -40; sample < 60; sample++)
                {
                    const int Total = 100_000;
                    int each = Total / threads, ran = 0;
                    long before = GC.GetTotalAllocatedBytes(precise: true);
                    long no = 0;
                    using var go = new ManualResetEventSlim();
                    SendOrPostCallback count = state => ((StrongBox<int>)state!).Value++;
                    var box = new StrongBox<int>();
                    var writers = new Thread[threads];
                    for (int t = 0; t < threads; t++)
                    {
                        writers[t] = new Thread(() =>
                        {
                            go.Wait();
                            for (int i = 0; i < each; i++)
                            {
                                while (!q.Post(count, box))
                                {
                                    Interlocked.Increment(ref no);
                                    Thread.Yield();
                                }
                            }
                        });
                        writers[t].Start();
                    }

                    long clock = Stopwatch.GetTimestamp();
                    go.Set();
                    while ((ran = box.Value) < Total)
                    {
                        q.Drain();
                    }

                    double took = Stopwatch.GetElapsedTime(clock).TotalNanoseconds / Total;
                    foreach (var w in writers)
                    {
                        w.Join();
                    }

                    if (sample >= 0)
                    {
                        ns.Add(took);
                        bytes += GC.GetTotalAllocatedBytes(precise: true) - before;
                        refused += no;
                    }
                }

                Console.WriteLine($"{name,-24} {threads,7} {Measure.Spread(ns, "ns/post")} {bytes / 60.0 / 100_000,9:0.00} {refused / 60,9:n0}");
            }
        }

        Console.WriteLine("\nWhat one post costs its caller, by how it is written (10,000 each, no other threads)");
        var d = Dispatcher.Current;
        var target = new StrongBox<int>();
        Cost("Post(static callback, state)", () => d.Post(static s => ((StrongBox<int>)s!).Value++, target));
        Cost("Post(() => captures)", () => { int n = target.Value; d.Post(() => target.Value = n + 1); });
        Cost("InvokeAsync(() => captures)", () => { int n = target.Value; _ = d.InvokeAsync(() => target.Value = n + 1); });

        void Cost(string name, Action post)
        {
            for (int i = 0; i < 20_000; i++)
            {
                post();
                d.RunDue();
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread(), clock = Stopwatch.GetTimestamp();
            for (int i = 0; i < 10_000; i++)
            {
                post();
                d.RunDue();
            }

            double each = Stopwatch.GetElapsedTime(clock).TotalNanoseconds / 10_000;
            Console.WriteLine($"{name,-34} {each,8:0} ns {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 10_000,6} B");
        }
    }
}
