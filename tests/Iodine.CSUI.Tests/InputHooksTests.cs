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
    // ---------------------------------------------------------------- release

    [Fact]
    public void The_nodes_a_press_went_through_hear_its_release_wherever_the_pointer_is() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node inner = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            Div().W(100).H(100).OnMouseUp(_ => heard.Add("outer")).Child(inner = Div().W(50).H(50).OnMouseUp(_ => heard.Add("inner"))),
            other = Div().W(100).H(100).OnMouseUp(_ => heard.Add("other"))));
        w.Press(inner).Hover(other).Release();
        Assert.Equal(["inner", "outer"], heard);   // innermost first; not the node it was let go over
        heard.Clear();
        w.Click(other);
        Assert.Equal(["other"], heard);
        heard.Clear();
        w.Release();                                // no press: nothing to hear
        Assert.Empty(heard);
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
        Assert.Equal(1, ups);
    });

    // ---------------------------------------------------------------- wheel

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
        Assert.Equal(1, heard);
        Assert.Equal(0, view.ScrollOffset.Y);       // taken: the view did not scroll
        take = false;
        w.Wheel(view, 50);
        Assert.Equal(2, heard);
        Assert.Equal(50, view.ScrollOffset.Y);      // passed on
    });

    // ---------------------------------------------------------------- edits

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
        Assert.Equal(("a", 1, 1, "b", EditSource.Typing), asked[^1]);
        w.Key(Key.Backspace);
        Assert.Equal(("ab", 1, 2, "", EditSource.Erasing), asked[^1]);
        w.Host.ClipboardText = "xyz";
        w.Key("secondary-v");
        Assert.Equal(EditSource.Paste, asked[^1].Source);
        w.Key("secondary-z");
        Assert.Equal(EditSource.Undo, asked[^1].Source);
        w.Key("secondary-shift-z");
        Assert.Equal(EditSource.Redo, asked[^1].Source);
        w.Key("secondary-a").Key("secondary-x");
        Assert.Equal(("axyz", 0, 4, "", EditSource.Cut), asked[^1]);
        Assert.Equal("", field.Text);

        refuse = true;
        w.Type("q");
        Assert.Equal("", field.Text);              // refused: nothing changes
        w.Key("secondary-z");                      // undo refused: the cut stays undoable
        Assert.Equal("", field.Text);
        refuse = false;
        w.Key("secondary-z");
        Assert.Equal("axyz", field.Text);
        Assert.Equal(EditSource.Undo, asked[^1].Source);
    });

    [Fact]
    public void Edit_filters_add_up_and_each_must_accept() => TestWindow.Run(() =>
    {
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField().W(200).H(24)
            .FilterEdits((_, _, _, insert, _) => !insert.Contains('x'))
            .FilterEdits((_, _, _, insert, _) => !insert.Contains('y'))));
        w.Click(field).Type("axbyc");
        Assert.Equal("abc", field.Text);
    });

    [Fact]
    public void A_text_change_listener_hears_each_edit_in_place_but_not_text_set_from_code() => TestWindow.Run(() =>
    {
        var heard = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = TextField().W(200).H(24).OnTextChange(t => heard.Add(t.ToString()))));
        w.Click(field).Type("hi");
        Assert.Equal(["h", "hi"], heard);
        w.Key("secondary-z");
        Assert.Equal("", heard[^1]);
        field.Text = "set";
        Assert.Equal(3, heard.Count);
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
                return source != EditSource.Composition || !insert.IsEmpty;   // keep the selection composing begins over
            })));
        w.Click(field);
        field.Select(1, 2);
        w.Window.Dispatch(new CompositionEvent("x", 1, 0));
        Assert.Equal("abc", field.Text);   // the text in progress shows in place of the selection, but isn't text yet
        w.Draw();
        Assert.Equal("abc", w.Get(Role.TextField).Value);
        w.Window.Dispatch(new CompositionEvent(""));
        Assert.Equal("abc", field.Text);   // dropped: the selection is back
        Assert.Equal((1, 2), (Math.Min(field.Selection.Anchor, field.Selection.Caret), Math.Max(field.Selection.Anchor, field.Selection.Caret)));
        w.Window.Dispatch(new CompositionEvent("y", 1, 0));
        w.Window.Dispatch(new TextInputEvent(new System.Text.Rune('Y')));
        Assert.Equal("aYc", field.Text);
        Assert.Equal(("abc", 1, 2, "Y", EditSource.Typing), seen[^1]);   // one edit: the selection replaced by the result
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
        Assert.Equal([Key.Up, Key.Down], keys);
    });

    // ---------------------------------------------------------------- focus

    [Fact]
    public void Pressing_a_node_that_keeps_focus_leaves_it_where_it_was() => TestWindow.Run(() =>
    {
        Node field = default, keeps = default, plain = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            field = TextField().W(100).H(24),
            keeps = Div().W(24).H(24).KeepsFocus().Child(Div().W(10).H(10)),
            plain = Div().W(24).H(24)));
        w.Click(field);
        Assert.True(field.IsFocused);
        w.Click(keeps);
        Assert.True(field.IsFocused);
        w.Click(plain);
        Assert.False(field.IsFocused);
    });

    // ---------------------------------------------------------------- tickers

    [Fact]
    public void A_ticker_ticks_after_its_delay_then_every_period_and_starts_over_when_started_again() => TestWindow.Run(() =>
    {
        int ticks = 0;
        Ticker ticker = null!;
        var owner = Root(o => { ticker = UI.Ticker(() => ticks++); return o; });
        using var w = new TestWindow(() => Div().SizeFull());
        ticker.Start(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(20));
        Assert.True(ticker.IsRunning);
        w.Advance(TimeSpan.FromMilliseconds(90));
        Assert.Equal(0, ticks);
        w.Advance(TimeSpan.FromMilliseconds(15));
        Assert.Equal(1, ticks);
        w.Advance(TimeSpan.FromMilliseconds(41));
        Assert.Equal(3, ticks);
        ticker.Start(TimeSpan.FromMilliseconds(50));   // once, after 50 ms
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(4, ticks);
        Assert.False(ticker.IsRunning);
        ticker.Start(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10));
        ticker.Stop();
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(4, ticks);
        ticker.Start(TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10));
        owner.Dispose();                               // its owner gone: it stops for good
        ticker.Start(TimeSpan.FromMilliseconds(10));
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(4, ticks);
        Assert.False(ticker.IsRunning);
    });

    [Fact]
    public void Component_states_reach_dragging() => TestWindow.Run(() =>
    {
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(node = Div().W(20).H(20).State(NodeStates.Dragging)));
        Assert.True(node.States.HasFlag(NodeStates.Dragging));
    });
}
