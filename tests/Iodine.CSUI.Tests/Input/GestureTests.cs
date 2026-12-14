using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class GestureTests
{
    static readonly Rgba First = Rgba.Hex(0xFF0000), Last = Rgba.Hex(0x0000FF), Gray = Rgba.Hex(0x808080);

    static Node List(out Node view)
    {
        view = Div().W(200).H(100).OverflowYScroll().FlexCol();
        view.Child(Div().H(20).FlexNone().Bg(First));
        for (int i = 0; i < 8; i++)
        {
            view.Child(Div().H(20).FlexNone().Bg(Gray));
        }

        view.Child(Div().H(20).FlexNone().Bg(Last));

        return Div().SizeFull().Child(view);
    }

    static float FirstTop(TestWindow w) => TopOf(w, First);

    static float LastTop(TestWindow w) => TopOf(w, Last);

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

        return float.NaN;
    }

    static void Momentum(TestWindow w, Node view, float dy)
    {
        var at = new Point(view.WindowPosition.X + 50, view.WindowPosition.Y + 50);
        w.Window.Dispatch(new ScrollWheelEvent(at, new Point(0, -dy), Precise: true) { Phase = ScrollPhase.Momentum });
        w.Draw();
    }

    [Fact]
    public void Pulled_past_its_top_a_view_stretches_less_than_the_pull_and_springs_back_once_let_go() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = true };
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Wheel(view, -30);
        float pulled = FirstTop(w);
        pulled.Should().BeInRange(10, 20, "30 px of pull past the top shows as about 14");
        view.ScrollOffset.Should().Be(Point.Zero);
        w.Wheel(view, -30);
        FirstTop(w).Should().BeGreaterThan(pulled).And.BeLessThan(2 * pulled, "each pixel further pulls it less");
        w.Advance(TimeSpan.FromMilliseconds(500));
        FirstTop(w).Should().Be(0, "nothing pulled it for a moment, so it sprang back");
    });

    [Fact]
    public void Pushed_back_a_stretched_view_lets_go_of_its_stretch_first_then_scrolls_on() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = true };
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Wheel(view, -30);
        w.Wheel(view, 40);
        FirstTop(w).Should().Be(-10);
        view.ScrollOffset.Should().Be(new Point(0, 10));
        w.Wheel(view, 200);
        view.ScrollOffset.Should().Be(new Point(0, 100));
        LastTop(w).Should().BeLessThan(80, "past the end it stretches the other way");
        w.Advance(TimeSpan.FromMilliseconds(500));
        LastTop(w).Should().Be(80);
    });

    [Fact]
    public void Momentum_reaching_the_end_bounces_out_and_back_and_the_rest_of_it_is_spent() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = true };
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Wheel(view, 90);
        Momentum(w, view, 30);
        view.ScrollOffset.Should().Be(new Point(0, 100));
        float furthest = 80;
        for (int i = 0; i < 6; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
            furthest = MathF.Min(furthest, LastTop(w));
        }

        furthest.Should().BeLessThan(77, "the content goes on past the end for a moment");
        w.Advance(TimeSpan.FromMilliseconds(600));
        LastTop(w).Should().Be(80, "and comes back");
        Momentum(w, view, 30);
        w.Advance(TimeSpan.FromMilliseconds(50));
        LastTop(w).Should().Be(80, "the rest of that momentum is spent");
        w.Wheel(view, -10);
        view.ScrollOffset.Should().Be(new Point(0, 90), "fingers on the trackpad again scroll as before");
    });

    [Fact]
    public void Momentum_arriving_while_stretched_lets_it_spring_back() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = true };
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Wheel(view, -40);
        Momentum(w, view, -10);
        float stretched = FirstTop(w);
        w.Advance(TimeSpan.FromMilliseconds(50));
        FirstTop(w).Should().BeLessThan(stretched, "it springs back at once, not after a pause");
        w.Advance(TimeSpan.FromMilliseconds(500));
        FirstTop(w).Should().Be(0);
    });

    [Fact]
    public void Where_the_platform_doesnt_stretch_an_end_stops_the_view() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = TestWindow.Conventions with { ElasticScroll = false };
        Node view = default;
        using var w = new TestWindow(() => List(out view));

        w.Wheel(view, -30);
        FirstTop(w).Should().Be(0);
        PlatformConventions.MacOS.ElasticScroll.Should().BeTrue();
        PlatformConventions.Windows.ElasticScroll.Should().BeFalse();
        PlatformConventions.Linux.ElasticScroll.Should().BeFalse();
    });

    [Fact]
    public void A_pinch_goes_to_the_innermost_node_that_takes_it_which_hears_it_out() => TestWindow.Run(() =>
    {
        float zoom = 1;
        var heard = new List<PinchPhase>();
        int outer = 0;
        Node map = default, label = default;
        using var w = new TestWindow(() => Div().SizeFull().OnPinch(_ => { outer++; return true; }).Child(
            map = Div().W(300).H(200).OnPinch(p =>
            {
                heard.Add(p.Phase);
                zoom *= p.Scale;
                return true;
            }).Child(label = Div().W(100).H(40).OnPinch(_ => false))));

        w.Pinch(label, 1.5f, 1.2f, 0.5f);
        zoom.Should().BeApproximately(0.9f, 1e-5f);
        heard.Should().Equal(PinchPhase.Began, PinchPhase.Changed, PinchPhase.Changed, PinchPhase.Changed, PinchPhase.Ended);
        outer.Should().Be(0, "the map took it, so the window around it heard nothing");

        w.Window.Dispatch(new PinchEvent(map.WindowPosition, 1, PinchPhase.Began));
        w.Window.Dispatch(new PinchEvent(new Point(900, 700), 2, PinchPhase.Changed));
        zoom.Should().BeApproximately(1.8f, 1e-5f, "the pointer left the map, but the pinch is still the map's");
        w.Window.Dispatch(new PinchEvent(new Point(900, 700), 1, PinchPhase.Ended));
        w.Pinch(new Point(900, 700), 2f);
        outer.Should().Be(3, "over nothing else, the window's own handler takes it");
    });

    [Fact]
    public void A_disabled_node_hears_no_pinch() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        int heard = 0;
        Node map = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            map = Div().W(300).H(200).Disabled(() => off.Value).OnPinch(_ => { heard++; return true; })));

        w.Pinch(map, 1.5f);
        heard.Should().Be(0);
        off.Value = false;
        w.Pinch(map, 1.5f);
        heard.Should().Be(3);
    });
}
