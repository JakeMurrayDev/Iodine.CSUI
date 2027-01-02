using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Tooltips given with <see cref="NodeExtensions.Tooltip(Node, TooltipStyle, string)"/>: the node stays as it is, its window has
/// one tooltip, made late, which goes to the node the pointer rests on, and it is there as if the node had it itself.
/// </summary>
public class TooltipTests
{
    static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(300), Short = TimeSpan.FromMilliseconds(100);

    static readonly TooltipStyle Plain = new(static tip => Div().P(4).Label("tip").Child(Text(() => tip.Text))) { Delay = Rest };

    static Node Box(string name) => Div().Size(40).FlexNone().Label(name).Role(Role.Button);

    static TestWindow Row(params Func<Node>[] nodes) =>
        new(() => Div().SizeFull().P(100).FlexRow().ItemsStart().Children([.. nodes.Select(static n => n())]));

    static string? Shown(TestWindow w) => w.Window.Tips is { } tips ? tips.Said : null;

    [Fact]
    public void It_opens_after_a_rest_goes_to_the_next_node_at_once_and_closes_as_the_pointer_leaves() => TestWindow.Run(() =>
    {
        int asked = 0;
        Node a = default, b = default;
        using var w = Row(() => a = Box("a").Tooltip(Plain, () => { asked++; return "first"; }), () => b = Box("b").Tooltip(Plain, "second"));
        w.Window.Tips.Should().BeNull("nothing is made before the pointer comes");
        w.Hover(a).Advance(Short);
        asked.Should().Be(0, "nothing is worked out before it opens");
        Shown(w).Should().BeNull();
        w.Advance(Rest);
        Shown(w).Should().Be("first");
        a.NextSibling.Should().NotBe(b, "it is in the tree just after its node");
        w.Hover(b);
        Shown(w).Should().Be("second");
        w.GetByText("second").Bounds.Bottom.Should().BeLessThanOrEqualTo(b.WindowPosition.Y);
        w.Hover(new Point(600, 600)).Advance(Rest);
        Shown(w).Should().BeNull();
        a.NextSibling.Should().Be(b);
        b.NextSibling.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void Its_words_follow_what_they_read_and_without_any_there_is_none() => TestWindow.Run(() =>
    {
        var words = Signal("");
        Node a = default, b = default;
        using var w = Row(() => a = Box("a").Tooltip(Plain, () => words.Value), () => b = Box("b").Tooltip(Plain, "other"));
        w.Hover(a).Advance(Rest * 2);
        Shown(w).Should().BeNull();
        words.Value = "one";
        w.Hover(new Point(600, 600)).Hover(a).Advance(Rest * 2);
        Shown(w).Should().Be("one");
        words.Value = "two";
        w.Draw();
        Shown(w).Should().Be("two");
        words.Value = "";
        w.Draw().Draw();
        Shown(w).Should().BeNull();
        w.Hover(b).Advance(Rest * 2);
        Shown(w).Should().Be("other");
        w.Hover(a).Draw();
        Shown(w).Should().BeNull("the node it went to has nothing to say");
    });

    [Fact]
    public void The_inner_of_two_shows_and_a_disabled_node_shows_none() => TestWindow.Run(() =>
    {
        Node outer = default, inner = default, off = default;
        using var w = Row(
            () => outer = Div().P(30).Tooltip(Plain, "outer").Children(
                inner = Box("inner").Tooltip(Plain, "inner"), off = Box("off").Disabled(static () => true).Tooltip(Plain, "off")));
        w.Hover(inner).Advance(Rest * 2);
        Shown(w).Should().Be("inner");
        w.Hover(off).Advance(Rest * 2);
        Shown(w).Should().Be("outer");
    });

    [Fact]
    public void The_keyboard_opens_it_and_Escape_closes_it_before_the_popover_it_is_in() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        Node inside = default;
        using var w = Popover(open, () => inside = Box("inside").Focusable().Tooltip(Plain, "about it"));
        open.Value = true;
        w.Draw().Tab();
        if (!inside.IsFocused)
        {
            w.Tab();
        }

        inside.IsFocused.Should().BeTrue();
        Shown(w).Should().Be("about it");
        w.Key(Key.Escape);
        Shown(w).Should().BeNull();
        open.Value.Should().BeTrue();
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
    });

    static TestWindow Popover(Signal<bool> open, Func<Node> content) => new(() =>
    {
        var popup = new Popup(open) { TakesFocus = true };
        var trigger = Box("trigger").Focusable();
        popup.AddTrigger(trigger);
        return Div().SizeFull().P(200).FlexRow().ItemsStart().Child(trigger.FollowedBy(
            popup.Portal(() => popup.Positioner(Div()).Child(popup.Surface(Div().P(60), Role.Dialog).Child(content())))));
    });

    [Fact]
    public void A_press_on_it_is_a_press_in_the_popover_that_holds_its_node() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        Node inside = default;
        using var w = Popover(open, () => inside = Box("inside").Tooltip(Plain, "about it"));
        w.Draw().Hover(inside).Advance(Rest * 2);
        Shown(w).Should().Be("about it");
        var tip = w.GetByText("about it");
        w.Hover(tip).Advance(Short);
        Shown(w).Should().Be("about it", "the pointer may go onto it");
        w.Click(tip);
        open.Value.Should().BeTrue();
        w.Click(new Point(5, 5));
        open.Value.Should().BeFalse();
    });

    [Fact]
    public void It_is_built_for_the_contexts_of_its_node() => TestWindow.Run(() =>
    {
        var place = new Context<string>("nowhere");
        var style = new TooltipStyle(tip => Div().Label(place.Value).Child(Text(() => tip.Text))) { Delay = Rest };
        Node a = default, b = default, c = default;
        using var w = Row(
            () => Provide(place, "here", () => a = Box("a").Tooltip(style, () => "a " + place.Value)),
            () => Provide(place, "there", () => Div().Children(b = Box("b").Tooltip(style, () => "b " + place.Value), c = Box("c").Tooltip(style, "c"))));
        w.Hover(a).Advance(Rest * 2);
        Shown(w).Should().Be("a here");
        w.Hover(b).Draw();
        Shown(w).Should().Be("b there");
        var box = b.NextSibling;
        w.Hover(c).Draw();
        Shown(w).Should().Be("c");
        c.NextSibling.Should().Be(box, "it goes from node to node");
    });

    [Fact]
    public void It_goes_with_its_node_and_the_next_one_still_opens() => TestWindow.Run(() =>
    {
        var there = Signal(true);
        Node a = default, b = default;
        using (var w = new TestWindow(() => Div().SizeFull().P(100).FlexRow().ItemsStart().Children(
            b = Box("b").Tooltip(Plain, "b"),
            Div().Show(() => there.Value, () => a = Box("a").Tooltip(Plain, "a")))))
        {
            w.Hover(a).Advance(Rest * 2);
            Shown(w).Should().Be("a");
            there.Value = false;
            w.Draw();
            Shown(w).Should().BeNull();
            w.Window.CheckInvariants();
            w.Hover(b).Advance(Rest * 2);
            Shown(w).Should().Be("b");
        }

        UiStore.Current.FollowerCount.Should().Be(0);
        UiStore.Current.HasTips.Should().BeFalse();
        UiStore.Current.Tree.LiveCount.Should().Be(0);
    });

    [Fact]
    public void It_closes_as_its_row_of_a_virtual_list_is_put_aside() => TestWindow.Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Child(
            list = VirtualList(static () => Enumerable.Range(0, 500).ToArray(), 30, static r => Div().H(30).Tooltip(Plain, () => "row " + r.Item)).H(200).W(200)));
        w.Draw().Hover(new Point(150, 110)).Advance(Rest * 2);
        Shown(w).Should().Be("row 0");
        w.Wheel(list, -3000).Advance(Short);
        Shown(w).Should().NotBe("row 0");
        w.Window.CheckInvariants();
    });

    [Fact]
    public void The_root_of_a_window_and_a_node_in_a_dialog_can_have_one() => TestWindow.Run(() =>
    {
        using (var w = new TestWindow(static () => Div().Tooltip(Plain, "the page"), new Size(300, 300)))
        {
            w.Hover(new Point(150, 150)).Advance(Rest * 2);
            Shown(w).Should().Be("the page");
        }

        Node inside = default;
        var open = Signal(true);
        using var d = new TestWindow(() =>
        {
            var dialog = new Popup(open) { Anchored = false, Modality = PopupModal.Modal, TakesFocus = true };
            return Div().SizeFull().Child(dialog.Portal(() => dialog.Viewport(Div().P(100)).Child(
                dialog.Surface(Div().P(50), Role.Dialog).Child(inside = Box("inside").Tooltip(Plain, "in it")))));
        });
        d.Draw().Hover(inside).Advance(Rest * 2);
        Shown(d).Should().Be("in it");
        d.GetByText("in it").Should().NotBeNull("assistive technology reaches it too");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_closes_once_its_node_is_hidden_or_disabled(bool disabled) => TestWindow.Run(() =>
    {
        var off = Signal(false);
        Node a = default, b = default;
        using var w = Row(
            () => Div().Hidden(() => !disabled && off.Value).Disabled(() => disabled && off.Value).Child(a = Box("a").Focusable().Tooltip(Plain, "a")),
            () => b = Box("b").Tooltip(Plain, "b"));
        w.Hover(a).Advance(Rest * 2);
        Shown(w).Should().Be("a");
        off.Value = true;
        w.Draw().Draw();
        Shown(w).Should().BeNull("the pointer is still");
        w.Hover(b).Advance(Rest * 2);
        Shown(w).Should().Be("b");
        off.Value = false;
        w.Hover(new Point(600, 600)).Advance(Rest).Tab();
        Shown(w).Should().Be("a", "the keyboard opens it");
        off.Value = true;
        w.Draw().Draw();
        Shown(w).Should().BeNull();
    });

    [Fact]
    public void Focus_on_a_node_to_scroll_to_shows_its_tooltip_and_a_disabled_one_shows_none() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Child(view = Div().H(100).W(200).FlexCol().OverflowYScroll().Children(
            Box("first").Focusable(), Div().H(300).FlexNone(), Box("far").Focusable().Tooltip(Plain, "far"),
            Box("off").Focusable().FocusableWhenDisabled().Disabled(static () => true).Tooltip(Plain, "off"))));
        w.Draw().Tab().Tab().Draw().Draw();
        w.Tree.Focus!.Name.Should().Be("far");
        Shown(w).Should().Be("far");
        w.Wheel(view, -300).Draw().Draw();
        Shown(w).Should().BeNull("it is scrolled out of sight");
        w.Tab().Draw();
        w.Tree.Focus!.Name.Should().Be("off");
        Shown(w).Should().BeNull();
    });

    [Fact]
    public void A_keymaps_binding_to_show_follows_the_keymap() => TestWindow.Run(() =>
    {
        var map = new Keymap();
        Node a = default;
        using var w = Row(() => a = Box("a"));
        w.Window.Keymap = map;
        var keys = Memo(() => a.BindingFor(new Open("x"))?.ToString() ?? "none");
        string seen = "";
        Effect(() => seen = keys.Value);
        seen.Should().Be("none");
        map.Bind("f2", new Open("y")).Bind("f3", new Open("x"), "Editor");
        seen.Should().Be("F3");
        map.Bind("f4", new Open("x"));
        seen.Should().Be("F4", "one that applies everywhere comes first");
        map.Load("""[ { "bindings": { "f4": null } } ]""");
        seen.Should().Be("F3", "a keymap file took the other away");
        map.Unbind("f3", "Editor");
        seen.Should().Be("none");
        w.Window.Keymap = new Keymap().Bind("f6", new Open("x"));
        seen.Should().Be("F6");
    });

    /// <summary>What is built while the window shows reads its keymap before it is in the window.</summary>
    [Fact]
    public void A_keymaps_binding_shows_in_what_is_built_later() => TestWindow.Run(() =>
    {
        var shown = Signal(false);
        int reads = 0;
        Node Hint(string name)
        {
            var hint = Div();
            return hint.Child(Text(() =>
            {
                reads++;
                return $"{name} {hint.BindingFor(new Open("x"))?.ToString() ?? "none"}";
            }));
        }

        Node root = default;
        using var w = new TestWindow(() => root = Div().SizeFull().Child(Hint("first")).Show(() => shown.Value, () => Div().Child(Hint("later"))));
        w.Window.Keymap = new Keymap().Bind("f2", new Open("x"));
        w.Draw();
        w.GetByText("first F2").Should().NotBeNull();
        shown.Value = true;
        w.Draw();
        w.GetByText("later F2").Should().NotBeNull();
        int settled = reads;
        w.Draw();
        reads.Should().Be(settled);
        w.Window.Keymap = new Keymap().Bind("f6", new Open("x"));
        w.Draw();
        w.GetByText("first F6").Should().NotBeNull();
        w.GetByText("later F6").Should().NotBeNull();

        var apart = Hint("apart");
        settled = reads;
        w.Draw().Draw();
        reads.Should().Be(settled, "a node in no window asks for nothing");
        root.Child(apart);
        w.Draw();
        w.GetByText("apart F6").Should().NotBeNull();
    });

    sealed record Open(string Name);

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        const int Count = 365;

        static TestWindow Chart(bool tips) => new(() => Div().SizeFull().P(100).FlexRow().Children(
            [.. Enumerable.Range(0, Count).Select(i => tips ? Div().H(100).Flex1().Tooltip(Plain, "tip") : Div().H(100).Flex1())]));

        static (long Bytes, int Nodes) Built(bool tips)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            using var w = Chart(tips);
            w.Draw();
            return (GC.GetAllocatedBytesForCurrentThread() - before, UiStore.Current.Tree.LiveCount);
        }

        /// <summary>A tooltip that hasn't opened is a small object in a table: no node, effect, signal or window handler.</summary>
        [Fact]
        public void A_tooltip_costs_next_to_nothing_until_it_opens() => TestWindow.Run(() =>
        {
            Built(false);
            Built(true);
            var without = Built(false);
            var with = Built(true);
            with.Nodes.Should().Be(without.Nodes);
            ((with.Bytes - without.Bytes) / Count).Should().BeLessThan(400);
        });

        /// <summary>The pointer going from bar to bar of a chart, with a tooltip open or about to, allocates nothing.</summary>
        [Theory]
        [InlineData("cross", 5), InlineData("rest", 400)]
        public void Going_over_nodes_with_tooltips_allocates_nothing(string scenario, int rest) => TestWindow.Run(() =>
        {
            using var w = Chart(true);
            w.Draw();
            Action<int> step = i => w.Hover(new Point(110 + i * 7 % 900, 150)).Advance(TimeSpan.FromMilliseconds(rest));
            long bytes = Allocation.Steady(step, 400, 400);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 400 steps");
        });

        /// <summary>Opening one builds its box again, and allocates no more than what the style's own functions capture.</summary>
        [Fact]
        public void Opening_and_closing_one_allocates_only_what_its_style_captures() => TestWindow.Run(() =>
        {
            using var w = Chart(true);
            w.Draw();
            Action<int> step = i => w.Hover(i % 2 == 0 ? new Point(110 + i * 7 % 900, 150) : new Point(600, 600)).Advance(TimeSpan.FromMilliseconds(400));
            (Allocation.Steady(step, 400, 400) / 200).Should().BeLessThanOrEqualTo(88);
        });
    }
}
