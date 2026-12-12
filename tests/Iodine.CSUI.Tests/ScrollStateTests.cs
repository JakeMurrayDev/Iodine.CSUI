using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A scroll view's state read as a signal, keys that scroll, and views that draw scrollbars of their own.</summary>
public class ScrollStateTests
{
    // A 200 × 100 view over 20 focusable rows of 40 px (800 px).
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

        // Layout shrinks the content under the offset: clamped, and not the user's doing.
        int before = heard.Count;
        list.H(760);   // the view grows to 760: 40 px left to scroll
        w.Draw();
        (heard.Count > before).Should().BeTrue();
        heard[^1].Should().Be(new ScrollState(new Point(0, 40), new Size(200, 800), new Size(200, 760), false));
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
        w.Key(Key.End).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(700);
        w.Key(Key.Home).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(0);
        w.Key(Key.Down, Modifiers.Control).Advance(TimeSpan.FromMilliseconds(300));
        list.ScrollOffset.Y.Should().Be(0);   // a key with a modifier is someone else's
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
        w.Key(Key.Down).Advance(TimeSpan.FromMilliseconds(300));   // inner at its end: the outer view moves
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
        w.Window.Scene.QuadCount.Should().Be(quads);   // nothing drawn over it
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
            // Each time it shows it is scrolled, as a list that opens on its chosen row is, and its bars show; hidden,
            // its bars are dropped. Their record is reused.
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
}
