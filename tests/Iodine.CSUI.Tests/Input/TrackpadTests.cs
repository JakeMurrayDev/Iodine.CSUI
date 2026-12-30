using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A trackpad on iOS, whose fingers scroll as one on the screen does: the system says when they lift and adds nothing after.</summary>
public class TrackpadTests
{
    static readonly Point s_at = new(100, 50);
    static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(8);

    static Node List(out Node view, Node? inner = null)
    {
        view = Div().W(200).H(100).OverflowYScroll().FlexCol();
        if (inner is { } first)
        {
            view.Child(first);
        }

        return Div().SizeFull().Child(view.Child(Div().H(3000).FlexNone()));
    }

    static bool Scroll(TestWindow w, ScrollPhase phase, float dy = 0, float speed = 0, Point? at = null)
    {
        bool took = w.Window.Dispatch(new ScrollWheelEvent(at ?? s_at, new Point(0, dy), Precise: true) { Phase = phase, Velocity = new Point(0, speed) });
        w.Draw();
        return took;
    }

    static void InIOS(Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        test();
    });

    [Fact]
    public void A_view_follows_the_fingers_and_coasts_from_the_speed_they_lift_at() => InIOS(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        Scroll(w, ScrollPhase.Began, -10).Should().BeTrue();
        Scroll(w, ScrollPhase.Changed, -30).Should().BeTrue();
        view.ScrollOffset.Y.Should().Be(40);
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(40, "fingers at rest hold it where it is");
        Scroll(w, ScrollPhase.Ended, speed: -1000).Should().BeTrue();
        w.Advance(TimeSpan.FromSeconds(6));
        view.ScrollOffset.Y.Should().BeApproximately(40 + ((1000 - 20) * 0.4995f), 15, "UIScrollView's normal rate");
    });

    [Fact]
    public void Fingers_laid_on_the_trackpad_stop_a_view_that_coasts() => InIOS(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        Scroll(w, ScrollPhase.Began, -10);
        Scroll(w, ScrollPhase.Ended, speed: -1000);
        w.Advance(TimeSpan.FromMilliseconds(50));
        float at = view.ScrollOffset.Y;
        at.Should().BeGreaterThan(11);
        Scroll(w, ScrollPhase.Began).Should().BeTrue();
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(at);
    });

    [Fact]
    public void Pulled_past_its_end_a_view_stays_stretched_until_the_fingers_lift() => InIOS(() =>
    {
        Node view = default, mark = default;
        using var w = new TestWindow(() => List(out view, mark = Div().H(20).FlexNone().Bg(Rgba.Hex(0xFF0000))));

        float Top()
        {
            var scene = w.Window.Scene;
            for (int i = 0; i < scene.QuadCount; i++)
            {
                if (scene.SortedQuads[i].Background == Rgba.Hex(0xFF0000))
                {
                    return scene.SortedQuads[i].Bounds.Y / 2;
                }
            }

            return float.NaN;
        }

        Scroll(w, ScrollPhase.Began, 10);
        Scroll(w, ScrollPhase.Changed, 40);
        float pulled = Top();
        pulled.Should().BeInRange(15, 30, "50 px of pull show as fewer");
        w.Advance(TimeSpan.FromSeconds(1));
        Top().Should().Be(pulled, "the fingers hold it, however long they rest");
        Scroll(w, ScrollPhase.Ended);
        w.Advance(TimeSpan.FromMilliseconds(600));
        Top().Should().Be(0);

        Scroll(w, ScrollPhase.Began, -30);
        Scroll(w, ScrollPhase.Ended, speed: 2000);
        float furthest = 0;
        for (int i = 0; i < 60; i++)
        {
            w.Advance(s_step);
            furthest = MathF.Max(furthest, Top());
        }

        furthest.Should().BeInRange(3, 30, "coasting into the end it bounces");
        w.Advance(TimeSpan.FromSeconds(1));
        Top().Should().Be(0);
    });

    [Fact]
    public void The_view_a_scroll_began_on_keeps_it_to_its_end_and_the_next_goes_to_the_one_around_it() => InIOS(() =>
    {
        Node outer = default, inner = default;
        using var w = new TestWindow(() => List(out outer, inner = Div().H(80).FlexNone().OverflowYScroll().FlexCol().Child(Div().H(120).FlexNone())));

        Scroll(w, ScrollPhase.Began, -20);
        Scroll(w, ScrollPhase.Changed, -200);
        inner.ScrollOffset.Y.Should().Be(40);
        outer.ScrollOffset.Y.Should().Be(0, "the scroll belongs to the inner view");
        Scroll(w, ScrollPhase.Ended);
        w.Advance(TimeSpan.FromSeconds(1));
        Scroll(w, ScrollPhase.Began, -20);
        Scroll(w, ScrollPhase.Ended);
        outer.ScrollOffset.Y.Should().Be(20);
        inner.ScrollOffset.Y.Should().Be(40);
    });

    [Fact]
    public void A_node_that_takes_the_wheel_hears_the_fingers_lift_and_nothing_coasts() => InIOS(() =>
    {
        var heard = new List<ScrollWheelEvent>();
        bool takes = true;
        Node view = default;
        using var w = new TestWindow(() => List(out view, Div().H(80).FlexNone().OnWheel(e => { heard.Add(e); return takes; })));

        Scroll(w, ScrollPhase.Began, -10);
        Scroll(w, ScrollPhase.Changed, -20);
        Scroll(w, ScrollPhase.Ended, speed: -900).Should().BeTrue();
        heard.Select(static e => (e.Phase, e.Delta.Y, e.Velocity.Y, e.LocalPosition)).Should().Equal(
            (ScrollPhase.Began, -10, 0, s_at), (ScrollPhase.Changed, -20, 0, s_at), (ScrollPhase.Ended, 0, -900, s_at));
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(0);

        takes = false;
        Scroll(w, ScrollPhase.Began, -10);
        Scroll(w, ScrollPhase.Ended, speed: -900);
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().BeGreaterThan(100, "a handler that passes the scroll on leaves it to the view");
    });

    [Fact]
    public void A_node_around_a_view_that_goes_the_other_way_takes_what_the_view_cant() => InIOS(() =>
    {
        float zoomed = 0;
        Node across = default;
        using var w = new TestWindow(() => Div().SizeFull().OnWheel(e => { zoomed += e.Delta.Y; return true; }).Child(
            across = Div().W(200).H(100).OverflowXScroll().FlexRow().Child(Div().W(900).H(50).FlexNone())));

        Scroll(w, ScrollPhase.Began, -10);
        Scroll(w, ScrollPhase.Changed, -10);
        zoomed.Should().Be(-20);
        w.Window.Dispatch(new ScrollWheelEvent(s_at, default, Precise: true) { Phase = ScrollPhase.Ended });
        w.Window.Dispatch(new ScrollWheelEvent(s_at, new Point(-30, 0), Precise: true) { Phase = ScrollPhase.Began });
        across.ScrollOffset.X.Should().Be(30);
        zoomed.Should().Be(-20);
    });

    [Fact]
    public void A_scroll_pans_and_picks_up_nothing() => InIOS(() =>
    {
        int pans = 0;
        Node view = default;
        using var w = new TestWindow(() => List(out view, Div().H(80).FlexNone().OnPan(_ => { pans++; return true; }).Draggable(() => "x")));

        Scroll(w, ScrollPhase.Began, -10);
        Scroll(w, ScrollPhase.Changed, -30);
        w.Advance(TimeSpan.FromSeconds(1));
        (pans, view.ScrollOffset.Y).Should().Be((0, 40));
    });

    [Fact]
    public void A_press_ends_the_scroll() => InIOS(() =>
    {
        int clicks = 0;
        Node view = default;
        using var w = new TestWindow(() => List(out view, Div().H(80).FlexNone().OnClick(_ => clicks++)));

        Scroll(w, ScrollPhase.Began, 30);
        w.Click(s_at);
        clicks.Should().Be(1);
        Scroll(w, ScrollPhase.Changed, -30);
        Scroll(w, ScrollPhase.Ended, speed: -900);
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void A_wheels_notches_glide_as_elsewhere() => InIOS(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Window.Dispatch(new ScrollWheelEvent(s_at, new Point(0, -53)));
        w.Draw();
        view.ScrollOffset.Y.Should().BeLessThan(53);
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(53);
    });
}
