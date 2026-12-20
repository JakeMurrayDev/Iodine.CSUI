using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Reactive;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Random graphs of signals, memos and effects, written to at random, where memos and effects throw on some values and
/// some effects dispose themselves partway through a run. After every write the graph's bookkeeping holds, every memo
/// gives what a model of it gives (a value, or the error), every effect has seen the latest values, and when each graph
/// is disposed every cleanup has run once and nothing is left. Throwing cleanups are not drawn: a cleanup that throws
/// still stops a disposal partway.
/// </summary>
public class ReactiveFuzzTests
{
    sealed class Fault(string message) : Exception(message);

    sealed class Sink : IErrorSink
    {
        public int Errors;

        public bool Report(Exception error)
        {
            Errors++;
            return true;
        }
    }

    enum Style { Catches, Escapes, Routed, DisposesItself }

    sealed class Watcher
    {
        public required Style Style;
        public required int A, B;
        public (bool Threw, int A, int B) Seen;
        public bool Gone;
        public int Runs;
        public Effect Handle;
    }

    readonly record struct Spec(int Kind, int A, int B, int C, bool Throws);

    sealed class Tally
    {
        public int Routed, Escaped, MemoErrors, SelfDisposals;
    }

    [Fact]
    public void Throwing_memos_and_effects_and_effects_that_dispose_themselves_leave_a_consistent_graph() => TestWindow.Run(() =>
    {
        var tally = new Tally();
        foreach (int seed in FuzzSeeds.Each(50))
        {
            RunSeed(seed, tally);
        }

        if (FuzzSeeds.Only != 0)
        {
            return;
        }

        tally.Routed.Should().BePositive("some effects' errors went to a boundary");
        tally.Escaped.Should().BePositive("some writes threw");
        tally.MemoErrors.Should().BePositive("some memos were read in error");
        tally.SelfDisposals.Should().BePositive("some effects disposed themselves");
    });

    static void RunSeed(int seed, Tally tally)
    {
        var rnd = new Random(seed);
        var g = Graph.Current;
        var before = Reactive.LiveCounts;
        const int signals = 6, memos = 12, effects = 12;
        var sigs = new Signal<int>[signals];
        for (int i = 0; i < signals; i++)
        {
            sigs[i] = Signal(rnd.Next(10));
        }

        var specs = new Spec[memos];
        var ms = new Memo<int>[memos];
        var watchers = new Watcher[effects];
        var cleanups = new Dictionary<int, int>();
        int nextToken = 0;
        var sink = new Sink();

        int Read(int i) => i < signals ? sigs[i].Value : ms[i - signals].Value;

        var owner = Root(o =>
        {
            for (int m = 0; m < memos; m++)
            {
                int limit = signals + m;
                var sp = specs[m] = new Spec(rnd.Next(3), rnd.Next(limit), rnd.Next(limit), rnd.Next(limit), rnd.Next(3) == 0);
                ms[m] = Memo(() =>
                {
                    int v = sp.Kind switch
                    {
                        0 => Read(sp.A) + Read(sp.B),
                        1 => Read(sp.A) % 2 == 0 ? Read(sp.B) : Read(sp.C),
                        _ => (Read(sp.A) - Read(sp.B)) / 3,
                    };
                    return sp.Throws && Math.Abs(v) % 7 == 3 ? throw new Fault("memo") : v;
                });
            }

            var routed = g.CreateOwner(o.Id, new Provided<IErrorSink>(ContextFrame.ErrorKey, sink));
            for (int e = 0; e < effects; e++)
            {
                var w = watchers[e] = new Watcher { Style = (Style)rnd.Next(4), A = rnd.Next(signals + memos), B = rnd.Next(signals + memos) };
                void Run()
                {
                    w.Runs++;
                    int token = nextToken++;
                    cleanups[token] = 0;
                    OnCleanup(() => cleanups[token]++);
                    if (w.Style is Style.Catches or Style.DisposesItself)
                    {
                        try { w.Seen = (false, Read(w.A), Read(w.B)); }
                        catch (Fault) { w.Seen = (true, 0, 0); }
                        if (w.Style == Style.DisposesItself && w.Runs > 1 && !w.Seen.Threw && (w.Seen.A + w.Seen.B) % 11 == 0)
                        {
                            w.Gone = true;
                            tally.SelfDisposals++;
                            w.Handle.Dispose();
                            _ = sigs[0].Value;
                            Effect(() => _ = sigs[1].Value);
                            _ = Memo(() => sigs[2].Value + 1).Value;
                        }

                        return;
                    }

                    try
                    {
                        int a = Read(w.A), b = Read(w.B);
                        w.Seen = (false, a, b);
                        if ((a + b) % 5 == 0)
                        {
                            throw new Fault("effect");
                        }
                    }
                    catch (Fault)
                    {
                        w.Seen = (true, 0, 0);
                        throw;
                    }
                }

                if (w.Style == Style.Routed)
                {
                    w.Handle = RunWithOwner(routed, () => Effect(Run));
                }
                else
                {
                    try { w.Handle = Effect(Run); }
                    catch (Fault) { }
                }
            }

            return o;
        });

        for (int step = 0; step < FuzzSeeds.Steps(200); step++)
        {
            try
            {
                Batch(() =>
                {
                    int writes = 1 + rnd.Next(3);
                    for (int k = 0; k < writes; k++)
                    {
                        sigs[rnd.Next(signals)].Value = rnd.Next(12);
                    }
                });
            }
            catch (Exception e) when (e is Fault or AggregateException)
            {
                tally.Escaped++;
            }

            g.Validate();
            var model = Model(sigs, specs);
            for (int m = 0; m < memos; m++)
            {
                var expected = model[signals + m];
                if (expected.Threw)
                {
                    tally.MemoErrors++;
                    ms[m].Invoking(x => x.Peek()).Should().Throw<Fault>($"memo {m} throws at seed {seed}, step {step}");
                }
                else
                {
                    ms[m].Peek().Should().Be(expected.Value, $"memo {m} at seed {seed}, step {step}");
                }
            }
            foreach (var w in watchers)
            {
                if (w.Gone)
                {
                    w.Handle.IsDisposed.Should().BeTrue($"an effect that disposed itself stays disposed (seed {seed}, step {step})");
                    continue;
                }

                var (a, b) = (model[w.A], model[w.B]);
                bool threw = a.Threw || b.Threw || (w.Style is Style.Escapes or Style.Routed && (a.Value + b.Value) % 5 == 0);
                w.Seen.Should().Be(threw ? (true, 0, 0) : (false, a.Value, b.Value), $"a {w.Style} effect has seen the latest values (seed {seed}, step {step})");
            }
        }

        tally.Routed += sink.Errors;
        owner.Dispose();
        g.Validate();
        Reactive.LiveCounts.Should().Be(before, $"seed {seed} leaves nothing behind");
        cleanups.Values.Should().AllSatisfy(n => n.Should().Be(1), $"every cleanup runs once (seed {seed})");
        var runs = watchers.Select(w => w.Runs).ToArray();
        foreach (var s in sigs)
        {
            s.Value++;
        }

        watchers.Select(w => w.Runs).Should().Equal(runs, $"nothing runs once its graph is disposed (seed {seed})");
    }

    static (bool Threw, int Value)[] Model(Signal<int>[] sigs, Spec[] specs)
    {
        var r = new (bool Threw, int Value)[sigs.Length + specs.Length];
        for (int i = 0; i < sigs.Length; i++)
        {
            r[i] = (false, sigs[i].Peek());
        }

        for (int m = 0; m < specs.Length; m++)
        {
            var sp = specs[m];
            var a = r[sp.A];
            (bool Threw, int Value) v;
            if (a.Threw)
            {
                v = a;
            }
            else if (sp.Kind == 1)
            {
                v = a.Value % 2 == 0 ? r[sp.B] : r[sp.C];
            }
            else
            {
                var b = r[sp.B];
                v = b.Threw ? b : (false, sp.Kind == 0 ? a.Value + b.Value : (a.Value - b.Value) / 3);
            }

            r[sigs.Length + m] = !v.Threw && sp.Throws && Math.Abs(v.Value) % 7 == 3 ? (true, 0) : v;
        }

        return r;
    }
}
