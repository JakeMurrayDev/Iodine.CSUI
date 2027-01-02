using System.Runtime.ExceptionServices;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Virtual lists: rows only for what shows, reused as the list scrolls, with measured heights.</summary>
public class VirtualListTests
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

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    static string[] Labels(int n) => Enumerable.Range(0, n).Select(i => $"Item {i}").ToArray();

    sealed class Rows
    {
        public readonly List<(VirtualRow<string> Row, Node Node)> Made = new();

        public Node Build(VirtualRow<string> row, float height = 20)
        {
            var node = Div().H(height).Child(Text(() => row.Item));
            Made.Add((row, node));
            return node;
        }

        /// <summary>The row showing item <paramref name="index"/>, if one does.</summary>
        public Node Showing(int index)
        {
            foreach (var (row, node) in Made)
            {
                if (row.IndexSignal.Peek() == index && InTree(node))
                {
                    return node;
                }
            }

            return default;
        }
    }

    static bool InTree(Node n) => n.IsAlive && UiStore.Current.Tree.Parent(n.Id) != 0;

    static string TextOf(Node row) => row.ChildNodes.First().Text;

    static Size ContentOf(VirtualList<string> list) => UiStore.Current.Tree.ContentSize(list.Node.Id);

    static VirtualList<string> Make(string[] items, Rows rows, float height = 20) =>
        UI.VirtualList<string>(() => items, height, r => rows.Build(r, height)).W(400).H(400);

    static void Scroll(SignalWindow w, float dy)
    {
        w.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -dy), Precise: true));
        w.Draw();
    }

    [Fact]
    public void A_long_list_makes_rows_only_for_its_view() => Run(_ =>
    {
        var items = Labels(100_000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = Make(items, rows)));
        w.Draw();
        list.Rendered.Should().Be((0, 25));
        list.RowCount.Should().Be(25);
        ContentOf(list).Should().Be(new Size(400, 2_000_000));
        TextOf(rows.Showing(0)).Should().Be("Item 0");
        (UI.LiveCounts.Nodes < 200).Should().BeTrue();
    });

    [Fact]
    public void Scrolling_reuses_rows_and_keeps_those_still_in_view() => Run(_ =>
    {
        var items = Labels(100_000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = Make(items, rows)));
        w.Draw();
        var keep = rows.Showing(10);

        Scroll(w, 60);
        list.Rendered.Should().Be((0, 25));

        Scroll(w, 100);
        list.Rendered.Should().Be((4, 33));
        rows.Made.Count.Should().Be(29);
        rows.Showing(10).Should().Be(keep);
        TextOf(rows.Showing(30)).Should().Be("Item 30");

        Scroll(w, 1_000_000 - 160);
        rows.Made.Count.Should().Be(29);
        var top = rows.Showing(50_000);
        TextOf(top).Should().Be("Item 50000");
        top.WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y, MathF.Pow(10, -3));
    });

    [Fact]
    public void A_click_reaches_the_row_now_showing_the_item_under_it() => Run(_ =>
    {
        var items = Labels(1000);
        int clicked = -1;
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 20, r => Div().H(20).OnClick(_ => clicked = r.IndexSignal.Peek()).Child(Text(() => r.Item))).W(400).H(400)));
        w.Draw();
        Scroll(w, 2000);
        var p = new Point(50, list.Node.WindowPosition.Y + 45);
        w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
        clicked.Should().Be(102);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Heights_measured_go_with_the_items_as_others_come_and_go_at_either_end(int columns) => Run(_ =>
    {
        const float Assumed = 20;
        var random = new Random(41);
        int next = 0;
        string New() => $"Item {next++}";
        static float TallOf(string item) => 21 + (int.Parse(item.AsSpan(5)) * 7 % 40);
        var items = new Signal<string[]>([.. Enumerable.Range(0, (400 * columns) + 1).Select(_ => New())]);
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items.Value, Assumed, r => Div().H(() => TallOf(r.Item)).Child(Text(() => r.Item))).W(400).H(400)));
        if (columns > 1)
        {
            list.Node.GridCols(columns);
        }

        w.Draw();
        for (int i = 0; i < 60; i++)
        {
            Scroll(w, 380);
        }

        for (int step = 0; step < 60; step++)
        {
            list.ScrollToIndex(random.Next(columns * 40, items.Peek().Length - (columns * 60)), ScrollAlign.Start);
            w.Draw();
            var before = Lines(items.Peek());
            int by = columns * random.Next(1, 40);
            var now = items.Peek().ToList();
            switch (step % 4)
            {
                case 0: now.AddRange(Enumerable.Range(0, by).Select(_ => New())); break;
                case 1: now.InsertRange(0, Enumerable.Range(0, by).Select(_ => New())); break;
                case 2: now.RemoveRange(0, by); break;
                default: now.RemoveRange(now.Count - by, by); break;
            }

            items.Value = [.. now];
            var after = Lines(items.Peek());
            foreach (var (first, height) in after)
            {
                if (before.TryGetValue(first, out float was))
                {
                    height.Should().BeApproximately(was, 0.02f, $"the line of {first} was measured before step {step}");
                }
            }

            w.Draw();
        }

        Dictionary<string, float> Lines(string[] shown)
        {
            var found = new Dictionary<string, float>();
            for (int i = 0; i + columns <= shown.Length; i += columns)
            {
                found[shown[i]] = list.OffsetOf(i + columns) - list.OffsetOf(i);
            }

            return found;
        }
    });

    [Fact]
    public void A_chat_that_gets_a_message_keeps_the_heights_of_those_above() => Run(_ =>
    {
        var items = new Signal<string[]>(Labels(1000));
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items.Value, 20, r => Div().H(50).Child(Text(() => r.Item))).StayAtEnd().W(400).H(400)));
        w.Draw();
        for (int i = 0; i < 10; i++)
        {
            Scroll(w, -300);
        }

        float above = list.OffsetOf(1000) - list.OffsetOf(950);
        above.Should().BeApproximately(50 * 50, 0.01f);
        items.Value = Labels(1001);
        w.Draw();
        (list.OffsetOf(1000) - list.OffsetOf(950)).Should().BeApproximately(above, 0.01f);
        items.Value = ["Earlier", .. Labels(1001)];
        w.Draw();
        (list.OffsetOf(1001) - list.OffsetOf(951)).Should().BeApproximately(above, 0.01f);
    });

    [Fact]
    public void Rows_taller_than_assumed_are_measured_and_the_view_stays_on_its_row() => Run(_ =>
    {
        var items = Labels(10_000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 20, r => rows.Build(r, 30)).W(400).H(400)));
        w.Draw();
        list.OffsetOf(1).Should().Be(30);
        ContentOf(list).Height.Should().BeApproximately(25 * 30 + (10_000 - 25) * 20, MathF.Pow(10, -0));

        Scroll(w, 2000);
        var top = rows.Showing(87);
        top.IsAlive.Should().BeTrue();
        top.WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y - 10, MathF.Pow(10, -3));
        list.Node.ScrollOffset.Y.Should().BeApproximately(list.OffsetOf(87) + 10, MathF.Pow(10, -3));
        list.Node.ScrollOffset.Y.Should().BeApproximately(2040, MathF.Pow(10, -3));
    });

    [Fact]
    public void Rows_of_mixed_heights_stack_without_gaps() => Run(_ =>
    {
        var items = Labels(500);
        var heights = new Dictionary<Node, VirtualRow<string>>();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 24, r =>
            {
                var n = Div().Child(Text(() => r.Item));
                Reactive.Bind(n, () => 20f + r.Index % 3 * 15, static (node, h) => node.StyleRef.Height = h);
                heights[n] = r;
                return n;
            }).W(400).H(300)));
        w.Draw();
        for (int k = 0; k < 4; k++)
        {
            Scroll(w, 517);
            foreach (var (node, row) in heights)
            {
                int i = row.IndexSignal.Peek();
                if (!InTree(node) || i < 0)
                {
                    continue;
                }

                float expected = list.Node.WindowPosition.Y - list.Node.ScrollOffset.Y + list.OffsetOf(i);
                node.WindowPosition.Y.Should().BeApproximately(expected, MathF.Pow(10, -2));
                (list.OffsetOf(i + 1) - list.OffsetOf(i)).Should().BeApproximately(20f + i % 3 * 15, MathF.Pow(10, -2));
            }
        }
    });

    [Fact]
    public void ScrollToIndex_shows_an_item_never_made() => Run(_ =>
    {
        var items = Labels(100_000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = Make(items, rows)));
        w.Draw();
        list.ScrollToIndex(70_000, ScrollAlign.Start);
        w.Draw();
        rows.Showing(70_000).WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y, MathF.Pow(10, -3));
        list.ScrollToIndex(80_000, ScrollAlign.Center);
        w.Draw();
        var row = rows.Showing(80_000);
        row.WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y + 190, MathF.Pow(10, -3));
        list.ScrollToIndex(80_005);
        w.Draw();
        rows.Showing(80_000).WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y + 190, MathF.Pow(10, -3));
    });

    [Fact]
    public void A_scroll_to_an_index_asked_once_the_list_has_its_size_happens_in_that_frame() => Run(_ =>
    {
        var items = Labels(1000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () =>
        {
            list = Make(items, rows);
            list.Node.Bind(() => list.Node.BoundsIn(list.Node).Height > 0, (_, sized) =>
            {
                if (sized)
                {
                    list.ScrollToIndex(500, ScrollAlign.Start);
                }
            });
            return Div().SizeFull().Child(list);
        });
        w.Draw();
        list.Node.ScrollOffset.Y.Should().BeApproximately(10_000, MathF.Pow(10, -3));
        TextOf(rows.Showing(500)).Should().Be("Item 500");
    });

    [Fact]
    public void An_animated_scroll_to_an_index_glides_there() => Run(d =>
    {
        var items = Labels(1000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = Make(items, rows)));
        w.Draw();
        list.ScrollToIndex(500, ScrollAlign.Start, animate: true);
        w.Draw();
        d.AdvanceTime(TimeSpan.FromMilliseconds(100));
        w.Draw();
        float mid = list.Node.ScrollOffset.Y;
        mid.Should().BeInRange(1, 9999);
        for (int i = 0; i < 60; i++)
        {
            d.AdvanceTime(TimeSpan.FromMilliseconds(16));
            w.Draw();
        }

        list.Node.ScrollOffset.Y.Should().BeApproximately(10_000, MathF.Pow(10, -3));
        TextOf(rows.Showing(500)).Should().Be("Item 500");
    });

    [Fact]
    public void A_shorter_list_drops_its_rows_and_brings_the_view_back() => Run(_ =>
    {
        var items = Signal<IReadOnlyList<string>>(Labels(1000));
        var rows = new Rows();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList(items, 20, r => rows.Build(r)).W(400).H(400)));
        w.Draw();
        Scroll(w, 5000);
        items.Value = Labels(30);
        w.Draw();
        list.Count.Should().Be(30);
        list.Node.ScrollOffset.Y.Should().BeApproximately(200, MathF.Pow(10, -3));
        TextOf(rows.Showing(29)).Should().Be("Item 29");
        items.Value = [];
        w.Draw();
        list.Rendered.Should().Be((0, 0));
        ContentOf(list).Height.Should().Be(0);
    });

    [Fact]
    public void Items_replaced_in_place_update_the_rows_showing_them() => Run(_ =>
    {
        var items = Signal<IReadOnlyList<string>>(Labels(100));
        var rows = new Rows();
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            UI.VirtualList(items, 20, r => rows.Build(r)).W(400).H(400)));
        w.Draw();
        int made = rows.Made.Count;
        var next = Labels(100);
        next[3] = "Changed";
        items.Value = next;
        w.Draw();
        TextOf(rows.Showing(3)).Should().Be("Changed");
        rows.Made.Count.Should().Be(made);
    });

    [Fact]
    public void A_row_is_built_with_its_item_already_set() => Run(_ =>
    {
        var items = Labels(100);
        var seen = new List<string?>();
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            UI.VirtualList<string>(() => items, 20, r =>
            {
                seen.Add(r.Item);
                return Div().H(20).Child(Text(() => r.Item.ToUpperInvariant()));
            }).W(400).H(400)));
        w.Draw();
        seen.Should().Equal(items.Take(seen.Count));
    });

    [Fact]
    public void Closing_the_window_frees_every_row_including_those_waiting_for_reuse() => Run(_ =>
    {
        var before = UI.LiveCounts;
        var items = Signal<IReadOnlyList<string>>(Labels(1000));
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            UI.VirtualList(items, 20, r => Div().H(20).Child(Text(() => r.Item))).W(400).H(400)));
        w.Draw();
        Scroll(w, 3000);
        items.Value = Labels(3);
        w.Draw();
        w.Dispose();
        UI.LiveCounts.Should().Be(before);
        UiStore.Current.VirtualLists.Should().BeEmpty();
    });

    static void ScrollSideways(SignalWindow w, float dx)
    {
        w.Dispatch(new ScrollWheelEvent(new Point(100, 30), new Point(-dx, 0), Precise: true));
        w.Draw();
    }

    [Fact]
    public void A_horizontal_list_makes_items_for_its_width_and_reuses_them_sideways() => Run(_ =>
    {
        var items = Labels(10_000);
        var made = new List<(VirtualRow<string> Row, Node Node)>();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 50, r =>
            {
                var n = Div().W(50).Child(Text(() => r.Item));
                made.Add((r, n));
                return n;
            }, orientation: Orientation.Horizontal).W(400).H(60)));
        w.Draw();
        list.Orientation.Should().Be(Orientation.Horizontal);
        list.Rendered.Should().Be((0, 13));
        ContentOf(list).Should().Be(new Size(500_000, 60));
        Node Showing(int i) => made.First(m => m.Row.IndexSignal.Peek() == i && InTree(m.Node)).Node;
        Showing(2).WindowPosition.X.Should().BeApproximately(list.Node.WindowPosition.X + 100, MathF.Pow(10, -3));
        UiStore.Current.Tree.Box(Showing(2).Id).Height.Should().Be(60);

        ScrollSideways(w, 250_000);
        made.Count.Should().Be(17);
        Showing(5000).WindowPosition.X.Should().BeApproximately(list.Node.WindowPosition.X, MathF.Pow(10, -3));
        TextOf(Showing(5000)).Should().Be("Item 5000");

        list.ScrollToIndex(20, ScrollAlign.Start);
        w.Draw();
        UiStore.Current.ScrollOf(list.Node.Id).X.Should().BeApproximately(1000, MathF.Pow(10, -3));
        UiStore.Current.ScrollOf(list.Node.Id).Y.Should().Be(0);
    });

    [Fact]
    public void A_horizontal_list_measures_its_items_widths() => Run(_ =>
    {
        var items = Labels(200);
        VirtualList<string> list = null!;
        var nodes = new Dictionary<VirtualRow<string>, Node>();
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 50, r =>
            {
                var n = Div().H(30);
                Reactive.Bind(n, () => r.Index, static (n, i) => n.StyleRef.Width = 40 + (i % 3) * 20);
                nodes[r] = n;
                return n;
            }, orientation: Orientation.Horizontal).W(400).H(60)));
        w.Draw();
        float x = list.Node.WindowPosition.X;
        foreach (var (row, n) in nodes.OrderBy(p => p.Key.IndexSignal.Peek()).Where(p => InTree(p.Value)).Take(6))
        {
            n.WindowPosition.X.Should().BeApproximately(x, MathF.Pow(10, -3));
            x += 40 + (row.IndexSignal.Peek() % 3) * 20;
        }
        list.OffsetOf(3).Should().BeApproximately(180, MathF.Pow(10, -3));
    });

    [Fact]
    public void Row_state_follows_its_item_as_rows_are_reused() => Run(_ =>
    {
        var items = Signal<IReadOnlyList<string>>(Labels(1000));
        var open = RowState(false, (string s) => s);
        var rows = new List<(VirtualRow<string> Row, Signal<bool> Open, Node Node)>();
        VirtualList<string> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList(items, 20, r =>
            {
                var state = open.For(r);
                var n = Div().H(20).Child(Text(() => r.Item));
                Reactive.Bind(n, () => state.Value, static (n, v) => n.StyleRef.Height = v ? 40 : 20);
                rows.Add((r, state, n));
                return n;
            }).W(400).H(400)));
        w.Draw();
        Signal<bool> StateOf(int i) => rows.First(x => x.Row.IndexSignal.Peek() == i && InTree(x.Node)).Open;
        IEnumerable<bool> InView() => rows.Where(x => InTree(x.Node)).Select(x => x.Open.Peek());
        StateOf(3).Value = true;
        w.Draw();
        UiStore.Current.Tree.Box(rows.First(x => x.Row.IndexSignal.Peek() == 3).Node.Id).Height.Should().Be(40);

        Scroll(w, 10_000);
        InView().Should().AllSatisfy(static x => x.Should().BeFalse());
        open["Item 3"].Should().BeTrue();
        var visible = rows.First(x => InTree(x.Node));
        string visibleItem = visible.Row.ItemSignal.Peek();
        open[visibleItem] = true;
        visible.Open.Peek().Should().BeTrue();
        open["Item 9"] = true;

        list.ScrollToIndex(0, ScrollAlign.Start);
        w.Draw();
        StateOf(3).Peek().Should().BeTrue();
        StateOf(9).Peek().Should().BeTrue();
        StateOf(4).Peek().Should().BeFalse();
        open[visibleItem].Should().BeTrue();

        var reordered = Labels(1000).ToList();
        reordered.RemoveAt(0);
        items.Value = reordered;
        w.Draw();
        StateOf(2).Peek().Should().BeTrue();
        StateOf(3).Peek().Should().BeFalse();
        StateOf(8).Peek().Should().BeTrue();

        open.Clear();
        InView().Should().AllSatisfy(static x => x.Should().BeFalse());
        open[visibleItem].Should().BeFalse();
    });

    sealed class Drafts
    {
        public readonly Signal<IReadOnlyList<string>> Items;
        public readonly RowState<string, string, string> State = RowState("", (string s) => s);
        public readonly List<(VirtualRow<string> Row, Signal<string> Draft, Node Node)> Rows = new();
        public readonly SignalWindow Window;
        public VirtualList<string> List = null!;

        public Drafts(IReadOnlyList<string> items)
        {
            Items = Signal(items);
            Window = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
                List = UI.VirtualList(Items, 20, r =>
                {
                    var draft = State.For(r);
                    var n = Div().H(20).Child(Text(() => r.Item + ": " + draft.Value));
                    Rows.Add((r, draft, n));
                    return n;
                }, overscan: 2).W(400).H(200)));
            Window.Draw();
        }

        public IEnumerable<(string Item, Signal<string> Draft)> Shown()
        {
            var tree = UiStore.Current.Tree;
            var children = new HashSet<int>();
            for (int child = tree.FirstChild(List.Node.Id); child != 0; child = tree.NextSibling(child))
            {
                children.Add(child);
            }

            return Rows.Where(x => x.Node.IsAlive && children.Contains(x.Node.Id)).Select(x => (x.Row.ItemSignal.Peek(), x.Draft));
        }

        public Signal<string> DraftOf(string item)
        {
            var showing = Shown().Where(x => x.Item == item).ToArray();
            showing.Should().ContainSingle("{0} shows once among {1}", item, string.Join(", ", Shown().Select(x => x.Item)));
            return showing[0].Draft;
        }

        public void Set(IReadOnlyList<string> items)
        {
            Items.Value = items;
            Window.Draw();
        }
    }

    [Fact]
    public void Swapping_two_shown_rows_keeps_each_items_draft() => Run(_ =>
    {
        var d = new Drafts(["A", "B", "C"]);
        d.DraftOf("B").Value = "draft for B";
        d.Window.Draw();

        d.Set(["B", "A", "C"]);
        d.State["B"].Should().Be("draft for B");
        d.State["A"].Should().BeEmpty();
        d.DraftOf("B").Peek().Should().Be("draft for B");
        d.DraftOf("A").Peek().Should().BeEmpty();
    });

    [Fact]
    public void Turning_the_shown_rows_round_keeps_every_items_draft() => Run(_ =>
    {
        var d = new Drafts(["A", "B", "C", "D", "E"]);
        foreach (var item in new[] { "A", "B", "C", "D", "E" })
        {
            d.DraftOf(item).Value = "draft for " + item;
        }

        d.Set(["E", "D", "C", "B", "A"]);
        d.Set(["C", "A", "E", "B", "D"]);
        foreach (var item in new[] { "A", "B", "C", "D", "E" })
        {
            d.State[item].Should().Be("draft for " + item);
            d.DraftOf(item).Peek().Should().Be("draft for " + item);
        }
    });

    [Fact]
    public void Filtering_moves_a_draft_from_a_row_past_the_new_end_to_the_row_now_showing_its_item() => Run(_ =>
    {
        var d = new Drafts(["A", "B", "C", "D"]);
        d.DraftOf("D").Value = "draft for D";
        d.DraftOf("A").Value = "draft for A";

        d.Set(["D"]);
        d.State["D"].Should().Be("draft for D");
        d.DraftOf("D").Peek().Should().Be("draft for D");
        d.State["A"].Should().Be("draft for A");

        d.Set(["A", "B", "C", "D"]);
        d.DraftOf("A").Peek().Should().Be("draft for A");
        d.DraftOf("D").Peek().Should().Be("draft for D");
    });

    [Fact]
    public void Inserting_removing_and_replacing_items_keep_drafts_with_their_items() => Run(_ =>
    {
        var d = new Drafts(["A", "B", "C"]);
        d.DraftOf("B").Value = "b";
        d.DraftOf("C").Value = "c";

        d.Set(["X", "A", "B", "C"]);
        d.DraftOf("B").Peek().Should().Be("b");
        d.DraftOf("C").Peek().Should().Be("c");
        d.DraftOf("X").Peek().Should().BeEmpty();

        d.Set(["X", "C"]);
        d.DraftOf("C").Peek().Should().Be("c");
        d.State["B"].Should().Be("b");

        d.Set(["Y", "C"]);
        d.DraftOf("Y").Peek().Should().BeEmpty();
        d.DraftOf("C").Peek().Should().Be("c");
    });

    [Fact]
    public void Drafts_follow_their_items_through_random_edits_scrolls_and_list_changes() => Run(_ =>
    {
        var random = new Random(20261213);
        var all = Enumerable.Range(0, 60).Select(i => "K" + i).ToArray();
        var model = new Dictionary<string, string>();
        var d = new Drafts(all.Take(30).ToArray());
        string Expected(string item) => model.GetValueOrDefault(item, "");
        for (int step = 0; step < 3000; step++)
        {
            var current = d.Items.Peek();
            switch (random.Next(7))
            {
                case 0 or 1:
                {
                    var shown = d.Shown().ToArray();
                    if (shown.Length > 0)
                    {
                        var (item, draft) = shown[random.Next(shown.Length)];
                        string value = random.Next(4) == 0 ? "" : "v" + step;
                        draft.Value = value;
                        model[item] = value;
                    }

                    break;
                }
                case 2:
                {
                    var item = all[random.Next(all.Length)];
                    string value = random.Next(4) == 0 ? "" : "w" + step;
                    d.State[item] = value;
                    model[item] = value;
                    break;
                }
                case 3:
                    d.Set(current.OrderBy(_ => random.Next()).ToArray());
                    break;
                case 4:
                    d.Set(all.Where(_ => random.Next(3) != 0).OrderBy(_ => random.Next()).Take(random.Next(0, 40)).ToArray());
                    break;
                case 5:
                {
                    var swapped = current.ToArray();
                    if (swapped.Length > 1)
                    {
                        int i = random.Next(swapped.Length), j = random.Next(swapped.Length);
                        (swapped[i], swapped[j]) = (swapped[j], swapped[i]);
                    }

                    d.Set(swapped);
                    break;
                }
                default:
                    d.List.ScrollToIndex(random.Next(Math.Max(1, current.Count)), ScrollAlign.Start);
                    d.Window.Draw();
                    break;
            }

            d.Window.Draw();
            foreach (var (item, draft) in d.Shown())
            {
                draft.Peek().Should().Be(Expected(item), "step {0} shows {1}", step, item);
            }

            foreach (var item in all)
            {
                d.State[item].Should().Be(Expected(item), "step {0} keeps {1}", step, item);
            }
        }

        d.Window.Dispose();
        foreach (var item in all)
        {
            d.State[item].Should().Be(Expected(item));
        }
    });

    [Fact]
    public void A_field_in_a_row_that_scrolls_out_of_the_list_keeps_focus_and_typing_edits_its_own_item_only() => Iodine.CSUI.Testing.TestWindow.Run(() =>
    {
        var items = Labels(200);
        var drafts = RowState("", (string s) => s);
        Node first = default;
        using var w = new Iodine.CSUI.Testing.TestWindow(() => Div().SizeFull().Child(
            UI.VirtualList<string>(() => items, 20, r =>
            {
                var field = TextField(drafts.For(r), "Draft").H(20);
                if (r.IndexSignal.Peek() == 0)
                {
                    first = field;
                }

                return field;
            }, overscan: 1).W(400).H(200)));
        w.Click(first);
        w.Type("a");
        drafts["Item 0"].Should().Be("a");
        w.Focused.Should().Be(first);

        w.Wheel(new Point(100, 100), 3000);
        w.Draw();
        w.Focused.Should().Be(first, "the row holding focus is kept out of view");
        w.Type("b");
        drafts["Item 0"].Should().Be("ab");
        foreach (var item in items.Skip(1))
        {
            drafts[item].Should().BeEmpty(because: "typing after {0} scrolled away went to {1}", "Item 0", item);
        }

        w.Wheel(new Point(100, 100), -3000);
        w.Draw();
        w.Focused.Should().Be(first, "scrolling back finds the same row, still focused");
        drafts["Item 0"].Should().Be("ab");
    });

    [Fact]
    public void A_field_whose_row_is_given_another_item_by_a_reorder_loses_focus_and_typing_edits_neither_item() => Iodine.CSUI.Testing.TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["A", "B", "C"]);
        var drafts = RowState("", (string s) => s);
        var fields = new List<(VirtualRow<string> Row, Node Field)>();
        using var w = new Iodine.CSUI.Testing.TestWindow(() => Div().SizeFull().Child(
            UI.VirtualList(items, 20, r =>
            {
                var field = TextField(drafts.For(r), "Draft").H(20);
                fields.Add((r, field));
                return field;
            }).W(400).H(200)));
        var b = fields.Single(f => f.Row.ItemSignal.Peek() == "B").Field;
        w.Click(b);
        w.Type("b");
        drafts["B"].Should().Be("b");

        items.Value = ["B", "A", "C"];
        w.Draw();
        w.Type("x");
        drafts["A"].Should().BeEmpty();
        drafts["B"].Should().Be("b");
        w.Focused.Should().NotBe(b);

        items.Value = ["B", "A", "C"];
        var a = fields.Single(f => f.Row.ItemSignal.Peek() == "A").Field;
        w.Click(a);
        items.Value = ["B", "A", "C", "D"];
        w.Draw();
        w.Focused.Should().Be(a, "a row whose item stays the same keeps focus");
    });

    [Fact]
    public void Row_state_outlives_its_list() => Run(_ =>
    {
        var items = Labels(100);
        var count = RowState(0, (string s) => s);
        Signal<int> second = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            UI.VirtualList<string>(() => items, 20, r =>
            {
                var s = count.For(r);
                if (r.IndexSignal.Peek() == 1)
                {
                    second = s;
                }

                return Div().H(20);
            }).W(400).H(400)));
        w.Draw();
        second.Value = 5;
        w.Dispose();
        count["Item 1"].Should().Be(5);
        count["Item 2"].Should().Be(0);
    });
    [Fact]
    public void A_row_given_another_item_paints_with_its_state_styles_in_the_same_frame() => Run(_ =>
    {
        var items = Labels(1000);
        var red = Rgba.Hex(0xFF0000);
        var rows = new List<(VirtualRow<string> Row, Node Node)>();
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            UI.VirtualList<string>(() => items, 20, r =>
            {
                var n = Div().H(20).Bg(() => r.Item == "Item 50" ? red : Rgba.Transparent).Hover(s => s.Bg(Rgba.White)).Child(Text(() => r.Item));
                rows.Add((r, n));
                return n;
            }).W(400).H(400)));
        w.Draw();
        Scroll(w, 900);
        var (_, node) = rows.Single(x => x.Row.ItemSignal.Peek() == "Item 50");
        var ui = UiStore.Current.Ui[node.Id];
        (ui.Quad >= 0).Should().BeTrue();
        w.Scene.Quad(ui.Quad).Background.Should().Be(red);
        w.Dispose();
    });

    [Fact]
    public void Two_lists_sharing_row_state_show_one_value_for_an_item_both_show() => Run(_ =>
    {
        var items = Labels(100);
        var open = RowState(false, (string s) => s);
        var rows = new List<(int List, VirtualRow<string> Row, Signal<bool> Open)>();
        VirtualList<string> left = null!, right = null!;
        Node Row(int list, VirtualRow<string> r)
        {
            rows.Add((list, r, open.For(r)));
            return Div().H(20).Child(Text(() => r.Item));
        }

        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().FlexRow().Children(
            left = UI.VirtualList<string>(() => items, 20, r => Row(0, r)).W(200).H(200),
            right = UI.VirtualList<string>(() => items, 20, r => Row(1, r)).W(200).H(200)));
        w.Draw();
        Signal<bool> In(int list, string item) =>
            rows.First(x => x.List == list && !x.Row.Parked && x.Row.ItemSignal.Peek() == item).Open;

        In(0, "Item 3").Value = true;
        w.Draw();
        In(1, "Item 3").Peek().Should().BeTrue("a write in one list shows in the other");
        In(1, "Item 3").Value = false;
        w.Draw();
        In(0, "Item 3").Peek().Should().BeFalse();

        In(0, "Item 4").Value = true;
        left.ScrollToIndex(90, ScrollAlign.Start);
        w.Draw();
        In(1, "Item 4").Peek().Should().BeTrue();
        In(1, "Item 4").Value = false;
        right.ScrollToIndex(90, ScrollAlign.Start);
        w.Draw();
        open["Item 4"].Should().BeFalse("the row that moved on last saved the value both shared");

        In(1, "Item 95").Value = true;
        w.Draw();
        In(0, "Item 95").Peek().Should().BeTrue();
        left.ScrollToIndex(0, ScrollAlign.Start);
        w.Draw();
        In(0, "Item 3").Value = true;
        right.ScrollToIndex(0, ScrollAlign.Start);
        w.Draw();
        In(1, "Item 3").Peek().Should().BeTrue("a row arriving at an item another list shows takes the value shown, not the one saved");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_that_grows_is_filled_in_the_same_frame(bool byWatch) => TestWindow.Run(() =>
    {
        var height = Signal(60f);
        var made = new Rows();
        using var w = new TestWindow(() =>
        {
            var panel = Div().FlexCol().FlexNone().W(() => height.Value);
            return Div().FlexCol().Child(panel.Child(VirtualList<string>(static () => Labels(1_000), 20, r => made.Build(r), overscan: 0)
                .FlexNone().H(byWatch ? () => panel.BoundsIn(panel).Width : () => height.Value)));
        }, new Size(600, 600));
        w.Draw();
        made.Made.Count.Should().BeInRange(3, 4);

        height.Value = 400;
        w.Window.Draw();

        made.Showing(19).IsAlive.Should().BeTrue("the last row in view is there at once, not at the next change");
        made.Made.Count.Should().BeInRange(20, 21);
    });

    [Fact]
    public void A_list_a_layout_watch_swaps_in_shows_its_rows_in_the_same_frame() => TestWindow.Run(() =>
    {
        var width = Signal(100f);
        var made = new Rows();
        using var w = new TestWindow(() =>
        {
            var panel = Div().FlexCol().H(100).W(() => width.Value);
            return Div().Flex().Child(panel.Show(() => panel.BoundsIn(panel).Width >= 200,
                () => VirtualList<string>(static () => Labels(1_000), 20, r => made.Build(r)).H(100), static () => Div().Size(10)));
        });
        w.Draw();
        made.Made.Should().BeEmpty();

        width.Value = 300;
        w.Window.Draw();

        made.Showing(4).IsAlive.Should().BeTrue();
    });

    static readonly Context<string> Where = new("the default");

    /// <summary>Rows are made by frames, long after the code that made the list ran.</summary>
    [Fact]
    public void A_row_reads_the_contexts_and_boundaries_around_its_list() => TestWindow.Run(() =>
    {
        var theme = Theme.Light with { RadiusMd = 77 };
        var seen = new List<string>();
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Provide(Where, "around the list", () => ProvideTheme(() => theme, () =>
            list = VirtualList<int>(static () => Enumerable.Range(0, 1_000).ToArray(), 20, row =>
            {
                seen.Add(Where.Value + " " + Themes.Current.RadiusMd);
                return Div().H(20).Child(Text(() => row.Item + Where.Value));
            }).H(100))));
        w.Draw();
        int first = seen.Count;
        list.ScrollToIndex(500);
        w.Draw();
        list.Node.H(300);
        w.Draw();

        seen.Count.Should().BeGreaterThan(first, "a taller view makes rows in a later frame");
        seen.Should().OnlyContain(s => s == "around the list 77");
    });

    [Fact]
    public void An_error_boundary_around_a_list_takes_the_error_of_a_row_it_builds_later() => TestWindow.Run(() =>
    {
        VirtualList<int> list = null!;
        Node below = default;
        int live = 0;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().FlexNone().ErrorBoundary(
                () => (list = VirtualList<int>(static () => Enumerable.Range(0, 1_000).ToArray(), 20, static row =>
                    row.Item == 12 ? throw new FormatException("bad row") : Div().H(20).Child(Text(() => "row " + row.Item)))).Node.H(60),
                static (e, _) => Text("caught " + e.Message)),
            below = VirtualList<int>(static () => [1, 2, 3], 20, static row => Div().H(20).Child(Text(() => "below " + row.Item))).Node.H(60)));
        w.Draw();
        live = UI.LiveCounts.Nodes;
        w.Tree.Dump().Should().Contain("row 2").And.Contain("below 3");

        list.Node.H(400);
        w.Draw();

        w.Tree.Dump().Should().Contain("caught bad row").And.NotContain("row 2").And.Contain("below 3");
        UI.LiveCounts.Nodes.Should().BeLessThan(live, "the list and every row it made are freed");
        w.Window.CheckInvariants();
    });

    [Fact]
    public void A_row_that_throws_with_no_boundary_leaves_the_list_whole() => TestWindow.Run(() =>
    {
        bool bad = true;
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().FlexCol().Child(list = VirtualList<int>(static () => Enumerable.Range(0, 1_000).ToArray(), 20, row =>
            row.Item == 12 && bad ? throw new FormatException("bad row") : Div().H(20).Child(Text(() => "row " + row.Item))).H(60).FlexNone()));
        w.Draw();
        list.Node.H(400);

        w.Invoking(static x => x.Draw()).Should().Throw<FormatException>();
        w.Window.CheckInvariants();

        bad = false;
        list.Node.H(380);
        w.Draw();
        w.Tree.Dump().Should().Contain("row 12").And.Contain("row 15");
        w.Window.CheckInvariants();
    });

    [Fact]
    public void A_hidden_list_given_more_items_makes_no_rows_until_it_shows() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        var items = Signal<IReadOnlyList<int>>(Enumerable.Range(0, 3).ToArray());
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Hidden(() => hidden.Value).Child(
            list = VirtualList(items, 20, static row => Div().H(20).Child(Text(() => "row " + row.Item))).H(200))));
        w.Draw();
        list.RowCount.Should().Be(3);

        hidden.Value = true;
        items.Value = Enumerable.Range(0, 100_000).ToArray();
        list.ScrollToIndex(5_000, ScrollAlign.Start);
        for (int i = 0; i < 10; i++)
        {
            w.Draw();
        }

        list.RowCount.Should().Be(3);

        hidden.Value = false;
        w.Draw();
        list.Rendered.First.Should().BeInRange(4_980, 5_000);
        list.Rendered.End.Should().BeInRange(5_010, 5_030);
        list.RowCount.Should().BeLessThan(50);
        list.Node.ScrollOffset.Y.Should().Be(100_000);
        list.OffsetOf(100_000).Should().Be(2_000_000, "no row was measured while nothing was laid out");
        w.Window.CheckInvariants();
    });

    [Fact]
    public void A_row_says_when_it_leaves_its_item_and_may_change_the_list_then() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(Labels(200));
        List<string> left = [];
        string? takes = null;
        Node list = default;
        using var w = new TestWindow(() => list = VirtualList(() => items.Value, 20, row =>
        {
            row.OnLeave(() =>
            {
                string item = Untrack(() => row.Item);
                left.Add(item);
                if (item == takes)
                {
                    items.Value = [.. items.Peek().Where(i => i != item)];
                }
            });
            return Div().H(20).Child(Text(() => row.Item));
        }).W(400).H(400), new Size(400, 400));
        w.Draw();
        items.Value = [.. items.Peek()];
        w.Draw();
        left.Should().BeEmpty("they go on showing the same items");

        items.Value = [.. items.Peek().Where(static i => i != "Item 3")];
        w.Draw();
        left.Should().StartWith("Item 3").And.OnlyHaveUniqueItems();

        left.Clear();
        takes = "Item 5";
        list.ScrollOffset = new Point(0, 1000);
        w.Draw().Draw();
        left.Should().Contain("Item 0").And.Contain("Item 5").And.OnlyHaveUniqueItems();
        items.Peek().Should().HaveCount(198).And.NotContain("Item 5");
        list.ScrollOffset = default;
        w.Draw();
        list.ChildNodes.Where(static n => n.ChildNodes.Any()).Take(5).Select(TextOf).Should().Equal("Item 0", "Item 1", "Item 2", "Item 4", "Item 6");
    });

    [Fact]
    public void A_row_put_aside_leaves_the_others_to_go_with_the_list() => TestWindow.Run(() =>
    {
        int before = UI.LiveCounts.Nodes;
        var items = Signal<IReadOnlyList<string>>(Labels(200));
        Node list = default;
        using (var w = new TestWindow(() => list = VirtualList(() => items.Value, 20, static row =>
            Div().H(20).Focusable().Child(Text(() => row.Item))).W(400).H(400), new Size(400, 400)))
        {
            w.Draw();
            list.ChildNodes.First(static n => n.ChildNodes.Any()).Focus();
            list.ScrollOffset = new Point(0, 2000);
            w.Draw();
            items.Value = [.. items.Peek().Skip(1)];
        }

        UI.LiveCounts.Nodes.Should().Be(before, "the row that had focus waits for a frame to leave the list, which closed first");
    });
}
