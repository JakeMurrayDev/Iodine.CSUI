using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless splitter: what a drag, the keys, a double click and a screen reader do to the pane it sizes, both ways and
/// in both reading directions, and how the panes keep their least sizes as the window shrinks.
/// </summary>
[Collection(AllocationBudgets.Name)]
public class HeadlessSplitterTests
{
    /// <summary>Two panes with a divider 2 pixels wide between them, filling a window.</summary>
    sealed class Rig : IDisposable
    {
        public readonly Signal<float> Size = Signal(200f);
        public Splitter Splitter = null!;
        public Node Pane, Rest, Handle;
        public int PressedRest;
        public readonly TestWindow W;
        readonly bool _down;

        public Rig(Func<Signal<float>, Splitter>? make = null, Size? window = null, bool mirrored = false)
        {
            W = new TestWindow(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
            {
                Splitter = make?.Invoke(Size) ?? new Splitter(Size) { Min = 100, Max = 400, MinRest = 150 };
                bool down = Splitter.Orientation == Orientation.Vertical;
                Pane = Splitter.Pane(Div().OnMouseDown(static _ => { }));
                Handle = Splitter.Handle(Div().Label("Folders"));
                _ = down ? Handle.H(2) : Handle.W(2);
                Rest = Splitter.Rest(Div().OnMouseDown(_ => PressedRest++));
                return Splitter.Root(Div().SizeFull()).Children(Splitter.SizesSecond ? [Rest, Handle, Pane] : [Pane, Handle, Rest]);
            }), window ?? new Size(600, 500));
            _down = Splitter.Orientation == Orientation.Vertical;
            W.Draw();
        }

        public float Shown => _down ? Pane.Layout.Height : Pane.Layout.Width;

        public float ShownRest => _down ? Rest.Layout.Height : Rest.Layout.Width;

        public Point Grip => Handle.MiddleInWindow;

        public AccessNode Access => W.Get(Role.Separator, "Folders");

        public void Drag(float by)
        {
            var from = Grip;
            W.Drag(from, from + (_down ? new Point(3, by) : new Point(by, 3)));
            W.Draw();
        }

        public void Key(Key key, Modifiers modifiers = Modifiers.None)
        {
            Handle.Focus();
            W.Key(key, modifiers).Draw();
        }

        public void Dispose() => W.Dispose();
    }

    [Theory]
    [InlineData(false, false, false, 1)]
    [InlineData(false, true, false, -1)]
    [InlineData(false, false, true, -1)]
    [InlineData(false, true, true, 1)]
    [InlineData(true, false, false, 1)]
    [InlineData(true, true, false, -1)]
    [InlineData(true, false, true, 1)]
    [InlineData(true, true, true, -1)]
    public void The_divider_goes_where_a_drag_or_an_arrow_takes_it(bool down, bool second, bool mirrored, int onward) => TestWindow.Run(() =>
    {
        using var r = new Rig(size => new Splitter(size)
        {
            Min = 100, Max = 400, MinRest = 50, Step = 25, SizesSecond = second, Orientation = down ? Orientation.Vertical : Orientation.Horizontal,
        }, mirrored: mirrored);
        float Place() => down ? r.Grip.Y : r.Grip.X;
        r.Shown.Should().Be(200);

        float at = Place();
        r.Drag(40);
        Place().Should().Be(at + 40);
        r.Size.Value.Should().Be(200 + (40 * onward));
        r.Shown.Should().Be(r.Size.Value);

        r.Key(down ? Key.Down : Key.Right);
        Place().Should().Be(at + 65);
        r.Key(down ? Key.Up : Key.Left);
        r.Key(down ? Key.Up : Key.Left);
        Place().Should().Be(at + 15);
        r.Key(down ? Key.Right : Key.Down);
        r.Key(down ? Key.Left : Key.Up);
        Place().Should().Be(at + 15, "an arrow across the divider's way is not for it");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Home_and_End_give_the_pane_its_least_and_most(bool second) => TestWindow.Run(() =>
    {
        using var r = new Rig(size => new Splitter(size) { Min = 100, Max = 400, SizesSecond = second });
        r.Key(Key.End);
        r.Size.Value.Should().Be(400);
        r.Key(Key.Home);
        r.Size.Value.Should().Be(100);
        r.Drag(second ? 900 : -900);
        r.Size.Value.Should().Be(100);
        r.Drag(second ? -500 : 500);
        r.Size.Value.Should().Be(400);
    });

    [Fact]
    public void A_key_with_a_modifier_is_left_to_the_app() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        foreach (var modifier in new[] { Modifiers.Alt, Modifiers.Control, Modifiers.Shift, Modifiers.Super })
        {
            r.Key(Key.Right, modifier);
            r.Key(Key.Home, modifier);
        }

        r.Size.Value.Should().Be(200);
    });

    [Fact]
    public void A_double_click_goes_back_to_the_usual_size() => TestWindow.Run(() =>
    {
        using (var r = new Rig())
        {
            r.Drag(90);
            r.Size.Value.Should().Be(290);
            r.W.Click(r.Grip);
            r.Size.Value.Should().Be(290);
            r.W.DoubleClick(r.Grip).Draw();
            r.Size.Value.Should().Be(200, "it is the size the splitter was made with");
        }

        using var told = new Rig(static size => new Splitter(size) { Min = 100, Max = 400, Usual = 260 });
        told.W.DoubleClick(told.Grip).Draw();
        told.Size.Value.Should().Be(260);
        told.Shown.Should().Be(260);
    });

    [Fact]
    public void The_divider_is_easier_to_take_than_it_is_wide() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Handle.Layout.Width.Should().Be(2);
        foreach (float off in new[] { -3.5f, 3.5f })
        {
            r.Size.Value = 200;
            r.W.Draw();
            var from = r.Grip + new Point(off, 0);
            r.W.Hover(from);
            r.W.Host.Cursor.Should().Be(CursorStyle.ResizeEW);
            r.W.Drag(from, from + new Point(30, 0));
            r.Size.Value.Should().Be(230);
        }

        r.PressedRest.Should().Be(0);
        r.W.Click(r.Grip + new Point(6, 0));
        r.PressedRest.Should().Be(1, "past the room around the divider is the pane");
    });

    [Fact]
    public void A_shrinking_window_takes_from_the_rest_then_from_the_pane_down_to_their_least() => TestWindow.Run(() =>
    {
        using var r = new Rig(static size => new Splitter(size) { Min = 100, Max = 400, MinRest = 150 });
        r.W.Resize(new Size(400, 300)).Draw();
        (r.Shown, r.ShownRest).Should().Be((200, 198));
        r.W.Resize(new Size(300, 300)).Draw();
        (r.Shown, r.ShownRest).Should().Be((148, 150));
        r.W.Resize(new Size(200, 300)).Draw();
        (r.Shown, r.ShownRest).Should().Be((100, 150));
        r.Size.Value.Should().Be(200, "the person chose it, and there is room for it again later");
        r.W.Resize(new Size(600, 300)).Draw();
        r.Shown.Should().Be(200);
    });

    [Fact]
    public void A_pane_that_gave_way_is_dragged_from_the_size_it_shows() => TestWindow.Run(() =>
    {
        using var r = new Rig(window: new Size(300, 300));
        r.Shown.Should().Be(148);
        r.Drag(-20);
        r.Size.Value.Should().Be(128);
        r.Drag(100);
        r.Size.Value.Should().Be(148, "the rest keeps its least size");
        r.Key(Key.End);
        r.Size.Value.Should().Be(148);
        r.Size.Value = 300;
        r.W.Draw();
        r.Key(Key.Left);
        r.Size.Value.Should().Be(138);
    });

    [Fact]
    public void Two_keys_before_a_frame_take_two_steps() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Handle.Focus();
        r.Size.Value = 210;
        r.W.Key(Key.Right).Key(Key.Right);
        r.Size.Value.Should().Be(230);
    });

    [Fact]
    public void A_size_kept_from_before_is_shown_within_the_limits() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Size.Value = 5000;
        r.W.Draw();
        r.Shown.Should().Be(400);
        r.Splitter.Value.Should().Be(400);
        r.Size.Value = float.NaN;
        r.W.Draw();
        r.Shown.Should().Be(100);
    });

    [Fact]
    public void With_no_most_the_pane_grows_until_the_rest_has_its_least() => TestWindow.Run(() =>
    {
        using var r = new Rig(static size => new Splitter(size) { MinRest = 150 });
        r.Key(Key.End);
        r.Size.Value.Should().Be(600 - 2 - 150);
        r.Access.Range.Should().Be(new AccessRange(448, 0, 448));
        r.Key(Key.Home);
        r.Size.Value.Should().Be(0);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_divider_says_how_far_it_goes_whichever_part_is_made_first(bool handleFirst) => TestWindow.Run(() =>
    {
        Node pane = default;
        using var w = new TestWindow(() =>
        {
            var splitter = new Splitter(Signal(200f)) { Min = 100, MinRest = 150 };
            Node handle = handleFirst ? splitter.Handle(Div().W(2).Label("Folders")) : default;
            pane = splitter.Pane(Div().Label("The folders").Role(Role.Group));
            var rest = splitter.Rest(Div());
            handle = handleFirst ? handle : splitter.Handle(Div().W(2).Label("Folders"));
            return splitter.Root(Div().SizeFull()).Children(pane, handle, rest);
        }, new Size(600, 300));
        w.Draw();
        w.Get(Role.Separator, "Folders").Range.Should().Be(new AccessRange(200, 100, 448));
        w.Resize(new Size(500, 300)).Draw();
        w.Get(Role.Separator, "Folders").Range.Should().Be(new AccessRange(200, 100, 348));
        w.Get(Role.Separator, "Folders").Controls!.Name.Should().Be("The folders");
    });

    [Fact]
    public void Assistive_technology_hears_a_splitter_with_the_panes_size_and_moves_it() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Access.Range.Should().Be(new AccessRange(200, 100, 400));
        (r.Access.States & AccessStates.Vertical).Should().Be(AccessStates.Vertical, "a divider between panes side by side runs down");
        r.Access.Controls!.Node.Should().Be(r.Pane);
        r.W.Do(r.Access, AccessAction.Increment).Draw();
        r.Access.Range!.Value.Value.Should().Be(210);
        r.W.Do(r.Access, AccessAction.Decrement).Do(r.Access, AccessAction.Decrement).Draw();
        r.Size.Value.Should().Be(190);
        r.W.Do(r.Access, AccessAction.SetValue, "325.5").Draw();
        r.Size.Value.Should().Be(325.5f);
        r.W.Do(r.Access, AccessAction.SetValue, "wide").Draw();
        r.Size.Value.Should().Be(325.5f);

        r.W.Resize(new Size(300, 300)).Draw();
        r.Access.Range.Should().Be(new AccessRange(148, 100, 148), "it is what the person sees");
    });

    [Fact]
    public void A_change_can_be_refused_and_its_end_is_told() => TestWindow.Run(() =>
    {
        List<(float Size, ChangeReason Reason)> ends = [];
        using var r = new Rig(size => new Splitter(size)
        {
            Min = 100, Max = 400,
            OnChange = static (float value, ref ChangeDetails details) =>
            {
                if (value > 300)
                {
                    details.Cancel();
                }
            },
            OnCommit = (value, in details) => ends.Add((value, details.Reason)),
        });
        r.Drag(50);
        r.Size.Value.Should().Be(250);
        ends.Should().Equal((250, ChangeReason.Drag));
        r.Key(Key.Right);
        ends[^1].Should().Be((260, ChangeReason.Keyboard));
        r.Key(Key.End);
        r.Size.Value.Should().Be(260);
        ends.Should().HaveCount(2);
    });

    [Fact]
    public void A_disabled_divider_stays_where_it_is() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        using var r = new Rig(size => new Splitter(size) { Min = 100, Max = 400, Disabled = () => off.Value });
        r.Drag(50);
        r.Key(Key.Right);
        r.W.DoubleClick(r.Grip);
        r.Size.Value.Should().Be(200);
        r.W.Hover(r.Grip);
        r.W.Host.Cursor.Should().Be(CursorStyle.Arrow);
        off.Value = false;
        r.Drag(50);
        r.Size.Value.Should().Be(250);
    });

    [Fact]
    public void The_divider_shows_that_it_is_dragged() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Splitter.Dragging.Should().BeFalse();
        r.W.Press(r.Grip).Hover(r.Grip + new Point(20, 0)).Hover(r.Grip + new Point(900, 0));
        r.Splitter.Dragging.Should().BeTrue();
        (r.Handle.States & NodeStates.Dragging).Should().Be(NodeStates.Dragging);
        r.W.Release();
        r.Splitter.Dragging.Should().BeFalse();
    });

    [Fact]
    public void Dragging_and_stepping_allocate_nothing() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        float y = r.Grip.Y;
        r.W.Press(r.Grip).Hover(new Point(220, y));
        r.W.CheckAllocations(i => r.W.Hover(new Point(200 + (i % 40), y)));
        r.W.Release();
        r.Handle.Focus();
        r.W.CheckAllocations(i => r.W.Key(i % 2 == 0 ? Key.Right : Key.Left));
    });
}
