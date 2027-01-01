using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a view can be scrolled to: whatever runs out of what it holds, as in a browser. The numbers are what Chrome 159 gives
/// for the same boxes.
/// </summary>
public class ScrollableOverflowTests
{
    static readonly string Long = new('x', 401);

    static Node Rtl(Func<Node> content) => Provide(ReadingDirection, TextDirection.RightToLeft, content);

    static Node Line(string text) => Text(text).FontMono().TextSize(12.5f).NoWrap();

    static Node Wide(float width = 500, float height = 20) => Div().W(width).H(height).FlexNone();

    static Node View(params Node[] children) => Div().W(300).H(100).FlexNone().OverflowScroll().Children(children);

    static ScrollState Drawn(Func<Node> make)
    {
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(view = make()), new Size(600, 400));
        w.Draw();
        return view.ScrollState();
    }

    static float Across(Func<Node> make) => Drawn(make).Content.Width;

    [Fact]
    public void A_view_scrolls_to_the_end_of_text_that_runs_out_of_its_row() => TestWindow.Run(() =>
    {
        Node text = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(text = Line(Long).FlexNone()), new Size(600, 400));
        w.Draw();
        float line = text.Layout.Width;
        line.Should().BeGreaterThan(2000, "no system's font with letters of one width is so narrow");
        Across(() => View(Line(Long))).Should().BeApproximately(line, 0.01f, "the text is the row");
        Across(() => View(Div().Child(Line(Long)))).Should().BeApproximately(line, 0.01f, "the text is in a box");
        Across(() => View(Div().FlexRow().Child(Line(Long)))).Should().BeApproximately(line, 0.01f, "the text is in a flex row");
        Across(() => View(Div().Grid().GridCols(1).Child(Line(Long)))).Should().BeApproximately(line, 0.01f, "the text is in a grid");
        Across(() => View(Div().Child(Div().Px(7).Child(Div().Pl(3).Child(Line(Long)))))).Should().BeApproximately(line + 10, 0.01f, "the text is deep down");
    });

    [Fact]
    public void Content_that_runs_out_counts_as_far_as_it_reaches() => TestWindow.Run(() =>
    {
        Across(() => View(Div().H(20).Child(Wide()))).Should().Be(500);
        Across(() => View(Div().H(20).Child(Wide())).P(10)).Should().Be(510, "the view's padding doesn't follow what runs out");
        Across(() => View(Wide()).P(10)).Should().Be(520, "it does follow a row that is this wide itself");
        Across(() => View(Div().FlexRow().H(20).JustifyCenter().Child(Wide()))).Should().Be(500);
        Across(() => View(Div().H(20).Child(Wide(300.4f)))).Should().Be(300, "less than half a pixel is nothing to scroll to");
        Drawn(() => View(Div().H(20).FlexNone().Child(Wide(10, 150)))).Content.Height.Should().Be(150);
        Drawn(() => View(Div().H(20).Child(Wide())).Border(5)).Range.Width.Should().Be(210);
    });

    [Fact]
    public void What_a_child_hides_or_scrolls_itself_does_not_count() => TestWindow.Run(() =>
    {
        Across(() => View(Div().H(20).OverflowHidden().Child(Wide()))).Should().Be(300);
        Across(() => View(Div().H(20).OverflowScroll().Child(Wide()))).Should().Be(300);
        Across(() => View(Div().H(20).Child(Div().H(20).OverflowHidden().Child(Div().Child(Wide()))))).Should().Be(300);
        Across(() => View(Div().Child(Line(Long).Truncate()))).Should().Be(300, "the text ends in an ellipsis");
        Across(() => View(Div().H(20).Child(Div().Hidden().Child(Wide())))).Should().Be(300);
        Across(() => View(Div().H(20).Child(Wide())).OverflowHidden().OverflowYScroll()).Should().Be(300, "the view doesn't scroll this way");
    });

    [Fact]
    public void The_spaces_a_wrapped_line_ends_in_do_not_count() => TestWindow.Run(() =>
    {
        string spaces = "word word" + new string(' ', 60);
        Across(() => View(Text(spaces).FontMono().TextSize(12))).Should().Be(300);
        Across(() => View(Text(spaces).FontMono().TextSize(12).NoWrap())).Should().BeGreaterThan(400);
    });

    [Fact]
    public void A_view_that_reads_from_the_right_scrolls_to_what_runs_out_at_the_left() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => Rtl(() => Div().SizeFull().ItemsStart().Child(view = View(Div().H(20).Child(Wide())).BorderS(5).BorderE(2))), new Size(600, 400));
        w.Draw().Wheel(view, 0, -1000);
        view.ScrollState().Offset.X.Should().Be(-207);
        Across(() => View(Rtl(() => Div().H(20).Child(Wide())))).Should().Be(300, "a view that reads from the left can't be scrolled to it");
    });

    [Fact]
    public void The_extent_follows_what_runs_out_as_it_changes() => TestWindow.Run(() =>
    {
        Node view = default, wide = default, row = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(view = View(row = Div().H(20).Child(wide = Wide()), Div().H(20))), new Size(600, 400));
        w.Draw().Wheel(view, 0, 1000);
        view.ScrollState().Offset.X.Should().Be(200);
        wide.W(400);
        w.Draw();
        view.ScrollState().Content.Width.Should().Be(400);
        view.ScrollState().Offset.X.Should().Be(100);
        row.OverflowHidden();
        w.Draw();
        view.ScrollState().Should().Be(new ScrollState(default, new Size(300, 40), new Size(300, 100), false));
        row.StyleRef.OverflowX = row.StyleRef.OverflowY = Overflow.Visible;
        w.Draw();
        view.ScrollState().Content.Width.Should().Be(400);
        wide.Hidden();
        w.Draw();
        view.ScrollState().Content.Width.Should().Be(300);
    });

    [Fact]
    public void Showing_a_row_that_fills_the_view_leaves_the_view_where_it_is() => TestWindow.Run(() =>
    {
        Node view = default, first = default, last = default;
        using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(view = View(
            first = Wide(900, 30).Focusable(), Wide(900, 200), last = Wide(900, 30).Focusable())), new Size(600, 400));
        w.Draw().Wheel(view, 0, 300);
        w.Tab();
        first.IsFocused.Should().BeTrue();
        view.ScrollState().Offset.Should().Be(new Point(300, 0));
        w.Tab();
        last.IsFocused.Should().BeTrue();
        view.ScrollState().Offset.Should().Be(new Point(300, 160));
    });
}
