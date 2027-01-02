using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Parts of a tree that fail as they are built or taken down: a list's map, a branch's builder, a window's root function
/// or a cleanup that throws, and windows used after they are disposed. Each leaves the graph and the node store as they
/// were, and nothing it made goes on running.
/// </summary>
public class BuildFailureTests
{
    static string Shown(Node n)
    {
        var parts = new List<string>();
        void Walk(Node x)
        {
            string text;
            try { text = x.Text; }
            catch (InvalidOperationException) { text = ""; }
            if (text.Length > 0)
            {
                parts.Add(text);
            }

            foreach (var c in x.ChildNodes)
            {
                Walk(c);
            }
        }
        Walk(n);
        return string.Join("|", parts);
    }

    static void Counted(Action test) => TestWindow.Run(() =>
    {
        var graph = Reactive.LiveCounts;
        var ui = UI.LiveCounts;
        test();
        Graph.Current.Validate();
        UiStore.Current.Validate();
        Reactive.LiveCounts.Should().Be(graph);
        UI.LiveCounts.Should().Be(ui);
        UiStore.Current.WindowCount.Should().Be(0);
    });

    [Fact]
    public void A_list_row_that_throws_inside_a_boundary_leaves_no_rows_running_behind_the_fallback() => Counted(() =>
    {
        var items = Signal<IReadOnlyList<int>>(new[] { 1, 2 });
        var tick = Signal(0);
        int rowRuns = 0;
        Node root = default;
        var w = new TestWindow(() => root = Div().ErrorBoundary(() => Div().For(items, i =>
        {
            var n = Div().Child(Text(() => { rowRuns++; return $"{i}:{tick.Value}"; }));
            if (i == 99)
            {
                throw new InvalidOperationException("bad row");
            }

            return n;
        }), (e, r) => Text("fallback: " + e.Message)));
        Shown(root).Should().Be("1:0|2:0");
        items.Value = new[] { 1, 2, 3, 99 };
        w.Draw();
        Shown(root).Should().Be("fallback: bad row");
        rowRuns = 0;
        tick.Value = 1;
        rowRuns.Should().Be(0);
        w.Dispose();
    });

    [Fact]
    public void A_list_whose_first_rows_fail_without_a_boundary_shows_none_and_builds_them_once_they_can() => Counted(() =>
    {
        var items = Signal<IReadOnlyList<int>>(Array.Empty<int>());
        bool bad = true;
        Node root = default;
        var w = new TestWindow(() => root = Div().For(items, i => bad && i == 3 ? throw new InvalidOperationException("row") : Text(i.ToString())));
        var write = () => items.Value = new[] { 1, 2, 3 };
        write.Should().Throw<InvalidOperationException>().WithMessage("row");
        w.Draw();
        Shown(root).Should().BeEmpty();
        bad = false;
        items.Value = new[] { 1, 3 };
        w.Draw();
        Shown(root).Should().Be("1|3");
        w.Dispose();
    });

    [Fact]
    public void A_list_change_that_fails_part_way_keeps_the_rows_it_had_and_undoes_the_ones_it_made() => Counted(() =>
    {
        var items = Signal<IReadOnlyList<int>>(new[] { 1, 2 });
        var tick = Signal(0);
        int runs = 0;
        Node root = default;
        var w = new TestWindow(() => root = Div().For(items, i => i == 99
            ? throw new InvalidOperationException("row")
            : Text(() => { runs++; return $"{i}:{tick.Value}"; })));
        var write = () => items.Value = new[] { 1, 5, 6, 99 };
        write.Should().Throw<InvalidOperationException>().WithMessage("row");
        w.Draw();
        Shown(root).Should().Be("1:0|2:0");
        runs = 0;
        tick.Value = 1;
        runs.Should().Be(2);
        items.Value = new[] { 1, 5 };
        w.Draw();
        Shown(root).Should().Be("1:1|5:1");
        w.Dispose();
    });

    [Fact]
    public void A_branch_that_throws_later_inside_a_boundary_leaves_nothing_running() => Counted(() =>
    {
        var flag = Signal(false);
        var tick = Signal(0);
        int runs = 0;
        Node root = default;
        var w = new TestWindow(() => root = Div().ErrorBoundary(() => Div().Show(() => flag.Value, () =>
        {
            Div().Child(Text(() => { runs++; return "half " + tick.Value; }));
            throw new InvalidOperationException("branch");
        }), (e, r) => Text("fallback: " + e.Message)));
        flag.Value = true;
        w.Draw();
        Shown(root).Should().Be("fallback: branch");
        runs = 0;
        tick.Value = 1;
        runs.Should().Be(0);
        w.Dispose();
    });

    [Fact]
    public void A_branch_that_throws_without_a_boundary_shows_nothing_and_builds_again_on_the_next_change() => Counted(() =>
    {
        var flag = Signal(false);
        bool bad = true;
        Node root = default;
        var w = new TestWindow(() => root = Div().Show(() => flag.Value, () => bad ? throw new InvalidOperationException("then") : Text("then"), () => Text("else")));
        Shown(root).Should().Be("else");
        var write = () => flag.Value = true;
        write.Should().Throw<InvalidOperationException>().WithMessage("then");
        w.Draw();
        Shown(root).Should().BeEmpty();
        flag.Value = false;
        w.Draw();
        Shown(root).Should().Be("else");
        bad = false;
        flag.Value = true;
        w.Draw();
        Shown(root).Should().Be("then");
        w.Dispose();
    });

    [Fact]
    public void A_cleanup_that_throws_when_a_binding_runs_again_goes_to_its_boundary() => Counted(() =>
    {
        var s = Signal(0);
        Node root = default;
        var w = new TestWindow(() => root = Div().ErrorBoundary(() => Div().Child(Text(() =>
        {
            int v = s.Value;
            OnCleanup(() =>
            {
                if (v == 0)
                {
                    throw new InvalidOperationException("cleanup");
                }
            });
            return v.ToString();
        })), (e, r) => Text("fallback: " + e.Message)));
        Shown(root).Should().Be("0");
        s.Value = 1;
        w.Draw();
        Shown(root).Should().Be("fallback: cleanup");
        w.Dispose();
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_branch_being_taken_away_never_runs_on_the_data_that_takes_it_away(bool dataFirst, bool throughMemos) => Counted(() =>
    {
        var user = Signal<string?>("ann");
        var loggedIn = Signal(true);
        int runs = 0;
        Node root = default;
        var w = new TestWindow(() =>
        {
            var name = Memo(() => user.Value);
            var shown = Memo(() => loggedIn.Value);
            return root = Div().Show(() => throughMemos ? shown.Value : loggedIn.Value,
                () => Div().Child(Text(() => { runs++; return (throughMemos ? name.Value : user.Value)!.ToUpperInvariant(); })));
        });
        Shown(root).Should().Be("ANN");
        runs = 0;
        Batch(() =>
        {
            if (dataFirst)
            {
                user.Value = null;
                loggedIn.Value = false;
            }
            else
            {
                loggedIn.Value = false;
                user.Value = null;
            }
        });
        runs.Should().Be(0);
        w.Draw();
        Shown(root).Should().BeEmpty();
        w.Dispose();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_list_row_being_removed_never_runs_on_the_data_that_removes_it(bool dataFirst) => Counted(() =>
    {
        var store = new Dictionary<int, string> { [1] = "a", [2] = "b" };
        var version = Signal(0);
        var ids = Signal<IReadOnlyList<int>>(new[] { 1, 2 });
        int runs = 0;
        Node root = default;
        var w = new TestWindow(() => root = Div().For(ids, id => Text(() => { _ = version.Value; runs++; return store[id]; })));
        Shown(root).Should().Be("a|b");
        runs = 0;
        Batch(() =>
        {
            store.Remove(2);
            if (dataFirst)
            {
                version.Value++;
                ids.Value = new[] { 1 };
            }
            else
            {
                ids.Value = new[] { 1 };
                version.Value++;
            }
        });
        runs.Should().Be(1);
        w.Draw();
        Shown(root).Should().Be("a");
        w.Dispose();
    });

    [Fact]
    public void A_root_function_that_throws_leaves_nothing_behind() => Counted(() =>
    {
        var s = Signal(0);
        int runs = 0;
        var mount = () => new TestWindow(() =>
        {
            Div().Child(Text(() => { runs++; return "x" + s.Value; }));
            throw new InvalidOperationException("app failed to build");
        });
        mount.Should().Throw<InvalidOperationException>().WithMessage("app failed to build");
        runs = 0;
        s.Value = 1;
        runs.Should().Be(0);
    });

    [Fact]
    public void A_window_whose_cleanup_throws_is_still_taken_down_whole() => Counted(() =>
    {
        new TestWindow(() => Div().Child(Text(() => "bound"))).Dispose();
        int timers = Dispatcher.Current.TimerCount;
        var w = new TestWindow(() =>
        {
            OnCleanup(() => throw new InvalidOperationException("cleanup"));
            return Div().Child(Text("hi")).Child(Text(() => "bound"));
        });
        var dispose = () => w.Dispose();
        dispose.Should().Throw<InvalidOperationException>().WithMessage("cleanup");
        Dispatcher.Current.TimerCount.Should().Be(timers);
        dispose.Should().NotThrow();
    });

    [Fact]
    public void A_disposed_window_neither_draws_nor_takes_input_and_leaves_the_next_window_alone() => Counted(() =>
    {
        Node button = default;
        var w1 = new TestWindow(() => Div().SizeFull().Child(button = Div().W(100).H(40).OnClick(_ => { })));
        var at = new Point(button.WindowPosition.X + 5, button.WindowPosition.Y + 5);
        w1.Window.Dispose();
        int clicks = 0;
        Node other = default;
        var width = Signal(300f);
        var w2 = new TestWindow(() => other = Div().SizeFull()
            .Child(Div().W(100).H(40).OnClick(_ => clicks++))
            .Child(Div().H(10).Bind(() => width.Value, static (n, v) => n.StyleRef.Width = Length.Px(v))), size: new Size(400, 300));
        var laidOut = other.Layout;
        w1.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left)).Should().BeFalse();
        w1.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left)).Should().BeFalse();
        clicks.Should().Be(0);
        width.Value = 200f;
        w1.Window.IsDirty.Should().BeFalse();
        w1.Window.Draw().Should().BeFalse();
        other.Layout.Should().Be(laidOut);
        w2.Draw();
        (other.Layout.Width, other.Layout.Height).Should().Be((400f, 300f));
        w2.Dispose();
    });

    [Fact]
    public void A_window_closed_by_its_own_click_handler_ignores_what_comes_after() => Counted(() =>
    {
        TestWindow w = null!;
        Node button = default;
        w = new TestWindow(() => Div().SizeFull().Child(button = Div().W(100).H(40).OnClick(_ => w.Window.Dispose())));
        var at = new Point(button.WindowPosition.X + 5, button.WindowPosition.Y + 5);
        w.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        w.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        w.Window.Dispatch(new MouseMoveEvent(at)).Should().BeFalse();
        w.Window.Draw().Should().BeFalse();
    });

    [Fact]
    public void A_rebuild_whose_root_function_throws_shows_the_error_and_the_next_rebuild_recovers() => Counted(() =>
    {
        int thread = Environment.CurrentManagedThreadId;
        var reported = new List<Exception>();
        EventHandler<UnhandledErrorEventArgs> handler = (_, e) =>
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                reported.Add(e.Error);
            }
        };
        bool bad = false;
        var s = Signal(0);
        int runs = 0;
        var w = new TestWindow(() =>
        {
            var root = Div().Child(Text(() => { runs++; return "ok " + s.Value; }));
            return bad ? throw new InvalidOperationException("new code") : root;
        });
        Shown(w.Window.Root).Should().Be("ok 0");
        bad = true;
        Diagnostics.UnhandledError += handler;
        try { w.Window.Rebuild(); }
        finally { Diagnostics.UnhandledError -= handler; }
        w.Draw();
        reported.Select(e => e.Message).Should().Equal("new code");
        Shown(w.Window.Root).Should().Contain("new code");
        runs = 0;
        s.Value = 1;
        runs.Should().Be(0);
        bad = false;
        w.Window.Rebuild();
        w.Draw();
        Shown(w.Window.Root).Should().Be("ok 1");
        w.Dispose();
    });

    [Fact]
    public void Work_that_throws_in_a_dispatcher_pass_goes_to_the_unhandled_error_handler_or_on_up() => TestWindow.Run(() =>
    {
        int thread = Environment.CurrentManagedThreadId;
        var seen = new List<string>();
        bool handle = true;
        EventHandler<UnhandledErrorEventArgs> handler = (_, e) =>
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                seen.Add(e.Error.Message);
                e.Handled = handle;
            }
        };
        var d = Dispatcher.Current;
        int after = 0;
        Diagnostics.UnhandledError += handler;
        try
        {
            d.Post(() => throw new InvalidOperationException("posted"));
            d.Post(() => after++);
            UI.After(TimeSpan.Zero, () => throw new InvalidOperationException("timer"));
            d.RunDue();
            seen.Should().Equal("posted", "timer");
            after.Should().Be(1);
            handle = false;
            d.Post(() => throw new InvalidOperationException("not handled"));
            var pass = () => d.RunDue();
            pass.Should().Throw<InvalidOperationException>().WithMessage("not handled");
        }
        finally { Diagnostics.UnhandledError -= handler; }
    });

    [Fact]
    public void Messages_from_outside_the_app_go_to_the_message_handler() => TestWindow.Run(() =>
    {
        int thread = Environment.CurrentManagedThreadId;
        var seen = new List<string>();
        Action<DiagnosticMessage> handler = m =>
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                seen.Add(m.ToString());
            }
        };
        Diagnostics.Message += handler;
        try
        {
            Diagnostics.Report(DiagnosticOrigin.Gpu, "validation");
            Diagnostics.Report(DiagnosticOrigin.Accessibility, "no adapter");
            Diagnostics.Report(DiagnosticOrigin.Platform, "dialog", new InvalidOperationException("x"));
        }
        finally { Diagnostics.Message -= handler; }
        seen.Should().Equal("Gpu: validation", "Accessibility: no adapter", "Platform: dialog");
    });

    [Fact]
    public void An_image_file_that_cannot_be_read_says_why_and_leaves_its_box_empty() => TestWindow.Run(() =>
    {
        int thread = Environment.CurrentManagedThreadId;
        var seen = new List<DiagnosticMessage>();
        Action<DiagnosticMessage> handler = m =>
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                seen.Add(m);
            }
        };
        string path = Path.Combine(Path.GetTempPath(), "iodine-missing-" + Guid.NewGuid().ToString("N") + ".png");
        Node image = default;
        var w = new TestWindow(() => Div().Child(image = UI.Image(path).W(20).H(20)));
        Diagnostics.Message += handler;
        try
        {
            for (int i = 0; i < 500 && seen.Count == 0; i++)
            {
                Thread.Sleep(10);
                Dispatcher.Current.RunDue();
            }
        }
        finally { Diagnostics.Message -= handler; }
        seen.Should().ContainSingle().Which.Origin.Should().Be(DiagnosticOrigin.Image);
        seen[0].Text.Should().Contain(path);
        seen[0].Error.Should().BeAssignableTo<IOException>();
        image.IsAlive.Should().BeTrue();
        w.Dispose();
    });

    [Fact]
    public void A_node_made_for_a_page_that_never_opens_goes_with_the_window() => Counted(() =>
    {
        for (int i = 0; i < 3; i++)
        {
            var opened = Signal(false);
            using var w = new TestWindow(() =>
            {
                var search = Div().Hover(s => s.Bg(Rgba.Black)).Label("Search").Focusable().Child(Text("Search"));
                return Div().Show(() => opened.Value, () => Div().Child(search));
            });
            w.Draw();
        }
    });

    [Fact]
    public void A_node_made_ahead_and_put_in_a_page_later_is_there_and_goes_once() => Counted(() =>
    {
        var opened = Signal(false);
        Node search = default, root = default;
        using (var w = new TestWindow(() =>
        {
            search = Div().Label("Search").Child(Text("Search"));
            return root = Div().Show(() => opened.Value, () => Div().Child(search));
        }))
        {
            w.Draw();
            search.IsAlive.Should().BeTrue();
            opened.Value = true;
            w.Draw();
            Shown(root).Should().Be("Search");
            opened.Value = false;
            w.Draw();
        }

        search.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_node_a_row_or_a_branch_made_and_put_nowhere_goes_with_it() => Counted(() =>
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var shown = Signal(true);
        var made = new List<Node>();
        Node Extra()
        {
            var node = Div().Child(Text("extra"));
            made.Add(node);
            return node;
        }

        using var w = new TestWindow(() => Div().Children(
            Div().For(items, i => { _ = Extra(); return Text($"{i}"); }),
            Div().Show(() => shown.Value, () => { _ = Extra(); return Text("branch"); })));
        w.Draw();
        made.Should().HaveCount(4).And.OnlyContain(n => n.IsAlive);

        items.Value = [1, 3];
        w.Draw();
        made.Count(n => n.IsAlive).Should().Be(3, "the row that went took its own");
        shown.Value = false;
        w.Draw();
        made.Count(n => n.IsAlive).Should().Be(2, "and so did the branch");
    });

    [Fact]
    public void A_node_one_branch_made_and_another_shows_stays_as_the_first_goes() => Counted(() =>
    {
        var first = Signal(true);
        Node kept = default, home = default, root = default;
        using var w = new TestWindow(() => root = Div().Children(
            home = Div(),
            Div().Show(() => first.Value, () => { kept = Div().Child(Text("kept")); return Div(); })));
        w.Draw();
        home.Child(kept);
        first.Value = false;
        w.Draw();
        kept.IsAlive.Should().BeTrue();
        Shown(root).Should().Be("kept");
    });
}
