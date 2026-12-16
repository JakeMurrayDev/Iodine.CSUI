using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class FreedNodeTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static bool Hovered(Node node) => (node.States & NodeStates.Hover) != 0;

    [Fact]
    public void A_node_says_what_it_is() => TestWindow.Run(() =>
    {
        Node words = default, named = default, longer = default, button = default, box = default, gone = default;
        var shown = Signal(true);
        using var w = new TestWindow(() => box = Div().Children(
            words = Text("Copied."),
            named = Text("12").Label("Twelve"),
            longer = Text("We are a quarter of a mile south of the breakwater."),
            button = Div().Role(Role.Button).Label("Send")).Show(() => shown.Value, () => gone = Div()), new Size(300, 300));
        new[] { words, named, longer, button, box, default }.Select(static n => $"{n}").Should().Equal(
            "text \"Copied.\"", "text \"Twelve\"", "text \"We are a quarter of a mile south of the…\"", "Button \"Send\"", "box", "no node");
        shown.Value = false;
        w.Draw();
        $"{gone}".Should().Be("a freed node");
    });

    [Fact]
    public void Focus_watches_only_the_node_that_has_it_and_lets_go_when_that_node_is_freed() => TestWindow.Run(() =>
    {
        var items = Signal(Enumerable.Range(0, 20).ToArray());
        Node list = default;
        using var w = new TestWindow(() => list = Div().Label("Items").Focusable().FlexCol()
            .For(() => items.Value, i => Div().H(20).Focusable().Label("Item " + i)));
        var store = list.Store;
        int before = store.WatchCount;
        for (int i = 0; i < 20; i++)
        {
            w.Click(w.GetByText("Item " + i));
        }

        store.WatchCount.Should().Be(before + 1, "focus watches the node that has it, not every node that had it");
        w.Window.Focused.Should().Be(w.GetByText("Item 19").Node);

        items.Set([.. items.Peek()[..19]]);
        w.Draw();
        w.Window.Focused.Should().Be(list, "focus moves to the nearest node it was within when its node is freed");
        store.WatchCount.Should().Be(before + 1);

        w.Window.ClearFocus();
        store.WatchCount.Should().Be(before);
    });

    [Fact]
    public void A_default_node_says_it_was_never_made_and_a_freed_one_that_it_is_gone() => TestWindow.Run(() =>
    {
        Node made = default;
        using (var w = new TestWindow(() => Div().Child(made = Div())))
        {
            Node none = default;
            FluentActions.Invoking(() => none.P(1)).Should().ThrowExactly<InvalidOperationException>().WithMessage("*never made*");
            FluentActions.Invoking(() => Div().Children(Div(), none)).Should().ThrowExactly<InvalidOperationException>().WithMessage("*leave an optional child out*");
        }

        FluentActions.Invoking(() => made.P(1)).Should().ThrowExactly<ObjectDisposedException>();
    });

    [Fact]
    public void A_modal_layer_freed_while_on_is_taken_off_and_the_pointer_reaches_the_rest() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        Node outside = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(20).Children(
            outside = Div().W(100).H(40).Label("Outside").Hover(s => s.Bg(Rgba.Black)),
            Div().Show(() => shown.Value, () => Div().W(50).H(50).Label("Sheet").Modal(() => ModalMode.BlockPointer))));
        w.Hover(outside);
        Hovered(outside).Should().BeFalse("the layer keeps the pointer from the rest of the window");

        shown.Set(false);
        w.Draw();
        Hovered(outside).Should().BeTrue("once the layer is freed, the pointer reaches what is under it, though it hasn't moved");
        outside.Store.HasModals.Should().BeFalse();
    });

    [Fact]
    public void A_group_whose_open_tooltip_is_freed_cools_down_as_if_it_had_closed() => TestWindow.Run(() =>
    {
        var group = new TooltipGroup();
        var first = new Tooltip { Group = group };
        var second = new Tooltip { Group = group };
        var shown = Signal(true);
        Node firstTrigger = default, secondTrigger = default, far = default;
        using var w = new TestWindow(() => Div().SizeFull().P(200).FlexRow().Gap(40).ItemsStart().Children(
            Div().Show(() => shown.Value, () => Div().Children(
                first.Trigger(firstTrigger = Div().W(80).H(30).Label("Save").Focusable()),
                first.Portal(() => first.Positioner(Div()).Child(first.Popup(Div().W(120).H(40)))))),
            second.Trigger(secondTrigger = Div().W(80).H(30).Label("Open").Focusable()),
            second.Portal(() => second.Positioner(Div()).Child(second.Popup(Div().W(100).H(30)))),
            Div().W(300),
            far = Div().W(40).H(40).Label("Far")));
        w.Hover(firstTrigger).Advance(Ms(650));
        first.Open.Should().BeTrue();

        shown.Set(false);
        w.Draw();
        w.Hover(far).Advance(Ms(500)).Hover(secondTrigger);
        second.Open.Should().BeFalse("the group's open tooltip went with its popup, so the group cooled down and the next one waits");
        w.Advance(Ms(650));
        second.Open.Should().BeTrue();
    });
}
