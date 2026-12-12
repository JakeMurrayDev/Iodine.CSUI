using System.Runtime.ExceptionServices;

using Iodine.CSUI;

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
        // 400 px of 20 px rows: 20 in view plus the one cut at the bottom edge, and 4 more below.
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

        // Within the rows made, nothing changes but the offset.
        Scroll(w, 60);
        list.Rendered.Should().Be((0, 25));

        // Past them, rows leaving the top come back at the bottom with other items.
        Scroll(w, 100);   // 160 px: rows 8 to 28 show
        list.Rendered.Should().Be((4, 33));
        rows.Made.Count.Should().Be(29);   // four more made for the taller range; the rest reused
        rows.Showing(10).Should().Be(keep);
        TextOf(rows.Showing(30)).Should().Be("Item 30");

        // A long way down: no new rows at all, and the one at the top of the view is where it should be.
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
        var p = new Point(50, list.Node.WindowPosition.Y + 45);   // the third row in view
        w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
        clicked.Should().Be(102);
    });

    [Fact]
    public void Rows_taller_than_assumed_are_measured_and_the_view_stays_on_its_row() => Run(_ =>
    {
        var items = Labels(10_000);
        var rows = new Rows();
        VirtualList<string> list = null!;
        // Assumed 20 px; every row is really 30.
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = UI.VirtualList<string>(() => items, 20, r => rows.Build(r, 30)).W(400).H(400)));
        w.Draw();
        list.OffsetOf(1).Should().Be(30);                                      // measured
        ContentOf(list).Height.Should().BeApproximately(25 * 30 + (10_000 - 25) * 20, MathF.Pow(10, -0));  // the 25 rows made are 30 px, the rest still assumed 20

        // At 2,000 px the view starts 10 px into item 87 (750 px for the first 25, then 20 each). Its rows are
        // made, and 83 to 86, above it, turn out 10 px taller: the view moves down 40 px to stay 10 px into 87.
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
            // Each row in view sits where the heights before it put it.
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
        list.ScrollToIndex(80_005);   // nearest: already in view, so nothing moves
        w.Draw();
        rows.Showing(80_000).WindowPosition.Y.Should().BeApproximately(list.Node.WindowPosition.Y + 190, MathF.Pow(10, -3));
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
        d.AdvanceTime(TimeSpan.FromSeconds(1));
        w.Draw();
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
        list.Node.ScrollOffset.Y.Should().BeApproximately(200, MathF.Pow(10, -3));   // the end of 600 px of rows in a 400 px view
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
                seen.Add(r.Item);   // bindings made here run at once and must not see an empty row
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
        items.Value = Labels(3);   // most rows go spare
        w.Draw();
        w.Dispose();
        UI.LiveCounts.Should().Be(before);
        UiStore.Current.VirtualLists.Should().BeEmpty();
    });

    // ---------------------------------------------------------------- sideways

    static void ScrollSideways(SignalWindow w, float dx)
    {
        w.Dispatch(new ScrollWheelEvent(new Point(100, 30), new Point(-dx, 0), Precise: true));   // inside the 60 px list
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
        // 400 px of 50 px items: 8 in view, the one cut at the right edge, and 4 more.
        list.Rendered.Should().Be((0, 13));
        ContentOf(list).Should().Be(new Size(500_000, 60));
        Node Showing(int i) => made.First(m => m.Row.IndexSignal.Peek() == i && InTree(m.Node)).Node;
        Showing(2).WindowPosition.X.Should().BeApproximately(list.Node.WindowPosition.X + 100, MathF.Pow(10, -3));
        UiStore.Current.Tree.Box(Showing(2).Id).Height.Should().Be(60);   // stretched across

        ScrollSideways(w, 250_000);
        made.Count.Should().Be(17);   // 9 in view and 4 either side: rows reused, 4 more made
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
        // Widths 40, 60, 80, 40, ... laid side by side with no gaps.
        float x = list.Node.WindowPosition.X;
        foreach (var (row, n) in nodes.OrderBy(p => p.Key.IndexSignal.Peek()).Where(p => InTree(p.Value)).Take(6))
        {
            n.WindowPosition.X.Should().BeApproximately(x, MathF.Pow(10, -3));
            x += 40 + (row.IndexSignal.Peek() % 3) * 20;
        }
        list.OffsetOf(3).Should().BeApproximately(180, MathF.Pow(10, -3));
    });

    // ---------------------------------------------------------------- state that follows items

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

        // Far away, every row shows another item, closed; item 3's value is kept.
        Scroll(w, 10_000);
        InView().Should().AllSatisfy(static x => x.Should().BeFalse());
        open["Item 3"].Should().BeTrue();
        var visible = rows.First(x => InTree(x.Node));
        string visibleItem = visible.Row.ItemSignal.Peek();
        open[visibleItem] = true;   // shown now: its row's signal changes
        visible.Open.Peek().Should().BeTrue();
        open["Item 9"] = true;      // not shown: kept for when it is

        // Back at the top, item 3 is open again, whichever row shows it, and so is item 9.
        list.ScrollToIndex(0, ScrollAlign.Start);
        w.Draw();
        StateOf(3).Peek().Should().BeTrue();
        StateOf(9).Peek().Should().BeTrue();
        StateOf(4).Peek().Should().BeFalse();
        open[visibleItem].Should().BeTrue();

        // Items moved: the state goes with the item, not the place.
        var reordered = Labels(1000).ToList();
        reordered.RemoveAt(0);
        items.Value = reordered;
        w.Draw();
        StateOf(2).Peek().Should().BeTrue();   // "Item 3" is at index 2 now
        StateOf(3).Peek().Should().BeFalse();
        StateOf(8).Peek().Should().BeTrue();

        open.Clear();
        InView().Should().AllSatisfy(static x => x.Should().BeFalse());
        open[visibleItem].Should().BeFalse();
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
        count["Item 1"].Should().Be(5);   // saved as the row was freed
        count["Item 2"].Should().Be(0);
    });
    [Fact]
    public void A_row_given_another_item_paints_with_its_state_styles_in_the_same_frame() => Run(_ =>
    {
        // A row with a hover style keeps its bound colour in its base style, resolved once per frame. Rows are
        // given their items during the frame, so the window resolves again after: no frame shows the old colour.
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
        Scroll(w, 900);   // one draw: Item 50 is now in view, on a row that showed another item
        var (_, node) = rows.Single(x => x.Row.ItemSignal.Peek() == "Item 50");
        var ui = UiStore.Current.Ui[node.Id];
        (ui.Quad >= 0).Should().BeTrue();
        w.Scene.Quad(ui.Quad).Background.Should().Be(red);
        w.Dispose();
    });
}
