using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Loading boundaries: a resource read during its first load holds up the nearest one, which shows its fallback,
/// keeping the content built out of the tree, until every load it waits on is over.
/// </summary>
public class SuspenseTests
{
    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static readonly CpuHost Host = new(TextSystem.CreateDefault());

    /// <summary>The texts of the window's text nodes, in tree order.</summary>
    static string Shown(SignalWindow w)
    {
        var parts = new List<string>();
        void Walk(Node n)
        {
            if (n.Style.Hidden)
            {
                return;
            }

            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 && n.Text.Length > 0)
            {
                parts.Add(n.Text);
            }

            foreach (var c in n.ChildNodes)
            {
                Walk(c);
            }
        }
        Walk(w.Root);
        return string.Join(" ", parts);
    }

    [Fact]
    public void The_fallback_shows_until_every_first_load_lands_with_the_content_kept_running() => Run(d =>
    {
        var a = new TaskCompletionSource<string>();
        var b = new TaskCompletionSource<string>();
        int runs = 0;
        var w = SignalWindow.Mount(Host, () =>
        {
            var ra = Resource(_ => a.Task);
            var rb = Resource(_ => b.Task);
            return Div().Suspense(
                () => Div().Children(
                    Text(() => { runs++; return ra.Value ?? "-"; }),
                    Text(() => rb.Value ?? "-")),
                () => Text("loading"));
        });
        w.Draw();
        Shown(w).Should().Be("loading");
        runs.Should().Be(1);
        a.SetResult("A");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("loading");
        runs.Should().Be(2);
        b.SetResult("B");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("A B");
    });

    [Fact]
    public void Refreshing_keeps_the_content_and_a_source_never_set_holds_nothing_up() => Run(d =>
    {
        var id = Signal<int?>(1);
        var none = Signal<int?>(null);
        var loads = new Dictionary<int, TaskCompletionSource<string>>();
        var w = SignalWindow.Mount(Host, () =>
        {
            var r = Resource(() => id.Value, (int? i, CancellationToken _) => (loads[i!.Value] = new()).Task);
            var idle = Resource(() => none.Value, (int? i, CancellationToken _) => Task.FromResult("never"));
            return Div().Suspense(() => Div().Children(
                    Text(() => r.Value ?? "-"),
                    Text(() => idle.Value ?? "nothing")),
                () => Text("loading"));
        });
        w.Draw();
        Shown(w).Should().Be("loading");
        loads[1].SetResult("one");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("one nothing");
        id.Value = 2;
        w.Draw();
        Shown(w).Should().Be("one nothing");
        loads[2].SetResult("two");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("two nothing");
    });

    [Fact]
    public void A_failed_load_lets_the_content_show_and_throws_to_the_error_boundary() => Run(d =>
    {
        var load = new TaskCompletionSource<string>();
        var w = SignalWindow.Mount(Host, () =>
        {
            var r = Resource(_ => load.Task);
            return Div().ErrorBoundary(
                () => Div().Suspense(() => Text(() => r.Value ?? "-"), () => Text("loading")),
                (e, _) => Text("failed: " + e.Message));
        });
        w.Draw();
        Shown(w).Should().Be("loading");
        load.SetException(new InvalidOperationException("offline"));
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("failed: offline");
    });

    [Fact]
    public void The_nearest_boundary_waits_and_a_read_in_a_fallback_holds_up_the_next_one_out() => Run(d =>
    {
        var outer = new TaskCompletionSource<string>();
        var inner = new TaskCompletionSource<string>();
        var hint = new TaskCompletionSource<string>();
        var w = SignalWindow.Mount(Host, () =>
        {
            var ro = Resource(_ => outer.Task);
            var ri = Resource(_ => inner.Task);
            var rh = Resource(_ => hint.Task);
            return Div().Suspense(() => Div().Children(
                    Text(() => ro.Value ?? "-"),
                    Div().Suspense(() => Text(() => ri.Value ?? "-"), () => Text(() => "inner loading " + (rh.Value ?? "")))),
                () => Text("outer loading"));
        });
        w.Draw();
        Shown(w).Should().Be("outer loading");
        outer.SetResult("O");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("outer loading");
        hint.SetResult("soon");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("O inner loading soon");
        inner.SetResult("I");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("O I");
    });

    [Fact]
    public void Closing_a_waiting_boundary_frees_its_content() => Run(d =>
    {
        var show = Signal(true);
        var load = new TaskCompletionSource<string>();
        var w = SignalWindow.Mount(Host, () => Div().Show(() => show.Value, () =>
        {
            var r = Resource(_ => load.Task);
            return Div().Suspense(() => Div().Children(Text(() => r.Value ?? "-"), Div(), Div()), () => Text("loading"));
        }));
        w.Draw();
        int live = UiStore.Current.Tree.LiveCount;
        show.Value = false;
        w.Draw();
        (UiStore.Current.Tree.LiveCount <= live - 6).Should().BeTrue($"{live} -> {UiStore.Current.Tree.LiveCount}");
        load.SetResult("late");
        d.RunDue();
        w.Draw();
        Shown(w).Should().Be("");
    });

    [Fact]
    public void Closing_a_boundary_that_went_back_to_its_fallback_frees_the_content_it_had_shown() => Run(d =>
    {
        var show = Signal(true);
        var source = Signal<int?>(null);
        var load = new TaskCompletionSource<string>();
        var w = SignalWindow.Mount(Host, () => Div().Show(() => show.Value, () =>
        {
            var r = Resource(() => source.Value, (int? _, CancellationToken _) => load.Task);
            return Div().Suspense(() => Div().Children(Text(() => r.Value ?? "-"), Div(), Div()), () => Text("loading"));
        }));
        w.Draw();
        Shown(w).Should().Be("-");
        source.Value = 1;
        w.Draw();
        Shown(w).Should().Be("loading");
        int live = UiStore.Current.Tree.LiveCount;
        show.Value = false;
        w.Draw();
        (UiStore.Current.Tree.LiveCount <= live - 6).Should().BeTrue(
            $"the content set aside for the fallback goes with the boundary: {live} -> {UiStore.Current.Tree.LiveCount}");
        UiStore.Current.Validate();
    });

    [Fact]
    public void Focus_inside_content_that_goes_back_to_its_fallback_moves_out() => Run(d =>
    {
        var source = Signal<int?>(null);
        var load = new TaskCompletionSource<string>();
        Node panel = default, field = default;
        var w = SignalWindow.Mount(Host, () =>
        {
            var r = Resource(() => source.Value, (int? _, CancellationToken _) => load.Task);
            return panel = Div().Label("Panel").Focusable().Suspense(
                () => Div().Children(Text(() => r.Value ?? "-"), field = Div().Label("Field").Focusable()),
                () => Text("loading"));
        });
        w.Draw();
        w.SetFocus(field);
        w.Focused.Should().Be(field);
        source.Value = 1;
        w.Draw();
        Shown(w).Should().Be("loading");
        w.Focused.Should().Be(panel, "the field went with the content, out of the window, though it lives on");
        w.CheckInvariants();
    });
}
