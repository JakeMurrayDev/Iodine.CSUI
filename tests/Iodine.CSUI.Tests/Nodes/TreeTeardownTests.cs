using AwesomeAssertions;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.TeardownTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Rows, branches, screens, popups and windows go whole: each after what was made since, whatever its cleanups throw or close,
/// and with what they hold still able to read what was made around it.
/// </summary>
public class TreeTeardownTests
{
    [Theory]
    [InlineData("for")]
    [InlineData("virtual")]
    [InlineData("suspense")]
    public void A_row_whose_cleanup_throws_stops_none_of_the_others_from_going(string kind) => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        var tick = Signal(0);
        int runs = 0;
        List<int> cleaned = [];
        Node Row(int i)
        {
            Effect(() =>
            {
                _ = tick.Value;
                runs++;
            });
            OnCleanup(() =>
            {
                cleaned.Add(i);
                if (i == 1)
                {
                    throw new InvalidOperationException("row 1");
                }
            });
            return Div().Size(10);
        }

        var w = new TestWindow(() => kind switch
        {
            "for" => Div().Size(100).For<int>(static () => [1, 2, 3], Row),
            "virtual" => VirtualList<int>(static () => [1, 2, 3], 10, r => Row(r.Item)).Size(100),
            _ => Div().Size(100).Suspense(() =>
            {
                var r = Resource<int>(static _ => new TaskCompletionSource<int>().Task);
                _ = r.Value;
                return Row(2);
            }, () => Row(1)),
        });
        w.Draw();
        _ = Caught(w.Dispose);
        runs = 0;
        tick.Value++;
        (string.Join(",", cleaned.Order()), runs).Should().Be((kind == "suspense" ? "1,2" : "1,2,3", 0));
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void A_list_goes_on_though_a_cleanup_in_a_row_throws() => Ends(() =>
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var w = new TestWindow(() => Div().Size(50).For(() => items.Value, static i =>
        {
            OnCleanup(() =>
            {
                if (i == 2)
                {
                    throw new InvalidOperationException("The cleanup");
                }
            });
            return Text($"row {i}");
        }));
        w.Draw();
        var error = Caught(() => items.Value = [1, 3, 4]);
        w.Draw();
        error!.Message.Should().Be("The cleanup");
        w.Snapshot().ToString().Should().NotContain("row 2").And.Contain("row 4");
    });

    [Fact]
    public void A_row_made_as_another_goes_with_an_error_is_not_forgotten() => Ends(() =>
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var tick = Signal(0);
        int runs = 0;
        var w = new TestWindow(() => Div().Size(50).For(() => items.Value, i =>
        {
            OnCleanup(() =>
            {
                if (i == 2)
                {
                    throw new InvalidOperationException("The cleanup");
                }
            });
            return Text(() =>
            {
                runs += i == 4 ? 1 : 0;
                return $"row {i} {tick.Value}";
            });
        }));
        w.Draw();
        _ = Caught(() => items.Value = [1, 3, 4]);
        _ = Caught(w.Dispose);
        runs = 0;
        _ = Caught(() => tick.Value++);
        runs.Should().Be(0, "the window has closed");
    });

    [Fact]
    public void A_branch_switches_though_a_cleanup_in_it_throws() => Ends(() =>
    {
        var on = Signal(true);
        var w = new TestWindow(() => Div().Size(50).Show(() => on.Value, static () =>
        {
            OnCleanup(static () => throw new InvalidOperationException("The cleanup"));
            return Text("first");
        }, static () => Text("second")));
        w.Draw();
        var error = Caught(() => on.Value = false);
        w.Draw();
        error!.Message.Should().Be("The cleanup");
        w.Snapshot().ToString().Should().Contain("second");
    });

    [Fact]
    public void A_boundary_shows_its_fallback_though_a_cleanup_in_the_content_throws() => Ends(() =>
    {
        var broken = Signal(false);
        var w = new TestWindow(() => Div().Size(50).ErrorBoundary(() =>
        {
            OnCleanup(static () => throw new InvalidOperationException("The cleanup"));
            return Text(() => broken.Value ? throw new InvalidOperationException("The binding") : "fine");
        }, static (_, _) => Text("fallback")));
        w.Draw();
        var error = Caught(() => broken.Value = true);
        w.Draw();
        w.Snapshot().ToString().Should().Contain("fallback", $"told: {error?.Message}");
    });

    [Theory]
    [InlineData("for")]
    [InlineData("virtual")]
    public void A_row_may_close_the_window_as_it_leaves_the_list(string kind) => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        TestWindow? w = null;
        List<int> cleaned = [];
        Node Row(int i)
        {
            OnCleanup(() =>
            {
                cleaned.Add(i);
                if (i == 2)
                {
                    w!.Window.Dispose();
                }
            });
            return Div().Size(10);
        }

        w = new TestWindow(() => kind == "for"
            ? Div().Size(100).For(() => items.Value, Row)
            : VirtualList(() => items.Value, 10, r => Row(r.Item)).Size(100));
        w.Draw();
        var error = Caught(() =>
        {
            items.Value = [1, 3];
            w.Draw();
        });
        w.Dispose();
        error.Should().BeNull();
        cleaned.Order().Should().Equal(1, 2, 3);
        Graph.Current.Validate();
    });

    [Fact]
    public void A_field_that_saves_as_its_window_closes_can_read_the_selection() => Ends(() =>
    {
        List<string> saved = [];
        var w = new TestWindow(() =>
        {
            var items = new ListCollection<string, string>(static () => ["Apple", "Pear"], static s => s);
            var list = new SelectableList<string>(items);
            return Div().Size(200).Show(static () => true, () => Div().FlexCol().Children(
                Text(() => $"{list.Selected.Count} selected"),
                TextField().Size(100).Label("Name").Commits(static () => "", text => saved.Add($"{text} for {list.Selected.Count}"))));
        });
        w.Draw();
        w.Click(w.Get(Role.TextField)).Type("typed");
        var error = Caught(() =>
        {
            w.Dispose();
            _ = Dispatcher.Current.RunDue();
        });
        saved.Should().Equal(["typed for 0"], $"told: {error?.Message}");
    });

    [Theory]
    [InlineData("meter")]
    [InlineData("combobox")]
    [InlineData("selection")]
    public void A_branch_still_reads_a_part_made_before_it_and_first_used_in_it(string part) => Ends(() =>
    {
        string saved = "";
        var w = new TestWindow(() =>
        {
            var items = new ListCollection<string, string>(static () => ["Apple", "Pear"], static s => s);
            var meter = new Iodine.Headless.CSUI.Meter(static () => 7);
            var box = new Iodine.Headless.CSUI.Combobox<string>(items);
            var list = new SelectableList<string>(items);
            Func<string> read = part switch
            {
                "meter" => () => meter.Text,
                "combobox" => () => $"{box.Filtered.Count}",
                _ => () => $"{list.Selected.Count}",
            };
            return Div().Size(50).Show(static () => true, () =>
            {
                Effect(() => OnCleanup(() => saved = read()));
                return Text(read);
            });
        });
        w.Draw();
        Caught(w.Dispose).Should().BeNull();
        saved.Should().NotBeEmpty();
    });

    [Fact]
    public void A_screen_goes_before_the_one_under_it() => Ends(() =>
    {
        int saved = 0;
        var path = new ScreenPath<string>("List");
        var w = new TestWindow(() =>
        {
            Memo<int> total = default;
            return new ScreenStack<string>(path, s =>
            {
                if (s.Value == "List")
                {
                    total = Memo(static () => 7);
                    return Text(() => $"{total.Value}");
                }

                Effect(() => OnCleanup(() => saved = total.Value));
                return Text(() => $"detail {total.Value}");
            }).Host(Div().Size(200));
        });
        w.Draw();
        path.Push("Detail");
        w.Draw();
        w.Advance(TimeSpan.FromSeconds(2));
        Caught(w.Dispose).Should().BeNull();
        saved.Should().Be(7);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_window_closed_in_the_middle_of_a_drag_leaves_nothing(bool writes) => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        var count = Signal(0);
        int saved = 0;
        Node card = default;
        var w = new TestWindow(() =>
        {
            var total = Memo(() => count.Value + 7);
            OnCleanup(() => count.Value += writes ? 1 : 0);
            return Div().Size(300).Child(card = Div().Size(100).Draggable(static () => "card", _ =>
            {
                Effect(() => OnCleanup(() => saved = total.Value));
                return Text(() => $"{total.Value} {count.Value}");
            }));
        });
        w.Draw();
        w.Press(card).Hover(new Point(150, 150)).Draw();
        w.Window.DragPayload.Should().Be("card");
        var error = Caught(w.Dispose);
        error.Should().BeNull();
        count.Value++;
        Reactive.LiveCounts.Should().Be(before);
        saved.Should().Be(7);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dialog_on_its_way_out_as_the_window_closes_reads_what_was_made_before_it(bool kept) => Ends(() =>
    {
        for (int shown = 0; shown < 4; shown++)
        {
            for (int leaving = 0; leaving < 4; leaving++)
            {
                List<int> saved = [];
                var before = Reactive.LiveCounts;
                var outside = kept ? new Iodine.Headless.CSUI.Dialog() : null;
                var dialog = outside;
                var w = new TestWindow(() =>
                {
                    var total = Memo(static () => 7);
                    dialog = outside ?? new Iodine.Headless.CSUI.Dialog();
                    return Div().SizeFull().Child(dialog.Portal(() => dialog.Popup(Div().Size(100)
                        .Opacity(() => dialog.Open ? 1 : 0).Transition(StyleProps.Opacity, TimeSpan.FromMilliseconds(200))
                        .Child(Div().Show(static () => true, () =>
                        {
                            Effect(() => OnCleanup(() => saved.Add(total.Value)));
                            return Text(() => $"{total.Value}");
                        })))));
                });
                w.Draw();
                dialog!.Show();
                w.Draw().Advance(TimeSpan.FromMilliseconds(70 * shown));
                if (leaving > 0)
                {
                    dialog.Hide();
                    w.Draw().Advance(TimeSpan.FromMilliseconds(60 * (leaving - 1)));
                }

                w.Dispose();
                saved.Should().Equal([7], $"{shown} {leaving}");
                Graph.Current.Validate();
                Reactive.LiveCounts.Should().Be(before);
            }
        }
    });

    [Theory]
    [InlineData("click")]
    [InlineData("frame")]
    [InlineData("effect")]
    [InlineData("every")]
    [InlineData("bounds")]
    [InlineData("state")]
    public void A_window_closed_from_within_leaves_nothing(string from) => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        var done = Signal(false);
        TestWindow? w = null;
        bool closed = false;
        List<string> saved = [];
        Node App()
        {
            var total = Memo(static () => 7);
            _ = total.Value;
            void Close()
            {
                if (done.Value)
                {
                    closed = true;
                    w!.Window.Dispose();
                }
            }

            if (from == "frame")
            {
                _ = EveryFrame(_ => Close());
            }

            if (from == "every")
            {
                _ = Every(TimeSpan.FromSeconds(1), Close);
            }

            if (from == "effect")
            {
                Effect(Close);
            }

            var box = Div().Size(30);
            if (from == "bounds")
            {
                Effect(() =>
                {
                    _ = box.BoundsIn(box);
                    Close();
                });
            }

            return Div().Size(200).FlexCol().Children(
                Text("Close").OnClick(_ => Close()).Size(40),
                box.W(() => done.Value ? 40 : 30),
                Div().State(NodeStates.Invalid, () =>
                {
                    if (from == "state")
                    {
                        Close();
                    }

                    return done.Value;
                }).Size(10),
                Div().Show(static () => true, () =>
                {
                    Effect(() => OnCleanup(() => saved.Add($"branch {total.Value}")));
                    return Text(() => $"{total.Value} {done.Value}");
                }),
                VirtualList<int>(static () => [1, 2, 3], 10, r =>
                {
                    Effect(() => OnCleanup(() => saved.Add($"row {total.Value}")));
                    return Text(() => $"{r.Item} {done.Value}");
                }).Size(50));
        }

        w = new TestWindow(App);
        w.Draw();
        done.Value = true;
        if (from == "click")
        {
            w.Click(w.GetByText("Close"));
        }
        else if (!closed)
        {
            w.Advance(TimeSpan.FromSeconds(2));
        }

        closed.Should().BeTrue();
        w.Dispose();
        saved.Should().HaveCount(4).And.OnlyContain(static t => t.EndsWith('7'));
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_timer_may_close_its_window_and_open_the_next_or_build_it_again(bool rebuild) => Ends(() =>
    {
        TestWindow? splash = null, main = null;
        var count = Signal(0);
        int seen = -1;
        var list = new ListCollection<string, string>(static () => ["Apple"], static s => s);
        Node Main()
        {
            Effect(() => seen = count.Value + list.Count);
            return Div().Size(20).Show(() => count.Value > 0, static () => Div());
        }

        bool again = false;
        splash = new TestWindow(() =>
        {
            if (again)
            {
                return Main();
            }

            again = true;
            After(TimeSpan.FromSeconds(1), () =>
            {
                if (rebuild)
                {
                    splash!.Window.Rebuild();
                }
                else
                {
                    splash!.Window.Dispose();
                    main = new TestWindow(Main);
                }
            });
            return Div();
        });
        splash.Advance(TimeSpan.FromSeconds(2));
        count.Value = 5;
        seen.Should().Be(6);
        Graph.Current.Validate();
        main?.Dispose();
        splash.Dispose();
        Graph.Current.Validate();
    });

    [Fact]
    public void What_a_timer_makes_after_it_closed_its_window_belongs_to_no_stranger() => Ends(() =>
    {
        TestWindow? splash = null, main = null;
        var count = Signal(0);
        List<int> seen = [];
        splash = new TestWindow(() =>
        {
            Effect(() => After(TimeSpan.FromSeconds(1), () =>
            {
                splash!.Window.Dispose();
                main = new TestWindow(() => Div().Size(100).FlexCol().Children(
                    Text(() => $"{count.Value}"), Text(() => $"{count.Value}"), Text(() => $"{count.Value}"),
                    Text(() => $"{count.Value}"), Text(() => $"{count.Value}"), Text(() => $"{count.Value}")));
                Effect(() => seen.Add(count.Value));
            }));
            return Div();
        });
        splash.Advance(TimeSpan.FromSeconds(2));
        count.Value = 1;
        count.Value = 2;
        count.Value = 3;
        seen.Should().Equal(0, 1, 2, 3);
        main!.Dispose();
    });

    [Fact]
    public void A_timer_that_closes_its_window_may_start_another_timer() => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        TestWindow? w = null;
        int ticks = 0;
        w = new TestWindow(() =>
        {
            After(TimeSpan.FromSeconds(1), () =>
            {
                w!.Window.Dispose();
                After(TimeSpan.FromSeconds(1), () => ticks++);
            });
            return Div();
        });
        w.Advance(TimeSpan.FromSeconds(2));
        w.Dispose();
        Graph.Current.Validate();
        Scope(static () => { }).Dispose();
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void The_app_is_served_by_a_window_still_open_after_one_closes_another() => Ends(() =>
    {
        var before = Reactive.LiveCounts;
        TestWindow? inspector = null;
        var first = new TestWindow(() =>
        {
            OnCleanup(() => inspector!.Dispose());
            return Div();
        });
        inspector = new TestWindow(static () => Div());
        var third = new TestWindow(static () => Div());
        first.Dispose();
        bool served = !Graph.Current.Serving.IsDisposed;
        var items = Signal<IReadOnlyList<string>>(["Apple"]);
        var list = new ListCollection<string, string>(() => items.Value, static s => s);
        Effect(() => _ = list.Count).Dispose();
        third.Dispose();
        (served, Reactive.LiveCounts).Should().Be((true, before), "a window was still open, and what joined it goes with it");
    });

    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    [InlineData(400)]
    public void Random_trees_read_what_was_made_before_them_and_leave_nothing(int first)
    {
        for (int seed = first; seed < first + 200; seed++)
        {
            int of = seed;
            Caught(() => Ends(() => new RandomTree(new Random(of)).Run())).Should().BeNull($"tree {seed} has to hold");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public void What_an_app_keeps_is_followed_through_windows_that_come_and_go(int first)
    {
        for (int seed = first; seed < first + 300; seed++)
        {
            int of = seed;
            Caught(() => Ends(() => Windows(new Random(of)))).Should().BeNull($"windows {seed} have to hold");
        }
    }

    static void Windows(Random random)
    {
        var before = Reactive.LiveCounts;
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var list = new ListCollection<int, int>(() => items.Value, static i => i);
        var filtered = new FilteredCollection<int>(list, static () => "");
        List<TestWindow> open = [];
        List<string> wrong = [];
        int app = -1;
        Effect follows = default;
        Node Body()
        {
            bool shows = random.Next(2) == 0;
            bool saves = random.Next(2) == 0;
            return Div().Size(100).Show(() => shows || items.Value.Count > 3, () =>
            {
                if (saves)
                {
                    Effect(() => OnCleanup(() =>
                    {
                        if (filtered.Count != items.Peek().Count || list.Count != items.Peek().Count)
                        {
                            wrong.Add("a cleanup read another count");
                        }
                    }));
                }

                return random.Next(2) == 0
                    ? Text(() => $"{filtered.Count}")
                    : VirtualList(() => items.Value, 10, _ => Text(() => $"{list.Count}")).Size(50);
            });
        }

        for (int step = 0; step < 25; step++)
        {
            switch (random.Next(6))
            {
                case 0 when open.Count < 3:
                    open.Add(new TestWindow(Body));
                    break;
                case 1 when open.Count > 1 || (open.Count == 1 && follows.IsDisposed):
                    int at = random.Next(open.Count);
                    open[at].Dispose();
                    open.RemoveAt(at);
                    break;
                case 2 when open.Count > 0:
                    open[random.Next(open.Count)].Window.Rebuild();
                    break;
                case 3 when follows.IsDisposed && open.Count > 0:
                    follows = Effect(() => app = filtered.Count);
                    break;
                case 4 when open.Count > 0:
                    _ = open[random.Next(open.Count)].Click(new Point(5, 5)).Draw();
                    break;
                default:
                    items.Value = [.. Enumerable.Range(0, random.Next(6))];
                    break;
            }

            Graph.Current.Validate();
            if (!follows.IsDisposed)
            {
                app.Should().Be(items.Peek().Count, $"at step {step}");
            }
        }

        follows.Dispose();
        foreach (var w in open)
        {
            w.Dispose();
        }

        wrong.Should().BeEmpty();
        Reactive.LiveCounts.Should().Be(before);
    }

    /// <summary>Branches, lists, boundaries and the rest inside one another, whose cleanups write and read memos made around them, changed at random.</summary>
    sealed class RandomTree(Random random)
    {
        const int MostParts = 4000, Deepest = 2;
        static readonly Context<string> Path = new("");
        readonly Signal<int>[] _numbers = [Signal(0), Signal(1), Signal(2)];
        readonly Signal<bool>[] _switches = [Signal(true), Signal(false), Signal(true)];
        readonly Signal<IReadOnlyList<int>>[] _lists = [Signal<IReadOnlyList<int>>([1, 2, 3]), Signal<IReadOnlyList<int>>([4])];
        readonly Signal<bool> _broken = Signal(false);
        readonly List<string> _wrong = [];
        int _made, _name;

        public void Run()
        {
            var before = Reactive.LiveCounts;
            var w = new TestWindow(() => Part(0, "", []), new Size(300, 300));
            for (int step = 0; step < 15; step++)
            {
                Change();
                if (random.Next(3) == 0)
                {
                    using (BatchScope())
                    {
                        Change();
                        Change();
                    }
                }

                if (random.Next(2) == 0)
                {
                    w.Draw();
                }

                if (random.Next(20) == 0)
                {
                    w.Window.Rebuild();
                }

                Graph.Current.Validate();
            }

            w.Dispose();
            _wrong.Should().BeEmpty();
            Graph.Current.Validate();
            Reactive.LiveCounts.Nodes.Should().BeLessThanOrEqualTo(before.Nodes, "closing a large window trims, and lets the app's theme go too");
        }

        void Change()
        {
            switch (random.Next(7))
            {
                case 0 or 1:
                    _numbers[random.Next(3)].Value++;
                    break;
                case 2 or 3:
                    var on = _switches[random.Next(3)];
                    on.Value = !on.Value;
                    break;
                case 4 or 5:
                    _lists[random.Next(2)].Value = [.. Enumerable.Range(0, 8).Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next())];
                    break;
                default:
                    _broken.Value = !_broken.Value;
                    break;
            }
        }

        Node Part(int depth, string path, List<(Memo<string> Memo, Func<string> Expected)> around)
        {
            List<(Memo<string> Memo, Func<string> Expected)> seen = [.. around];
            var node = Div().FlexCol();
            int parts = random.Next(1, 4);
            for (int i = 0; i < parts; i++)
            {
                if (_made++ < MostParts)
                {
                    Add(node, depth, path, seen);
                }
            }

            return node;
        }

        void Add(Node node, int depth, string path, List<(Memo<string> Memo, Func<string> Expected)> seen)
        {
            int n = ++_name;
            var number = _numbers[random.Next(3)];
            var at = seen.ToList();
            switch (random.Next(depth > Deepest ? 4 : 10))
            {
                case 0 or 1:
                    seen.Add((Memo(() => $"{n} {Path.Value} {number.Value}"), () => $"{n} {path} {number.Peek()}"));
                    break;
                case 2:
                    Effect(() =>
                    {
                        _ = number.Value;
                        OnCleanup(() => Check(at));
                    });
                    break;
                case 3:
                    Effect(() => OnCleanup(() =>
                    {
                        number.Value++;
                        Check(at);
                    }));
                    _ = node.Child(Text(() => $"{number.Value}"));
                    break;
                case 4:
                    var on = _switches[random.Next(3)];
                    _ = node.Show(() => on.Value, () => Part(depth + 1, path, at), random.Next(2) == 0 ? null : () => Part(depth + 1, path, at));
                    break;
                case 5:
                    var list = _lists[random.Next(2)];
                    _ = node.For(() => list.Value, _ => Part(depth + 1, path, at));
                    break;
                case 6:
                    var rows = _lists[random.Next(2)];
                    _ = node.Child(VirtualList(() => rows.Value, 20, _ => Part(depth + 1, path, at)).Size(60));
                    break;
                case 7:
                    _ = node.Child(Provide(Path, path + n, () => Part(depth + 1, path + n, at)));
                    break;
                case 8:
                    bool breaks = random.Next(2) == 0;
                    _ = node.ErrorBoundary(() =>
                    {
                        var part = Part(depth + 1, path, at);
                        Effect(() =>
                        {
                            if (breaks && _broken.Value)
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
                        return Part(depth + 1, path, at);
                    });
                    break;
                default:
                    _ = node.Suspense(() => Part(depth + 1, path, at), () => Part(depth + 1, path, at));
                    break;
            }
        }

        void Check(List<(Memo<string> Memo, Func<string> Expected)> seen)
        {
            foreach (var (memo, expected) in seen)
            {
                string got;
                try { got = memo.Peek(); }
                catch (Exception e) { got = e.GetType().Name; }

                if (got != expected())
                {
                    _wrong.Add($"{got} and not {expected()}");
                }
            }
        }
    }
}
