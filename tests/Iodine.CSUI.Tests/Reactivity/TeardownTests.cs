using AwesomeAssertions;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What an owner made goes newest first and as one batch, whatever its cleanups read, write, make, dispose or throw.</summary>
public class TeardownTests
{
    static readonly Context<string> Session = new("nobody");

    internal static Owner Scope(Action build) => Root(owner =>
    {
        build();
        return owner;
    });

    static void Provided<T>(int key, T value, Action build) =>
        Reactive.RunWithOwner(Graph.Current.CreateOwner(Graph.Current.CurrentOwner, new Provided<T>(key, value)), () =>
        {
            build();
            return 0;
        });

    static string Messages(Action act)
    {
        try { act(); }
        catch (AggregateException e) { return string.Join(", ", e.Flatten().InnerExceptions.Select(static x => x.Message)); }
        catch (InvalidOperationException e) { return e.Message; }

        return "";
    }

    static void ShouldLeave((int, int, int) before)
    {
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(before);
    }

    /// <summary>Runs a test that could go on for ever where what it holds to is broken.</summary>
    internal static void Ends(Action test)
    {
        Exception? wrong = null;
        var thread = new Thread(() =>
        {
            try { TestWindow.Run(test); }
            catch (Exception e) { wrong = e; }
        })
        { IsBackground = true };
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(30)).Should().BeTrue("it has to come to an end");
        if (wrong is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(wrong);
        }
    }

    internal static Exception? Caught(Action act)
    {
        try { act(); }
        catch (Exception e) { return e; }

        return null;
    }

    sealed class Sink(List<string> caught) : IErrorSink
    {
        public bool Report(Exception error)
        {
            caught.Add(error.Message);
            return true;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_cleanup_reads_from_before_it_is_still_there_and_sees_its_context(bool rerun)
    {
        var before = Reactive.LiveCounts;
        var text = Signal("a");
        var again = Signal(0);
        List<string> saved = [];
        var owner = Scope(() => Provided(Session.Id, "jake", () => Effect(() =>
        {
            _ = again.Value;
            var line = Memo(() => $"{Session.Value}: {text.Value}");
            _ = line.Peek();
            Effect(() => OnCleanup(() => saved.Add(line.Value)));
        })));
        text.Value = "b";
        if (rerun)
        {
            again.Value++;
        }

        owner.Dispose();
        saved.Should().HaveCount(rerun ? 2 : 1).And.OnlyContain(static s => s == "jake: b", "a memo that runs again as others go is still where it was");
        ShouldLeave(before);
    }

    [Fact]
    public void A_branch_a_list_and_a_virtual_list_go_before_what_was_made_before_them() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<int>>([1, 2]);
        List<string> saved = [];
        var w = new TestWindow(() =>
        {
            var total = Memo(() => items.Value.Sum());
            Node Saves(string name)
            {
                OnCleanup(() => saved.Add($"{name} {total.Value}"));
                return Div().Size(10);
            }

            return Div().FlexCol().Size(100).Children(
                Div().Show(static () => true, () => Saves("branch")),
                Div().Show(static () => "value", _ => Saves("value")),
                Div().For<int>(static () => [1], _ => Saves("row")),
                VirtualList<int>(() => items.Value, 10, row => Saves($"virtual {row.Item}")).Size(50));
        });
        w.Draw();
        items.Value = [1, 2, 3];
        w.Dispose();
        saved.Should().BeEquivalentTo("virtual 1 6", "virtual 2 6", "row 6", "value 6", "branch 6");
    });

    [Fact]
    public void A_memos_cleanup_reads_what_an_older_owner_made()
    {
        List<int> read = [];
        var owner = Scope(() =>
        {
            Memo<int> inner = default;
            Provided(Session.Id, "x", () => inner = Memo(static () => 7));
            _ = Memo(() =>
            {
                OnCleanup(() => read.Add(inner.Value));
                return 1;
            }).Value;
        });
        owner.Dispose();
        read.Should().Equal(7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_effect_whose_cleanup_writes_what_it_reads_does_not_run_as_it_goes(bool byOwner)
    {
        var before = Reactive.LiveCounts;
        var open = Signal(1);
        int runs = 0;
        Effect effect = default;
        var owner = Scope(() => effect = Effect(() =>
        {
            _ = open.Value;
            runs++;
            OnCleanup(() => open.Value = 0);
        }));
        if (!byOwner)
        {
            effect.Dispose();
        }

        owner.Dispose();
        runs.Should().Be(1);
        ShouldLeave(before);
    }

    [Fact]
    public void What_a_cleanup_writes_runs_nothing_that_goes_too()
    {
        var before = Reactive.LiveCounts;
        var count = Signal(0);
        List<string> caught = [];
        List<int> seen = [];
        var owner = Scope(() => Provided<IErrorSink>(ContextFrame.ErrorKey, new Sink(caught), () =>
        {
            Effect(() =>
            {
                if (count.Value > 0)
                {
                    throw new InvalidOperationException("It ran on its way out");
                }
            });
            OnCleanup(() => count.Value++);
        }));
        var beside = Effect(() => seen.Add(count.Value));
        owner.Dispose();
        caught.Should().BeEmpty();
        seen.Should().Equal(0, 1);
        beside.Dispose();
        ShouldLeave(before);
    }

    [Fact]
    public void A_memo_whose_cleanup_writes_what_an_effect_inside_it_reads_runs_once_for_each_change()
    {
        var before = Reactive.LiveCounts;
        var (go, count) = (Signal(0), Signal(0));
        int runs = 0;
        Memo<int> outer = default;
        var owner = Scope(() => outer = Memo(() =>
        {
            _ = go.Value;
            _ = Memo(() =>
            {
                Effect(() => _ = count.Value);
                return 1;
            }).Value;
            OnCleanup(() => count.Value++);
            return ++runs;
        }));
        _ = outer.Value;
        go.Value++;
        _ = outer.Value;
        runs.Should().Be(2);
        owner.Dispose();
        ShouldLeave(before);
    }

    [Fact]
    public void A_cleanup_may_dispose_the_owner_around_the_one_that_goes()
    {
        var before = Reactive.LiveCounts;
        Owner inner = default;
        int cleaned = 0;
        var outer = Root(owner =>
        {
            inner = Graph.Current.CreateOwner(Graph.Current.CurrentOwner);
            return Reactive.RunWithOwner(inner, () =>
            {
                OnCleanup(() => cleaned++);
                OnCleanup(owner.Dispose);
                return owner;
            });
        });
        inner.Dispose();
        outer.IsDisposed.Should().BeTrue();
        cleaned.Should().Be(1);
        ShouldLeave(before);
    }

    [Fact]
    public void What_a_cleanup_makes_under_the_owner_that_goes_goes_too()
    {
        var before = Reactive.LiveCounts;
        var count = Signal(0);
        int cleaned = 0;
        var owner = Scope(() => OnCleanup(() => Effect(() =>
        {
            _ = count.Value;
            OnCleanup(() => cleaned++);
        })));
        Graph.Current.RunAs(owner, static o => o.Dispose(), owner);
        cleaned.Should().Be(1);
        ShouldLeave(before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_error_is_told_whether_a_cleanup_what_it_read_or_a_reader_threw(bool reader)
    {
        var before = Reactive.LiveCounts;
        bool fails = false;
        var late = new LateMemo<int>(() =>
        {
            OnCleanup(() => throw new InvalidOperationException("The memo"));
            return 1;
        });
        var watched = new LateMemo<int>(static () => 1);
        var owner = Scope(() =>
        {
            _ = watched.Value;
            OnCleanup(() =>
            {
                _ = reader ? 0 : late.Value;
                throw new InvalidOperationException("The cleanup");
            });
        });
        var beside = reader
            ? Effect(() =>
            {
                _ = watched.Value;
                if (fails)
                {
                    throw new InvalidOperationException("The reader");
                }
            })
            : default;
        fails = true;
        Messages(owner.Dispose).Should().Be(reader ? "The cleanup, The reader" : "The cleanup, The memo");
        Graph.Current.IsDisposing.Should().BeFalse();
        Graph.Current.Validate();
        beside.Dispose();
    }

    [Fact]
    public void An_effect_outside_goes_on_following_a_model_it_first_read_as_something_went()
    {
        var items = Signal(1);
        var ask = Signal(false);
        var late = new LateMemo<int>(() => items.Value);
        List<int> seen = [];
        var app = Effect(() => seen.Add(ask.Value ? late.Value : -1));
        Scope(() => OnCleanup(() => ask.Value = true)).Dispose();
        items.Value = 2;
        items.Value = 3;
        app.Dispose();
        seen.Should().Equal(-1, 1, 2, 3);
    }

    [Fact]
    public void Those_who_read_a_model_are_told_as_what_held_it_runs_again()
    {
        var (items, again) = (Signal(1), Signal(0));
        var late = new LateMemo<int>(() => items.Value);
        List<int> seen = [];
        var maker = Effect(() =>
        {
            int n = again.Value;
            Provided(Session.Id, "x", () => _ = n == 0 ? late.Value : 0);
        });
        var reader = Effect(() => seen.Add(late.Value));
        again.Value = 1;
        items.Value = 2;
        seen.Should().EndWith([2]);
        maker.Dispose();
        reader.Dispose();
    }

    [Fact]
    public void A_part_first_started_by_a_cleanup_goes_once_the_cleanups_have_run()
    {
        var count = Signal(0);
        int starts = 0;
        var start = new LateStart(() =>
        {
            starts++;
            Effect(() => _ = count.Value);
        });
        var before = Reactive.LiveCounts;
        Scope(() => OnCleanup(start.Ensure)).Dispose();
        ShouldLeave(before);
        Scope(start.Ensure).Dispose();
        ShouldLeave(before);
        starts.Should().Be(2, "it starts again for the next that shows it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_window_its_own_timer_closes_leaves_nothing(bool timer) => TestWindow.Run(() =>
    {
        var before = Reactive.LiveCounts;
        var list = new ListCollection<string, string>(static () => ["Apple"], static s => s);
        int saved = 0;
        TestWindow? w = null;
        w = new TestWindow(() =>
        {
            OnCleanup(() => saved = list.Count);
            After(TimeSpan.FromSeconds(1), () => w!.Window.Dispose());
            return Div();
        });
        if (timer)
        {
            w.Advance(TimeSpan.FromSeconds(2));
        }

        w.Dispose();
        saved.Should().Be(1);
        ShouldLeave(before);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_an_app_keeps_follows_a_window_built_again_and_goes_with_it(bool batched) => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple"]);
        var before = Reactive.LiveCounts;
        var list = new ListCollection<string, string>(() => items.Value, static s => s);
        var w = new TestWindow(static () => Div());
        List<int> seen = [];
        var app = Effect(() => seen.Add(list.Count));
        if (batched)
        {
            Batch(w.Window.Rebuild);
        }
        else
        {
            w.Window.Rebuild();
        }

        items.Value = ["Apple", "Banana"];
        seen.Should().EndWith([2]);
        app.Dispose();
        w.Dispose();
        ShouldLeave(before);
    });

    [Fact]
    public void What_an_app_keeps_goes_over_to_a_window_still_open_as_the_first_closes() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple"]);
        var before = Reactive.LiveCounts;
        var list = new ListCollection<string, string>(() => items.Value, static s => s);
        var first = new TestWindow(static () => Div());
        var second = new TestWindow(static () => Div());
        List<int> seen = [];
        var app = Effect(() => seen.Add(list.Count));
        first.Dispose();
        Graph.Current.Serving.IsDisposed.Should().BeFalse();
        items.Value = ["Apple", "Banana"];
        seen.Should().EndWith([2]);
        app.Dispose();
        second.Dispose();
        Graph.Current.Serving.IsDisposed.Should().BeTrue();
        ShouldLeave(before);
    });

    [Fact]
    public void A_slot_reused_while_its_computation_was_to_run_again_is_not_taken_down() => Ends(() =>
    {
        var go = Signal(0);
        var count = Signal(0);
        int seen = -1, cleaned = 0;
        Owner first = default, second = default;
        first = Scope(() => Effect(() =>
        {
            _ = go.Value;
            Effect(() => OnCleanup(() =>
            {
                if (second.Id != 0)
                {
                    return;
                }

                first.Dispose();
                second = Scope(() =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Effect(() =>
                        {
                            OnCleanup(() => cleaned++);
                            Effect(() => seen = count.Value);
                        });
                    }
                });
            }));
        }));
        go.Value = 1;
        first.IsDisposed.Should().BeTrue();
        second.IsDisposed.Should().BeFalse();
        cleaned.Should().Be(0, "nothing disposed what was made in its place");
        count.Value = 5;
        seen.Should().Be(5);
        Graph.Current.Validate();
    });

    [Fact]
    public void A_part_may_use_itself_in_its_own_cleanup() => Ends(() =>
    {
        LateStart start = null!;
        Memo<int> total = default;
        int saved = 0;
        start = new LateStart(() =>
        {
            total = Memo(static () => 7);
            Effect(() => OnCleanup(() =>
            {
                start.Ensure();
                saved = total.Value;
            }));
        });
        var w = new TestWindow(() =>
        {
            start.Ensure();
            return Div();
        });
        w.Dispose();
        saved.Should().Be(7);
    });

    [Fact]
    public void What_a_disposed_computation_went_on_to_make_goes_as_one_batch() => Ends(() =>
    {
        var count = Signal(0);
        int runs = 0;
        Scope(() => { });
        Root(owner =>
        {
            Effect(() =>
            {
                owner.Dispose();
                Effect(() =>
                {
                    _ = count.Value;
                    runs++;
                });
                OnCleanup(() => count.Value++);
                Effect(() => OnCleanup(() => count.Value++));
            });
            return owner;
        });
        runs.Should().Be(1, "nothing on its way out runs again");
    });

    [Fact]
    public void Both_errors_are_told_when_a_disposed_computation_throws_and_so_does_its_cleanup() => Ends(() =>
    {
        var error = Caught(() => Root(owner =>
        {
            Effect(() =>
            {
                owner.Dispose();
                OnCleanup(() => throw new InvalidOperationException("The cleanup"));
                throw new InvalidOperationException("The run");
            });
            return owner;
        }));
        error!.ToString().Should().Contain("The run").And.Contain("The cleanup");
    });

    [Fact]
    public void Those_who_read_a_model_are_told_as_it_goes_with_a_computation_disposed_as_it_ran() => Ends(() =>
    {
        var items = Signal(1);
        var late = new LateMemo<int>(() => items.Value);
        Effect self = default;
        var go = Signal(false);
        List<int> seen = [];
        Effect reader = default;
        self = Effect(() =>
        {
            if (!go.Value)
            {
                return;
            }

            self.Dispose();
            Reactive.RunWithOwner(Graph.Current.CreateOwner(Graph.Current.CurrentOwner), () => late.Value);
            reader = Reactive.RunWithOwner(default, () => Effect(() => seen.Add(late.Value)));
        });
        go.Value = true;
        items.Value = 2;
        items.Value = 3;
        seen.Should().EndWith([2, 3]);
        reader.Dispose();
    });

    [Fact]
    public void A_cleanup_that_closes_all_around_it_leaves_the_rest_their_context() => Ends(() =>
    {
        var name = new Context<string>("nobody");
        var text = Signal("a");
        List<string> saved = [];
        Effect inner = default;
        var outer = Root(owner =>
        {
            var provided = Graph.Current.CreateOwner(Graph.Current.CurrentOwner, new Provided<string>(name.Id, "jake"));
            return Reactive.RunWithOwner(provided, () =>
            {
                inner = Effect(() =>
                {
                    var line = Memo(() => $"{name.Value}: {text.Value}");
                    _ = line.Peek();
                    Effect(() => OnCleanup(() => saved.Add(line.Value)));
                    Effect(() => OnCleanup(owner.Dispose));
                });
                return owner;
            });
        });
        text.Value = "b";
        inner.Dispose();
        outer.IsDisposed.Should().BeTrue();
        saved.Should().Equal("jake: b");
    });

    [Fact]
    public void An_effect_that_disposes_something_does_not_follow_what_its_cleanups_read() => Ends(() =>
    {
        var (go, text) = (Signal(false), Signal("a"));
        int runs = 0;
        List<string> saved = [];
        var held = Scope(() => OnCleanup(() => saved.Add(text.Value)));
        var closes = Effect(() =>
        {
            runs++;
            if (go.Value)
            {
                held.Dispose();
            }
        });
        go.Value = true;
        runs = 0;
        text.Value = "b";
        runs.Should().Be(0);
        closes.Dispose();
    });

    [Fact]
    public void Two_parts_that_use_each_other_in_their_cleanups_are_told_so() => Ends(static () =>
    {
        LateStart first = null!, second = null!;
        int starts = 0;
        void Starts(Func<LateStart> other)
        {
            starts++;
            OnCleanup(() => other().Ensure());
        }

        first = new LateStart(() => Effect(() => Starts(() => second)));
        second = new LateStart(() => Effect(() => Starts(() => first)));
        Messages(Scope(() =>
        {
            first.Ensure();
            second.Ensure();
        }).Dispose).Should().Contain("use each other in their cleanups");
        starts.Should().BeLessThan(1000);
        Graph.Current.Validate();
    });

    [Fact]
    public void A_model_that_reads_itself_in_its_own_cleanup_is_told_it_is_gone() => Ends(static () =>
    {
        LateMemo<int> late = null!;
        late = new LateMemo<int>(() =>
        {
            OnCleanup(() => _ = late.Value);
            return 1;
        });
        FluentActions.Invoking(Scope(() => _ = late.Value).Dispose).Should().Throw<ObjectDisposedException>();
        Graph.Current.Validate();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_is_made_after_the_owner_running_was_disposed_belongs_to_nothing(bool trims) => Ends(() =>
    {
        Reactive.TrimExcess();
        var before = Reactive.LiveCounts;
        var graph = Graph.Current;
        var first = Scope(static () => { });
        Owner second = default;
        Effect effect = default;
        graph.RunAs(first, _ =>
        {
            Reactive.Untrack(() => Reactive.RunWithOwner(first, () =>
            {
                first.Dispose();
                if (trims)
                {
                    Reactive.TrimExcess();
                }

                return 0;
            }));
            Reactive.CurrentOwner.Should().Be(default(Owner));
            second = Scope(static () => { });
            effect = Effect(static () => { });
        }, 0);
        second.Dispose();
        effect.IsDisposed.Should().BeFalse();
        effect.Dispose();
        ShouldLeave(before);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(2000)]
    [InlineData(3000)]
    public void Random_graphs_stay_whole_and_leave_nothing(int first)
    {
        for (int seed = first; seed < first + 1000; seed++)
        {
            Exception? wrong = null;
            int of = seed;
            var thread = new Thread(() =>
            {
                try { new RandomGraph(new Random(of)).Run(); }
                catch (Exception e) { wrong = e; }
            }, 16 << 20)
            { IsBackground = true };
            thread.Start();
            thread.Join(TimeSpan.FromSeconds(30)).Should().BeTrue($"graph {seed} has to come to an end");
            wrong.Should().BeNull($"graph {seed} has to hold");
        }
    }

    /// <summary>Memos, effects and owners made inside one another, whose cleanups read, write, throw and dispose others, used at random and then disposed.</summary>
    sealed class RandomGraph(Random random)
    {
        const int MostMade = 60, MostWrites = 20, Deepest = 4;

        readonly List<Signal<int>> _signals = [Signal(0), Signal(0), Signal(0)];
        readonly List<LateMemo<int>> _late = [];
        readonly List<Memo<int>> _memos = [];
        readonly List<Effect> _effects = [];
        readonly List<Owner> _owners = [];
        int _made, _writes;

        public void Run()
        {
            var before = Reactive.LiveCounts;
            foreach (var signal in _signals)
            {
                _late.Add(new LateMemo<int>(() => signal.Value));
            }

            for (int i = 0; i < 3; i++)
            {
                Try(() => _owners.Add(Root(owner =>
                {
                    Body(0, []);
                    return owner;
                })));
            }

            for (int step = 0; step < 12; step++)
            {
                _writes = 0;
                Try(Step);
            }

            (_made, _writes) = (MostMade, MostWrites);
            Root(owner =>
            {
                foreach (var late in _late)
                {
                    _ = late.Value;
                }

                return owner;
            }).Dispose();
            foreach (var owner in _owners.ToArray())
            {
                Try(owner.Dispose);
            }

            foreach (var effect in _effects.ToArray())
            {
                Try(effect.Dispose);
            }

            foreach (var memo in _memos.ToArray())
            {
                Try(memo.Dispose);
            }

            Graph.Current.Validate();
            (Reactive.LiveCounts.Nodes - before.Nodes).Should().BeLessThanOrEqualTo(2 * _late.Count, "only a model first read with no window open lives on, with the signal it reads");
        }

        static void Try(Action act)
        {
            try { act(); }
            catch (Exception e) when (Expected(e)) { }
        }

        static bool Expected(Exception e) => e is ObjectDisposedException or InvalidOperationException { Message: "Thrown by a cleanup" }
            || e is AggregateException all && all.Flatten().InnerExceptions.All(Expected);

        Signal<int> AnySignal() => _signals[random.Next(_signals.Count)];

        void Step()
        {
            switch (random.Next(6))
            {
                case 0 or 1:
                    AnySignal().Value++;
                    break;
                case 2:
                    using (BatchScope())
                    {
                        AnySignal().Value++;
                        DisposeAny();
                        AnySignal().Value++;
                    }

                    break;
                case 3:
                    DisposeAny();
                    break;
                default:
                    ReadAny(_memos);
                    break;
            }
        }

        void DisposeAny()
        {
            switch (random.Next(3))
            {
                case 0 when _owners.Count > 0:
                    _owners[random.Next(_owners.Count)].Dispose();
                    break;
                case 1 when _effects.Count > 0:
                    _effects[random.Next(_effects.Count)].Dispose();
                    break;
                case 2 when _memos.Count > 0:
                    _memos[random.Next(_memos.Count)].Dispose();
                    break;
            }
        }

        void ReadAny(List<Memo<int>> from)
        {
            if (from.Count > 0 && from[random.Next(from.Count)] is { IsDisposed: false } memo)
            {
                _ = memo.Value;
            }
        }

        int Body(int depth, List<Memo<int>> around)
        {
            List<Memo<int>> seen = [.. around];
            int sum = 0;
            for (int i = random.Next(4); i >= 0; i--)
            {
                bool makes = depth < Deepest && _made < MostMade;
                switch (random.Next(10))
                {
                    case 0 or 1:
                        sum += AnySignal().Value;
                        break;
                    case 2 or 3 when makes:
                        _made++;
                        List<Memo<int>> before = [.. seen];
                        var memo = Memo(() => Body(depth + 1, before));
                        _memos.Add(memo);
                        seen.Add(memo);
                        break;
                    case 4 or 5 when makes:
                        _made++;
                        List<Memo<int>> until = [.. seen];
                        _effects.Add(Effect(() => Body(depth + 1, until)));
                        break;
                    case 6 when makes && Graph.Current.CurrentOwner != 0:
                        _made++;
                        var owner = Graph.Current.CreateOwner(Graph.Current.CurrentOwner);
                        _owners.Add(owner);
                        sum += Reactive.RunWithOwner(owner, () => Body(depth + 1, seen));
                        break;
                    case 7 when Graph.Current.CurrentOwner != 0:
                        OnCleanup(Clean);
                        break;
                    case 8:
                        ReadAny(seen);
                        break;
                    case 9:
                        sum += _late[random.Next(_late.Count)].Value;
                        break;
                }
            }

            return sum;
        }

        void Clean()
        {
            switch (random.Next(5))
            {
                case 0 when _writes < MostWrites:
                    _writes++;
                    AnySignal().Value++;
                    break;
                case 1:
                    ReadAny(_memos);
                    break;
                case 2:
                    _ = _late[random.Next(_late.Count)].Value;
                    break;
                case 3:
                    throw new InvalidOperationException("Thrown by a cleanup");
                case 4:
                    DisposeAny();
                    break;
            }
        }
    }
}
