using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Drawers a spring moves, frame by frame: that nothing which changes on the way (its content, the keyboard, a finger, the
/// height it rests at) makes one jump, that what follows <see cref="Drawer.Position"/> stays with it, and that it always
/// comes to rest.
/// </summary>
public class HeadlessDrawerSpringTests
{
    static readonly SpringOptions Usual = new(210, 29);

    static float Shift(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? t.Matrix.M32 : 0;

    static float ShiftX(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? t.Matrix.M31 : 0;

    static void Frames(TestWindow w, int n, double ms = 16)
    {
        for (int i = 0; i < n; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(ms)).Draw();
        }
    }

    sealed class Parts
    {
        public Node Popup;
        public float Told = float.NaN, ToldInside = float.NaN;
    }

    /// <summary>A drawer 300 high at the bottom of a window of 1280 by 800, and two nodes that are told where it is: one behind it, one in it.</summary>
    static TestWindow DrawerWindow(Drawer d, out Parts parts, Func<float>? height = null, Func<Node>? inside = null)
    {
        var p = parts = new Parts();
        return new TestWindow(() => Div().SizeFull().Children(
            Div().Size(10).Bind(() => d.Position, (_, at) => p.Told = at),
            d.Portal(() => Div().Children(
                d.Backdrop(Div().Bind(() => d.Position, (_, at) => p.ToldInside = at)),
                p.Popup = d.Popup(Div().Fixed().Left(0).Bottom(0).W(1280).H(() => height?.Invoke() ?? 300).FlexCol()).Child(inside?.Invoke() ?? Div())))));
    }

    static TestWindow Opened(Drawer d, out Parts parts, Func<float>? height = null, Func<Node>? inside = null)
    {
        var w = DrawerWindow(d, out parts, height, inside);
        d.Show();
        w.Draw();
        Frames(w, 90);
        return w;
    }

    [Fact]
    public void What_follows_a_drawer_stays_with_it_each_time_it_opens() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        using var w = DrawerWindow(d, out var p);
        for (int round = 1; round <= 3; round++)
        {
            d.Show();
            w.Draw();
            for (int i = 0; i < 60; i++)
            {
                Frames(w, 1);
                (p.Told, p.ToldInside).Should().Be((Shift(p.Popup), Shift(p.Popup)), $"round {round}, frame {i}");
                Untrack(() => d.Progress).Should().BeApproximately(1 - Shift(p.Popup) / 300, 0.001f);
            }

            d.Hide();
            Frames(w, 90);
            p.Popup.IsAlive.Should().BeFalse();
            (p.Told, Untrack(() => d.Position), Untrack(() => d.Progress)).Should().Be((300, 300, 0), "it is off its edge");
        }
    });

    [Fact]
    public void A_finger_that_catches_a_drawer_on_its_way_takes_it_from_there() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        using var w = DrawerWindow(d, out var p);
        d.Show();
        w.Draw();
        Frames(w, 8);
        w.TouchDown(1, new Point(600, 790));
        Frames(w, 1);
        float at = Shift(p.Popup);
        at.Should().BeInRange(30, 280);
        w.TouchMove(1, new Point(600, 795));
        Shift(p.Popup).Should().BeApproximately(at + 5, 0.01f);
        w.TouchMove(1, new Point(600, 780));
        Shift(p.Popup).Should().BeApproximately(at - 10, 0.01f);
        w.TouchUp(1);
        Frames(w, 90);
        (Shift(p.Popup), d.Open).Should().Be((0, true));
    });

    [Fact]
    public void A_finger_that_catches_a_drawer_past_its_end_moves_it_on_from_there() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual, Resistance = static o => o < 0 ? o / 2 : o };
        using var w = Opened(d, out var p);
        w.TouchDown(1, new Point(600, 700)).TouchMove(1, new Point(600, 660)).TouchMove(1, new Point(600, 620));
        Shift(p.Popup).Should().Be(-40);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1);
        Frames(w, 2);
        float at = Shift(p.Popup);
        at.Should().BeInRange(-39, -5);
        w.TouchDown(1, new Point(600, 700)).TouchMove(1, new Point(600, 695));
        Shift(p.Popup).Should().BeApproximately(at - 2.5f, 0.01f);
        w.TouchUp(1);
    });

    [Theory]
    [InlineData(310)]
    [InlineData(260)]
    public void Content_that_changes_height_doesnt_end_a_move(float to) => TestWindow.Run(() =>
    {
        var height = Signal(300f);
        var d = new Drawer { Spring = Usual };
        using var w = DrawerWindow(d, out var p, () => height.Value);
        float Shown() => height.Peek() - Shift(p.Popup);

        d.Show();
        w.Draw();
        Frames(w, 6);
        float before = Shown();
        Frames(w, 1);
        float each = Shown() - before;
        before = Shown();
        height.Value = to;
        Frames(w, 1);
        (Shown() - before).Should().BeInRange(1, each * 1.5f, "it goes on as fast");
        Frames(w, 90);
        Shift(p.Popup).Should().Be(0);

        height.Value = 300;
        w.Draw();
        Shift(p.Popup).Should().Be(0, "a drawer at rest is as high as its content at once");
        d.Hide();
        height.Value = to;
        w.Draw();
        Frames(w, 3);
        before = Shown();
        before.Should().BeInRange(150, to, "it was told to go in the frame its content changed in");
        height.Value = 280;
        Frames(w, 1);
        Shown().Should().BeInRange(before - 60, before);
        Frames(w, 90);
        p.Popup.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_keyboard_that_goes_as_a_drawer_closes_leaves_it_its_way_out() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var d = new Drawer { Spring = Usual };
        Node popup = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(d.Portal(() =>
            popup = d.Popup(Div().Fixed().Left(0).Bottom(0).W(402)).Child(Div().H(200)))), new Size(402, 874));
        w.SetInsets(new(new Edges(62, 0, 34, 0), 336));
        d.Show();
        w.Draw();
        Frames(w, 90);
        Untrack(() => d.Height).Should().Be(536);
        d.Hide();
        w.Draw();
        float least = 0, last = 536;
        for (int keyboard = 300; keyboard >= 0; keyboard -= 60)
        {
            w.SetInsets(new(new Edges(62, 0, 34, 0), keyboard));
            Frames(w, 1);
            popup.IsAlive.Should().BeTrue($"{keyboard}");
            least = Math.Min(least, Shift(popup));
            float shown = Untrack(() => d.Height) - Shift(popup);
            shown.Should().BeLessThanOrEqualTo(last);
            last = shown;
        }

        least.Should().Be(0, "it lies on the window's edge");
        Frames(w, 90);
        popup.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void What_changes_under_a_still_finger_leaves_the_drawer_under_it() => TestWindow.Run(() =>
    {
        var (low, height) = (Signal(100f), Signal(300f));
        var d = new Drawer { Spring = Usual, SnapPoints = [1, 2], SnapHeight = p => p == 1 ? low.Value : 300 };
        using var w = Opened(d, out var p, () => height.Value);
        Shift(p.Popup).Should().Be(200);
        w.TouchDown(1, new Point(600, 720)).TouchMove(1, new Point(600, 700)).TouchMove(1, new Point(600, 680));
        Shift(p.Popup).Should().Be(160);
        low.Value = 160;
        w.Draw();
        Shift(p.Popup).Should().Be(160, "the finger hasn't moved");
        height.Value = 320;
        w.Draw();
        Shift(p.Popup).Should().Be(180, "its top is under the finger");
        w.TouchMove(1, new Point(600, 690));
        Shift(p.Popup).Should().Be(190);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1);
        Frames(w, 90);
        Shift(p.Popup).Should().Be(160, "it rests where the height is now");
    });

    public static TheoryData<PlatformKind, bool, bool> Held()
    {
        var all = new TheoryData<PlatformKind, bool, bool>();
        foreach (var platform in new[] { PlatformKind.Windows, PlatformKind.MacOS, PlatformKind.IOS })
        {
            foreach (bool spring in new[] { false, true })
            {
                all.Add(platform, spring, false);
                all.Add(platform, spring, true);
            }
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Held))]
    public void A_drawer_that_shrinks_under_a_still_finger_stays_on_its_edge(PlatformKind platform, bool spring, bool snaps) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        var height = Signal(400f);
        var d = new Drawer { Spring = spring ? Usual : null, SnapPoints = snaps ? [0.5f, 1] : null };
        using var w = Opened(d, out var p, () => height.Value);
        if (snaps)
        {
            d.SnapTo(1);
            Frames(w, 90);
        }

        float y = 500;
        void Move(float to) => w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(600, y = to)).Draw();
        w.TouchDown(1, new Point(600, y));
        for (int i = 1; i <= 4; i++)
        {
            Move(500 + i * 5);
        }

        float held = Shift(p.Popup);
        held.Should().BeInRange(5, 20);
        height.Value = 200;
        w.Draw();
        Frames(w, 3);
        Shift(p.Popup).Should().Be(0, "no more of it shows than there is, and it is on its edge");
        Move(y + 1);
        Shift(p.Popup).Should().BeInRange(0, 1.01f, "it goes on from there");
        Move(y + 9);
        Shift(p.Popup).Should().BeInRange(5, 10.01f);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1);
        Frames(w, 90);
        (d.Open, Shift(p.Popup)).Should().Be((true, 0f), "it was hardly moved");
    });

    [Theory]
    [MemberData(nameof(Held))]
    public void A_drawer_that_grows_under_a_still_finger_keeps_its_top_there(PlatformKind platform, bool spring, bool snaps) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        var height = Signal(200f);
        var d = new Drawer { Spring = spring ? Usual : null, SnapPoints = snaps ? [0.5f, 1] : null };
        using var w = Opened(d, out var p, () => height.Value);
        if (snaps)
        {
            d.SnapTo(1);
            Frames(w, 90);
        }

        float y = 650;
        void Move(float to) => w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(600, y = to)).Draw();
        w.TouchDown(1, new Point(600, y));
        for (int i = 1; i <= 4; i++)
        {
            Move(650 + i * 5);
        }

        float held = Shift(p.Popup);
        height.Value = 400;
        w.Draw();
        Frames(w, 3);
        Shift(p.Popup).Should().Be(held + 200);
        Move(y + 1);
        Shift(p.Popup).Should().BeApproximately(held + 201, 0.01f);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1);
        Frames(w, 90);
        d.Open.Should().BeTrue("the finger moved it 21 px, the rest is what it grew by");
    });

    [Theory]
    [InlineData(210, 29)]
    [InlineData(210, 60)]
    [InlineData(180, 12)]
    public void A_drawer_thrown_open_stops_at_the_windows_edge(float stiffness, float damping) => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = new(stiffness, damping), SnapPoints = [30, 300] };
        using var w = Opened(d, out var p);
        w.TouchDown(1, new Point(600, 780));
        for (int i = 1; i <= 5; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(8)).TouchMove(1, new Point(600, 780 - i * 35));
        }

        float last = Shift(p.Popup);
        w.TouchUp(1);
        for (int i = 0; i < 300; i++)
        {
            Frames(w, 1, 8);
            Shift(p.Popup).Should().BeGreaterThanOrEqualTo(0, "under it there is nothing");
            if (damping > 20)
            {
                Shift(p.Popup).Should().BeLessThanOrEqualTo(last, "it doesn't come back");
            }

            last = Shift(p.Popup);
        }

        (last, d.SnapPoint, Animator.Current.HasActive).Should().Be((0, 300, false));
    });

    [Theory]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(float.NegativeInfinity, 400)]
    [InlineData(-50, 400)]
    public void A_snap_height_that_is_none_still_comes_to_rest(float none, float at) => TestWindow.Run(() =>
    {
        var height = Signal(200f);
        var d = new Drawer { Spring = Usual, SnapPoints = [1], SnapHeight = _ => height.Value };
        using var w = Opened(d, out var p, static () => 400);
        Shift(p.Popup).Should().Be(200);
        height.Value = none;
        w.Draw();
        Frames(w, 120);
        (Shift(p.Popup), Animator.Current.HasActive).Should().Be((at, false));
        d.Hide();
        w.Draw();
        Frames(w, 90);
        (p.Popup.IsAlive, Animator.Current.HasActive).Should().Be((false, false));
    });

    [Fact]
    public void A_resistance_that_is_no_number_leaves_the_drawer_where_it_was() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual, Resistance = static o => o > 30 ? float.NaN : o };
        using var w = Opened(d, out var p);
        w.TouchDown(1, new Point(600, 700)).TouchMove(1, new Point(600, 710)).TouchMove(1, new Point(600, 720)).TouchMove(1, new Point(600, 740));
        Shift(p.Popup).Should().Be(20);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1);
        Frames(w, 90);
        (Shift(p.Popup), Animator.Current.HasActive).Should().Be((0, false));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_that_goes_as_its_drawer_moves_leaves_nothing_moving(bool spring) => TestWindow.Run(() =>
    {
        var there = Signal(true);
        var d = new Drawer { Spring = spring ? Usual : null };
        Node popup = default;
        using var w = new TestWindow(() => Div().SizeFull().Show(() => there.Value, () => Div().Child(d.Portal(() =>
            popup = d.Popup(Div().Fixed().Left(0).Bottom(0).W(1280).H(400))))));
        d.Show();
        w.Draw();
        Frames(w, 6);
        there.Value = false;
        w.Draw();
        popup.IsAlive.Should().BeFalse();
        Frames(w, 1);
        Animator.Current.HasActive.Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_the_app_closes_under_a_finger_goes_and_opens_whole_again(bool moves) => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        using var w = Opened(d, out var p);
        w.TouchDown(1, new Point(600, 560));
        for (int i = 1; i <= 10; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(600, 560 + i * 10));
        }

        Shift(p.Popup).Should().Be(100);
        d.Hide();
        Frames(w, 2);
        Shift(p.Popup).Should().BeInRange(101, 250, "it goes on from the finger");
        if (moves)
        {
            w.TouchMove(1, new Point(600, 580));
        }

        Frames(w, 90);
        p.Popup.IsAlive.Should().BeFalse();
        d.Show();
        Frames(w, 90);
        w.TouchMove(1, new Point(600, 500)).TouchUp(1);
        Frames(w, 90);
        (d.Open, Shift(p.Popup)).Should().Be((true, 0));
    });

    [Fact]
    public void Opened_again_on_its_way_out_it_turns_round_where_it_is() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        using var w = Opened(d, out var p);
        d.Hide();
        w.Draw();
        Frames(w, 6);
        float at = Shift(p.Popup);
        at.Should().BeInRange(100, 299);
        d.Show();
        Frames(w, 1);
        Shift(p.Popup).Should().BeInRange(at - 60, at + 60);
        Frames(w, 90);
        (Shift(p.Popup), p.Popup.IsAlive, Animator.Current.HasActive).Should().Be((0, true, false));
    });

    [Fact]
    public void With_less_motion_it_is_there_and_gone_at_once() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        var d = new Drawer { Spring = Usual };
        using var w = DrawerWindow(d, out var p);
        d.Show();
        w.Draw();
        Frames(w, 3);
        Shift(p.Popup).Should().Be(0);
        d.Hide();
        w.Draw();
        Frames(w, 3);
        p.Popup.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_swipe_area_pulls_it_from_under_the_edge() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        Node popup = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            d.SwipeArea(Div().Absolute().Left(0).Bottom(0).W(1280).H(30)),
            d.Portal(() => popup = d.Popup(Div().Fixed().Left(0).Bottom(0).W(1280).H(400)))));
        w.Draw().TouchDown(1, new Point(300, 790));
        for (int i = 1; i <= 25; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(300, 790 - i * 10)).Draw();
            if (i > 3)
            {
                (400 - Shift(popup)).Should().BeApproximately(i * 10, 16, $"it is under the finger at move {i}");
            }
        }

        float at = Shift(popup);
        w.TouchUp(1).Draw();
        Shift(popup).Should().BeApproximately(at, 40);
        Frames(w, 90);
        (d.Open, Shift(popup)).Should().Be((true, 0));
    });

    [Fact]
    public void A_second_finger_moves_nothing() => TestWindow.Run(() =>
    {
        var d = new Drawer { Spring = Usual };
        using var w = Opened(d, out var p);
        w.TouchDown(1, new Point(300, 600)).TouchMove(1, new Point(300, 640)).TouchMove(1, new Point(300, 680)).Draw();
        float at = Shift(p.Popup);
        w.TouchDown(2, new Point(500, 700)).Draw();
        Shift(p.Popup).Should().Be(at);
        w.Advance(TimeSpan.FromMilliseconds(200)).TouchUp(1).TouchMove(2, new Point(500, 705)).TouchUp(2);
        Frames(w, 90);
        Shift(p.Popup).Should().Be(0);
    });

    [Theory]
    [InlineData(SwipeDirection.Left, false)]
    [InlineData(SwipeDirection.Right, false)]
    [InlineData(SwipeDirection.Left, true)]
    [InlineData(SwipeDirection.Right, true)]
    public void One_at_the_side_moves_the_same_way_whichever_way_the_app_reads(SwipeDirection side, bool rightToLeft) => TestWindow.Run(() =>
    {
        float sign = side == SwipeDirection.Right ? 1 : -1, x = side == SwipeDirection.Right ? 1200 : 80;
        var width = Signal(300f);
        var d = new Drawer { Spring = Usual, SwipeDirection = side };
        Node popup = default;
        using var w = new TestWindow(() => Provide(ReadingDirection, rightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight, () => Div().SizeFull().Child(d.Portal(() =>
        {
            var box = Div().Fixed().Top(0).H(800).W(() => width.Value);
            return popup = d.Popup(side == SwipeDirection.Right ? box.Right(0) : box.Left(0));
        }))));
        d.Show();
        w.Draw();
        Frames(w, 6);
        float at = ShiftX(popup) * sign;
        at.Should().BeInRange(20, 280);
        Untrack(() => d.Position).Should().Be(at);
        width.Value = 320;
        Frames(w, 1);
        (ShiftX(popup) * sign).Should().BeInRange(at - 20, at + 20, "20 more are under the edge, and it went on");
        at = ShiftX(popup) * sign;
        w.TouchDown(1, new Point(x, 400)).TouchMove(1, new Point(x + sign * 12, 400));
        (ShiftX(popup) * sign).Should().BeApproximately(at + 12, 0.01f, "the finger caught it there");
        w.TouchUp(1);
        Frames(w, 90);
        ShiftX(popup).Should().Be(0);

        w.TouchDown(1, new Point(x, 400));
        for (int i = 1; i <= 5; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(8)).TouchMove(1, new Point(x + sign * i * 15, 400));
        }

        (ShiftX(popup) * sign).Should().Be(75);
        w.TouchUp(1);
        Frames(w, 1);
        (ShiftX(popup) * sign).Should().BeInRange(80, 300, "it goes on as fast as it was let go");
        Frames(w, 90);
        (d.Open, popup.IsAlive).Should().Be((false, false));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_in_it_that_always_stretches_leaves_it_the_finger(bool always) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var d = new Drawer { Spring = Usual };
        Node view = default;
        using var w = Opened(d, out var p, inside: () => view = Div().H(300).OverflowYScroll().FlexCol().AlwaysStretches(always).Child(Div().H(100).FlexNone()));
        w.TouchDown(1, new Point(300, 550));
        for (int i = 1; i <= 8; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(300, 550 + i * 15)).Draw();
        }

        Shift(p.Popup).Should().BeGreaterThan(50);
        view.ScrollState().Past.Should().Be(default(Point));
        w.TouchUp(1);
    });

    [Fact]
    public void Following_a_finger_and_going_on_allocate_nothing() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var d = new Drawer { Spring = Usual, SnapPoints = [1, 2], SnapHeight = static p => p * 140 };
        using var w = Opened(d, out var p);
        Shift(p.Popup).Should().Be(160);
        w.TouchDown(1, new Point(300, 700)).TouchMove(1, new Point(300, 710)).TouchMove(1, new Point(300, 720)).Draw();
        w.CheckAllocations(i => w.Advance(TimeSpan.FromMilliseconds(8)).TouchMove(1, new Point(300, 720 + i % 40)));
        w.TouchUp(1);
        Frames(w, 90);
        w.CheckAllocations(i =>
        {
            d.SnapTo(1 + i % 2);
            for (int frame = 0; frame < 4; frame++)
            {
                w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
            }
        });
        Animator.Current.HasActive.Should().BeTrue();
    });
}
