using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A scroll view's state read as a signal, keys that scroll, and views that draw scrollbars of their own.</summary>
public class ScrollStateTests
{
    static Node List(out Node[] rows, int count = 20)
    {
        var made = new Node[count];
        var list = Div().W(200).H(100).OverflowYScroll();
        for (int i = 0; i < count; i++)
        {
            list.Child(made[i] = Div().H(40).FlexNone().Focusable());
        }

        rows = made;
        return list;
    }

    [Fact]
    public void A_views_state_is_read_as_a_signal_and_says_who_moved_it() => TestWindow.Run(() =>
    {
        Node list = default;
        var heard = new List<ScrollState>();
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _)));
        list.Bind(() => list.ScrollState(), (_, s) => heard.Add(s));
        w.Draw();
        heard[^1].Should().Be(new ScrollState(default, new Size(200, 800), new Size(200, 100), false));
        heard[^1].Range.Should().Be(new Size(0, 700));

        w.Wheel(list, 60);
        heard[^1].Offset.Should().Be(new Point(0, 60));
        heard[^1].ByUser.Should().BeTrue();

        list.ScrollOffset = new Point(0, 100);
        w.Draw();
        heard[^1].Offset.Should().Be(new Point(0, 100));
        heard[^1].ByUser.Should().BeFalse();

        int before = heard.Count;
        list.H(760);
        w.Draw();
        (heard.Count > before).Should().BeTrue();
        heard[^1].Should().Be(new ScrollState(new Point(0, 40), new Size(200, 800), new Size(200, 760), false));
    });

    [Fact]
    public void An_offset_set_with_a_size_is_told_with_that_size() => TestWindow.Run(() =>
    {
        Node list = default;
        var heard = new List<ScrollState>();
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _)));
        list.Bind(() => list.ScrollState(), (_, s) => heard.Add(s));
        w.Draw();
        heard.Clear();
        list.H(300).ScrollOffset = new Point(0, 700);
        heard.Should().BeEmpty("the view is yet to have the height it was given");
        w.Draw();
        heard.Should().Equal(new ScrollState(new Point(0, 500), new Size(200, 800), new Size(200, 300), false));
    });

    [Fact]
    public void Keys_no_node_takes_scroll_the_view_holding_focus() => TestWindow.Run(() =>
    {
        Node list = default;
        Node[] rows = [];
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out rows)));
        w.Draw();
        rows[0].Focus();
        w.Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(40);
        w.Key(Key.PageDown).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(40 + 87.5f);
        w.Key(Key.Space, Modifiers.Shift).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(40);
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(700));
        list.ScrollOffset.Y.Should().Be(700);
        w.Key(Key.Home).Advance(TimeSpan.FromMilliseconds(700));
        list.ScrollOffset.Y.Should().Be(0);
        w.Key(Key.Down, Modifiers.Control).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void A_view_at_its_end_lets_the_view_around_it_scroll_and_a_text_field_keeps_its_keys() => TestWindow.Run(() =>
    {
        Node outer = default, inner = default, field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(outer = Div().W(200).H(100).OverflowYScroll().Children(
            inner = Div().H(80).FlexNone().OverflowYScroll().Children(field = TextField(""), Div().H(100).FlexNone()),
            Div().H(300).FlexNone())));
        w.Draw();
        w.Click(field);
        field.IsFocused.Should().BeTrue();
        w.Key(Key.Space).Type(" ").Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));
        field.Text.Should().Be(" ");
        inner.ScrollOffset.Should().Be(default(Point));
        outer.ScrollOffset.Should().Be(default(Point));

        inner.Focusable().Focus();
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(300));
        (inner.ScrollOffset.Y > 0).Should().BeTrue();
        outer.ScrollOffset.Y.Should().Be(0);
        w.Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));
        outer.ScrollOffset.Y.Should().Be(40);
    });

    [Fact]
    public void A_view_with_scrollbars_of_its_own_gets_none_of_the_windows() => TestWindow.Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _).Scrollbars(false)));
        w.Draw();
        int quads = w.Window.Scene.QuadCount;
        w.Wheel(list, 60);
        list.ScrollOffset.Y.Should().Be(60);
        w.Window.Scene.QuadCount.Should().Be(quads);
        list.Scrollbars(true);
        w.Wheel(list, 20);
        (w.Window.Scene.QuadCount > quads).Should().BeTrue();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_view_scrolled_now_and_then_allocates_nothing_for_its_bars_once_warm() => TestWindow.Run(() =>
        {
            Node list = default;
            var shown = Signal(true);
            using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _).Hidden(() => !shown.Value)));
            w.Draw();
            Action<int> step = i =>
            {
                shown.Value = true;
                w.Draw();
                list.ScrollOffset = new Point(0, (i & 1) == 0 ? 40 : 0);
                w.Advance(TimeSpan.FromMilliseconds(100));
                shown.Value = false;
                w.Draw();
            };
            for (int i = 0; i < 20; i++)
            {
                step(i);
            }

            long bytes = Allocation.Measure(step, 20, 20);
            (bytes == 0).Should().BeTrue($"{bytes} bytes over 20 scrolls");
        });
    }

    [Fact]
    public void A_rule_that_undoes_its_own_condition_is_left_with_nothing_more_to_draw() => TestWindow.Run(() =>
    {
        Node panel = default;
        int runs = 0;
        var undoes = Signal(false);
        using var w = new TestWindow(() =>
        {
            panel = Div().Flex();
            panel.Child(Div().H(20).Bind(() => { runs++; return !undoes.Value ? 50 : panel.BoundsIn(panel).Width >= 200 ? 100f : 300f; }, static (n, v) => n.W(v)));
            return Div().Flex().ItemsStart().Child(panel);
        });
        runs = 0;
        undoes.Value = true;
        w.Window.Draw();
        w.Window.LayoutProblem.Should().NotBeNull();
        w.Window.IsDirty.Should().BeFalse("a window that stayed dirty would draw for ever");
        runs.Should().BeLessThan(7, "a frame lays out again for its rules five times at most");
        runs = 0;
        w.Window.Draw().Should().BeFalse();
        runs.Should().Be(0);
    });

    [Fact]
    public void A_view_is_told_a_place_to_scroll_to_and_eases_there() => TestWindow.Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _)));
        w.Draw();
        list.ScrollTo(new Point(0, 9000));
        w.Draw();
        list.ScrollOffset.Y.Should().Be(700, "no further than the content");
        list.ScrollTo(default, animate: true);
        w.Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(100)).Draw();
        list.ScrollOffset.Y.Should().BeInRange(1, 699);
        w.Advance(TimeSpan.FromSeconds(1)).Draw();
        list.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void The_last_place_a_view_is_told_to_scroll_to_is_where_it_ends_up() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _)));
        w.Draw();
        list.ScrollTo(new Point(0, 600), animate: true);
        w.Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(100)).Draw();
        list.ScrollOffset.Y.Should().BeInRange(1, 599);
        list.ScrollTo(new Point(0, 30));
        w.Draw().Advance(TimeSpan.FromSeconds(1)).Draw();
        list.ScrollOffset.Y.Should().Be(30, "it gave up the first place");

        list.ScrollTo(new Point(0, 600), animate: true);
        list.ScrollTo(new Point(0, 40));
        w.Draw().Advance(TimeSpan.FromSeconds(1)).Draw();
        list.ScrollOffset.Y.Should().Be(40, "it hadn't begun");

        var at = list.WindowBounds().Box;
        var from = new Point(at.X + 10, at.Bottom - 10);
        w.TouchDown(1, from);
        for (int i = 1; i <= 6; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(8)).TouchMove(1, new Point(from.X, from.Y - i * 12));
        }

        w.TouchUp(1).Advance(TimeSpan.FromMilliseconds(16)).Draw();
        list.ScrollTo(default);
        w.Draw().Advance(TimeSpan.FromSeconds(1)).Draw();
        list.ScrollOffset.Y.Should().Be(0, "it coasts no more");
    });

    public enum Asks { Row, RowEased, Place, PlaceEased }

    public static TheoryData<Asks, Asks> InOneGo()
    {
        var all = new TheoryData<Asks, Asks>();
        foreach (var first in Enum.GetValues<Asks>())
        {
            foreach (var then in Enum.GetValues<Asks>())
            {
                all.Add(first, then);
            }
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(InOneGo))]
    public void The_later_of_two_places_asked_for_in_one_go_wins(Asks first, Asks then) => TestWindow.Run(() =>
    {
        Node outer = default, view = default;
        var rows = new Node[2];
        using var w = new TestWindow(() => outer = Div().Size(400).OverflowYScroll().FlexCol().Children(
            Div().H(600).FlexNone(),
            view = Div().H(300).FlexNone().OverflowYScroll().FlexCol().Children(
                Div().H(1000).FlexNone(), rows[0] = Div().H(40).FlexNone(), Div().H(1000).FlexNone(), rows[1] = Div().H(40).FlexNone(), Div().H(1000).FlexNone()),
            Div().H(600).FlexNone()), new Size(400, 400));
        w.Draw();
        void Ask(Asks what, int n)
        {
            if (what is Asks.Row or Asks.RowEased)
            {
                rows[n].ScrollIntoView(ScrollAlign.Start, animate: what == Asks.RowEased);
            }
            else
            {
                view.ScrollTo(new Point(0, 100 + n * 100), animate: what == Asks.PlaceEased);
            }
        }

        Ask(first, 0);
        Ask(then, 1);
        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromSeconds(1)).Advance(TimeSpan.FromSeconds(1)).Draw();
        view.ScrollOffset.Y.Should().BeApproximately(then is Asks.Row or Asks.RowEased ? 2040 : 200, 1);
        if (first is Asks.Row or Asks.RowEased || then is Asks.Row or Asks.RowEased)
        {
            outer.ScrollOffset.Y.Should().BeGreaterThan(0, "the view a row is in was to show it, wherever that one ends up");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_place_and_an_item_of_a_long_list_asked_for_in_one_go(bool place) => TestWindow.Run(() =>
    {
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = VirtualList(Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 1000)]), 20, static _ => Div().H(20)).W(400).H(400)), new Size(400, 400));
        w.Draw();
        if (place)
        {
            list.ScrollToIndex(500, ScrollAlign.Start);
            list.Node.ScrollTo(new Point(0, 100));
        }
        else
        {
            list.Node.ScrollTo(new Point(0, 100), animate: true);
            list.ScrollToIndex(500, ScrollAlign.Start);
        }

        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromSeconds(1)).Draw();
        list.Node.ScrollOffset.Y.Should().BeApproximately(place ? 100 : 10_000, 1);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_view_the_app_scrolls_under_a_finger_goes_on_from_there(int how) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        Node view = default, row = default;
        using var w = new TestWindow(() => view = Div().SizeFull().OverflowYScroll().FlexCol().Children(Div().H(2500).FlexNone(), row = Div().H(40).FlexNone(), Div().H(2500).FlexNone()), new Size(400, 700));
        w.Draw();
        w.TouchDown(1, new Point(200, 600));
        for (int i = 1; i <= 10; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(200, 600 - i * 10)).Draw();
        }

        switch (how)
        {
            case 0: row.ScrollIntoView(); break;
            case 1: view.ScrollTo(new Point(0, 2000)); break;
            default: view.ScrollTo(new Point(0, 2000), animate: true); break;
        }

        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(200)).Draw();
        float at = view.ScrollOffset.Y;
        at.Should().BeGreaterThan(200);
        w.TouchMove(1, new Point(200, 490)).Draw();
        view.ScrollOffset.Y.Should().BeApproximately(at + 10, 1, "the finger moves it on by what it moved itself");
        w.TouchMove(1, new Point(200, 520)).Draw();
        view.ScrollOffset.Y.Should().BeApproximately(at - 20, 1);
    });

    [Fact]
    public void A_view_that_is_hidden_as_it_eases_still_tells_where_it_is() => TestWindow.Run(() =>
    {
        Node list = default;
        var hidden = Signal(false);
        var told = new List<float>();
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().SizeFull().Hidden(hidden).Child(list = List(out _))));
        list.Bind(() => list.ScrollState().Offset.Y, (_, y) => told.Add(y));
        w.Draw();
        list.ScrollTo(new Point(0, 600), animate: true);
        w.Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(50)).Draw();
        hidden.Value = true;
        w.Draw().Advance(TimeSpan.FromMilliseconds(50)).Draw().Advance(TimeSpan.FromSeconds(1)).Draw();
        told[^1].Should().Be(600);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_scrolls_as_far_as_content_that_was_just_added(bool animate) => TestWindow.Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = List(out _)));
        w.Draw();
        list.ScrollTo(new Point(0, 9000));
        w.Draw();
        list.ScrollOffset.Y.Should().Be(700);
        list.Child(Div().H(500).FlexNone());
        list.ScrollTo(new Point(0, 9000), animate);
        w.Draw().Advance(TimeSpan.FromSeconds(1)).Advance(TimeSpan.FromSeconds(1)).Draw();
        list.ScrollOffset.Y.Should().Be(1200);
    });
}
