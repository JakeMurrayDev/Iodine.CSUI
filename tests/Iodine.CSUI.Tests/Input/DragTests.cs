using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A drag has one owner, and every other node the press went through is told its press ended: pans, long presses, views
/// that scroll by dragging and things picked up, together.
/// </summary>
public class DragTests
{
    static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(500);

    static Node Page(out Node page, params Node[] top) =>
        page = Div().SizeFull().FlexCol().OverflowYScroll().DragScroll().Children([.. top, Div().H(3000).FlexNone()]);

    static Point By(Node n, float x, float y)
    {
        var box = n.WindowBounds().Box;
        return new(box.X + box.Width / 2 + x, box.Y + box.Height / 2 + y);
    }

    [Fact]
    public void A_finger_that_scrolls_past_a_slider_leaves_its_value_and_one_that_goes_along_it_moves_it() => TestWindow.Run(() =>
    {
        Slider slider = null!;
        Node page = default, control = default;
        int changes = 0, commits = 0;
        using var w = new TestWindow(() =>
        {
            slider = new Slider(50) { OnChange = (ReadOnlySpan<double> _, ref ChangeDetails _) => changes++, OnCommit = (ReadOnlySpan<double> _, in ChangeDetails _) => commits++ };
            return Page(out page, control = slider.Control(Div().W(200).H(20).FlexNone()).Child(slider.Track(Div().Relative().WFull().H(4)).Child(slider.Thumb(Div().Size(12)))));
        }) { PointerKind = PointerKind.Touch };

        w.Drag(By(control, 50, 0), By(control, 50, -60));
        page.ScrollOffset.Y.Should().Be(60);
        (slider.Value, changes, commits).Should().Be((50, 0, 0));

        page.ScrollOffset = default;
        w.Draw().Hover(By(control, -80, 0));
        slider.Value.Should().Be(50, "nothing is pressed");

        w.Drag(By(control, 0, 0), By(control, 50, 3));
        page.ScrollOffset.Y.Should().Be(0);
        slider.Value.Should().BeGreaterThan(70);
        commits.Should().Be(1);

        w.Click(By(control, -50, 0));
        slider.Value.Should().BeLessThan(30, "a tap moves the thumb there");
        commits.Should().Be(2);
    });

    [Fact]
    public void A_finger_on_a_scrollbar_still_shown_scrolls_the_page_and_a_mouse_there_pages_or_drags() => TestWindow.Run(() =>
    {
        Node page = default;
        using var w = new TestWindow(() => Page(out page, Div().Size(40).FlexNone())) { PointerKind = PointerKind.Touch };
        var edge = new Point(page.WindowBounds().Box.Right - 5, page.WindowBounds().Box.Bottom - 20);
        foreach (float y in new[] { edge.Y, page.WindowBounds().Box.Y + 70 })
        {
            page.ScrollOffset = default;
            w.Wheel(page, 10).Draw();
            w.Drag(new Point(edge.X, y), new Point(edge.X, y - 60));
            w.Advance(TimeSpan.FromSeconds(1));
            page.ScrollOffset.Y.Should().BeApproximately(70, 1, "a finger moves what it lies on");
        }

        page.ScrollOffset = default;
        w.PointerKind = PointerKind.Mouse;
        w.Wheel(page, 10).Draw();
        w.Click(edge).Advance(TimeSpan.FromSeconds(1));
        page.ScrollOffset.Y.Should().BeGreaterThan(70, "a press under the thumb goes a page down");
    });

    /// <summary>
    /// Every control that answers a press, with what a scroll that starts on it must leave as it was, and a tap must change.
    /// </summary>
    static (Node Node, Func<string> State) Control(string name)
    {
        var fruit = new ListCollection<string, string>(static () => ["Apple", "Banana"], static s => s, static s => s);
        switch (name)
        {
            case "button":
                {
                    var clicks = Signal(0);
                    return (new Button().Root(Div().OnClick(_ => clicks.Value++)), () => $"{clicks.Peek()}");
                }
            case "checkbox": { var c = new Checkbox(); return (c.Root(Div()), () => $"{c.Checked}"); }
            case "switch": { var c = new Switch(); return (c.Root(Div()), () => $"{c.Checked}"); }
            case "toggle": { var c = new Toggle(); return (c.Root(Div()), () => $"{c.Pressed}"); }
            case "list box":
                {
                    var c = new ListBox<string>(fruit);
                    Node row = default;
                    var root = c.Root(Div()).Child(row = c.Item(Div().SizeFull(), "Apple"));
                    return (root, () => $"{c.Selection.Count}");
                }
            case "select":
                {
                    var c = new Select<string>(fruit);
                    return (Div().Children(c.Trigger(Div().SizeFull()), c.Popover(() => c.List(Div().Size(50)))), () => $"{c.Open}");
                }
            case "menu":
                {
                    var c = new Menu<string>(fruit);
                    return (Div().Children(c.Trigger(Div().SizeFull()), c.Popover(() => c.List(Div().Size(50)))), () => $"{c.Open}");
                }
            case "combo box":
                {
                    var c = new Combobox<string>(fruit);
                    return (Div().Children(c.Trigger(Div().SizeFull()), c.Popover(() => c.List(Div().Size(50)))), () => $"{c.Open}");
                }
            case "stepper": { var c = new NumberField(5); return (c.Increment(Div()), () => $"{c.Value}"); }
            case "dialog": { var c = new Dialog(); return (c.Trigger(Div()), () => $"{c.Open}"); }
            default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }
    }

    [Theory]
    [InlineData("button")]
    [InlineData("checkbox")]
    [InlineData("switch")]
    [InlineData("toggle")]
    [InlineData("list box")]
    [InlineData("select")]
    [InlineData("menu")]
    [InlineData("combo box")]
    [InlineData("stepper")]
    [InlineData("dialog")]
    public void A_finger_that_scrolls_from_a_control_leaves_it_alone_and_a_tap_does_not(string name) => TestWindow.Run(() =>
    {
        Func<string> state = null!;
        Node page = default, control = default;
        using var w = new TestWindow(() =>
        {
            (control, state) = Control(name);
            return Page(out page, control.W(100).H(30).FlexNone());
        }) { PointerKind = PointerKind.Touch };
        string before = state();
        w.Press(control);
        state().Should().Be(before, "the finger may be about to scroll");
        w.Hover(By(control, 0, -20)).Hover(By(control, 0, -60)).Release().Advance(TimeSpan.FromSeconds(1));
        page.ScrollOffset.Y.Should().BeGreaterThan(0);
        state().Should().Be(before);

        page.ScrollOffset = default;
        w.Draw().Click(control);
        state().Should().NotBe(before);
    });

    [Fact]
    public void Hover_follows_a_pointer_that_pans_as_it_does_any_other() => TestWindow.Run(() =>
    {
        var over = new List<string>();
        Node knob = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            knob = Div().Size(50).OnPan(_ => true),
            other = Div().Size(50).OnHover(h => over.Add(h ? "in" : "out"))));
        w.Press(knob).Hover(other).Hover(knob).Release();
        over.Should().Equal(["in", "out"]);
    });

    [Fact]
    public void A_stepper_stops_when_the_finger_on_it_scrolls_the_page() => TestWindow.Run(() =>
    {
        NumberField field = null!;
        Node page = default, up = default;
        using var w = new TestWindow(() =>
        {
            field = new NumberField(5);
            return Page(out page, up = field.Increment(Div().Size(40).FlexNone()));
        }) { PointerKind = PointerKind.Touch };

        w.Press(up).Advance(TimeSpan.FromMilliseconds(300));
        var held = field.Value;
        held.Should().BeGreaterThan(5);
        w.Hover(By(up, 0, -30)).Advance(TimeSpan.FromSeconds(2));
        page.ScrollOffset.Y.Should().Be(30);
        field.Value.Should().Be(held);
        w.Release().Advance(TimeSpan.FromSeconds(2));
        field.Value.Should().Be(held);
    });

    [Fact]
    public void A_finger_chooses_in_a_list_as_it_lifts_and_not_when_it_scrolls() => TestWindow.Run(() =>
    {
        int[] items = [.. Enumerable.Range(0, 60)];
        var chosen = new SelectionModel<int>(SelectionMode.Multiple);
        Node view = default;
        Node[] rows = [];
        using var w = new TestWindow(() =>
        {
            var list = new SelectableList<int>(new ListCollection<int, int>(() => items, static i => i), chosen);
            rows = [.. items.Select(i => list.Row(Div().H(40).FlexNone(), i))];
            return view = list.Root(Div().SizeFull().FlexCol().OverflowYScroll().DragScroll()).Children(rows);
        }) { PointerKind = PointerKind.Touch };

        w.Drag(By(rows[5], 0, 0), By(rows[5], 0, -120));
        view.ScrollOffset.Y.Should().Be(120);
        items.Where(chosen.IsSelected).Should().BeEmpty();

        w.Press(rows[7]);
        items.Where(chosen.IsSelected).Should().BeEmpty();
        w.Release();
        items.Where(chosen.IsSelected).Should().Equal(7);

        w.PointerKind = PointerKind.Mouse;
        w.Press(rows[9], modifiers: PlatformConventions.Current.ToggleModifier);
        items.Where(chosen.IsSelected).Should().Equal([7, 9], "a mouse chooses as it presses");
        w.Release();
    });

    [Fact]
    public void A_strip_in_a_page_scrolls_across_and_the_page_down_and_a_view_at_its_end_passes_the_drag_on() => TestWindow.Run(() =>
    {
        Node page = default, strip = default, inner = default;
        using var w = new TestWindow(() => Page(out page,
            strip = Div().WFull().H(100).FlexNone().Flex().OverflowXScroll().DragScroll().Child(Div().W(4000).H(100).FlexNone()),
            inner = Div().WFull().H(100).FlexNone().OverflowYScroll().DragScroll().Child(Div().H(160).FlexNone())));

        w.Drag(By(strip, 0, 0), By(strip, 5, -40));
        (page.ScrollOffset.Y, strip.ScrollOffset.X).Should().Be((40, 0));
        w.Drag(By(strip, 0, 0), By(strip, -60, 5));
        (page.ScrollOffset.Y, strip.ScrollOffset.X).Should().Be((40, 60));

        w.Drag(By(inner, 0, 40), By(inner, 0, -40));
        (page.ScrollOffset.Y, inner.ScrollOffset.Y).Should().Be((40, 60));
        w.Drag(By(inner, 0, 10), By(inner, 0, -20));
        (page.ScrollOffset.Y, inner.ScrollOffset.Y).Should().Be((70, 60));
        w.Drag(By(inner, 0, 0), By(inner, 0, 30));
        (page.ScrollOffset.Y, inner.ScrollOffset.Y).Should().Be((70, 30));
    });

    [Fact]
    public void Dragging_in_a_field_on_a_card_that_can_be_picked_up_selects_its_text() => TestWindow.Run(() =>
    {
        Node field = default, card = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            card = Div().W(300).P(20).Draggable(static () => "card").Child(field = TextField("some words here").WFull())));

        w.Press(By(field, -100, 0)).Hover(By(field, 100, 0));
        w.Window.IsDragging.Should().BeFalse();
        field.Selection.Caret.Should().NotBe(field.Selection.Anchor);
        w.Release().Press(By(card, 0, card.WindowBounds().Box.Height / 2 - 5)).Hover(By(card, 60, 60));
        w.Window.DragPayload.Should().Be("card");
        w.Release();
    });

    [Fact]
    public void The_innermost_node_dragged_that_way_has_the_drag_and_the_others_hear_that_their_press_ended() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node outer = default, across = default, down = default, leaf = default;
        Node Listens(Node n, string name) => n
            .OnMouseDown(_ => heard.Add(name + " down")).OnMouseUp(e => heard.Add(name + (e.IsCanceled ? " canceled" : " up"))).OnClick(_ => heard.Add(name + " click"));
        Func<PanEvent, bool> Pans(string name) => e =>
        {
            heard.Add($"{name} {e.Phase}");
            return true;
        };
        using var w = new TestWindow(() => outer = Listens(Div().Size(400), "outer").Child(
            down = Listens(Div().Size(300), "down").OnPan(Pans("down"), Orientation.Vertical).Child(
                across = Listens(Div().Size(200), "across").OnPan(Pans("across"), Orientation.Horizontal).Child(leaf = Listens(Div().Size(100), "leaf")))));
        string[] pressed = ["leaf down", "across down", "down down", "outer down"];

        w.Press(leaf).Hover(By(leaf, 2, 1));
        heard.Should().Equal(pressed, "3 px is no drag yet");
        w.Hover(By(leaf, 6, 2)).Hover(By(leaf, 6, 90)).Release();
        heard.Should().Equal([.. pressed, "across Began", "leaf canceled", "down canceled", "outer canceled", "across Changed", "across up", "across Ended"]);

        heard.Clear();
        w.Press(leaf).Hover(By(leaf, 2, 6)).Release();
        heard.Should().Equal([.. pressed, "down Began", "leaf canceled", "across canceled", "outer canceled", "down up", "down Ended"]);

        heard.Clear();
        w.Click(leaf);
        heard.Should().Equal([.. pressed, "leaf up", "across up", "down up", "outer up", "leaf click"]);
    });

    [Fact]
    public void A_node_that_turns_a_drag_down_is_asked_again_until_something_takes_it() => TestWindow.Run(() =>
    {
        Node page = default, sheet = default;
        var taken = new List<float>();
        using var w = new TestWindow(() => Page(out page, sheet = Div().WFull().H(200).FlexNone().OnPan(
            e =>
            {
                if (e.Moved.Y > 0)
                {
                    taken.Add(e.Moved.Y);
                }

                return e.Moved.Y > 0;
            },
            Orientation.Vertical)));

        w.Drag(By(sheet, 0, 0), By(sheet, 0, -40));
        page.ScrollOffset.Y.Should().Be(40);
        taken.Should().BeEmpty();

        page.ScrollOffset = default;
        page.DragScroll(false);
        w.Draw().Press(sheet).Hover(By(sheet, 0, -10)).Hover(By(sheet, 0, 10)).Release();
        taken.Should().Equal(10, 10);
    });

    [Fact]
    public void A_pan_nothing_else_wants_begins_with_the_first_move_and_one_on_a_button_waits() => TestWindow.Run(() =>
    {
        Node alone = default, button = default;
        int began = 0, clicks = 0;
        bool Count(PanEvent e)
        {
            began += e.Phase == PanPhase.Began ? 1 : 0;
            return true;
        }

        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            alone = Div().Size(100).OnPan(Count), button = Div().Size(100).OnPan(Count).OnClick(_ => clicks++)));
        w.Press(alone).Hover(By(alone, 1, 0));
        began.Should().Be(1);
        w.Release().Press(button).Hover(By(button, 2, 0)).Release();
        (began, clicks).Should().Be((1, 1));
        w.Press(button).Hover(By(button, 5, 0)).Release();
        (began, clicks).Should().Be((2, 1));
    });

    [Fact]
    public void A_pan_says_how_far_and_how_fast_in_the_nodes_own_pixels_even_as_the_node_moves_with_it() => TestWindow.Run(() =>
    {
        Node card = default;
        var last = default(PanEvent);
        var offset = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(400).Transform(Transform.Scale(0.5f)).Child(
            card = Div().Size(200).Transform(() => Transform.Translate(offset.Value, 0)).OnPan(e =>
            {
                last = e;
                offset.Value = e.Moved.X;
                return true;
            }))));

        var from = By(card, 0, 0);
        w.Press(from);
        for (int i = 1; i <= 5; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(10)).Hover(new Point(from.X + 10 * i, from.Y));
            last.Moved.X.Should().BeApproximately(20 * i, 0.01f);
        }

        last.Velocity.X.Should().BeApproximately(2000, 1);
        w.Release();
        (last.Phase, last.Position).Should().Be((PanPhase.Ended, new Point(from.X + 50, from.Y)));

        w.Press(By(card, 0, 0)).Advance(TimeSpan.FromMilliseconds(10)).Hover(By(card, 30, 0)).Advance(TimeSpan.FromMilliseconds(200)).Release();
        last.Velocity.Should().Be(Point.Zero, "it rested before it was let go");
    });

    [Theory]
    [InlineData("button")]
    [InlineData("window")]
    [InlineData("disabled")]
    public void A_pan_cut_short_is_canceled_once(string by) => TestWindow.Run(() =>
    {
        Node pad = default, other = default;
        var off = Signal(false);
        var heard = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull().Children(
            pad = Div().Size(100).Disabled(() => off.Value).Active(static s => s.Opacity(0.5f)).OnMouseUp(e => heard.Add(e.IsCanceled ? "canceled" : "up")).OnPan(e =>
            {
                heard.Add(e.Phase.ToString());
                return true;
            }),
            other = Div().Size(100).OnMouseDown(_ => heard.Add("other down"))));
        w.Press(pad).Hover(By(pad, 10, 0));
        pad.States().HasFlag(NodeStates.Active).Should().BeTrue();
        switch (by)
        {
            case "button": w.Press(other, MouseButton.Right); break;
            case "window": w.Window.Dispatch(new WindowFocusEvent(false)); break;
            default: off.Value = true; break;
        }

        w.Hover(By(pad, 30, 0)).Release();
        heard.Should().Equal(by switch
        {
            "button" => ["Began", "Changed", "Canceled", "canceled", "other down"],
            "window" => ["Began", "Canceled", "canceled"],
            _ => ["Began", "up", "Canceled"],
        });
        pad.States().HasFlag(NodeStates.Active).Should().BeFalse();
        w.Window.Captured.IsAlive.Should().BeFalse();
    });

    [Theory]
    [InlineData("release")]
    [InlineData("pan")]
    [InlineData("scroll")]
    [InlineData("blur")]
    [InlineData("drop")]
    public void A_handler_that_throws_as_a_press_ends_keeps_nothing_from_the_others(string how) => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node inner = default;
        using var w = new TestWindow(() =>
        {
            inner = Div().Size(60).FlexNone()
                .OnMouseUp(_ => { heard.Add("inner"); throw new InvalidOperationException("inner"); })
                .OnClick(_ => heard.Add("click"));
            var middle = Div().Size(120).FlexNone().OnMouseUp(_ => { heard.Add("middle"); throw new InvalidOperationException("middle"); }).Child(inner);
            var outer = Div().Size(200).OnMouseUp(_ => heard.Add("outer")).Child(middle);
            return Div().SizeFull().FlexCol().Children(how switch
            {
                "pan" => Div().Size(200).FlexNone().OnPan(e => { heard.Add($"{e.Phase}"); return true; }).Child(outer),
                "scroll" => Div().Size(200).FlexNone().OverflowYScroll().DragScroll().Child(outer.H(900).FlexNone()),
                "drop" => Div().Size(200).FlexNone().Draggable(() => "card").Child(outer),
                _ => outer,
            }, Div().Size(200).OnDrop<string>((s, _) => heard.Add($"dropped {s}")));
        });

        static void Throws(Action act) => act.Should().Throw<AggregateException>().Which.InnerExceptions.Select(static e => e.Message).Should().Equal("inner", "middle");

        w.Press(inner);
        switch (how)
        {
            case "release":
                Throws(() => w.Release());
                heard.Should().Equal("inner", "middle", "outer");
                break;
            case "pan":
                Throws(() => w.Hover(By(inner, 0, -10)));
                w.Hover(By(inner, 0, -20)).Release();
                heard.Should().Equal("Began", "inner", "middle", "outer", "Changed", "Ended");
                break;
            case "scroll":
                Throws(() => w.Hover(By(inner, 0, -10)));
                w.Release();
                heard.Should().Equal("inner", "middle", "outer");
                break;
            case "blur":
                Throws(() => w.Window.Dispatch(new WindowFocusEvent(false)));
                w.Release();
                heard.Should().Equal("inner", "middle", "outer");
                break;
            default:
                Throws(() => w.Hover(By(inner, 0, -10)));
                w.Release();
                w.Window.IsDragging.Should().BeFalse();
                heard.Should().Equal("inner", "middle", "outer");
                break;
        }

        heard.Clear();
        w.Hover(By(inner, 5, 5));
        heard.Should().BeEmpty("the press is over");
    });

    [Theory]
    [InlineData("pan")]
    [InlineData("long press")]
    [InlineData("canceled")]
    public void A_handler_that_takes_the_windows_focus_away_ends_the_press_it_is_asked_about(string from) => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node node = default;
        TestWindow w = null!;
        void Dialog() => w.Window.Dispatch(new WindowFocusEvent(false));
        using (w = new TestWindow(() => Div().SizeFull().OnMouseUp(e => heard.Add($"outer {e.IsCanceled}")).Child(
            from switch
            {
                "pan" => node = Div().Size(60).OnPan(e => { heard.Add($"{e.Phase}"); if (e.Phase == PanPhase.Began) { Dialog(); } return true; }),
                "long press" => node = Div().Size(60).OnLongPress(_ => { heard.Add("held"); Dialog(); return true; }),
                _ => Div().Size(100).Draggable(() => "card").Child(node = Div().Size(60).OnMouseUp(_ => { heard.Add("up"); Dialog(); })),
            })))
        {
            w.Press(node).Hover(By(node, 2, 0));
            if (from == "long press")
            {
                w.Advance(Hold);
            }

            w.Hover(By(node, 20, 0));
            w.Window.IsDragging.Should().BeFalse();
            w.Hover(By(node, 25, 0)).Release();
        }

        heard.Should().Equal(from switch
        {
            "pan" => ["Began", "outer True", "Canceled"],
            "long press" => ["held", "outer True"],
            _ => ["up", "outer True"],
        });
    });

    [Fact]
    public void A_long_press_goes_to_the_innermost_that_takes_it_and_is_no_click_and_no_drag() => TestWindow.Run(() =>
    {
        Node page = default, outer = default, inner = default;
        var heard = new List<string>();
        bool takes = true;
        using var w = new TestWindow(() => Page(out page,
            outer = Div().Size(200).FlexNone().OnLongPress(_ =>
            {
                heard.Add("outer");
                return true;
            }).OnMouseUp(e => heard.Add(e.IsCanceled ? "outer canceled" : "outer up")).Child(inner = Div().Size(100).OnClick(_ => heard.Add("click")).OnLongPress(e =>
            {
                heard.Add($"inner at {e.LocalPosition.X:0}");
                return takes;
            })))) { PointerKind = PointerKind.Touch };

        w.Press(By(inner, -40, 0)).Advance(Hold - TimeSpan.FromMilliseconds(1));
        heard.Should().BeEmpty();
        w.Advance(TimeSpan.FromMilliseconds(1));
        heard.Should().Equal("inner at 10", "outer canceled");
        w.Hover(By(inner, 0, -60)).Release();
        page.ScrollOffset.Y.Should().Be(0);
        heard.Should().HaveCount(2);

        heard.Clear();
        takes = false;
        w.Press(inner).Advance(Hold).Release();
        heard.Should().Equal("inner at 50", "outer", "outer up");

        heard.Clear();
        w.Press(inner).Advance(Hold / 2).Hover(By(inner, 0, -20)).Advance(Hold).Release();
        heard.Should().Equal("outer canceled");
        page.ScrollOffset.Y.Should().Be(20);

        heard.Clear();
        w.Press(inner).Advance(Hold / 2).Release().Advance(Hold);
        heard.Should().Equal("outer up", "click");
    });

    [Fact]
    public void A_finger_scrolls_a_list_of_cards_that_can_be_picked_up_and_picks_one_up_by_a_long_press() => TestWindow.Run(() =>
    {
        Node page = default, card = default, target = default;
        var dropped = new List<string>();
        using var w = new TestWindow(() => Page(out page,
            card = Div().Size(100).FlexNone().Draggable(static () => "card", static c => Text(c)),
            target = Div().Size(100).FlexNone().OnDrop<string>((c, _) => dropped.Add(c)))) { PointerKind = PointerKind.Touch };

        w.Drag(By(card, 0, 0), By(card, 0, -30));
        page.ScrollOffset.Y.Should().Be(30);
        page.ScrollOffset = default;

        w.Draw().Press(card).Advance(Hold);
        w.Window.DragPayload.Should().Be("card");
        w.Hover(target).Release();
        dropped.Should().Equal("card");
        page.ScrollOffset.Y.Should().Be(0);

        w.PointerKind = PointerKind.Mouse;
        w.Drag(card, target);
        dropped.Should().Equal("card", "card");
    });

    [Fact]
    public void A_drawers_list_scrolls_first_and_the_finger_swipes_the_drawer_once_it_is_at_its_end() => TestWindow.Run(() =>
    {
        var drawer = new Drawer();
        Node popup = default, list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(drawer.Portal(() => drawer.Viewport(Div()).Child(popup = drawer.Popup(Div().Absolute().Left(0).Right(0).Bottom(0).H(400).Child(
            drawer.Content(list = Div().SizeFull().OverflowYScroll().DragScroll().Child(Div().H(1000).FlexNone())))))))) { PointerKind = PointerKind.Touch };
        drawer.Show();
        w.Draw().Advance(TimeSpan.FromSeconds(1));

        w.Drag(By(list, 0, 0), By(list, 0, -100));
        (list.ScrollOffset.Y, drawer.Open).Should().Be((100, true));
        w.Press(list).Hover(By(list, 0, 60));
        list.ScrollOffset.Y.Should().Be(40);
        popup.WindowPosition.Y.Should().Be(400, "the list had the drag");
        w.Hover(By(list, 0, 150)).Release();
        (list.ScrollOffset.Y, popup.WindowPosition.Y, drawer.Open).Should().Be((0, 400, true));

        w.Press(list).Hover(By(list, 0, 60));
        popup.WindowPosition.Y.Should().Be(460);
        w.Hover(By(list, 0, 300)).Release();
        drawer.Open.Should().BeFalse();
    });

    sealed class Spy
    {
        public Node Node;
        public string Name = "";
        public int Downs, Ups, Canceled, Clicks;
        public bool Panning, Scrolls;
        public Point Offset;
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(16);

    /// <summary>
    /// Random nests of nodes that pan, scroll, can be picked up, click and take long presses, under random presses, moves,
    /// second buttons, disabling and the window losing focus.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Every_press_ends_once_and_every_drag_has_one_owner(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var spies = new List<Spy>();
        var off = new List<Signal<bool>>();
        string log = "";

        Node Nest(int depth)
        {
            var spy = new Spy { Name = $"n{spies.Count}" };
            spies.Add(spy);
            var disabled = Signal(false);
            off.Add(disabled);
            int size = 120 + 60 * depth;
            var n = spy.Node = Div().Size(size).FlexNone().Disabled(() => disabled.Value)
                .OnMouseDown(_ => spy.Downs++)
                .OnMouseUp(e =>
                {
                    spy.Ups++;
                    spy.Canceled += e.IsCanceled ? 1 : 0;
                });
            Orientation? along = rng.Next(3) switch { 0 => null, 1 => Orientation.Horizontal, _ => Orientation.Vertical };
            int kind = rng.Next(6);
            if (kind is 0 or 1)
            {
                int refuses = rng.Next(3);
                n.OnPan(
                    e =>
                    {
                        switch (e.Phase)
                        {
                            case PanPhase.Began:
                                spy.Panning.Should().BeFalse(log);
                                return spy.Panning = refuses == 0 || rng.Next(3) == 0;
                            case PanPhase.Changed:
                                spy.Panning.Should().BeTrue(log);
                                return true;
                            default:
                                spy.Panning.Should().BeTrue(log);
                                spy.Panning = false;
                                return true;
                        }
                    },
                    along);
            }
            else if (kind is 2 or 3)
            {
                spy.Scrolls = true;
                n.DragScroll();
                n = along switch { Orientation.Horizontal => n.OverflowXScroll(), Orientation.Vertical => n.OverflowYScroll(), _ => n.OverflowScroll() };
            }
            else if (kind == 4)
            {
                n.Draggable(() => spy.Name);
            }

            if (rng.Next(3) == 0)
            {
                n.OnClick(_ => spy.Clicks++);
            }

            if (rng.Next(4) == 0)
            {
                bool takes = rng.Next(2) == 0;
                n.OnLongPress(_ => takes);
            }

            if (rng.Next(4) == 0)
            {
                n.Transform(rng.Next(2) == 0 ? Transform.Scale(0.7f) : Transform.Rotate(90));
            }

            if (spy.Scrolls)
            {
                n.Child(Div().Size(size * 2).FlexNone().Children(depth > 0 ? [Nest(depth - 1)] : []));
            }
            else if (depth > 0)
            {
                n.Child(Nest(depth - 1));
            }

            return n;
        }

        using var w = new TestWindow(() => Div().SizeFull().Child(Nest(4)), new Size(500, 500));
        MouseButton? held = null;
        int downs = 0;
        bool claimed = false;

        int Moving() => spies.Count(static s => s.Panning) + (w.Window.IsDragging ? 1 : 0);

        void Ended(string how)
        {
            foreach (var s in spies)
            {
                (s.Downs - s.Ups).Should().Be(0, $"{s.Name} after {how}:{log}");
                s.Panning.Should().BeFalse($"{s.Name} after {how}:{log}");
            }

            w.Window.IsDragging.Should().BeFalse(log);
        }

        for (int step = 0; step < FuzzSeeds.Steps(1200); step++)
        {
            int clicks = spies.Sum(static s => s.Clicks);
            foreach (var s in spies)
            {
                s.Offset = s.Scrolls ? s.Node.ScrollOffset : default;
            }

            var at = held is null || rng.Next(4) == 0 ? new Point(rng.Next(420), rng.Next(420)) : new Point(w.Pointer.X + rng.Next(-9, 10), w.Pointer.Y + rng.Next(-9, 10));
            switch (rng.Next(12))
            {
                case 0 or 1 or 2 when held is null:
                case 3 when rng.Next(6) == 0:
                    var button = rng.Next(6) == 0 ? MouseButton.Right : MouseButton.Left;
                    w.PointerKind = rng.Next(2) == 0 ? PointerKind.Touch : PointerKind.Mouse;
                    log += $"\npress {button} {w.PointerKind} {at}";
                    w.Press(at, button);
                    held = button;
                    claimed = false;
                    downs++;
                    foreach (var s in spies)
                    {
                        (s.Downs - s.Ups).Should().BeInRange(0, 1, $"{s.Name}:{log}");
                    }

                    break;
                case 4 or 5 when held is { } b:
                    log += $"\nrelease {b}";
                    w.Release(b);
                    held = null;
                    Ended("release");
                    if (claimed)
                    {
                        spies.Sum(static s => s.Clicks).Should().Be(clicks, log);
                    }

                    break;
                case 6:
                    log += "\nwait";
                    w.Advance(TimeSpan.FromMilliseconds(rng.Next(400)));
                    break;
                case 7 when rng.Next(8) == 0:
                    log += "\nblur";
                    w.Window.Dispatch(new WindowFocusEvent(false));
                    w.Window.Dispatch(new WindowFocusEvent(true));
                    held = null;
                    Ended("blur");
                    break;
                case 8 when rng.Next(4) == 0:
                    int i = rng.Next(off.Count);
                    off[i].Value = !off[i].Peek();
                    log += $"\ndisable {i} {off[i].Peek()}";
                    w.Draw();
                    break;
                default:
                    log += $"\nmove {at}";
                    w.Hover(at);
                    int scrolled = held is null ? 0 : spies.Count(static s => s.Scrolls && s.Node.ScrollOffset != s.Offset);
                    (scrolled + Moving()).Should().BeInRange(0, 1, log);
                    break;
            }

            claimed |= held is not null && Moving() > 0;
            if (held is null)
            {
                log = "";
            }
        }

        downs.Should().BeGreaterThan(50);
    });
}
