using System.Runtime.ExceptionServices;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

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
            if (n.Style.Hidden) return;
            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 && n.Text.Length > 0) parts.Add(n.Text);
            foreach (var c in n.ChildNodes) Walk(c);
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
        Assert.Equal("loading", Shown(w));
        Assert.Equal(1, runs);                    // built at once
        a.SetResult("A");
        d.RunDue();
        w.Draw();
        Assert.Equal("loading", Shown(w));        // still waiting on the other
        Assert.Equal(2, runs);                    // its bindings run while it waits
        b.SetResult("B");
        d.RunDue();
        w.Draw();
        Assert.Equal("A B", Shown(w));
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
        Assert.Equal("loading", Shown(w));
        loads[1].SetResult("one");
        d.RunDue();
        w.Draw();
        Assert.Equal("one nothing", Shown(w));
        id.Value = 2;                             // loads again with a value in hand
        w.Draw();
        Assert.Equal("one nothing", Shown(w));
        loads[2].SetResult("two");
        d.RunDue();
        w.Draw();
        Assert.Equal("two nothing", Shown(w));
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
        Assert.Equal("loading", Shown(w));
        load.SetException(new InvalidOperationException("offline"));
        d.RunDue();
        w.Draw();
        Assert.Equal("failed: offline", Shown(w));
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
        Assert.Equal("outer loading", Shown(w));
        outer.SetResult("O");
        d.RunDue();
        w.Draw();
        Assert.Equal("outer loading", Shown(w));  // the inner fallback reads a load: that holds up the outer one
        hint.SetResult("soon");
        d.RunDue();
        w.Draw();
        Assert.Equal("O inner loading soon", Shown(w));
        inner.SetResult("I");
        d.RunDue();
        w.Draw();
        Assert.Equal("O I", Shown(w));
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
        Assert.True(UiStore.Current.Tree.LiveCount <= live - 6, $"{live} -> {UiStore.Current.Tree.LiveCount}");
        load.SetResult("late");
        d.RunDue();
        w.Draw();
        Assert.Equal("", Shown(w));
    });
}
