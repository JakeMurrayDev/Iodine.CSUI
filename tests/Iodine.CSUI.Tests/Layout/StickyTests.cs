using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class StickyTests
{
    static readonly Rgba Gray = Rgba.Hex(0x808080);

    static float TopOf(TestWindow w, Rgba color)
    {
        var scene = w.Window.Scene;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            if (scene.SortedQuads[i].Background == color)
            {
                return scene.SortedQuads[i].Bounds.Y / 2;
            }
        }

        throw new InvalidOperationException("Iodine: no quad of that color was drawn.");
    }

    static Node Rows(int count, Action<int>? click = null)
    {
        var rows = Div().FlexCol().FlexNone();
        for (int i = 0; i < count; i++)
        {
            int row = i;
            rows.Child(Div().H(20).FlexNone().Bg(Gray).OnClick(_ => click?.Invoke(row)));
        }

        return rows;
    }

    [Fact]
    public void A_header_stays_at_the_top_of_its_scrolled_view_and_takes_the_presses_over_the_rows_under_it() => TestWindow.Run(() =>
    {
        var red = Rgba.Hex(0xFF0000);
        int header = 0, row = -1;
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(200).H(100).OverflowYScroll().FlexCol().Children(
            Div().H(20).FlexNone().Bg(red).Sticky(top: 0).OnClick(_ => header++),
            Rows(20, r => row = r))));

        TopOf(w, red).Should().Be(0);
        w.Wheel(view, 60);
        TopOf(w, red).Should().Be(0, "it sticks at the top as the rows scroll under it");
        w.Click(new Point(100, 10));
        header.Should().Be(1, "it is drawn over the rows, and hit there");
        row.Should().Be(-1);
        w.Click(new Point(100, 50));
        row.Should().Be(4, "the rows below it are where scrolling put them");
    });

    [Fact]
    public void A_section_heading_is_pushed_away_by_the_end_of_its_section() => TestWindow.Run(() =>
    {
        var first = Rgba.Hex(0xFF0000);
        var second = Rgba.Hex(0x00FF00);
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(200).H(100).OverflowYScroll().FlexCol().Children(
            Div().FlexCol().FlexNone().Children(Div().H(20).FlexNone().Bg(first).Sticky(top: 0), Rows(4)),
            Div().FlexCol().FlexNone().Children(Div().H(20).FlexNone().Bg(second).Sticky(top: 0), Rows(4)),
            Rows(10))));

        w.Wheel(view, 50);
        TopOf(w, first).Should().Be(0);
        TopOf(w, second).Should().Be(50);
        w.Wheel(view, 40);
        TopOf(w, first).Should().Be(-10, "the end of its section, 10 px into the view, pushes it up");
        TopOf(w, second).Should().Be(10);
        w.Wheel(view, 20);
        TopOf(w, second).Should().Be(0, "the next heading sticks in its place");
    });

    [Fact]
    public void A_footer_stays_at_the_bottom_until_its_place_comes_into_view() => TestWindow.Run(() =>
    {
        var blue = Rgba.Hex(0x0000FF);
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(200).H(100).OverflowYScroll().FlexCol().Children(
            Rows(10),
            Div().H(20).FlexNone().Bg(blue).Sticky(bottom: 0))));

        TopOf(w, blue).Should().Be(80, "laid out at 200, it is drawn at the bottom of the view");
        w.Wheel(view, 70);
        TopOf(w, blue).Should().Be(80);
        w.Wheel(view, 200);
        TopOf(w, blue).Should().Be(80, "scrolled to the end, it is where layout put it, at the bottom");
    });

    [Fact]
    public void A_column_sticks_to_the_left_as_a_row_scrolls_sideways() => TestWindow.Run(() =>
    {
        var red = Rgba.Hex(0xFF0000);
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(100).H(40).OverflowXScroll().FlexRow().Children(
            Div().W(30).H(40).FlexNone().Bg(red).Sticky(left: 4),
            Div().W(400).H(40).FlexNone().Bg(Gray))));

        w.Wheel(view, 0, 100);
        var scene = w.Window.Scene;
        float left = -1;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            if (scene.SortedQuads[i].Background == red)
            {
                left = scene.SortedQuads[i].Bounds.X / 2;
            }
        }

        left.Should().Be(4);
    });

    [Fact]
    public void Without_a_view_that_scrolls_it_the_window_edges_count_and_unsticking_puts_it_back() => TestWindow.Run(() =>
    {
        var red = Rgba.Hex(0xFF0000);
        Node header = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().H(300).FlexNone(),
            header = Div().H(20).FlexNone().Bg(red).Sticky(bottom: 10)), new Size(200, 200));

        TopOf(w, red).Should().Be(170);
        header.Sticky();
        w.Draw();
        var act = () => TopOf(w, red);
        act.Should().Throw<InvalidOperationException>("no longer sticky, it is where layout put it, below the window, and not drawn");
    });
}
