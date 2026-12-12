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
        area.HasOverflowY.Should().BeTrue();
        bar.Style.Hidden.Should().BeFalse();
        thumb.Layout.Height.Should().BeApproximately(24, MathF.Pow(10, -2));
        corner.Style.Hidden.Should().BeFalse();
        area.CornerSize.Should().Be(new Size(10, 10));
    });

    [Fact]
    public void The_thumb_is_sized_to_what_shows_and_follows_the_view() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        a.A.HasOverflowY.Should().BeTrue();
        a.A.HasOverflowX.Should().BeFalse();
        a.Thumb.Layout.Height.Should().BeApproximately(24, MathF.Pow(10, -2));
        a.BarX.Style.Hidden.Should().BeTrue();   // no overflow across: its scrollbar doesn't show
        a.Corner.Style.Hidden.Should().BeTrue();
        a.View.ScrollOffset = new Point(0, 150);   // half way: 150 of 300
        w.Draw();
        (Drawn(a.Thumb) - a.Bar.WindowPosition - new Point(2, 2)).Should().Be(new Point(0, 36));   // (96 - 24) / 2
        a.A.Overflow.Should().Be(new ScrollEdges(0, 0, 150, 150));
        a.A.IsScrolling.Should().BeFalse();   // code moved it, not its user
    });

    [Fact]
    public void The_wheel_over_the_view_marks_it_scrolling_for_half_a_second() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Wheel(a.View, 30);
        w.Advance(TimeSpan.FromMilliseconds(200));
        (a.View.ScrollOffset.Y > 0).Should().BeTrue();
        a.A.IsScrollingY.Should().BeTrue();
        a.A.IsScrollingX.Should().BeFalse();
        a.Root.States.HasFlag(NodeStates.Scrolling).Should().BeTrue();
        a.Bar.States.HasFlag(NodeStates.Scrolling).Should().BeTrue();
        a.A.IsAwayFrom(ScrollEdge.YStart).Should().BeTrue();
        a.A.IsAwayFrom(ScrollEdge.YEnd).Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(600));
        a.A.IsScrolling.Should().BeFalse();
        a.Bar.States.HasFlag(NodeStates.Scrolling).Should().BeFalse();
    });

    [Fact]
    public void Dragging_the_thumb_scrolls_in_proportion_and_letting_go_stops_scrolling_at_once() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        var t = Drawn(a.Thumb);
        w.Press(new Point(t.X + 3, t.Y + 10));
        a.Thumb.States.HasFlag(NodeStates.Dragging).Should().BeTrue();
        w.Hover(new Point(t.X + 3, t.Y + 10 + 36));   // half the room the thumb has (72 px): half the range
        a.View.ScrollOffset.Y.Should().BeApproximately(150, MathF.Pow(10, -1));
        a.A.IsScrollingY.Should().BeTrue();
        w.Hover(new Point(t.X + 3, t.Y + 500));
        a.View.ScrollOffset.Y.Should().BeApproximately(300, MathF.Pow(10, -1));   // no further than the end
        w.Release();
        a.A.IsScrollingY.Should().BeFalse();
        a.Thumb.States.HasFlag(NodeStates.Dragging).Should().BeFalse();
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
        a.View.ScrollOffset.Y.Should().BeApproximately(150, MathF.Pow(10, -1));
        w.Hover(new Point(bar.X + 5, bar.Y + 2 + 48 - 36));
        a.View.ScrollOffset.Y.Should().BeApproximately(0, MathF.Pow(10, -1));
        w.Release();
    });

    [Fact]
    public void The_wheel_over_a_scrollbar_scrolls_its_way_and_at_an_end_goes_on() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        w.Wheel(a.Bar, 40);
        a.View.ScrollOffset.Y.Should().BeApproximately(40, MathF.Pow(10, -1));
        a.A.IsScrollingY.Should().BeTrue();
        a.View.ScrollOffset = new Point(0, 0);
        w.Draw();
        int heard = 0;
        a.Root.OnWheel(_ => { heard++; return true; });
        w.Wheel(a.Bar, -40);   // up, at the top already: not taken
        heard.Should().Be(1);
    });

    [Fact]
    public void Both_ways_overflowing_shows_both_scrollbars_and_the_corner() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea(), wide: true);
        using var _ = w;
        w.Draw();
        a.A.HasOverflowX.Should().BeTrue();
        a.BarX.Style.Hidden.Should().BeFalse();
        a.Corner.Style.Hidden.Should().BeFalse();
        a.A.CornerSize.Should().Be(new Size(10, 10));
        new Size(a.Corner.Layout.Width, a.Corner.Layout.Height).Should().Be(new Size(10, 10));
        a.ThumbX.Layout.Width.Should().BeApproximately(196 * 200 / 300f, MathF.Pow(10, -1));
        w.Wheel(a.BarX, 0, 50);
        a.View.ScrollOffset.X.Should().BeApproximately(50, MathF.Pow(10, -1));
        a.A.IsScrollingX.Should().BeTrue();
        a.A.Overflow.Should().Be(new ScrollEdges(50, 50, 0, 300));
        var rtl = new ScrollArea { Direction = TextDirection.RightToLeft };
        var (w2, b) = Make(rtl, wide: true);
        using var __ = w2;
        w2.Draw();
        rtl.Overflow.Should().Be(new ScrollEdges(100, 0, 0, 300));   // reading starts at the right edge
    });

    [Fact]
    public void The_view_takes_focus_while_it_overflows_and_the_keys_scroll_it() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Draw();
        w.Tab().Tab();
        w.Focused.Should().Be(a.View);
        w.Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));
        a.View.ScrollOffset.Y.Should().BeApproximately(40, MathF.Pow(10, -1));
        a.A.IsScrollingY.Should().BeTrue();
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(300));
        a.View.ScrollOffset.Y.Should().BeApproximately(300, MathF.Pow(10, -1));
        w.Key(Key.PageUp).Advance(TimeSpan.FromMilliseconds(300));
        a.View.ScrollOffset.Y.Should().BeApproximately(300 - 87.5f, MathF.Pow(10, -1));
        w.Key(Key.Home).Advance(TimeSpan.FromMilliseconds(300));
        a.View.ScrollOffset.Y.Should().BeApproximately(0, MathF.Pow(10, -1));
        // A press on a scrollbar leaves focus where it is.
        w.Click(a.Bar);
        w.Focused.Should().Be(a.View);
        // A screen reader sees the view as a scroll view, and the rows; the scrollbars, thumbs and corner not at all.
        w.QueryAll(Role.ScrollView).Should().ContainSingle();
        w.Query(Role.Label, "Row 0").Should().NotBeNull();
        w.QueryAll(Role.Label, "Row", exact: false).Count.Should().Be(20);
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
        area.HasOverflowY.Should().BeFalse();
        view.CanFocus.Should().BeFalse();
        bar.Style.Hidden.Should().BeFalse();
    });

    [Fact]
    public void Hovering_the_area_is_read_as_a_signal() => TestWindow.Run(() =>
    {
        var (w, a) = Make(new ScrollArea());
        using var _ = w;
        w.Hover(a.View);
        a.A.IsHovering.Should().BeTrue();
        w.Hover(a.Before);
        a.A.IsHovering.Should().BeFalse();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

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
            if (scenario == "wheel")
            {
                step = i => w.Wheel(a.Bar, i % 2 == 0 ? 20 : -20);
            }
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
            long bytes = Allocation.Steady(step, 60, 60);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 60 steps");
        });
    }
}
