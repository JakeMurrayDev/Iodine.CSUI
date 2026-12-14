using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Reactive;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Roots and effects made and disposed at random, also from inside effects and from cleanups, checked step by step
/// against a small model with Solid's ownership rules. Disposing an owner disposes what it owns, newest first, then runs
/// its cleanups, newest first, and an owner already going is not disposed again. An effect whose source changed runs
/// again once, after the same teardown, unless an effect that owns it runs again first. A disposed effect never runs, an
/// untracked read subscribes to nothing, and a memo that computes the same value wakes no one. After every step the
/// runs and cleanups logged are exactly the ones the model expects, in its order; every handle says whether it is
/// disposed as the model does; every live effect has seen the latest values; and the live counts match the model's.
/// </summary>
public class OwnershipModelTests
{
    const int Signals = 5;
    const int Memos = 3;
    const int Sources = Signals + Memos;

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(40);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_making_and_disposing_follows_the_ownership_model(int seed) => TestWindow.Run(() =>
    {
        var walk = new Walk(seed);
        walk.Go(FuzzSeeds.Steps(300));
        walk.Reruns.Should().BePositive($"seed {seed} changed something an effect read");
    });

    [Fact]
    public void The_walks_reach_every_kind_of_disposal() => TestWindow.Run(() =>
    {
        int reruns = 0, selfDisposals = 0, fromCleanups = 0, againFromOwnCleanup = 0, ownRootFromEffect = 0, nested = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            var walk = new Walk(seed);
            walk.Go(300);
            reruns += walk.Reruns;
            selfDisposals += walk.SelfDisposals;
            fromCleanups += walk.FromCleanups;
            againFromOwnCleanup += walk.AgainFromOwnCleanup;
            ownRootFromEffect += walk.OwnRootFromEffect;
            nested += walk.NestedReruns;
        }

        reruns.Should().BePositive();
        selfDisposals.Should().BePositive("some effects disposed themselves as they ran again");
        fromCleanups.Should().BePositive("some cleanups disposed another root");
        againFromOwnCleanup.Should().BePositive("some cleanups disposed their own root again");
        ownRootFromEffect.Should().BePositive("some effects disposed the root they belong to as they first ran");
        nested.Should().BePositive("some changes reached an effect and one it owns at once");
    });

    readonly record struct Event(bool Run, int Id)
    {
        public override string ToString() => (Run ? "run " : "cleanup ") + Id;
    }

    sealed class Model
    {
        public required int Id;
        public required Model? Parent;
        public required int Depth;
        public bool IsRoot;
        public bool Live = true;
        public bool Going;
        public bool DisposesOnRerun;
        public Model? DisposesFirst;
        public int Runs;
        public List<Model> Children = new();
        public List<int> Cleanups = new();
        public List<int> Planned = new();
        public int[] Reads = [];
        public int[] Seen = [];
        public Owner Owner;
        public Effect Effect;

        public bool IsDisposed => IsRoot ? Owner.IsDisposed : Effect.IsDisposed;
    }

    sealed class Walk(int seed)
    {
        readonly Random _rng = new(seed);
        readonly List<Event> _log = new();
        readonly List<Model> _all = new();
        readonly Dictionary<int, int> _cleanupRuns = new();
        readonly Dictionary<int, Model?> _cleanupDisposes = new();
        readonly Signal<int>[] _signals = new Signal<int>[Signals];
        readonly Memo<int>[] _memos = new Memo<int>[Memos];
        int[] _values = new int[Signals];
        int _nextCleanup;

        public int Reruns, SelfDisposals, FromCleanups, AgainFromOwnCleanup, OwnRootFromEffect, NestedReruns;

        static int Mix(int a, int b, int c) => unchecked((a * 73_856_093) ^ (b * 19_349_663) ^ (c * 83_492_791));

        int Value(int[] values, int source) => source < Signals ? values[source] : values[source - Signals] / 2;

        int Read(int source) => source < Signals ? _signals[source].Value : _memos[source - Signals].Value;

        public void Go(int steps)
        {
            var g = Graph.Current;
            var start = Reactive.LiveCounts;
            for (int i = 0; i < Signals; i++)
            {
                _values[i] = _rng.Next(10);
                _signals[i] = Signal(_values[i]);
            }

            var memoRoot = Root(o =>
            {
                for (int m = 0; m < Memos; m++)
                {
                    int s = m;
                    _memos[m] = Memo(() => _signals[s].Value / 2);
                }

                Effect(() =>
                {
                    for (int s = 0; s < Sources; s++)
                    {
                        _ = Read(s);
                    }
                });
                return o;
            });
            var baseline = Reactive.LiveCounts;
            for (int step = 0; step < steps; step++)
            {
                string at = $"seed {seed}, step {step}";
                int firstNew = _all.Count;
                List<Event>? exact = new();
                List<List<Event>>? blocks = null;
                var roots = _all.Where(x => x.IsRoot && x.Live).ToList();
                int roll = _rng.Next(12);
                if (roots.Count == 0 || (roll < 2 && roots.Count < 8))
                {
                    NewRoot();
                }
                else if (roll == 2)
                {
                    var root = roots[_rng.Next(roots.Count)];
                    RunWithOwner(root.Owner, () => NewEffect(root, _rng.Next(8) == 0));
                }
                else if (roll < 7)
                {
                    blocks = Write(roll < 6);
                    exact = null;
                }
                else if (roll < 9)
                {
                    var root = roots[_rng.Next(roots.Count)];
                    Teardown(root, exact);
                    root.Owner.Dispose();
                }
                else if (roll == 9)
                {
                    var effects = _all.Where(x => !x.IsRoot && x.Live).ToList();
                    if (effects.Count > 0)
                    {
                        var e = effects[_rng.Next(effects.Count)];
                        Teardown(e, exact);
                        e.Effect.Dispose();
                    }
                }
                else
                {
                    OneShot(roots, exact);
                }

                g.Validate();
                Check(at, firstNew, exact, blocks, baseline);
            }

            foreach (var root in _all.Where(x => x.IsRoot && x.Live).OrderBy(_ => _rng.Next()).ToList())
            {
                if (!root.Live)
                {
                    continue;
                }

                var exact = new List<Event>();
                Teardown(root, exact);
                root.Owner.Dispose();
                Check($"seed {seed}, closing root {root.Id}", _all.Count, exact, null, baseline);
            }

            memoRoot.Dispose();
            g.Validate();
            _cleanupRuns.Should().AllSatisfy(c => c.Value.Should().Be(1, $"cleanup {c.Key} runs once (seed {seed})"));
            Reactive.LiveCounts.Should().Be(start, $"seed {seed} leaves nothing behind");
        }

        void Check(string at, int firstNew, List<Event>? exact, List<List<Event>>? blocks, (int Nodes, int Links, int Cleanups) baseline)
        {
            var actual = _log.Where(e => !(e.Run && e.Id >= firstNew)).ToList();
            string got = string.Join(", ", _log);
            if (exact is not null)
            {
                actual.Should().Equal(exact, $"{at}: the log was [{got}], the model expected [{string.Join(", ", exact)}]");
            }
            else
            {
                var pending = blocks!.ToList();
                int i = 0;
                while (i < actual.Count)
                {
                    var block = pending.FirstOrDefault(b => b[0] == actual[i]);
                    block.Should().NotBeNull($"{at}: {actual[i]} begins no run the model expected; the log was [{got}], the model expected [{string.Join(" | ", blocks!.Select(b => string.Join(", ", b)))}]");
                    actual.Skip(i).Take(block!.Count).Should().Equal(block, $"{at}: the log was [{got}]");
                    i += block.Count;
                    pending.Remove(block);
                }

                pending.Should().BeEmpty($"{at}: every effect the change reached runs again; the log was [{got}]");
            }

            _log.Clear();
            foreach (var m in _all)
            {
                m.IsDisposed.Should().Be(!m.Live, $"{at}: {(m.IsRoot ? "root" : "effect")} {m.Id} is {(m.Live ? "live" : "disposed")} in the model");
                if (m.Id >= firstNew && !m.IsRoot)
                {
                    m.Runs.Should().Be(1, $"{at}: new effect {m.Id} ran once");
                }

                if (m.Live && !m.IsRoot)
                {
                    for (int r = 0; r < m.Reads.Length; r++)
                    {
                        m.Seen[r].Should().Be(Value(_values, m.Reads[r]), $"{at}: effect {m.Id} has seen the latest value of source {m.Reads[r]}");
                    }
                }
            }

            _cleanupRuns.Values.Should().AllSatisfy(n => n.Should().BeLessThanOrEqualTo(1, $"{at}: no cleanup runs twice"));
            var live = Reactive.LiveCounts;
            live.Nodes.Should().Be(baseline.Nodes + _all.Count(x => x.Live), $"{at}: one graph node per live root and effect");
            live.Cleanups.Should().Be(baseline.Cleanups + _all.Where(x => x.Live).Sum(x => x.Cleanups.Count), $"{at}: one record per cleanup not yet run");
        }

        void NewRoot()
        {
            var m = new Model { Id = _all.Count, Parent = null, Depth = 0, IsRoot = true };
            _all.Add(m);
            var others = _all.Where(x => x.IsRoot && x.Live && x != m).ToList();
            int effects = 1 + _rng.Next(3);
            var flags = Enumerable.Range(0, effects).Select(_ => _rng.Next(8) == 0).ToArray();
            var cleanups = Enumerable.Range(0, _rng.Next(3)).Select(_ => _rng.Next(4) switch
            {
                2 => m,
                3 when others.Count > 0 => others[_rng.Next(others.Count)],
                _ => null,
            }).ToArray();
            m.Owner = Root(o =>
            {
                m.Owner = o;
                foreach (bool flag in flags)
                {
                    NewEffect(m, flag);
                }

                foreach (var target in cleanups)
                {
                    AddCleanup(m, target);
                }

                return o;
            });
        }

        Model NewEffect(Model parent, bool disposesOnRerun)
        {
            var m = new Model { Id = _all.Count, Parent = parent, Depth = parent.Depth + 1, DisposesOnRerun = disposesOnRerun };
            _all.Add(m);
            parent.Children.Add(m);
            m.Effect = Effect(() => Body(m));
            return m;
        }

        void AddCleanup(Model owner, Model? disposes)
        {
            int id = _nextCleanup++;
            owner.Cleanups.Add(id);
            _cleanupRuns[id] = 0;
            _cleanupDisposes[id] = disposes;
            OnCleanup(() =>
            {
                _log.Add(new Event(false, id));
                _cleanupRuns[id]++;
                if (disposes is not null)
                {
                    disposes.Owner.Dispose();
                }
            });
        }

        void Body(Model m)
        {
            m.Runs++;
            _log.Add(new Event(true, m.Id));
            if (m.DisposesFirst is { } target)
            {
                foreach (int id in m.Planned)
                {
                    RegisterPlanned(id);
                }

                if (target.IsRoot)
                {
                    target.Owner.Dispose();
                }
                else
                {
                    target.Effect.Dispose();
                }

                _ = Untrack(() => Read(0));
                if (!m.Live)
                {
                    Leftovers();
                }

                return;
            }

            if (m.DisposesOnRerun && m.Runs > 1)
            {
                m.Effect.Dispose();
                Leftovers();
                return;
            }

            var r = new Random(Mix(seed, m.Id, m.Runs));
            m.Children = new();
            m.Cleanups = new();
            var reads = new SortedSet<int>();
            for (int k = 1 + r.Next(2); k > 0; k--)
            {
                reads.Add(r.Next(Sources));
            }

            m.Reads = reads.ToArray();
            m.Seen = m.Reads.Select(Read).ToArray();
            int untracked = r.Next(Sources);
            if (r.Next(3) == 0 && !reads.Contains(untracked))
            {
                _ = Untrack(() => Read(untracked));
            }

            for (int c = r.Next(3); c > 0; c--)
            {
                AddCleanup(m, null);
            }

            if (m.Depth < 4)
            {
                for (int c = r.Next(m.Depth == 1 ? 3 : 2); c > 0; c--)
                {
                    NewEffect(m, r.Next(8) == 0);
                }
            }
        }

        void RegisterPlanned(int id)
        {
            OnCleanup(() =>
            {
                _log.Add(new Event(false, id));
                _cleanupRuns[id]++;
            });
        }

        void Leftovers()
        {
            _ = _signals[0].Value;
            Effect(() => _ = _signals[1].Value);
            _ = Memo(() => _signals[2].Value + 1).Value;
        }

        void OneShot(List<Model> roots, List<Event> exact)
        {
            var root = roots[_rng.Next(roots.Count)];
            var effects = _all.Where(x => !x.IsRoot && x.Live).ToList();
            Model target = _rng.Next(3) switch
            {
                0 => root,
                1 when effects.Count > 0 => effects[_rng.Next(effects.Count)],
                _ => roots[_rng.Next(roots.Count)],
            };
            var m = new Model { Id = _all.Count, Parent = root, Depth = 1, DisposesFirst = target };
            for (int c = _rng.Next(3); c > 0; c--)
            {
                int id = _nextCleanup++;
                _cleanupRuns[id] = 0;
                m.Planned.Add(id);
            }

            m.Cleanups = m.Planned.ToList();
            _all.Add(m);
            root.Children.Add(m);
            if (target == root)
            {
                OwnRootFromEffect++;
            }

            Teardown(target, exact);
            RunWithOwner(root.Owner, () => m.Effect = Effect(() => Body(m)));
        }

        List<List<Event>> Write(bool batch)
        {
            int writes = batch ? 1 + _rng.Next(3) : 1;
            var next = (int[])_values.Clone();
            var changes = new List<(int Signal, int Value)>();
            for (int k = 0; k < writes; k++)
            {
                int s = _rng.Next(Signals);
                next[s] += 1 + _rng.Next(3);
                changes.Add((s, next[s]));
            }

            var changed = Enumerable.Range(0, Sources).Where(s => Value(next, s) != Value(_values, s)).ToHashSet();
            var stale = _all.Where(x => x.Live && !x.IsRoot && x.Reads.Any(changed.Contains)).ToHashSet();
            var tops = stale.Where(x => !Above(x).Any(stale.Contains)).ToList();
            NestedReruns += stale.Count - tops.Count;
            Reruns += tops.Count;
            var blocks = new List<List<Event>>();
            foreach (var t in tops)
            {
                var block = new List<Event>();
                Clean(t, block);
                block.Add(new Event(true, t.Id));
                if (t.DisposesOnRerun)
                {
                    t.Live = false;
                    t.Reads = [];
                    SelfDisposals++;
                }

                blocks.Add(block);
            }

            _values = next;
            if (batch)
            {
                Batch(() =>
                {
                    foreach (var (s, v) in changes)
                    {
                        _signals[s].Value = v;
                    }
                });
            }
            else
            {
                foreach (var (s, v) in changes)
                {
                    _signals[s].Value = v;
                }
            }

            return blocks;
        }

        static IEnumerable<Model> Above(Model m)
        {
            for (var p = m.Parent; p is not null; p = p.Parent)
            {
                yield return p;
            }
        }

        void Teardown(Model m, List<Event> expected)
        {
            if (!m.Live || m.Going)
            {
                if (m.Going && m.IsRoot)
                {
                    AgainFromOwnCleanup++;
                }

                return;
            }

            m.Going = true;
            Clean(m, expected);
            m.Live = false;
            m.Going = false;
            m.Reads = [];
        }

        void Clean(Model m, List<Event> expected)
        {
            var children = m.Children;
            m.Children = new();
            for (int i = children.Count - 1; i >= 0; i--)
            {
                Teardown(children[i], expected);
            }

            var cleanups = m.Cleanups;
            m.Cleanups = new();
            for (int i = cleanups.Count - 1; i >= 0; i--)
            {
                int id = cleanups[i];
                expected.Add(new Event(false, id));
                if (_cleanupDisposes.GetValueOrDefault(id) is { } target)
                {
                    if (target != m)
                    {
                        FromCleanups++;
                    }

                    Teardown(target, expected);
                }
            }
        }
    }
}
