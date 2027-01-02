using AwesomeAssertions;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.TeardownTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// An app may close its window, or have it built again, from wherever its code runs: a builder, a cleanup, a handler told that
/// focus goes, a state's style, a drag's preview. Nothing throws for it then, and nothing stays.
/// </summary>
public class ClosedMidwayTests
{
    static ((int, int, int) Graph, int Nodes, int Boundaries) Counts() =>
        (Reactive.LiveCounts, UiStore.Current.LiveCounts.Nodes, UiStore.Current.Boundaries.Count);

    [Theory]
    [InlineData("for first", false)]
    [InlineData("for third", false)]
    [InlineData("for diff", false)]
    [InlineData("show", false)]
    [InlineData("show value", false)]
    [InlineData("boundary", false)]
    [InlineData("fallback", false)]
    [InlineData("suspense", false)]
    [InlineData("virtual", false)]
    [InlineData("screen", false)]
    [InlineData("for first", true)]
    [InlineData("for third", true)]
    [InlineData("for diff", true)]
    [InlineData("show", true)]
    [InlineData("show value", true)]
    [InlineData("boundary", true)]
    [InlineData("fallback", true)]
    [InlineData("suspense", true)]
    [InlineData("virtual", true)]
    [InlineData("screen", true)]
    public void A_builder_may_close_its_own_window(string kind, bool rebuild) => Ends(() =>
    {
        var before = Counts();
        var on = Signal(false);
        var tick = Signal(0);
        var waits = Signal(false);
        var items = Signal<IReadOnlyList<int>>(kind is "for diff" ? [7, 8] : []);
        var path = new ScreenPath<string>("List");
        TestWindow? w = null;
        int runs = 0;
        bool closed = false;
        Node Part(bool closes)
        {
            var early = Div().Size(5).W(() => tick.Value + 5);
            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            if (closes && !closed)
            {
                closed = true;
                if (rebuild)
                {
                    w!.Window.Rebuild();
                }
                else
                {
                    w!.Window.Dispose();
                }
            }

            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            return Div().Size(10).Child(early).Child(Div().Size(3).H(() => tick.Value + 3));
        }

        Node App() => kind switch
        {
            "for first" or "for third" or "for diff" => Div().Size(100).For(() => items.Value, i => Part(i == (kind == "for first" ? 1 : 3))),
            "show" => Div().Size(100).Show(() => on.Value, () => Part(true)),
            "show value" => Div().Size(100).Show(() => on.Value ? "x" : null, _ => Part(true), () => Div().Size(4)),
            "boundary" => Div().Size(100).Show(() => on.Value, () => Div().ErrorBoundary(() => Part(true), (_, _) => Div().Size(1))),
            "fallback" => Div().Size(100).ErrorBoundary(() =>
            {
                Effect(() =>
                {
                    if (on.Value)
                    {
                        throw new InvalidOperationException("content");
                    }
                });
                return Div().Size(4);
            }, (_, _) => Part(true)),
            "suspense" => Div().Size(100).Show(() => on.Value, () => Div().Suspense(() =>
            {
                var r = Resource<int>(static _ => new TaskCompletionSource<int>().Task);
                _ = r.Value;
                return Div().Size(4);
            }, () => Part(true))),
            "virtual" => VirtualList(() => items.Value, 10, r => Part(r.Item == 3)).Size(100),
            _ => new ScreenStack<string>(path, s => s.Value == "List" ? Div().Size(50) : Part(true)).Host(Div().Size(200)),
        };

        w = new TestWindow(App);
        w.Draw();
        var wrong = Caught(() =>
        {
            on.Value = true;
            items.Value = kind is "for diff" ? [8, 1, 2, 3, 7] : [1, 2, 3];
            _ = path.Push("Message");
            if (!closed)
            {
                w.Draw();
            }
        });
        var closing = Caught(() =>
        {
            closed.Should().BeTrue();
            if (rebuild)
            {
                w.Draw();
                Graph.Current.Validate();
            }

            w.Dispose();
        });
        runs = 0;
        var later = Caught(() => tick.Value++);
        Graph.Current.Validate();
        $"{wrong?.Message} | {closing?.Message} | {later?.Message} | {runs} | {Counts()}".Should().Be($" |  |  | 0 | {before}");
    });

    [Theory]
    [InlineData("for one", false)]
    [InlineData("for all", false)]
    [InlineData("show", false)]
    [InlineData("boundary", false)]
    [InlineData("virtual", false)]
    [InlineData("virtual leaves", false)]
    [InlineData("suspense", false)]
    [InlineData("screen", false)]
    [InlineData("for one", true)]
    [InlineData("for all", true)]
    [InlineData("show", true)]
    [InlineData("boundary", true)]
    [InlineData("virtual", true)]
    [InlineData("virtual leaves", true)]
    [InlineData("suspense", true)]
    [InlineData("screen", true)]
    public void What_loses_focus_as_it_is_removed_may_close_the_window(string kind, bool rebuild) => Ends(() =>
    {
        var before = Counts();
        var on = Signal(true);
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var path = new ScreenPath<string>("List", "Message");
        var loads = new TaskCompletionSource<int>();
        TestWindow? w = null;
        bool armed = false, closed = false;
        Node field = default;
        void Close()
        {
            if (armed && !closed)
            {
                closed = true;
                if (rebuild)
                {
                    w!.Window.Rebuild();
                }
                else
                {
                    w!.Window.Dispose();
                }
            }
        }

        Node Field() => field = TextField().Size(20).OnFocus(has =>
        {
            if (!has)
            {
                Close();
            }
        });
        w = new TestWindow(() => kind switch
        {
            "for one" or "for all" => Div().Size(100).For(() => items.Value, i => i == 2 ? Field() : Div().Size(5)),
            "show" => Div().Size(100).Show(() => on.Value, Field, () => Div().Size(4)),
            "boundary" => Div().Size(100).ErrorBoundary(() =>
            {
                Effect(() =>
                {
                    if (!on.Value)
                    {
                        throw new InvalidOperationException("content");
                    }
                });
                return Field();
            }, static (_, _) => Div().Size(4)),
            "virtual" => VirtualList(() => items.Value, 10, r => r.Item == 2 ? Field() : Div().Size(5)).Size(100),
            "virtual leaves" => VirtualList(() => items.Value, 10, r =>
            {
                r.OnLeave(Close);
                return Field();
            }).Size(100),
            "suspense" => Div().Size(100).Suspense(() =>
            {
                var r = Resource<int>(_ => loads.Task);
                _ = r.Value;
                return Div().Size(4);
            }, Field),
            _ => new ScreenStack<string>(path, s => s.Value == "List" ? Div().Size(50) : Field()) { Motion = ScreenMotion.None }.Host(Div().Size(200)),
        });
        w.Draw();
        field.Focus();
        w.Draw();
        armed = true;
        var wrong = Caught(() =>
        {
            on.Value = false;
            items.Value = kind == "for one" ? [3, 1] : kind.StartsWith("virtual", StringComparison.Ordinal) ? [1] : [];
            _ = path.Pop();
            loads.SetResult(1);
            w.Advance(TimeSpan.FromSeconds(1));
            if (!closed)
            {
                w.Draw();
            }
        });
        var closing = Caught(() =>
        {
            closed.Should().BeTrue();
            w.Dispose();
        });
        Graph.Current.Validate();
        $"{wrong?.GetType().Name} {wrong?.Message} | {closing?.Message} | {Counts()}".Should().Be($"  |  | {before}");
    });

    [Theory]
    [InlineData("some", "close")]
    [InlineData("some", "rebuild")]
    [InlineData("all", "close")]
    [InlineData("all", "rebuild")]
    public void A_row_that_goes_may_close_the_window_as_new_rows_come(string which, string how) => Ends(() =>
    {
        var before = Counts();
        var items = Signal<IReadOnlyList<int>>([1, 2]);
        TestWindow? w = null;
        bool closed = false;
        w = new TestWindow(() => Div().Size(100).For(() => items.Value, i =>
        {
            OnCleanup(() =>
            {
                if (i == 1 && !closed)
                {
                    closed = true;
                    if (how == "close")
                    {
                        w!.Window.Dispose();
                    }
                    else
                    {
                        w!.Window.Rebuild();
                    }
                }
            });
            return Div().Size(5).Children(Text($"{i}"));
        }));
        var wrong = Caught(() => items.Value = which == "some" ? [2, 3, 4] : [3, 4]);
        w.Dispose();
        Graph.Current.Validate();
        $"{closed} {wrong?.Message} | {Counts()}".Should().Be($"True  | {before}");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_virtual_list_may_have_its_window_closed_whatever_it_is_doing(bool rebuild)
    {
        for (int seed = 0; seed < 150; seed++)
        {
            int of = seed;
            Caught(() => Ends(() => Scrolled(new Random(of), rebuild))).Should().BeNull($"list {seed} has to hold");
        }
    }

    static void Scrolled(Random random, bool rebuild)
    {
        var before = Counts();
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 40)]);
        int left = random.Next(1, 60);
        TestWindow? w = null;
        Node list = default;
        void Count()
        {
            if (w is not null && --left == 0)
            {
                if (rebuild)
                {
                    w.Window.Rebuild();
                }
                else
                {
                    w.Window.Dispose();
                }
            }
        }

        w = new TestWindow(() => list = VirtualList(() => items.Value, 20, r =>
        {
            Count();
            r.OnLeave(Count);
            OnCleanup(Count);
            return Div().H(20).Child(TextField().H(20).Label($"{r.Item}").OnFocus(_ => Count()));
        }).Size(100));
        w.Draw();
        for (int step = 0; step < 40 && (rebuild || left > 0); step++)
        {
            switch (random.Next(4))
            {
                case 0:
                    int from = random.Next(5), by = random.Next(1, 9);
                    items.Value = random.Next(3) switch
                    {
                        0 => [.. items.Peek().Skip(from)],
                        1 => [.. Enumerable.Range(1000 + step * 10, by), .. items.Peek()],
                        _ => [.. items.Peek().OrderBy(_ => random.Next())],
                    };
                    break;
                case 1 when w.QueryAll(Role.TextField) is { Count: > 0 } fields:
                    fields[random.Next(fields.Count)].Node.Focus();
                    break;
                default:
                    list.ScrollTo(new Point(0, random.Next(600)));
                    break;
            }

            if (rebuild || left > 0)
            {
                w.Draw();
                w.Window.CheckInvariants();
            }
        }

        w.Dispose();
        Graph.Current.Validate();
        Counts().Should().Be(before);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("rebuild")]
    public void What_goes_as_a_window_is_rebuilt_may_close_it(string how) => Ends(() =>
    {
        var before = Counts();
        var tick = Signal(0);
        int builds = 0, runs = 0;
        bool armed = false;
        TestWindow? w = null;
        w = new TestWindow(() =>
        {
            builds++;
            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            OnCleanup(() =>
            {
                if (armed)
                {
                    armed = false;
                    if (how == "close")
                    {
                        w!.Window.Dispose();
                    }
                    else
                    {
                        w!.Window.Rebuild();
                    }
                }
            });
            return Div().Size(100).Children(Text("a"));
        });
        armed = true;
        var wrong = Caught(w.Window.Rebuild);
        int rebuilt = builds;
        var closing = Caught(w.Dispose);
        runs = 0;
        tick.Value++;
        Graph.Current.Validate();
        $"{wrong?.Message} | {closing?.Message} | {runs} | {Counts()}".Should().Be($" |  | 0 | {before}", $"it was built {rebuilt} times");
    });

    [Theory]
    [InlineData("build")]
    [InlineData("flush")]
    public void A_window_whose_start_fails_leaves_nothing(string when) => Ends(() =>
    {
        var before = Counts();
        var tick = Signal(0);
        int runs = 0;
        var wrong = Caught(() => SignalWindow.Mount(new TestHost(TextSystem.CreateDefault(), new Size(100, 100), 1), () =>
        {
            Effect(() =>
            {
                _ = tick.Value;
                runs++;
                OnCleanup(() => throw new InvalidOperationException("cleanup"));
            });
            if (when == "flush")
            {
                Effect(() => tick.Value = 1);
            }

            if (when == "build")
            {
                throw new InvalidOperationException("build");
            }

            return Div().Size(100).Children(Text("a"));
        }));
        runs = 0;
        var later = Caught(() => tick.Value = 5);
        $"{wrong is not null} | {later?.Message} | {runs} | {Counts()} | {UiStore.Current.WindowCount}".Should().Be($"True |  | 0 | {before} | 0");
    });

    [Theory]
    [InlineData("payload")]
    [InlineData("preview")]
    public void A_window_closed_as_a_drag_is_picked_up_leaves_nothing(string from) => Ends(() =>
    {
        var before = Counts();
        var tick = Signal(0);
        int runs = 0;
        TestWindow? w = null;
        Node source = default;
        w = new TestWindow(() => Div().Size(200).Child(source = Div().Size(40).Draggable(() =>
        {
            if (from == "payload")
            {
                w!.Window.Dispose();
            }

            return "x";
        }, carried =>
        {
            if (from == "preview")
            {
                w!.Window.Dispose();
            }

            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            return Div().Size(carried.Length * 10);
        })));
        w.Draw();
        var wrong = Caught(() =>
        {
            w.Window.Dispatch(new MouseDownEvent(new Point(10, 10), MouseButton.Left));
            w.Window.Dispatch(new MouseMoveEvent(new Point(40, 40)));
            w.Window.Dispatch(new MouseMoveEvent(new Point(80, 80)));
        });
        bool dragging = w.Window.IsDragging;
        w.Dispose();
        runs = 0;
        tick.Value++;
        $"{wrong?.Message} | {dragging} | {runs} | {Counts()}".Should().Be($" | False | 0 | {before}");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_state_style_that_closes_the_window_as_it_runs_again_leaves_nothing(bool keeps) => Ends(() =>
    {
        var before = Counts();
        var done = Signal(false);
        var tick = Signal(0);
        TestWindow? w = null;
        w = new TestWindow(() => Div().Size(200).Child(Div().Size(20).Selected(static () => true).When(NodeStates.Selected, s =>
        {
            if (keeps)
            {
                _ = tick.Value;
            }

            if (done.Value)
            {
                w!.Window.Dispose();
                _ = tick.Value;
            }

            s.W(30);
        })));
        w.Draw();
        done.Value = true;
        var wrong = Caught(() => w.Draw());
        w.Dispose();
        tick.Value++;
        Graph.Current.Validate();
        $"{wrong?.Message} | {Counts()}".Should().Be($" | {before}");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_state_style_that_closes_the_window_the_first_time_leaves_nothing(bool rebuild) => Ends(() =>
    {
        var on = Signal(false);
        var tick = Signal(0);
        var width = Signal(30f);
        bool armed = true;
        TestWindow? w = null;
        Node Styled(bool closes) => Div().Size(200).Child(Div().Size(20).Label("box").Role(Role.Button).Selected(() => on.Value).When(NodeStates.Selected, s =>
        {
            _ = tick.Value;
            if (closes && armed)
            {
                armed = false;
                if (rebuild)
                {
                    w!.Window.Rebuild();
                }
                else
                {
                    w!.Window.Dispose();
                }
            }

            s.W(width.Value);
        }));
        Exception? wrong = null;
        List<((int, int, int) Graph, int Nodes, int Boundaries)> counts = [];
        for (int round = 0; round < 4; round++)
        {
            (armed, on.Value) = (true, false);
            w = new TestWindow(() => Styled(true));
            wrong ??= Caught(() =>
            {
                on.Value = true;
                w.Draw();
            });
            if (rebuild)
            {
                w.Draw();
            }

            w.Dispose();
            tick.Value++;
            Graph.Current.Validate();
            counts.Add(Counts());
        }

        var (before, left) = (counts[0], counts[3]);
        var next = new TestWindow(() => Styled(false));
        next.Draw();
        width.Value = 50;
        next.Draw();
        float drawn = next.Get(Role.Button, "box").Bounds.Width;
        next.Window.CheckInvariants();
        next.Dispose();
        Graph.Current.Validate();
        $"{wrong?.Message} | {left} | {drawn}".Should().Be($" | {before} | 50");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Going_back_to_the_root_lets_every_screen_go_the_last_first(bool throws) => Ends(() =>
    {
        var before = Counts();
        var tick = Signal(0);
        int runs = 0;
        List<string> gone = [];
        var next = new ScreenPath<string>("A");
        var w = new TestWindow(() => new ScreenStack<string>(next, s =>
        {
            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            OnCleanup(() =>
            {
                gone.Add(s.Value);
                if (throws && s.Value == "B")
                {
                    throw new InvalidOperationException("B");
                }
            });
            return Div().Size(50);
        }) { Motion = ScreenMotion.None }.Host(Div().Size(200)));
        foreach (string at in new[] { "B", "C", "D" })
        {
            _ = next.Push(at);
            w.Draw();
        }

        _ = Caught(() =>
        {
            _ = next.PopToRoot();
            w.Draw();
        });
        w.Draw();
        string order = string.Join(",", gone);
        runs = 0;
        tick.Value++;
        int alive = runs;
        _ = Caught(w.Dispose);
        runs = 0;
        tick.Value++;
        $"{order} | {alive} | {runs} | {Counts()}".Should().Be($"D,C,B | 1 | 0 | {before}");
    });

    [Fact]
    public void A_screen_pushed_as_another_goes_with_an_error_still_shows() => Ends(() =>
    {
        var path = new ScreenPath<string>("A", "B");
        bool throws = true;
        var stack = new ScreenStack<string>(path, s =>
        {
            OnCleanup(() =>
            {
                if (throws && s.Value == "B")
                {
                    throws = false;
                    throw new InvalidOperationException("B");
                }
            });
            return Div().Size(50).Label(s.Value).Role(Role.Button);
        });
        var w = new TestWindow(() => stack.Host(Div().Size(200)));
        w.Draw();
        _ = path.Pop();
        w.Advance(TimeSpan.FromMilliseconds(30));
        bool moving = stack.IsMoving;
        var thrown = Caught(() => path.Push("C"));
        var later = Caught(() => w.Advance(TimeSpan.FromSeconds(3)).Draw());
        string shown = string.Join(",", w.QueryAll(Role.Button).Select(static b => b.Name));
        w.Dispose();
        $"{moving} {thrown?.Message} {later?.Message} {shown}".Should().Be("True B  C");
    });

    [Theory]
    [InlineData("retry")]
    [InlineData("retry, content breaks")]
    [InlineData("inside another")]
    public void A_boundary_goes_on_catching_after_a_cleanup_threw(string how) => Ends(() =>
    {
        var before = Counts();
        var broken = Signal(false);
        bool breaks = false, cleanupThrows = false;
        List<string> log = [];
        Node Inner() => Div().Size(100).ErrorBoundary(() =>
        {
            if (breaks)
            {
                throw new InvalidOperationException("build");
            }

            Effect(() =>
            {
                if (broken.Value)
                {
                    throw new InvalidOperationException("content");
                }
            });
            OnCleanup(() =>
            {
                if (cleanupThrows)
                {
                    throw new InvalidOperationException("content cleanup");
                }
            });
            return Text("content");
        }, (e, retry) =>
        {
            OnCleanup(() =>
            {
                if (cleanupThrows)
                {
                    throw new InvalidOperationException("fallback cleanup");
                }
            });
            return Text("fallback " + e.Message).OnClick(_ => retry());
        });
        var w = new TestWindow(() => how == "inside another"
            ? Div().Size(200).ErrorBoundary(Inner, (e, retry) => Text("outer " + e.Message).OnClick(_ => retry()))
            : Inner());
        w.Draw();
        void Step(string name, Action act)
        {
            var e = Caught(() =>
            {
                act();
                w.Draw();
            });
            log.Add($"{name}: {Caught(() => w.Draw())?.Message}{e?.Message} -> {w.Snapshot().Replace('\n', ' ')}");
        }

        cleanupThrows = true;
        Step("break", () => broken.Value = true);
        broken.Value = false;
        breaks = how == "retry, content breaks";
        cleanupThrows = how != "inside another";
        Step("retry", () => w.Click(new Point(5, 5)));
        breaks = false;
        cleanupThrows = false;
        Step("break again", () => broken.Value = true);
        broken.Value = false;
        Step("retry again", () => w.Click(new Point(5, 5)));
        Step("break last", () => broken.Value = true);
        w.Dispose();
        Graph.Current.Validate();
        log.Add(Counts() == before ? "clean" : $"{before} {Counts()}");
        string.Join(" # ", log).Should().Be(how switch
        {
            "retry" => "break: content cleanup -> window   label \"fallback content\" focusable  # retry: fallback cleanup -> window   label \"content\"  # break again:  -> window   label \"fallback content\" focusable  # retry again:  -> window   label \"content\"  # break last:  -> window   label \"fallback content\" focusable  # clean",
            "retry, content breaks" => "break: content cleanup -> window   label \"fallback content\" focusable  # retry: fallback cleanup -> window   label \"fallback build\" focusable  # break again:  -> window   label \"fallback build\" focusable  # retry again:  -> window   label \"content\"  # break last:  -> window   label \"fallback content\" focusable  # clean",
            _ => "break: fallback cleanup -> window   label \"outer content cleanup\" focusable  # retry:  -> window   label \"content\"  # break again:  -> window   label \"fallback content\" focusable  # retry again:  -> window   label \"content\"  # break last:  -> window   label \"fallback content\" focusable  # clean",
        });
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_builder_that_fails_leaves_the_windows_it_opened_or_built_again_alone(bool opens) => Ends(() =>
    {
        var before = Counts();
        var on = Signal(false);
        var wide = Signal(false);
        Node Page() => Div().Size(100).Role(Role.Group).Label("other").Show(() => wide.Value, static () => Text("wide"));
        TestWindow? other = opens ? null : new TestWindow(Page);
        var w = new TestWindow(() => Div().Size(100).ErrorBoundary(() => Div().Show(() => on.Value, () =>
        {
            if (opens)
            {
                other = new TestWindow(Page);
            }
            else
            {
                other!.Window.Rebuild();
            }

            throw new InvalidOperationException("builder");
        }), static (e, _) => Text(e.Message)));
        w.Draw();
        on.Value = true;
        w.Draw().Snapshot().Should().Contain("builder");
        wide.Value = true;
        other!.Draw().Snapshot().Should().Contain("wide");
        other.Window.CheckInvariants();
        w.Dispose();
        wide.Value = false;
        other.Draw().Snapshot().Should().NotContain("wide");
        other.Dispose();
        Counts().Should().Be(before);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Windows_closed_from_anywhere_leave_nothing(bool throws)
    {
        for (int seed = 0; seed < 200; seed++)
        {
            int of = seed;
            Wild wild = null!;
            Ends(() => (wild = new Wild(of, throws, closes: true, boundaries: true)).Run());
            wild.Wrong.Should().BeEmpty($"windows {seed} have to hold");
        }
    }

    [Fact]
    public void Cleanups_that_throw_change_nothing_shown()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            int of = seed;
            Wild calm = null!, angry = null!;
            Ends(() => (calm = new Wild(of, throws: false, closes: false, boundaries: false)).Run());
            Ends(() => (angry = new Wild(of, throws: true, closes: false, boundaries: false)).Run());
            calm.Wrong.Concat(angry.Wrong).Should().BeEmpty($"window {seed} has to hold");
            angry.Seen.Should().Equal(calm.Seen, $"window {seed} shows the same");
        }
    }

    /// <summary>
    /// Windows of branches, lists, boundaries and the rest inside one another, whose cleanups, effects, timers and
    /// builders throw, and close or rebuild one of the windows, at random.
    /// </summary>
    sealed class Wild(int seed, bool throws, bool closes, bool boundaries)
    {
        const int MostParts = 6000, Deepest = 2;

        readonly Random _random = new(seed);
        readonly Random _mischief = new(seed * 31 + 7);
        readonly Signal<int>[] _numbers = [Signal(0), Signal(1), Signal(2)];
        readonly Signal<bool>[] _switches = [Signal(true), Signal(false), Signal(true)];
        readonly Signal<IReadOnlyList<int>>[] _lists = [Signal<IReadOnlyList<int>>([1, 2, 3]), Signal<IReadOnlyList<int>>([4])];
        readonly Signal<bool> _broken = Signal(false);
        readonly ScreenPath<int> _path = new(0);
        readonly List<TestWindow> _open = [];
        readonly HashSet<TestWindow> _shut = [], _rebuilds = [];
        public readonly List<string> Seen = [];
        public readonly List<string> Wrong = [];
        int _made, _building;

        void Mischief(string from)
        {
            if (closes && _open.Count > 0 && _mischief.Next(25) == 0)
            {
                var w = _open[_mischief.Next(_open.Count)];
                if (_rebuilds.Contains(w))
                {
                    return;
                }

                if (_mischief.Next(3) == 0)
                {
                    if (_shut.Contains(w))
                    {
                        return;
                    }

                    _rebuilds.Add(w);
                    w.Window.Rebuild();
                    _rebuilds.Remove(w);
                }
                else if (_shut.Add(w))
                {
                    w.Window.Dispose();
                }
            }

            if (throws && _building == 0 && from == "cleanup" && _mischief.Next(6) == 0)
            {
                throw new InvalidOperationException("mischief");
            }
        }

        void Try(Action act)
        {
            var e = Caught(act);
            foreach (var one in e is AggregateException all ? all.Flatten().InnerExceptions : e is null ? [] : (IReadOnlyCollection<Exception>)[e])
            {
                if (one.Message is not ("mischief" or "broken"))
                {
                    Wrong.Add(one.ToString() is var t && t.Length > 900 ? t[..900] : one.ToString());
                }
            }
        }

        public void Run()
        {
            var before = Counts();
            for (int step = 0; step < 25; step++)
            {
                if (_open.Count == 0 || (closes && _open.Count < 3 && _random.Next(6) == 0))
                {
                    int shape = _random.Next();
                    _building++;
                    Try(() => _open.Add(new TestWindow(() => Part(new Random(shape), 0), new Size(300, 300))));
                    _building--;
                }

                Try(Change);
                foreach (var w in _open.ToArray())
                {
                    if (!_shut.Contains(w))
                    {
                        Try(() => w.Advance(TimeSpan.FromMilliseconds(400)));
                    }
                }

                _open.RemoveAll(_shut.Contains);
                if (!closes)
                {
                    Try(() => Seen.Add(_open.Count > 0 ? _open[0].Draw().Snapshot() : ""));
                }

                Try(Graph.Current.Validate);
            }

            foreach (var w in _open)
            {
                _shut.Add(w);
                Try(w.Dispose);
            }

            Try(Graph.Current.Validate);
            var after = Counts();
            if (after.Graph.Item1 > before.Graph.Item1 || after.Nodes != before.Nodes || after.Boundaries != before.Boundaries)
            {
                Wrong.Add($"leaves {before} {after}");
            }
        }

        void Change()
        {
            int what = _random.Next(9);
            switch (what)
            {
                case 0 or 1:
                    _numbers[_random.Next(3)].Value++;
                    break;
                case 2 or 3:
                    var on = _switches[_random.Next(3)];
                    on.Value = !on.Value;
                    break;
                case 4 or 5:
                    _lists[_random.Next(2)].Value = [.. Enumerable.Range(0, 8).Where(_ => _random.Next(2) == 0).OrderBy(_ => _random.Next())];
                    break;
                case 6 when _path.Now.Length < 4:
                    _ = _path.Push(_random.Next(9));
                    break;
                case 7 when _random.Next(3) == 0:
                    _ = _path.PopToRoot();
                    break;
                case 6 or 7:
                    _ = _path.Pop();
                    break;
                default:
                    if (boundaries)
                    {
                        _broken.Value = !_broken.Value;
                    }

                    break;
            }
        }

        Node Part(Random random, int depth)
        {
            var node = Div().FlexCol();
            int parts = random.Next(1, 4);
            _building++;
            try
            {
                for (int i = 0; i < parts; i++)
                {
                    if (_made++ < MostParts)
                    {
                        Add(random, node, depth);
                        Mischief("builder");
                    }
                }
            }
            finally
            {
                _building--;
            }

            return node;
        }

        void Add(Random random, Node node, int depth)
        {
            var number = _numbers[random.Next(3)];
            int shape = random.Next();
            int kind = random.Next(depth > Deepest ? 4 : 11);
            Node Inner() => Part(new Random(shape), depth + 1);
            switch (kind)
            {
                case 0:
                    Effect(() =>
                    {
                        _ = number.Value;
                        OnCleanup(() => Mischief("cleanup"));
                        Mischief("effect");
                    });
                    break;
                case 1:
                    OnCleanup(() => Mischief("cleanup"));
                    _ = node.Child(Text(() => $"{number.Value}"));
                    break;
                case 2:
                    _ = node.Child(Text(() => $"n {number.Value}"));
                    _ = Every(TimeSpan.FromSeconds(1), () => Mischief("timer"));
                    break;
                case 3:
                    Effect(() => OnCleanup(() =>
                    {
                        number.Value++;
                        Mischief("cleanup");
                    }));
                    break;
                case 4 or 5:
                    var on = _switches[random.Next(3)];
                    _ = node.Show(() => on.Value, Inner, random.Next(2) == 0 ? null : Inner);
                    break;
                case 6:
                    var list = _lists[random.Next(2)];
                    _ = node.For(() => list.Value, i => Div().Children(Text($"row {i}"), Inner()));
                    break;
                case 7:
                    var rows = _lists[random.Next(2)];
                    _ = node.Child(VirtualList(() => rows.Value, 20, r => Div().Children(Text(() => $"v {r.Item}"), Inner())).Size(60));
                    break;
                case 8 when boundaries:
                    _ = node.ErrorBoundary(() =>
                    {
                        var part = Inner();
                        Effect(() =>
                        {
                            if (_broken.Value)
                            {
                                throw new InvalidOperationException("broken");
                            }
                        });
                        return part;
                    }, (_, retry) =>
                    {
                        Effect(() =>
                        {
                            if (!_broken.Value)
                            {
                                retry();
                            }
                        });
                        return Inner();
                    });
                    break;
                case 9:
                    var motion = random.Next(2) == 0 ? ScreenMotion.None : ScreenMotion.Slide;
                    _ = node.Child(new ScreenStack<int>(_path, s => Div().Size(50).Children(Text($"s {s.Value}"), Inner())) { Motion = motion }.Host(Div().Size(50)));
                    break;
                default:
                    _ = node.Suspense(Inner, () => Text("waits"));
                    break;
            }
        }
    }
}
