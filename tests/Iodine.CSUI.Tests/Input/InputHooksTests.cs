using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What controls build on beyond clicks and keys: the release of a press, the wheel before scrolling, edits a field
/// asks about first, presses that leave focus where it is, and timers started over and over.
/// </summary>
public class InputHooksTests
{
    [Fact]
    public void The_nodes_a_press_went_through_hear_its_release_wherever_the_pointer_is() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node inner = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            Div().W(100).H(100).OnMouseUp(_ => heard.Add("outer")).Child(inner = Div().W(50).H(50).OnMouseUp(_ => heard.Add("inner"))),
            other = Div().W(100).H(100).OnMouseUp(_ => heard.Add("other"))));
        w.Press(inner).Hover(other).Release();
        heard.Should().Equal(["inner", "outer"]);
        heard.Clear();
        w.Click(other);
        heard.Should().Equal(["other"]);
        heard.Clear();
        w.Release();
        heard.Should().BeEmpty();
    });

    [Fact]
    public void Only_the_primary_button_clicks() => TestWindow.Run(() =>
    {
        int clicks = 0, ups = 0;
        Node button = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(button = Div().W(50).H(50).OnMouseUp(_ => ups++).OnClick(_ => clicks++)));
        w.Click(button, MouseButton.Right).Click(button, MouseButton.Middle);
        (clicks, ups).Should().Be((0, 2));
        w.Click(button);
        clicks.Should().Be(1);
        w.Press(button).Press(button, MouseButton.Right).Release(MouseButton.Left).Release(MouseButton.Right);
        clicks.Should().Be(1, "the second button ended the first one's press");
    });

    [Fact]
    public void A_press_that_became_disabled_still_hears_its_release() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        int ups = 0;
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(node = Div().W(50).H(50).Disabled(() => off.Value).OnMouseUp(_ => ups++)));
        w.Press(node);
        off.Set(true);
        w.Draw().Release();
        ups.Should().Be(1);
    });

    [Fact]
    public void A_wheel_handler_hears_the_wheel_before_scrolling_and_can_take_it() => TestWindow.Run(() =>
    {
        bool take = true;
        int heard = 0;
        Node view = default, inner = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            view = Div().W(100).H(100).OverflowYScroll().Child(
                inner = Div().W(100).H(400).OnWheel(e => { heard++; return take; }))));
        w.Wheel(view, 50);
        heard.Should().Be(1);
        view.ScrollOffset.Y.Should().Be(0);
        take = false;
        w.Wheel(view, 50);
        heard.Should().Be(2);
        view.ScrollOffset.Y.Should().Be(50);
    });

    [Fact]
    public void A_field_asks_its_filters_before_each_edit_with_where_it_came_from() => TestWindow.Run(() =>
    {
        var asked = new List<(string Text, int Start, int End, string Insert, EditSource Source)>();
        bool refuse = false;
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField().W(200).H(24)
            .FilterEdits((text, start, end, insert, source) =>
            {
                asked.Add((text.ToString(), start, end, insert.ToString(), source));
                return !refuse;
            })));
        w.Click(field).Type("ab");
        asked[^1].Should().Be(("a", 1, 1, "b", EditSource.Typing));
        w.Key(Key.Backspace);
        asked[^1].Should().Be(("ab", 1, 2, "", EditSource.Erasing));
        w.Host.ClipboardText = "xyz";
        w.Key("secondary-v");
        asked[^1].Source.Should().Be(EditSource.Paste);
        w.Key("secondary-z");
        asked[^1].Source.Should().Be(EditSource.Undo);
        w.Key("secondary-shift-z");
        asked[^1].Source.Should().Be(EditSource.Redo);
        w.Key("secondary-a").Key("secondary-x");
        asked[^1].Should().Be(("axyz", 0, 4, "", EditSource.Cut));
        field.Text.Should().Be("");

        refuse = true;
        w.Type("q");
        field.Text.Should().Be("");
        w.Key("secondary-z");
        field.Text.Should().Be("");
        refuse = false;
        w.Key("secondary-z");
        field.Text.Should().Be("axyz");
        asked[^1].Source.Should().Be(EditSource.Undo);
    });

    [Fact]
    public void Edit_filters_add_up_and_each_must_accept() => TestWindow.Run(() =>
    {
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField().W(200).H(24)
            .FilterEdits((_, _, _, insert, _) => !insert.Contains('x'))
            .FilterEdits((_, _, _, insert, _) => !insert.Contains('y'))));
        w.Click(field).Type("axbyc");
        field.Text.Should().Be("abc");
    });

    [Fact]
    public void A_text_change_listener_hears_each_edit_in_place_but_not_text_set_from_code() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField().W(200).H(24).OnTextChange(t => heard.Add(t.ToString()))));
        w.Click(field).Type("hi");
        heard.Should().Equal(["h", "hi"]);
        w.Key("secondary-z");
        heard[^1].Should().Be("");
        field.Text = "set";
        heard.Count.Should().Be(3);
    });

    [Fact]
    public void A_filter_that_keeps_the_selection_from_an_input_method_gets_its_result_as_one_edit() => TestWindow.Run(() =>
    {
        var seen = new List<(string Text, int Start, int End, string Insert, EditSource Source)>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField("abc").W(200).H(24)
            .FilterEdits((text, start, end, insert, source) =>
            {
                seen.Add((text.ToString(), start, end, insert.ToString(), source));
                return source != EditSource.Composition || !insert.IsEmpty;
            })));
        w.Click(field);
        field.Select(1, 2);
        w.Window.Dispatch(new CompositionEvent("x", 1, 0));
        field.Text.Should().Be("abc");
        w.Draw();
        w.Get(Role.TextField).Value.Should().Be("abc");
        w.Window.Dispatch(new CompositionEvent(""));
        field.Text.Should().Be("abc");
        ((Math.Min(field.Selection.Anchor, field.Selection.Caret), Math.Max(field.Selection.Anchor, field.Selection.Caret))).Should().Be((1, 2));
        w.Window.Dispatch(new CompositionEvent("y", 1, 0));
        w.Window.Dispatch(new TextInputEvent(new System.Text.Rune('Y')));
        field.Text.Should().Be("aYc");
        seen[^1].Should().Be(("abc", 1, 2, "Y", EditSource.Typing));
    });

    [Fact]
    public void Key_filters_add_up_and_a_key_passes_if_any_passes_it() => TestWindow.Run(() =>
    {
        var keys = new List<Key>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField("abc").W(200).H(24)
            .PassKeys((in KeyDownEvent k, int _, int _, int _) => k.Key == Key.Up)
            .PassKeys((in KeyDownEvent k, int _, int _, int _) => k.Key == Key.Down)
            .OnKeyDown(k => { keys.Add(k.Key); return true; })));
        w.Click(field).Key(Key.Up).Key(Key.Down).Key(Key.Left);
        keys.Should().Equal([Key.Up, Key.Down]);
    });

    [Fact]
    public void Pressing_a_node_that_keeps_focus_leaves_it_where_it_was() => TestWindow.Run(() =>
    {
        Node field = default, keeps = default, plain = default, button = default;
        int pressed = 0;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            field = TextField().W(100).H(24),
            keeps = Div().W(24).H(24).KeepsFocus().Child(Div().W(10).H(10)),
            plain = Div().W(24).H(24),
            button = Div().W(24).H(24).KeepsFocus().OnClick(_ => pressed++).Child(Div().W(10).H(10))));
        w.Click(field);
        field.IsFocused.Should().BeTrue();
        w.Click(keeps);
        field.IsFocused.Should().BeTrue();
        w.Click(button);
        (pressed, field.IsFocused).Should().Be((1, true), "a button that takes focus by key leaves it to a press");
        w.Tab();
        button.IsFocused.Should().BeTrue();
        w.Click(plain);
        button.IsFocused.Should().BeFalse();
    });

    [Fact]
    public void A_ticker_ticks_after_its_delay_then_every_period_and_starts_over_when_started_again() => TestWindow.Run(() =>
    {
        int ticks = 0;
        Ticker ticker = null!;
        var owner = Root(o => { ticker = UI.Ticker(() => ticks++); return o; });
        using var w = new TestWindow(() => Div().SizeFull());
        ticker.Start(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(20));
        ticker.IsRunning.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(90));
        ticks.Should().Be(0);
        w.Advance(TimeSpan.FromMilliseconds(15));
        ticks.Should().Be(1);
        w.Advance(TimeSpan.FromMilliseconds(41));
        ticks.Should().Be(3);
        ticker.Start(TimeSpan.FromMilliseconds(50));
        w.Advance(TimeSpan.FromMilliseconds(200));
        ticks.Should().Be(4);
        ticker.IsRunning.Should().BeFalse();
        ticker.Start(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10));
        ticker.Stop();
        w.Advance(TimeSpan.FromMilliseconds(50));
        ticks.Should().Be(4);
        ticker.Start(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10));
        owner.Dispose();
        ticker.Start(TimeSpan.FromMilliseconds(10));
        w.Advance(TimeSpan.FromMilliseconds(50));
        ticks.Should().Be(4);
        ticker.IsRunning.Should().BeFalse();
    });

    [Fact]
    public void Component_states_reach_dragging() => TestWindow.Run(() =>
    {
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(node = Div().W(20).H(20).State(NodeStates.Dragging)));
        node.States.HasFlag(NodeStates.Dragging).Should().BeTrue();
    });
}
