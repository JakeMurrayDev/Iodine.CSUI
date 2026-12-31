using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Random runs of lists and branches whose builders fail, inside and outside an error boundary, and of batches that
/// take rows and branches away together with the data they show. The window checks itself after each step, and when it
/// closes the graph and the node store are back where they started.
/// </summary>
public class SegmentFuzzTests
{
    public static TheoryData<int> Seeds() => FuzzSeeds.Range(25);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Builders_that_fail_at_random_leave_nothing_behind_and_nothing_running(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var graph = Reactive.LiveCounts;
        var ui = UI.LiveCounts;
        var bad = new HashSet<int>();
        var items = Signal<IReadOnlyList<int>>(Array.Empty<int>());
        var loose = Signal<IReadOnlyList<int>>(Array.Empty<int>());
        var flag = Signal(false);
        var value = Signal<int?>(null);
        var tick = Signal(0);
        var ran = new HashSet<int>();
        Action? reset = null;

        Node Row(int i)
        {
            var row = Div().Child(Text(() => { ran.Add(i); return $"{i}:{tick.Value}"; }));
            if (i % 3 == 0)
            {
                row.Child(Div().For(Signal<IReadOnlyList<int>>(new[] { i * 100, i * 100 + 1 }), j => bad.Contains(j % 100 + 50) ? throw new InvalidOperationException("inner") : Text(j.ToString())));
            }

            return bad.Contains(i) ? throw new InvalidOperationException("row " + i) : row;
        }

        Node Branch(bool then)
        {
            var b = Div().Child(Text(() => { ran.Add(then ? -1 : -2); return (then ? "then " : "else ") + tick.Value; }));
            return bad.Contains(then ? 40 : 41) ? throw new InvalidOperationException("branch") : b;
        }

        var w = new TestWindow(() => Div()
            .Child(Div().ErrorBoundary(
                () => Div().For(items, Row).Show(() => flag.Value, () => Branch(true), () => Branch(false))
                    .Show(() => value.Value, i => Row(900 + i), () => Branch(false)),
                (e, r) => { reset = r; return Text("fallback"); }))
            .Child(Div().For(loose, Row)));

        for (int step = 0; step < FuzzSeeds.Steps(150); step++)
        {
            try
            {
                switch (rng.Next(8))
                {
                    case 7:
                        value.Value = rng.Next(4) is var v && v == 3 ? null : v;
                        break;
                    case 0:
                        items.Value = RandomList(rng);
                        break;
                    case 1:
                        loose.Value = RandomList(rng);
                        break;
                    case 2:
                        flag.Value = !flag.Peek();
                        break;
                    case 3:
                        bad.Clear();
                        for (int k = rng.Next(3); k > 0; k--)
                        {
                            bad.Add(rng.Next(14) is int b && b >= 10 ? b >= 12 ? 900 + b - 12 : 40 + b - 10 : rng.Next(52));
                        }

                        break;
                    case 4:
                        reset?.Invoke();
                        reset = null;
                        break;
                    default:
                        ran.Clear();
                        tick.Value++;
                        var shown = Shown(w.Window.Root);
                        foreach (int i in ran)
                        {
                            shown.Should().Contain(i, $"only shown rows run (seed {seed}, step {step})");
                        }

                        break;
                }
            }
            catch (InvalidOperationException e) when (e.Message.StartsWith("row ", StringComparison.Ordinal) || e.Message is "branch" or "inner")
            {
            }

            w.Draw();
        }

        w.Dispose();
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(graph, $"seed {seed}");
        UI.LiveCounts.Should().Be(ui, $"seed {seed}");
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Rows_and_branches_taken_away_with_their_data_never_run_on_it(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var store = new Dictionary<int, string>();
        for (int i = 0; i < 12; i++)
        {
            store[i] = "v" + i;
        }

        var ids = Signal<IReadOnlyList<int>>(store.Keys.ToArray());
        var version = Signal(0);
        var selected = Signal<int?>(3);
        var throughMemo = rng.Next(2) == 0;
        var w = new TestWindow(() =>
        {
            var visible = Memo(() => selected.Value is int s && ids.Value.Contains(s));
            var count = Memo(() => ids.Value.Count);
            return Div()
                .For(ids, id => Div().Child(Text(() => { _ = version.Value; return store[id]; }))
                    .Show(() => (throughMemo ? count.Value : ids.Value.Count) > 0, () => Text(() => store[id] + version.Value)))
                .Show(() => throughMemo ? visible.Value : selected.Value is int s && ids.Value.Contains(s),
                    () => Text(() => { _ = version.Value; return store[selected.Value!.Value]; }));
        });

        for (int step = 0; step < FuzzSeeds.Steps(100); step++)
        {
            var now = ids.Peek().ToList();
            var gone = now.Where(_ => rng.Next(4) == 0).ToList();
            var added = Enumerable.Range(0, 2).Select(_ => rng.Next(40)).Where(k => !store.ContainsKey(k)).Distinct().ToList();
            var next = now.Except(gone).Concat(added).OrderBy(_ => rng.Next()).ToArray();
            int? pick = next.Length > 0 && rng.Next(3) > 0 ? next[rng.Next(next.Length)] : null;
            var writes = new List<Action>
            {
                () => version.Value++,
                () => ids.Value = next,
                () => selected.Value = pick,
            }.OrderBy(_ => rng.Next()).ToList();
            Batch(() =>
            {
                foreach (int k in gone)
                {
                    store.Remove(k);
                }

                foreach (int k in added)
                {
                    store[k] = "v" + k;
                }

                foreach (var write in writes)
                {
                    write();
                }
            });
            w.Draw();
        }

        w.Dispose();
    });

    /// <summary>
    /// A panel that shows other content, a virtual list among it, as its own width crosses two breakpoints, while focus
    /// is put on whatever can hold it and rows fail to build. The layout itself then frees what holds focus.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Content_swapped_by_its_panels_width_leaves_focus_and_lists_whole(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var graph = Reactive.LiveCounts;
        var ui = UI.LiveCounts;
        var width = Signal(300f);
        var height = Signal(80f);
        var items = Signal<IReadOnlyList<int>>(Enumerable.Range(0, 40).ToArray());
        int bad = -1;
        Action? reset = null;

        Node Row(VirtualRow<int> row) => row.Item == bad
            ? throw new InvalidOperationException("row " + bad)
            : Div().H(20).Focusable().Child(Text(() => "row " + row.Item));

        var w = new TestWindow(() =>
        {
            var panel = Div().FlexCol().FlexNone().Focusable().W(() => width.Value);
            return Div().FlexCol().Child(panel
                .Show(() => panel.BoundsIn(panel).Width >= 200,
                    () => Div().ErrorBoundary(
                        () => VirtualList<int>(items, 20, Row, overscan: 1).H(() => height.Value),
                        (_, r) => { reset = r; return Div().Focusable().Child(Text("fallback")); }),
                    () => Div().Focusable().Child(Text("narrow")))
                .Show(() => panel.BoundsIn(panel).Width >= 250, () => Div().Focusable().Child(Div().Focusable().Child(Text("wide")))));
        });

        for (int step = 0; step < FuzzSeeds.Steps(150); step++)
        {
            switch (rng.Next(6))
            {
                case 0:
                    width.Value = rng.Next(4) * 50 + 150;
                    break;
                case 1:
                    height.Value = rng.Next(1, 8) * 30;
                    break;
                case 2:
                    items.Value = Enumerable.Range(rng.Next(5), rng.Next(40)).ToArray();
                    break;
                case 3:
                    bad = rng.Next(3) == 0 ? rng.Next(40) : -1;
                    break;
                case 4:
                    reset?.Invoke();
                    reset = null;
                    break;
                default:
                    var all = Focusable(w.Window.Root);
                    all[rng.Next(all.Count)].Focus();
                    break;
            }

            w.Draw();
        }

        w.Dispose();
        Graph.Current.Validate();
        Reactive.LiveCounts.Should().Be(graph, $"seed {seed}");
        UI.LiveCounts.Should().Be(ui, $"seed {seed}");
    });

    static List<Node> Focusable(Node root)
    {
        var found = new List<Node>();
        void Walk(Node x)
        {
            if (x.CanFocus)
            {
                found.Add(x);
            }

            foreach (var c in x.ChildNodes)
            {
                Walk(c);
            }
        }
        Walk(root);
        return found;
    }

    static IReadOnlyList<int> RandomList(Random rng) =>
        Enumerable.Range(0, 12).Where(_ => rng.Next(2) == 0).OrderBy(_ => rng.Next(3)).ToArray();

    static HashSet<int> Shown(Node root)
    {
        var shown = new HashSet<int>();
        void Walk(Node x)
        {
            string text;
            try { text = x.Text; }
            catch (InvalidOperationException) { text = ""; }
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && int.TryParse(text.AsSpan(0, colon), out int i))
            {
                shown.Add(i);
            }
            else if (text.StartsWith("then ", StringComparison.Ordinal))
            {
                shown.Add(-1);
            }
            else if (text.StartsWith("else ", StringComparison.Ordinal))
            {
                shown.Add(-2);
            }

            foreach (var c in x.ChildNodes)
            {
                Walk(c);
            }
        }
        Walk(root);
        return shown;
    }
}
