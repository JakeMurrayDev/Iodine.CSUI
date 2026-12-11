using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The scroll area: a view with scrollbars of its own, driven as a person would.</summary>
public class HeadlessScrollAreaTests
{
    sealed class Area
    {
        public required ScrollArea A;
        public Node Root, View, Bar, Thumb, BarX, ThumbX, Corner, Before;
    }

    // A 200 × 100 area over 20 rows of 20 px (400 px) that are 300 px wide when wide is set; scrollbars 10 px thick
    // with 2 px padding, so the vertical track is 96 px (100 less padding) and the thumb 96 × 100/400 = 24 px.
    static (TestWindow W, Area A) Make(ScrollArea area, bool wide = false, bool keepMounted = false)
    {
        var a = new Area { A = area };
        var w = new TestWindow(() => Div().SizeFull().Children(
            a.Before = Div().W(20).H(20).Focusable(),
            a.Root = area.Root(Div().W(200).H(100).Children(
                a.View = area.Viewport(Div().SizeFull().OverflowScroll().Child(area.Content(Div().W(wide ? 300 : 200).Children(
                    Enumerable.Range(0, 20).Select(i => Div().H(20).Child(Text($"Row {i}"))).ToArray())))),
                a.Bar = area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).P(2), keepMounted: keepMounted)
                    .Child(a.Thumb = area.Thumb(Div().W(6))),
                a.BarX = area.Scrollbar(Div().Absolute().Left(0).Right(0).Bottom(0).H(10).P(2), Orientation.Horizontal)
                    .Child(a.ThumbX = area.Thumb(Div().H(6), Orientation.Horizontal)),
                a.Corner = area.Corner(Div().Absolute().Right(0).Bottom(0))))));
        return (w, a);
    }

    // Where a node is drawn: its laid-out origin moved by its translation.
    static Point Drawn(Node n)
    {
        var at = n.WindowPosition;
        var t = n.Store.EffectsRef(n.Id).Transform;
        return t is { } m ? new Point(at.X + m.Matrix.Translation.X, at.Y + m.Matrix.Translation.Y) : at;
    }

    [Fact]
    public void Scrollbars_and_a_corner_made_before_the_view_still_follow_it() => TestWindow.Run(() =>
    {
        // Parts found each other through plain fields: a scrollbar made before the view read no view, and nothing it
        // read changed when the view was named, so it never showed.
        var area = new ScrollArea();
        Node bar = default, thumb = default, corner = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(area.Root(Div().W(200).H(100).Children(
            corner = area.Corner(Div().Absolute().Right(0).Bottom(0)),
            bar = area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).P(2)).Child(thumb = area.Thumb(Div().W(6))),
            area.Scrollbar(Div().Absolute().Left(0).Right(0).Bottom(0).H(10).P(2), Orientation.Horizontal)
                .Child(area.Thumb(Div().H(6), Orientation.Horizontal)),
            area.Viewport(Div().SizeFull().OverflowScroll().Child(area.Content(Div().W(300).Children(
                Enumerable.Range(0, 20).Select(i => Div().H(20).Child(Text($"Row {i}"))).ToArray()))))))));
        w.Draw();
        Assert.True(area.HasOverflowY);
        Assert.False(bar.Style.Hidden);
        Assert.Equal(24, thumb.Layout.Height, 2);
        Assert.False(corner.Style.Hidden);
        Assert.Equal(new Size(10, 10), area.CornerSize);
    });

    [Fact]
    public void The_thumb_is_sized_to_what_shows_and_follows_the_view() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        Assert.True(a.A.HasOverflowY);
        Assert.False(a.A.HasOverflowX);
        Assert.Equal(24, a.Thumb.Layout.Height, 2);
        Assert.True(a.BarX.Style.Hidden);   // no overflow across: its scrollbar doesn't show
        Assert.True(a.Corner.Style.Hidden);
        a.View.ScrollOffset = new Point(0, 150);   // half way: 150 of 300
        w.Draw();
        Assert.Equal(new Point(0, 36), Drawn(a.Thumb) - a.Bar.WindowPosition - new Point(2, 2));   // (96 - 24) / 2
        Assert.Equal(new ScrollEdges(0, 0, 150, 150), a.A.Overflow);
        Assert.False(a.A.IsScrolling);   // code moved it, not its user
    });

    [Fact]
    public void The_wheel_over_the_view_marks_it_scrolling_for_half_a_second() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Wheel(a.View, 30);
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(a.View.ScrollOffset.Y > 0);
        Assert.True(a.A.IsScrollingY);
        Assert.False(a.A.IsScrollingX);
        Assert.True(a.Root.States.HasFlag(NodeStates.Scrolling));
        Assert.True(a.Bar.States.HasFlag(NodeStates.Scrolling));
        Assert.True(a.A.IsAwayFrom(ScrollEdge.YStart));
        Assert.True(a.A.IsAwayFrom(ScrollEdge.YEnd));
        w.Advance(TimeSpan.FromMilliseconds(600));
        Assert.False(a.A.IsScrolling);
        Assert.False(a.Bar.States.HasFlag(NodeStates.Scrolling));
    });

    [Fact]
    public void Dragging_the_thumb_scrolls_in_proportion_and_letting_go_stops_scrolling_at_once() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        var t = Drawn(a.Thumb);
        w.Press(new Point(t.X + 3, t.Y + 10));
        Assert.True(a.Thumb.States.HasFlag(NodeStates.Dragging));
        w.Hover(new Point(t.X + 3, t.Y + 10 + 36));   // half the room the thumb has (72 px): half the range
        Assert.Equal(150, a.View.ScrollOffset.Y, 1);
        Assert.True(a.A.IsScrollingY);
        w.Hover(new Point(t.X + 3, t.Y + 500));
        Assert.Equal(300, a.View.ScrollOffset.Y, 1);   // no further than the end
        w.Release();
        Assert.False(a.A.IsScrollingY);
        Assert.False(a.Thumb.States.HasFlag(NodeStates.Dragging));
    });

    [Fact]
    public void A_press_on_the_track_jumps_there_and_drags_on() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        var bar = a.Bar.WindowPosition;
        // The middle of the track: the thumb's middle goes there, which is half way.
        w.Press(new Point(bar.X + 5, bar.Y + 2 + 48));
        Assert.Equal(150, a.View.ScrollOffset.Y, 1);
        w.Hover(new Point(bar.X + 5, bar.Y + 2 + 48 - 36));
        Assert.Equal(0, a.View.ScrollOffset.Y, 1);
        w.Release();
    });

    [Fact]
    public void The_wheel_over_a_scrollbar_scrolls_its_way_and_at_an_end_goes_on() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        w.Wheel(a.Bar, 40);
        Assert.Equal(40, a.View.ScrollOffset.Y, 1);
        Assert.True(a.A.IsScrollingY);
        a.View.ScrollOffset = new Point(0, 0);
        w.Draw();
        int heard = 0;
        a.Root.OnWheel(_ => { heard++; return true; });
        w.Wheel(a.Bar, -40);   // up, at the top already: not taken
        Assert.Equal(1, heard);
    });

    [Fact]
    public void Both_ways_overflowing_shows_both_scrollbars_and_the_corner() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea(), wide: true);
        using var _ = w;
        w.Draw();
        Assert.True(a.A.HasOverflowX);
        Assert.False(a.BarX.Style.Hidden);
        Assert.False(a.Corner.Style.Hidden);
        Assert.Equal(new Size(10, 10), a.A.CornerSize);
        Assert.Equal(new Size(10, 10), new Size(a.Corner.Layout.Width, a.Corner.Layout.Height));
        Assert.Equal(196 * 200 / 300f, a.ThumbX.Layout.Width, 1);
        w.Wheel(a.BarX, 0, 50);
        Assert.Equal(50, a.View.ScrollOffset.X, 1);
        Assert.True(a.A.IsScrollingX);
        Assert.Equal(new ScrollEdges(50, 50, 0, 300), a.A.Overflow);
        var rtl = new ScrollArea { Direction = TextDirection.RightToLeft };
        var (w2, b) = Make(rtl, wide: true);
        using var __ = w2;
        w2.Draw();
        Assert.Equal(new ScrollEdges(100, 0, 0, 300), rtl.Overflow);   // reading starts at the right edge
    });

    [Fact]
    public void The_view_takes_focus_while_it_overflows_and_the_keys_scroll_it() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        w.Tab().Tab();
        Assert.Equal(a.View, w.Focused);
        w.Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(40, a.View.ScrollOffset.Y, 1);
        Assert.True(a.A.IsScrollingY);
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(300, a.View.ScrollOffset.Y, 1);
        w.Key(Key.PageUp).Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(300 - 87.5f, a.View.ScrollOffset.Y, 1);
        w.Key(Key.Home).Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(0, a.View.ScrollOffset.Y, 1);
        // A press on a scrollbar leaves focus where it is.
        w.Click(a.Bar);
        Assert.Equal(a.View, w.Focused);
        // A screen reader sees the view as a scroll view, and the rows; the scrollbars, thumbs and corner not at all.
        Assert.Single(w.QueryAll(Role.ScrollView));
        Assert.NotNull(w.Query(Role.Label, "Row 0"));
        Assert.Equal(20, w.QueryAll(Role.Label, "Row", exact: false).Count);
    });

    [Fact]
    public void A_view_that_fits_takes_no_focus_and_its_scrollbars_stay_unless_kept() => TestWindow.Run(() =>
    {
        var area = new ScrollArea();
        Node view = default, bar = default;
        using var w = new TestWindow(() => area.Root(Div().W(200).H(100).Children(
            view = area.Viewport(Div().SizeFull().OverflowYScroll().Child(Div().H(50))),
            bar = area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10), keepMounted: true).Child(area.Thumb(Div().W(6))))));
        w.Draw();
        Assert.False(area.HasOverflowY);
        Assert.False(view.CanFocus);
        Assert.False(bar.Style.Hidden);
    });

    [Fact]
    public void Hovering_the_area_is_read_as_a_signal() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Hover(a.View);
        Assert.True(a.A.IsHovering);
        w.Hover(a.Before);
        Assert.False(a.A.IsHovering);
    });

    [Theory]
    [InlineData("wheel")]
    [InlineData("view wheel")]
    [InlineData("keys")]
    [InlineData("drag")]
    public void Scrolling_and_dragging_the_thumb_allocate_nothing(string scenario) => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        var t = a.Thumb.WindowPosition;
        Action<int> step;
        if (scenario == "wheel") step = i => w.Wheel(a.Bar, i % 2 == 0 ? 20 : -20);
        else if (scenario == "view wheel")
        {
            a.View.ScrollOffset = new Point(0, 100);
            step = i => w.Wheel(a.View, i % 2 == 0 ? 20 : -20);
        }
        else if (scenario == "keys")
        {
            a.View.Focus();
            step = i => w.Key(i % 2 == 0 ? Key.Down : Key.Up).Advance(TimeSpan.FromMilliseconds(50));
        }
        else
        {
            w.Press(new Point(t.X + 3, t.Y + 10));
            step = i => w.Hover(new Point(t.X + 3, t.Y + 10 + (i % 10) * 6));
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 60 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 60; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 60 steps");
    });
}
