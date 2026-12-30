using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless controls under several fingers: one has a slider, a scrollbar, a stepper or a swipe at a time, and another
/// that lands or lifts leaves it alone; and what opens or takes focus as a mouse button goes down waits for a finger to lift.
/// </summary>
public class HeadlessTouchTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static Point By(Node n, float x, float y)
    {
        var box = n.WindowBounds().Box;
        return new(box.X + box.Width / 2 + x, box.Y + box.Height / 2 + y);
    }

    static ListCollection<string, string> Fruit() => new(static () => ["Apple", "Banana", "Cherry"], static s => s, static s => s);

    [Fact]
    public void One_finger_has_a_slider_until_it_lifts() => TestWindow.Run(() =>
    {
        Slider slider = null!;
        var commits = new List<string>();
        Node control = default, low = default, high = default;
        using var w = new TestWindow(() =>
        {
            slider = new Slider(20, 80) { OnCommit = (ReadOnlySpan<double> v, in ChangeDetails _) => commits.Add($"{v[0]:0} {v[1]:0}") };
            return Div().SizeFull().P(50).Child(control = slider.Control(Div().W(200).H(20)).Child(slider.Track(Div().Relative().WFull().H(4))
                .Children(low = slider.Thumb(Div().Size(12)), high = slider.Thumb(Div().Size(12)))));
        });

        w.TouchDown(1, low).TouchDown(2, high).TouchMove(2, By(high, 10, 0)).TouchMove(2, By(high, 20, 0));
        (slider[0], slider[1]).Should().Be((20, 80), "the first finger has it, moving or not");
        w.TouchMove(1, By(low, 20, 0));
        slider[0].Should().BeApproximately(30, 1);
        w.TouchUp(2);
        slider.Dragging.Should().BeTrue();
        commits.Should().BeEmpty();
        w.TouchUp(1);
        slider.Dragging.Should().BeFalse();
        commits.Should().ContainSingle();
        w.TouchDown(2, high).TouchMove(2, By(high, -20, 0)).TouchUp(2);
        slider[1].Should().BeApproximately(70, 1);
        control.IsAlive.Should().BeTrue();
    });

    [Fact]
    public void Another_finger_landing_or_lifting_leaves_a_drawers_swipe_alone() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        Node trigger = default, popup = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            d.Trigger(trigger = Div().W(80).H(30)),
            d.Portal(() => Div().Child(popup = d.Popup(Div().Fixed().Left(0).Top(500).W(1280).H(300).Child(d.Title(Text("Filters"))))))));
        w.Click(trigger).Advance(Ms(50));
        var from = new Point(600, 520);
        w.TouchDown(1, from);
        for (int i = 1; i <= 5; i++)
        {
            w.Advance(Ms(50)).TouchMove(1, from + new Point(0, 10 * i));
        }

        d.Swiping.Should().BeTrue();
        w.TouchDown(2, new Point(200, 600)).TouchMove(2, new Point(200, 700)).TouchUp(2);
        d.Swiping.Should().BeTrue();
        d.Open.Should().BeTrue();
        for (int i = 6; i <= 20; i++)
        {
            w.Advance(Ms(50)).TouchMove(1, from + new Point(0, 10 * i));
        }

        w.TouchUp(1);
        d.Open.Should().BeFalse("it went two thirds of the way");
        popup.IsAlive.Should().BeTrue();
    });

    [Fact]
    public void A_swipe_goes_by_when_its_moves_happened_and_not_when_they_came() => TestWindow.Run(() =>
    {
        var d = new Drawer();
        Node trigger = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            d.Trigger(trigger = Div().W(80).H(30)),
            d.Portal(() => Div().Child(d.Popup(Div().Fixed().Left(0).Top(500).W(1280).H(300).Child(d.Title(Text("Filters"))))))));
        w.Click(trigger).Advance(Ms(50));
        var at = new Point(600, 520);
        w.TouchDown(1, at);
        long start = w.Dispatcher.Now;
        for (int i = 1; i <= 16; i++)
        {
            if (i % 2 == 1)
            {
                w.Advance(Ms(16));
            }

            using var _ = InputTime.At(start + i * Dispatcher.Ticks(Ms(8)));
            w.Window.Dispatch(new MouseMoveEvent(at += new Point(0, 2.5f), Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        }

        using (InputTime.At(start + 16 * Dispatcher.Ticks(Ms(8))))
        {
            w.TouchUp(1);
        }

        d.Open.Should().BeTrue("0.3 px a millisecond is no flick, though two moves came at once");
    });

    [Fact]
    public void Another_finger_leaves_a_toasts_swipe_alone_and_a_touch_taken_back_closes_none() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = new TestWindow(() => Div().SizeFull().Child(
            toasts.Viewport(Div().Fixed().Left(964).Top(500).W(300).FlexCol().Gap(8), t =>
                toasts.Root(t, Div().W(300).H(60).Child(toasts.Title(t))))));
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var toast = toasts.List[0];
        Point at = new(1000, 540);

        w.TouchDown(1, at).TouchMove(1, at).TouchMove(1, at + new Point(30, 0));
        toast.Swiping.Should().BeTrue();
        float moved = toast.SwipeMovement.X;
        w.TouchDown(2, new Point(1100, 540)).TouchMove(2, new Point(900, 540));
        toast.SwipeMovement.X.Should().Be(moved);
        w.TouchUp(2);
        toast.Swiping.Should().BeTrue();
        w.TouchMove(1, at + new Point(60, 0)).TouchUp(1, canceled: true);
        toast.Swiping.Should().BeFalse();
        toast.SwipeMovement.Should().Be(default(Point));
        w.TouchDown(1, at).TouchMove(1, at).TouchMove(1, at + new Point(60, 0)).TouchUp(1).Advance(Ms(1000));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void A_finger_that_slides_off_a_held_stepper_stops_it_until_it_is_back() => TestWindow.Run(() =>
    {
        NumberField field = null!;
        Node up = default, down = default;
        using var w = new TestWindow(() =>
        {
            field = new NumberField(5);
            return Div().SizeFull().P(100).FlexRow().Gap(100).Children(up = field.Increment(Div().Size(40)), down = field.Decrement(Div().Size(40)));
        });

        w.TouchDown(1, up).Advance(Ms(1000));
        double? held = field.Value;
        held.Should().BeGreaterThan(6);
        w.TouchDown(2, down).Advance(Ms(1000));
        field.Value.Should().BeGreaterThan(held.Value, "the first finger still has it");
        w.TouchUp(2);
        held = field.Value;
        w.TouchMove(1, By(up, 0, 60)).Advance(Ms(1000));
        field.Value.Should().Be(held);
        w.TouchMove(1, By(up, 0, 5)).Advance(Ms(1000));
        field.Value.Should().BeGreaterThan(held.Value);
        w.TouchUp(1);
        held = field.Value;
        w.Advance(Ms(1000));
        field.Value.Should().Be(held);

        w.TouchDown(1, up).TouchMove(1, By(up, 0, 60)).Advance(Ms(1000)).TouchUp(1);
        field.Value.Should().Be(held, "it slid off before it had stepped");
    });

    [Theory]
    [InlineData(PlatformKind.IOS)]
    [InlineData(PlatformKind.Windows)]
    public void A_finger_takes_a_scroll_areas_bar_only_on_a_desktop(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        var area = new ScrollArea();
        Node bar = default, view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(area.Root(Div().Relative().W(200).H(100)).Children(
            view = area.Viewport(Div().SizeFull().OverflowYScroll().Child(area.Content(Div().H(1000)))),
            bar = area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10)).Child(area.Thumb(Div().W(10))))));
        w.Draw().TouchDown(1, By(bar, 0, 0));
        bool takes = platform == PlatformKind.Windows;
        (view.ScrollOffset.Y > 0).Should().Be(takes);
        w.TouchMove(1, By(bar, 0, 20));
        float at = view.ScrollOffset.Y;
        (at > 0).Should().Be(takes);
        w.TouchDown(2, By(bar, 0, -40)).TouchUp(2);
        view.ScrollOffset.Y.Should().Be(at);
        w.TouchUp(1);
        w.Press(By(bar, 0, 40)).Release();
        view.ScrollOffset.Y.Should().BeGreaterThan(at, "a mouse pages wherever it is");
    });

    [Fact]
    public void A_combo_box_opens_from_its_field_and_its_group_as_a_finger_lifts() => TestWindow.Run(() =>
    {
        var box = new Combobox<string>(Fruit());
        Node page = default, group = default, input = default;
        using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().OverflowYScroll().DragScroll().Children(
            group = box.InputGroup(Div().W(260).H(32).FlexNone().FlexRow().ItemsCenter().Child(input = box.Input(TextField()).W(100).H(24))),
            Div().H(3000).FlexNone(),
            box.Popover(() => Div().Child(box.List(Div().W(200).H(100))))));

        foreach (var at in new Point[] { By(input, 0, 0), By(group, 100, 0) })
        {
            w.TouchDown(1, at).TouchMove(1, at + new Point(0, -40)).TouchUp(1);
            page.ScrollOffset.Y.Should().Be(40);
            box.Open.Should().BeFalse();
            w.Focused.IsAlive.Should().BeFalse();
            page.ScrollOffset = default;

            w.Draw().TouchDown(1, at);
            box.Open.Should().BeFalse("the finger may be about to scroll");
            w.TouchUp(1);
            box.Open.Should().BeTrue();
            w.Focused.Should().Be(input);
            w.Key(Key.Escape);
            box.Open.Should().BeFalse();
            w.Window.ClearFocus();
            w.Draw();
        }
    });

    /// <summary>A pen on a tablet scrolls what it drags, so what it presses waits for it to lift, as for a finger. On a desktop it acts as it goes down.</summary>
    [Theory]
    [InlineData("select", true), InlineData("select", false)]
    [InlineData("menu", true), InlineData("menu", false)]
    [InlineData("submenu", true), InlineData("submenu", false)]
    [InlineData("combo box", true), InlineData("combo box", false)]
    [InlineData("combo box's button", true), InlineData("combo box's button", false)]
    [InlineData("code", true), InlineData("code", false)]
    [InlineData("slider", true), InlineData("slider", false)]
    public void A_pen_acts_as_it_lifts_on_a_tablet_and_as_it_goes_down_on_a_desktop(string control, bool tablet) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = tablet ? PlatformConventions.IOS : PlatformConventions.MacOS;
        Node pressed = default;
        Func<bool> acted = null!;
        Action<TestWindow>? first = null;
        using var w = new TestWindow(() =>
        {
            switch (control)
            {
                case "select":
                    var select = new Select<string>(Fruit());
                    acted = () => select.Open;
                    return Div().SizeFull().P(50).Children(pressed = select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div()))),
                        select.Popover(() => Div().W(180).Child(select.List(Div()).Children([.. ((string[])["Apple", "Banana", "Cherry"]).Select(n => select.Item(Div().H(24).Child(Text(n)), n))]))));
                case "menu" or "submenu":
                    var menu = new Menu<string>(Fruit());
                    var more = new Menu<string>(Fruit()) { Parent = menu };
                    var inside = Signal(default(Node));
                    Node trigger = menu.Trigger(Div().W(100).H(30));
                    acted = () => control == "menu" ? menu.Open : more.Open;
                    first = control == "menu" ? null : w =>
                    {
                        w.Click(trigger).Advance(Ms(1000));
                        pressed = inside.Peek();
                    };
                    pressed = trigger;
                    return Div().SizeFull().P(50).Children(trigger, menu.Popover(() => Div().W(180).Children(
                        menu.Item(Div().H(24).Child(Text("Apple")), "Apple"),
                        inside.Value = more.Trigger(menu.Item(Div().H(24).Child(Text("Banana")), "Banana"), openOnHover: false),
                        more.Popover(() => Div().W(180).Child(more.Item(Div().H(24).Child(Text("Cherry")), "Cherry"))))));
                case "code":
                    var code = new OtpField(4);
                    acted = () => pressed.IsFocused;
                    return Div().SizeFull().P(50).Child(code.Root(Div().FlexRow()).Children(pressed = code.Input(TextField().W(40).H(30)), code.Input(TextField().W(40).H(30))));
                case "slider":
                    var slider = new Slider(0);
                    acted = () => slider.Value > 0;
                    return Div().SizeFull().P(50).Child(pressed = slider.Control(Div().W(200).H(20)).Child(slider.Track(Div().Relative().WFull().H(4)).Child(slider.Thumb(Div().Size(12)))));
                default:
                    var box = new Combobox<string>(Fruit());
                    Node input = box.Input(TextField()).W(100).H(24), button = box.Trigger(Div().Size(24));
                    pressed = control == "combo box" ? input : button;
                    acted = () => box.Open;
                    return Div().SizeFull().P(50).Children(box.InputGroup(Div().W(260).H(32).FlexRow()).Children(input, button),
                        box.Popover(() => Div().Child(box.List(Div().W(200).H(100)))));
            }
        }, new Size(600, 500)) { PointerKind = PointerKind.Pen };
        w.Draw();
        first?.Invoke(w);
        acted().Should().BeFalse();
        w.Press(pressed);
        acted().Should().Be(!tablet, "the pen may be about to scroll");
        w.Release();
        acted().Should().BeTrue();
    });

    [Fact]
    public void A_pen_that_slides_off_a_held_stepper_on_a_tablet_stops_it() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        NumberField field = null!;
        Node up = default;
        using var w = new TestWindow(() =>
        {
            field = new NumberField(5);
            return Div().SizeFull().P(100).Child(up = field.Increment(Div().Size(40)));
        }) { PointerKind = PointerKind.Pen };
        w.Press(up).Advance(Ms(1000));
        field.Value.Should().BeGreaterThan(6);
        w.Hover(By(up, 0, 60));
        double? held = field.Value;
        w.Advance(Ms(1000));
        field.Value.Should().Be(held);
        w.Release();
    });

    [Fact]
    public void A_code_fields_slot_takes_focus_as_a_finger_lifts() => TestWindow.Run(() =>
    {
        var code = new OtpField(4);
        Node page = default;
        Node[] slots = [];
        using var w = new TestWindow(() => page = Div().SizeFull().FlexCol().OverflowYScroll().DragScroll().Children(
            code.Root(Div().FlexRow().FlexNone()).Children(slots = [.. Enumerable.Range(0, 4).Select(_ => code.Input(TextField().W(40).H(30)))]),
            Div().H(3000).FlexNone()));

        w.TouchDown(1, slots[2]).TouchMove(1, By(slots[2], 0, -40)).TouchUp(1);
        page.ScrollOffset.Y.Should().Be(40);
        w.Focused.IsAlive.Should().BeFalse();
        page.ScrollOffset = default;
        w.Draw().TouchDown(1, slots[2]);
        w.Focused.IsAlive.Should().BeFalse();
        w.TouchUp(1);
        w.Focused.Should().Be(slots[0], "the first empty one");
    });

    [Fact]
    public void A_finger_scrolls_a_long_select_and_chooses_only_with_a_tap() => TestWindow.Run(() =>
    {
        string[] numbers = [.. Enumerable.Range(1, 40).Select(static i => $"{i}")];
        var select = new Select<string>(new ListCollection<string, string>(() => numbers, static n => n, static n => n)) { AlignItemWithTrigger = false };
        Node trigger = default, list = default;
        var options = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            trigger = select.Trigger(Div().W(160).H(30).FlexNone().Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(180).Child(list = select.List(Div().H(120).FlexCol().Children(
                [.. numbers.Select(n => options[n] = select.Item(Div().H(24).FlexNone().Child(Text(n)), n))])))))) { PointerKind = PointerKind.Touch };
        w.Click(trigger).Advance(TimeSpan.FromSeconds(1));
        select.Open.Should().BeTrue();
        w.Drag(options["4"], options["1"]);
        (list.ScrollOffset.Y, select.Open).Should().Be((72, true));
        w.Click(options["6"]).Advance(TimeSpan.FromSeconds(1));
        select.Open.Should().BeFalse();
        w.Get(Role.ComboBox).Value.Should().Be("6");
    });

    [Fact]
    public void Two_fingers_choose_two_items_of_a_list() => TestWindow.Run(() =>
    {
        var chosen = new SelectionModel<string>(SelectionMode.Multiple);
        var list = new ListBox<string>(Fruit(), chosen);
        Node[] rows = [];
        using var w = new TestWindow(() => list.Root(Div().SizeFull().FlexCol()).Children(
            rows = [.. new[] { "Apple", "Banana", "Cherry" }.Select(s => list.Item(Div().H(40), s))]));
        w.TouchDown(1, rows[0]).TouchDown(2, rows[2]);
        chosen.Count.Should().Be(0);
        w.TouchUp(1);
        chosen.IsSelected("Apple").Should().BeTrue();
        chosen.IsSelected("Cherry").Should().BeFalse();
        w.TouchUp(2);
        chosen.IsSelected("Cherry").Should().BeTrue();
    });

    [Fact]
    public void A_mouse_outside_a_popover_closes_it_as_its_own_button_comes_up() => TestWindow.Run(() =>
    {
        var p = new Popover();
        Node trigger = default, popup = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
            p.Trigger(trigger = Div().W(80).H(30)),
            p.Portal(() => p.Positioner(Div()).Child(popup = p.Popup(Div().W(200).H(100))))));
        w.Click(trigger).Advance(Ms(200));
        p.Open.Should().BeTrue();
        w.Press(new Point(900, 600)).TouchDown(1, popup).TouchUp(1);
        p.Open.Should().BeTrue();
        w.Release();
        p.Open.Should().BeFalse();
    });
}
