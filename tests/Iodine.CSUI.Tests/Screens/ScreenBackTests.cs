using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Going back by a key, a button or a screen reader, who hears of it first, and where the focus goes.</summary>
public class ScreenBackTests
{
    static void On(PlatformConventions platform, Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = platform;
        test();
    });

    [Fact]
    public void A_back_button_goes_back_and_is_disabled_at_the_root() => On(PlatformConventions.IOS, () =>
    {
        var reasons = new List<ChangeReason>();
        var path = new ScreenPath<string>("A", "B") { OnChange = (_, ref d) => reasons.Add(d.Reason) };
        using var a = new App(path).Show(around: null, set: null, page: null);
        a.Dispose();
        ScreenStack<string> stack = null!;
        using var w = new TestWindow(() =>
        {
            stack = new ScreenStack<string>(path, static _ => Div().SizeFull());
            return Div().SizeFull().FlexCol().Children(stack.Back(Div().H(40).W(80).Label("Back")), stack.Host(Div().Flex1()));
        }, new Size(400, 800));
        w.Click(w.Get(Role.Button, "Back"));
        path.Current.Should().Be("A");
        reasons.Should().Equal(ChangeReason.ClosePress);
        w.Get(Role.Button, "Back").States.Should().HaveFlag(AccessStates.Disabled);
        w.Click(w.Get(Role.Button, "Back"));
        path.Current.Should().Be("A");
    });

    [Fact]
    public void Escape_goes_back_on_a_phone_and_not_on_a_desktop()
    {
        On(PlatformConventions.IOS, () => Presses(Key.Escape, Modifiers.None, goesBack: true, ChangeReason.EscapeKey));
        On(PlatformConventions.Android, () => Presses(Key.Escape, Modifiers.None, goesBack: true, ChangeReason.EscapeKey));
        On(PlatformConventions.MacOS, () => Presses(Key.Escape, Modifiers.None, goesBack: false));
        On(PlatformConventions.Windows, () => Presses(Key.Escape, Modifiers.None, goesBack: false));
    }

    [Fact]
    public void The_platforms_shortcut_goes_back()
    {
        On(PlatformConventions.IOS, () => Presses(Key.LeftBracket, Modifiers.Super, goesBack: true, ChangeReason.Keyboard));
        On(PlatformConventions.MacOS, () => Presses(Key.LeftBracket, Modifiers.Super, goesBack: true, ChangeReason.Keyboard));
        On(PlatformConventions.MacOS, () => Presses(Key.Left, Modifiers.Alt, goesBack: false));
        On(PlatformConventions.Windows, () => Presses(Key.Left, Modifiers.Alt, goesBack: true, ChangeReason.Keyboard));
        On(PlatformConventions.Linux, () => Presses(Key.Left, Modifiers.Alt, goesBack: true, ChangeReason.Keyboard));
        On(PlatformConventions.Windows, () => Presses(Key.Left, Modifiers.None, goesBack: false));
        On(PlatformConventions.Windows, () => Presses(Key.Right, Modifiers.Alt, goesBack: false));
        On(PlatformConventions.Windows, () => Presses(Key.Right, Modifiers.Alt, goesBack: true, ChangeReason.Keyboard, TextDirection.RightToLeft));
        On(PlatformConventions.Windows, () => Presses(Key.Left, Modifiers.Alt, goesBack: false, direction: TextDirection.RightToLeft));
    }

    static void Presses(Key key, Modifiers modifiers, bool goesBack, ChangeReason reason = default, TextDirection direction = TextDirection.LeftToRight)
    {
        ChangeReason? said = null;
        var path = new ScreenPath<string>("A", "B", "C") { OnChange = (_, ref d) => said = d.Reason };
        using var w = new TestWindow(() => Provide(ReadingDirection, direction, () =>
            new ScreenStack<string>(path, static _ => Div().SizeFull()).Host(Div().SizeFull())), new Size(400, 800));
        w.Window.Dispatch(new KeyDownEvent(key, modifiers)).Should().Be(goesBack);
        path.Current.Should().Be(goesBack ? "B" : "C");
        w.Window.Dispatch(new KeyDownEvent(key, modifiers, IsRepeat: true));
        path.Current.Should().Be(goesBack ? "B" : "C", "a key held goes back once");
        said.Should().Be(goesBack ? reason : null);
        path.PopToRoot();
        w.Window.Dispatch(new KeyDownEvent(key, modifiers)).Should().BeFalse("at the root the system may have it");
    }

    [Fact]
    public void Escape_goes_to_a_popup_and_to_a_field_first() => On(PlatformConventions.IOS, () =>
    {
        var open = Signal(false);
        var popup = new Popup(open) { Anchored = false, TakesFocus = true, Modality = PopupModal.TrapFocus };
        using var a = new App("A", "B").Show(s => Div().SizeFull().Children(
            Div().H(40).W(80).Role(Role.Button).Label("Open").Focusable().OnClick(_ => open.Value = true),
            popup.Portal(() => popup.Surface(Div().H(100).W(100), Role.Dialog))));
        a.Window.Click(a.Window.Get(Role.Button, "Open"));
        popup.Open.Should().BeTrue();
        a.Window.Key(Key.Escape);
        popup.Open.Should().BeFalse();
        a.Path.Current.Should().Be("B");
        a.Window.Key(Key.Escape);
        a.Path.Current.Should().Be("A");
    });

    [Fact]
    public void Under_a_dialog_the_shortcut_and_the_button_do_nothing() => On(PlatformConventions.Windows, () =>
    {
        var open = Signal(false);
        var popup = new Popup(open) { Anchored = false, TakesFocus = true, Modality = PopupModal.TrapFocus };
        using var a = new App("A", "B").Show(s => Div().SizeFull().Children(
            Div().H(40).W(80).Role(Role.Button).Label("Open").Focusable().OnClick(_ => open.Value = true),
            popup.Portal(() => popup.Surface(Div().Fixed().Top(200).Left(0).H(100).W(100), Role.Dialog))));
        a.Window.Click(a.Window.Get(Role.Button, "Open"));
        a.Window.Key(Key.Left, Modifiers.Alt);
        a.Path.Current.Should().Be("B");
        a.Window.Window.Dispatch(new MouseDownEvent(new(20, 250), MouseButton.Back));
        a.Window.Window.Dispatch(new MouseUpEvent(new(20, 250), MouseButton.Back));
        a.Path.Current.Should().Be("B");
    });

    [Fact]
    public void A_mouses_back_button_goes_back_and_presses_nothing() => On(PlatformConventions.Windows, () =>
    {
        int clicks = 0;
        using var a = new App("A", "B").Show(_ => Div().SizeFull().OnClick(_ => clicks++));
        a.Window.Window.Dispatch(new MouseDownEvent(new(20, 250), MouseButton.Forward));
        a.Window.Window.Dispatch(new MouseUpEvent(new(20, 250), MouseButton.Forward));
        a.Path.Current.Should().Be("B");
        a.Window.Window.Dispatch(new MouseDownEvent(new(20, 250), MouseButton.Back)).Should().BeTrue();
        a.Window.Window.Dispatch(new MouseUpEvent(new(20, 250), MouseButton.Back));
        a.Path.Current.Should().Be("A");
        clicks.Should().Be(0);
        SdlInput.Button(4).Should().Be(MouseButton.Back);
        SdlInput.Button(5).Should().Be(MouseButton.Forward);
    });

    [Fact]
    public void Of_two_stacks_side_by_side_the_one_with_the_focus_goes_back() => On(PlatformConventions.Windows, () =>
    {
        ScreenPath<string> left = new("a", "b"), right = new("a", "b");
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            Stack(left, "left"), Stack(right, "right")), new Size(800, 800));
        w.Click(w.Get(Role.Button, "left b"));
        w.Key(Key.Left, Modifiers.Alt);
        (left.Current, right.Current).Should().Be(("a", "b"));
        w.Key(Key.Left, Modifiers.Alt);
        (left.Current, right.Current).Should().Be(("a", "a"), "the focused one is at its root, so the other's turn");

        static Node Stack(ScreenPath<string> path, string name) => new ScreenStack<string>(path, s => Div().SizeFull().Child(
            Div().H(40).W(100).Role(Role.Button).Label($"{name} {s.Value}").Focusable().OnClick(_ => { }))).Host(Div().Flex1());
    });

    [Fact]
    public void A_stack_in_a_hidden_tab_does_not_go_back() => On(PlatformConventions.Windows, () =>
    {
        ScreenPath<string> first = new("a", "b"), second = new("a", "b");
        var tab = Signal(0);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            new ScreenStack<string>(first, _ => Div().SizeFull()).Host(Div().SizeFull().Hidden(() => tab.Value != 0)),
            new ScreenStack<string>(second, _ => Div().SizeFull()).Host(Div().SizeFull().Hidden(() => tab.Value != 1))), new Size(400, 800));
        w.Key(Key.Left, Modifiers.Alt);
        (first.Current, second.Current).Should().Be(("a", "b"));
        w.Key(Key.Left, Modifiers.Alt);
        second.Current.Should().Be("b");
        tab.Value = 1;
        w.Draw();
        w.Key(Key.Left, Modifiers.Alt);
        second.Current.Should().Be("a");
    });

    [Fact]
    public void Focus_goes_to_the_new_screen_and_comes_back_to_what_had_it() => On(PlatformConventions.IOS, () =>
    {
        using var a = new App("A").Show();
        a.Window.Click(a.Window.Get(Role.TextField, "Field of A"));
        var field = a.Window.Focused;
        a.Path.Push("B");
        a.Window.Draw();
        a.Window.Focused.Should().Be(a.Holder("B"), "as the push starts, so the keyboard goes away with it");
        a.Window.Get(Role.Group, "B").States.Should().HaveFlag(AccessStates.Focused);
        a.Settle();
        a.Window.Key(Key.Tab);
        a.Window.Focused.Should().Be(a.Window.Get(Role.Button, "Next of B").Node, "Tab goes on from there");
        a.Path.Pop();
        a.Window.Draw();
        a.Window.Focused.Should().Be(field);
        a.Settle();
        a.Window.Focused.Should().Be(field);
    });

    [Fact]
    public void A_screen_that_asks_for_focus_as_it_is_built_has_it() => On(PlatformConventions.IOS, () =>
    {
        Node wanted = default;
        using var a = new App("A");
        a.Show(s =>
        {
            var page = a.Plain(s);
            if (s.Value == "B")
            {
                wanted = page.Store.ChildrenOf(page).ElementAt(1);
                wanted.Focus();
            }

            return page;
        });
        a.Path.Push("B");
        a.Settle();
        a.Window.Focused.Should().Be(wanted);
    });

    [Fact]
    public void Focus_outside_the_stack_stays_there() => On(PlatformConventions.IOS, () =>
    {
        using var a = new App("A").Show(around: host => Div().SizeFull().FlexCol().Children(
            Div().H(40).W(80).Role(Role.Button).Label("Outside").Focusable().OnClick(_ => { }), host));
        a.Window.Click(a.Window.Get(Role.Button, "Outside"));
        a.Window.Get(Role.Button, "Outside").Node.Focus();
        a.Path.Push("B");
        a.Settle();
        a.Window.Get(Role.Button, "Outside").States.Should().HaveFlag(AccessStates.Focused);
    });

    [Fact]
    public void Only_the_screen_that_arrives_can_be_pressed_tabbed_to_or_read() => On(PlatformConventions.IOS, () =>
    {
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(60));
        a.Stack.IsMoving.Should().BeTrue();
        a.Window.Query(Role.Button, "Next of A").Should().BeNull();
        a.Window.Query(Role.Button, "Next of B").Should().NotBeNull();
        for (int i = 0; i < 6; i++)
        {
            a.Window.Key(Key.Tab);
            a.Window.Focused.Store.Within(a.Window.Focused.Id, a.Holder("A").Id).Should().BeFalse();
        }

        a.Settle();
    });

    [Fact]
    public void Focus_that_was_let_go_of_does_not_come_back() => On(PlatformConventions.IOS, () =>
    {
        using var a = new App("A").Show();
        a.Window.Click(a.Window.Get(Role.TextField, "Field of A"));
        var field = a.Window.Focused;
        a.Path.Push("B");
        a.Settle();
        a.Path.Pop();
        a.Settle();
        a.Window.Focused.Should().Be(field);
        a.Window.Window.ClearFocus();
        a.Path.Push("B");
        a.Settle();
        a.Path.Pop();
        a.Settle();
        a.Window.Focused.Should().Be(a.Holder("A"), "the person had closed the keyboard");
    });

    [Theory, InlineData(false), InlineData(true)]
    public void Focus_on_a_bars_back_button_goes_to_the_root_when_the_button_has_no_more_to_do(bool barLast) => On(PlatformConventions.Windows, () =>
    {
        using var a = new App("A", "B", "C");
        a.Window = new TestWindow(() =>
        {
            a.Stack = new ScreenStack<string>(a.Path, s => a.Pages[s.Value] = Div().SizeFull());
            var host = barLast ? a.Stack.Host(Div().Flex1()) : default;
            var back = a.Stack.Back(Div().H(40).W(80).Label("Back"));
            return Div().SizeFull().FlexCol().Children(back, barLast ? host : a.Stack.Host(Div().Flex1()));
        }, new Size(400, 800));
        a.Window.Draw();
        var button = a.Window.Get(Role.Button, "Back").Node;
        button.Focus();
        a.Window.Key(Key.Enter);
        a.Window.Advance(TimeSpan.FromSeconds(1));
        a.Path.Current.Should().Be("B");
        a.Window.Focused.Should().Be(button, "it can go back once more");
        a.Window.Key(Key.Enter);
        a.Window.Advance(TimeSpan.FromSeconds(1));
        a.Path.Current.Should().Be("A");
        a.Window.Focused.Should().Be(a.Holder("A"));
    });

    [Fact]
    public void Focus_asked_for_on_a_screen_that_leaves_waits_there_until_the_person_is_back() => On(PlatformConventions.IOS, () =>
    {
        using var a = new App("A").Show();
        a.Window.Draw();
        var field = a.Window.Get(Role.TextField, "Field of A").Node;
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(60));
        field.Focus();
        a.Window.Focused.Should().Be(a.Holder("B"), "the person is on their way to B");
        a.Settle();
        a.Window.Focused.Should().Be(a.Holder("B"));
        a.Path.Pop();
        a.Settle();
        a.Window.Focused.Should().Be(field);
    });
}
