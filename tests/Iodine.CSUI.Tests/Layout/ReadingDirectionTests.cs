using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Rows, columns, grids, edges, scrolling and lists where the tree reads from right to left.</summary>
public class ReadingDirectionTests
{
    static readonly Size Window = new(400, 300);

    static Node Rtl(Func<Node> content) => Provide(ReadingDirection, TextDirection.RightToLeft, content);

    static Node Ltr(Func<Node> content) => Provide(ReadingDirection, TextDirection.LeftToRight, content);

    static Bounds At(Node node) => node.WindowBounds().Box;

    static (float Left, float Width) Across(Node node) => (At(node).X, At(node).Width);

    /// <summary>A tree of every kind of box, styled only by start and end: the same seed gives the same tree.</summary>
    static Node Tree(Random random, List<Node> made, int depth)
    {
        var node = Div();
        made.Add(node);
        float Some(int most) => random.Next(most * 2) / 2f;
        bool One(int of) => random.Next(of) == 0;

        if (depth == 0)
        {
            node.W(5 + Some(60)).H(5 + Some(30));
        }
        else if (One(3))
        {
            node.GridCols(GridTrack.Fr(), GridTrack.Auto, 30).GapX(Some(8)).GapY(Some(8)).JustifyItems((Align)random.Next(Enum.GetValues<Align>().Length));
        }
        else
        {
            if (!One(3))
            {
                node.Flex();
            }

            if (One(3))
            {
                node.FlexWrap();
            }

            node.Gap(Some(8));
            node.StyleRef.AlignItems = (Align)random.Next(Enum.GetValues<Align>().Length);
            node.StyleRef.JustifyContent = (Justify)random.Next(5);
        }

        if (One(2))
        {
            node.Ps(Some(12)).Pe(Some(12));
        }

        if (One(3))
        {
            node.Ms(Some(12)).Me(Some(12));
        }

        if (One(4))
        {
            node.BorderS(1 + Some(4)).BorderE(Some(4));
        }

        if (One(5))
        {
            node.Flex1();
        }

        if (One(6))
        {
            node.SelfEnd().JustifySelf(Align.End);
        }

        if (One(8))
        {
            node.Absolute();
            if (One(2))
            {
                node.Start(Some(40));
            }

            if (One(2))
            {
                node.End(Some(40));
            }
        }

        if (depth > 0 && One(6))
        {
            node.W(60 + Some(60)).OverflowXScroll();
        }

        for (int i = depth == 0 ? 0 : 1 + random.Next(4); i > 0; i--)
        {
            node.Child(Tree(random, made, depth - 1));
        }

        return node;
    }

    [Fact]
    public void A_tree_styled_by_start_and_end_is_the_mirror_image_of_itself() => TestWindow.Run(() =>
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var left = new List<Node>();
            var right = new List<Node>();
            using var a = new TestWindow(() => Tree(new Random(seed), left, 3).SizeFull(), Window);
            using var b = new TestWindow(() => Rtl(() => Tree(new Random(seed), right, 3).SizeFull()), Window);
            a.Draw();
            b.Draw();
            ShouldMirror("");
            _ = a.Tree;
            _ = b.Tree;
            var tree = UiStore.Current.Tree;
            left.Concat(right).ToList().ForEach(n => tree.MarkDirty(n.Id));
            a.Draw();
            b.Draw();
            ShouldMirror(" after a screen reader has read it and it is laid out again");

            void ShouldMirror(string when)
            {
                right.Should().HaveCount(left.Count);
                for (int i = 0; i < left.Count; i++)
                {
                    Bounds l = At(left[i]), r = At(right[i]);
                    r.X.Should().BeApproximately(Window.Width - l.Right, 0.02f, $"node {i} of tree {seed} is mirrored{when}");
                    r.Y.Should().BeApproximately(l.Y, 0.02f, $"node {i} of tree {seed} stays at its height{when}");
                    r.Width.Should().BeApproximately(l.Width, 0.02f, $"node {i} of tree {seed} keeps its width{when}");
                    right[i].ScrollState().Range.Should().Be(left[i].ScrollState().Range);
                }
            }
        }
    });

    [Fact]
    public void A_row_starts_at_the_right_and_keeps_the_order_of_its_children() => TestWindow.Run(() =>
    {
        Node a = default, b = default, row = default;
        using var w = new TestWindow(() => Rtl(() => row = Div().SizeFull().Flex().Gap(10).Children(
            a = Div().Size(40).Focusable(), b = Div().Size(60).Focusable())), Window);
        w.Draw();
        Across(a).Should().Be((360, 40));
        Across(b).Should().Be((290, 60));
        w.Tab();
        a.IsFocused.Should().BeTrue();
        w.Tab();
        b.IsFocused.Should().BeTrue();

        row.JustifyEnd();
        w.Draw();
        Across(b).Should().Be((0, 60));
        Across(a).Should().Be((70, 40));
    });

    [Fact]
    public void A_column_starts_at_the_right_too_and_absolute_boxes_stay_where_they_would_be() => TestWindow.Run(() =>
    {
        Node narrow = default, loose = default, left = default, both = default, pinned = default;
        using var w = new TestWindow(() => Rtl(() => Div().SizeFull().Pl(5).Pr(20).ItemsStart().Children(
            narrow = Div().Size(40),
            loose = Div().Absolute().Size(30),
            left = Div().Absolute().Left(7).Size(30),
            both = Div().Absolute().Left(7).Right(9).Size(30),
            pinned = Div().Fixed().Size(30))), Window);
        w.Draw();
        Across(narrow).Should().Be((340, 40));
        Across(loose).Should().Be((350, 30));
        Across(left).Should().Be((7, 30));
        Across(both).Should().Be((361, 30));
        Across(pinned).Should().Be((370, 30));
    });

    [Fact]
    public void A_part_that_reads_its_own_way_is_left_as_it_is() => TestWindow.Run(() =>
    {
        Node a = default, inner = default, c = default, d = default;
        using var w = new TestWindow(() => Rtl(() => Div().SizeFull().Flex().Children(
            a = Div().Size(40),
            Ltr(() => inner = Div().Flex().W(200).Ps(8).Children(c = Div().Size(20), Div().Size(20))),
            Rtl(() => Ltr(() => d = Div().Size(20).Ps(4))))), Window);
        w.Draw();
        Across(a).Should().Be((360, 40));
        Across(inner).Should().Be((160, 200));
        Across(c).Should().Be((168, 20));
        d.Style.Padding.Left.Should().Be(4);
    });

    [Fact]
    public void A_drags_preview_reads_the_way_its_source_does() => TestWindow.Run(() =>
    {
        Node source = default, first = default, second = default;
        using var w = new TestWindow(() => Rtl(() => source = Div().Size(50).Draggable(static () => "card",
            _ => Div().W(90).Flex().Children(first = Div().Size(30), second = Div().Size(20)))), Window);
        w.Press(source).Hover(new Point(100, 100));
        (first.Layout.X, second.Layout.X).Should().Be((60, 40));
        w.Release();
    });

    [Fact]
    public void Edges_by_start_and_end_follow_the_direction_and_left_and_right_do_not() => TestWindow.Run(() =>
    {
        Node logical = default, physical = default, last = default, undone = default;
        var side = Signal(3f);
        using var w = new TestWindow(() => Rtl(() => Div().SizeFull().Children(
            logical = Div().Ps(1).Pe(2).Ms(3).Me(4).Start(5).End(6).BorderS(7).BorderE(8),
            physical = Div().Pl(1).Pr(2).Ml(() => side.Value).Mr(4).Mt(5).Mb(6).Left(5).Right(6).BorderL(7).BorderR(8),
            last = Div().Px(9).Ps(1).Mx(9).Ms(1),
            undone = Div().Ps(9).Pr(1).Pl(2).Ms(9).Mr(1).Ml(2))), Window);
        w.Draw();
        ref readonly var s = ref logical.Style;
        s.Padding.Should().Be(new Edges(0, 1, 0, 2));
        s.Margin.Should().Be(new Edges(0, 3, 0, 4));
        (s.Inset.Right, s.Inset.Left).Should().Be((5, 6));
        s.BorderWidths.Should().Be(new Edges(0, 7, 0, 8));
        physical.Style.Padding.Should().Be(new Edges(0, 2, 0, 1));
        physical.Style.Margin.Should().Be(new Edges(5, 4, 6, 3));
        side.Value = 7;
        physical.Style.Margin.Should().Be(new Edges(5, 4, 6, 7));
        (physical.Style.Inset.Right, physical.Style.Inset.Left).Should().Be((6, 5));
        physical.Style.BorderWidths.Should().Be(new Edges(0, 8, 0, 7));
        last.Style.Padding.Should().Be(new Edges(0, 1, 0, 9));
        last.Style.Margin.Should().Be(new Edges(0, 1, 0, 9));
        undone.Style.Padding.Should().Be(new Edges(0, 1, 0, 2));
        undone.Style.Margin.Should().Be(new Edges(0, 1, 0, 2), "the left and right set last aren't turned round");
    });

    [Fact]
    public void Content_built_outside_turns_when_it_is_put_inside() => TestWindow.Run(() =>
    {
        Node row = default, a = default, hovered = default, bound = default;
        var size = Signal(10f);
        using var w = new TestWindow(() =>
        {
            row = Div().Flex().W(200).H(50).Ps(30).Ms(() => size.Value).Children(
                a = Div().Size(20),
                hovered = Div().Size(20).Ps(1).Hover(static s => s.Ps(6)),
                bound = Div().Size(20).Pl(3).Pe(() => size.Value));
            return Rtl(() => Div().SizeFull().Flex().Child(row));
        }, Window);
        w.Draw();
        Across(row).Should().Be((190, 200));
        Across(a).Should().Be((340, 20));
        hovered.Style.Padding.Should().Be(new Edges(0, 1, 0, 0));
        bound.Style.Padding.Left.Should().Be(10);

        size.Value = 14;
        w.Draw();
        Across(row).Should().Be((186, 200));
        bound.Style.Padding.Left.Should().Be(14);

        w.Hover(hovered).Draw();
        hovered.Style.Padding.Should().Be(new Edges(0, 6, 0, 0));
    });

    [Fact]
    public void A_bound_edge_is_replaced_by_the_edge_on_its_side() => TestWindow.Run(() =>
    {
        Node node = default;
        var size = Signal(10f);
        int runs = 0;
        using var w = new TestWindow(() => Rtl(() => node = Div().Ps(() => { runs++; return size.Value; }).Pr(3)), Window);
        w.Draw();
        node.Style.Padding.Should().Be(new Edges(0, 3, 0, 0));
        int before = runs;
        size.Value = 20;
        w.Draw();
        runs.Should().Be(before);
        node.Style.Padding.Should().Be(new Edges(0, 3, 0, 0));
    });

    static Node Strip(out Node[] cells)
    {
        var made = new Node[10];
        var view = Div().SizeFull().Flex().OverflowXScroll();
        for (int i = 0; i < made.Length; i++)
        {
            view.Child(made[i] = Div().W(100).H(50).FlexNone().Focusable());
        }

        cells = made;
        return view;
    }

    [Fact]
    public void A_view_scrolls_sideways_from_its_right_edge() => TestWindow.Run(() =>
    {
        Node view = default;
        Node[] cells = [];
        using var w = new TestWindow(() => Rtl(() => view = Strip(out cells)), Window);
        w.Draw();
        Across(cells[0]).Should().Be((300, 100));
        view.ScrollState().Range.Width.Should().Be(600);
        view.ScrollState().RightToLeft.Should().BeTrue();

        w.Wheel(view, 0, 50);
        view.ScrollOffset.X.Should().Be(0);
        w.Wheel(view, 0, -50);
        view.ScrollOffset.X.Should().Be(-50);
        Across(cells[0]).Should().Be((350, 100));

        cells[0].Focus();
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(700));
        view.ScrollOffset.X.Should().Be(-600);
        Across(cells[9]).Should().Be((0, 100));
        w.Key(Key.Right).Advance(TimeSpan.FromMilliseconds(300));
        view.ScrollOffset.X.Should().Be(-560);
        w.Key(Key.Home).Advance(TimeSpan.FromMilliseconds(700));
        view.ScrollOffset.X.Should().Be(0);

        view.ScrollOffset = new Point(-9000, 0);
        w.Draw();
        view.ScrollOffset.X.Should().Be(-600);
    });

    [Theory]
    [InlineData(ScrollAlign.Start, -400)]
    [InlineData(ScrollAlign.End, -100)]
    [InlineData(ScrollAlign.Center, -250)]
    [InlineData(ScrollAlign.Nearest, -100)]
    public void A_node_is_scrolled_into_view_from_the_right(ScrollAlign align, float offset) => TestWindow.Run(() =>
    {
        Node view = default;
        Node[] cells = [];
        using var w = new TestWindow(() => Rtl(() => view = Strip(out cells)), Window);
        w.Draw();
        cells[4].ScrollIntoView(align);
        w.Draw();
        view.ScrollOffset.X.Should().Be(offset);
    });

    [Fact]
    public void A_sideways_list_starts_at_the_right() => TestWindow.Run(() =>
    {
        VirtualList<int> list = null!;
        var rows = new Dictionary<int, Node>();
        using var w = new TestWindow(() => Rtl(() => list = VirtualList(static () => (IReadOnlyList<int>)[.. Enumerable.Range(0, 1000)], 100, row =>
        {
            var cell = Div().W(() => 80 + row.Item % 3 * 20).HFull();
            cell.Bind(() => row.Item, (n, i) => rows[i] = n);
            return cell;
        }, overscan: 0, orientation: Orientation.Horizontal).SizeFull()), Window);
        w.Draw().Draw();
        At(rows[0]).Right.Should().Be(400);
        At(rows[1]).Right.Should().Be(320);

        w.Wheel(list.Node, 0, -100);
        w.Draw();
        At(rows[1]).Right.Should().Be(420);

        list.ScrollToIndex(500, ScrollAlign.Start);
        w.Draw().Draw();
        At(rows[500]).Right.Should().BeApproximately(400, 0.5f);
        list.ScrollToIndex(700, ScrollAlign.End);
        w.Draw().Draw();
        At(rows[700]).X.Should().BeApproximately(0, 0.5f);
    });

    [Fact]
    public void Dragging_a_sideways_thumb_follows_the_pointer() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => Rtl(() => view = Strip(out _)), Window);
        w.Draw();
        w.Wheel(view, 0, -10);
        var thumb = new Point(300, 294);
        w.Drag(thumb, new Point(200, 294));
        view.ScrollOffset.X.Should().BeInRange(-300, -200);
        w.Drag(new Point(200, 294), new Point(0, 294));
        view.ScrollOffset.X.Should().Be(-600);
    });
}
