using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Virtual lists that scroll across their rows too, as one of code that doesn't wrap.</summary>
public class WideRowsTests
{
    static readonly Size Window = new(600, 400);

    sealed class Fixture : IDisposable
    {
        public readonly Signal<IReadOnlyList<int>> Widths;
        public readonly List<(VirtualRow<int> Row, Node Node)> Made = [];
        public readonly TestWindow Window;
        public Node Node;

        /// <summary>A list whose items say how wide what their row holds is.</summary>
        public Fixture(IReadOnlyList<int> widths, bool rtl = false, bool sideways = false, Action<Node>? style = null)
        {
            Widths = Signal(widths);
            Window = new TestWindow(() => Provide(ReadingDirection, rtl ? TextDirection.RightToLeft : TextDirection.LeftToRight, () => Div().SizeFull().ItemsStart().Child(
                Node = VirtualList(Widths, 20, row =>
                {
                    var held = Div().FlexNone();
                    held = sideways ? held.W(10).H(() => row.Item) : held.H(10).W(() => row.Item);
                    var node = Div().FlexNone().Focusable().Child(held);
                    node = sideways ? node.W(20) : node.H(20);
                    style?.Invoke(node);
                    Made.Add((row, node));
                    return node;
                }, orientation: sideways ? Orientation.Horizontal : Orientation.Vertical).Node.W(300).H(100).OverflowScroll())), WideRowsTests.Window);
            Window.Draw();
        }

        public float Content => Node.ScrollState().Content.Width;

        public IEnumerable<Node> Rows => Made.Where(m => !m.Row.Parked && m.Node.IsAlive && m.Node.Layout.Width > 0).Select(m => m.Node);

        public void Dispose() => Window.Dispose();
    }

    static int[] Some(int count, params (int At, int Width)[] wide)
    {
        var widths = Enumerable.Repeat(50, count).ToArray();
        foreach (var (at, width) in wide)
        {
            widths[at] = width;
        }

        return widths;
    }

    [Fact]
    public void A_list_scrolls_to_the_end_of_its_longest_line() => TestWindow.Run(() =>
    {
        string[] lines = ["short", new string('x', 401), "short"];
        Node list = default, alone = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Children(
            list = VirtualList(() => lines, 19, row => Div().MinH(19).Child(Text(() => row.Item).FontMono().TextSize(12.5f).NoWrap())).Node.W(300).H(100).OverflowScroll(),
            alone = Text(lines[1]).FontMono().TextSize(12.5f).NoWrap().FlexNone()), Window);
        w.Draw();
        float line = alone.Layout.Width;
        line.Should().BeGreaterThan(2000, "no system's font with letters of one width is so narrow");
        list.ScrollState().Content.Width.Should().BeApproximately(line, 0.1f);
        w.Wheel(list, 0, 5000);
        list.ScrollState().Offset.X.Should().BeApproximately(line - 300, 0.1f);
    });

    [Fact]
    public void The_content_is_as_wide_as_the_widest_row_so_far_and_never_narrower_as_it_scrolls() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(500, (2, 700), (100, 1200), (300, 900)));
        f.Content.Should().Be(700);
        f.Window.Wheel(f.Node, 0, 1000);
        f.Node.ScrollState().Offset.X.Should().Be(400);
        float widest = 700;
        for (int i = 0; i < 480; i++)
        {
            f.Window.Wheel(f.Node, 20);
            f.Content.Should().BeGreaterThanOrEqualTo(widest);
            f.Node.ScrollState().Offset.X.Should().Be(400, "the view stays where it was across the rows");
            widest = f.Content;
        }

        widest.Should().Be(1200);
        f.Node.ScrollOffset = default;
        f.Window.Draw();
        f.Content.Should().Be(1200);
    });

    [Fact]
    public void Every_row_is_as_wide_as_the_content_in_the_same_frame() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(500, (100, 1200)));
        f.Rows.Should().OnlyContain(r => r.Layout.Width == 300);
        f.Node.ScrollOffset = new Point(0, 2000);
        f.Window.Draw();
        f.Content.Should().Be(1200);
        f.Rows.Where(r => r.WindowPosition.Y is >= 0 and < 100).Should().HaveCountGreaterThanOrEqualTo(5).And.OnlyContain(r => r.Layout.Width == 1200);
        f.Node.Layout.Width.Should().Be(300);
    });

    [Fact]
    public void Padding_and_margins_of_a_row_are_part_of_what_it_needs() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(50, (1, 700)), style: n => n.Px(10).Mx(4));
        f.Content.Should().Be(728);
        f.Rows.Should().OnlyContain(r => r.Layout.Width == 720);
    });

    [Fact]
    public void A_list_that_reads_from_the_right_grows_to_the_left() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(50, (1, 700)), rtl: true, style: n => n.Ps(10).Pe(20));
        f.Content.Should().Be(730);
        f.Rows.Should().OnlyContain(r => r.Layout.Width == 730);
        f.Window.Wheel(f.Node, 0, -1000);
        f.Node.ScrollState().Offset.X.Should().Be(-430);
    });

    [Fact]
    public void A_list_that_runs_sideways_grows_down() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(200, (1, 250)), sideways: true);
        f.Node.ScrollState().Content.Should().Be(new Size(4000, 250));
        f.Rows.Should().OnlyContain(r => r.Layout.Height == 250);
    });

    [Fact]
    public void A_list_that_scrolls_one_way_keeps_its_rows_as_wide_as_its_view() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(50, (1, 700)));
        f.Node.OverflowHidden().OverflowYScroll();
        f.Window.Draw();
        f.Content.Should().Be(300);
        f.Rows.Should().OnlyContain(r => r.Layout.Width == 300);
        f.Node.OverflowScroll();
        f.Window.Draw();
        f.Content.Should().Be(700);
    });

    [Fact]
    public void Items_that_come_leave_the_width_and_other_items_start_over() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(200, (1, 900)));
        f.Window.Wheel(f.Node, 1000, 200);
        f.Widths.Set([.. f.Widths.Peek(), 50, 50]);
        f.Window.Draw();
        f.Content.Should().Be(900, "the widest row is still there");
        f.Node.ScrollState().Offset.X.Should().Be(200);

        f.Widths.Set(Enumerable.Repeat(40, 30).ToArray());
        f.Window.Draw();
        f.Content.Should().Be(300);
        f.Node.ScrollState().Offset.X.Should().Be(0);
        f.Widths.Set(Some(30, (28, 600)));
        f.Window.Draw();
        f.Node.ScrollOffset = new Point(0, 500);
        f.Window.Draw();
        f.Content.Should().Be(600);
    });

    [Fact]
    public void Items_that_go_leave_the_view_where_it_is() => TestWindow.Run(() =>
    {
        int[] widths = [.. Enumerable.Range(0, 200).Select(i => i == 190 ? 900 : 40 + i % 7)];
        using var f = new Fixture(widths);
        f.Node.ScrollOffset = new Point(0, 3780);
        f.Window.Draw();
        f.Node.ScrollOffset = new Point(250, 0);
        f.Window.Draw();
        f.Content.Should().Be(900);
        f.Widths.Set(widths[..150]);
        f.Window.Draw();
        f.Node.ScrollState().Offset.X.Should().Be(250, "the view doesn't jump");
        f.Content.Should().Be(550, "there is nothing more to scroll to");
    });

    [Fact]
    public void A_row_that_always_needs_more_than_it_is_given_is_given_more_once() => TestWindow.Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(list = VirtualList(() => new int[100], 20,
            _ => Div().H(20).Child(Div().W(Length.Fraction(1.1f)).H(10).FlexNone())).Node.W(300).H(100).OverflowScroll()), Window);
        w.Draw();
        float first = list.ScrollState().Content.Width;
        for (int i = 0; i < 20; i++)
        {
            w.Wheel(list, 45);
        }

        first.Should().BeLessThan(400);
        list.ScrollState().Content.Width.Should().Be(first, "rows made later don't add to it");
    });

    [Fact]
    public void Moving_the_focus_along_wide_rows_leaves_the_view_where_it_is_across_them() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Some(100, (1, 900)));
        f.Window.Wheel(f.Node, 0, 350);
        for (int i = 0; i < 12; i++)
        {
            f.Window.Tab();
        }

        f.Node.ScrollState().Offset.X.Should().Be(350);
        f.Node.ScrollState().Offset.Y.Should().BeGreaterThan(0);
    });

    [Fact]
    public void Scrolling_wide_rows_allocates_nothing() => TestWindow.Run(() =>
    {
        using var f = new Fixture([.. Enumerable.Range(0, 2000).Select(i => 200 + i * 37 % 900)]);
        int steps = 0, moved = 0;
        Allocation.Steady(i =>
        {
            float from = f.Node.ScrollOffset.Y;
            f.Window.Wheel(f.Node, i / 1500 % 2 == 0 ? 23 : -23);
            steps++;
            moved += f.Node.ScrollOffset.Y != from ? 1 : 0;
        }, warmUp: 300, steps: 200).Should().Be(0);
        moved.Should().Be(steps, "a list at its end has nothing to allocate for");
        f.Content.Should().BeGreaterThan(1050);
    });
}
