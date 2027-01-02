using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Tests;

/// <summary>On a Mac a click with Control held is a right click: it opens menus, and neither presses, selects nor moves the focus.</summary>
public class ControlClickTests
{
    static void On(PlatformConventions conventions, Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = conventions;
        test();
    });

    static ContextMenu<string> MenuOf(params string[] keys) => new(new ListCollection<string, string>(() => keys, static s => s, static s => s));

    [Theory]
    [InlineData(PlatformKind.MacOS, true)]
    [InlineData(PlatformKind.IOS, true)]
    [InlineData(PlatformKind.Windows, false)]
    [InlineData(PlatformKind.Linux, false)]
    public void It_opens_a_menu_the_app_draws_and_presses_nothing(PlatformKind platform, bool opens) => On(PlatformConventions.For(platform), () =>
    {
        int clicks = 0;
        Node area = default, field = default;
        var menu = MenuOf("Copy");
        using var w = new TestWindow(() => Div().SizeFull().Children(
            menu.Trigger(area = Div().W(300).H(200).Focusable().OnClick(_ => clicks++)),
            field = Div().W(50).H(20).Focusable(),
            menu.Popover(() => Div().W(100).Child(menu.Item(Div().H(30).Child(Text("Copy")), "Copy")))));
        field.Focus();

        w.Click(new Point(200, 100), modifiers: Modifiers.Control);

        menu.Open.Should().Be(opens);
        clicks.Should().Be(opens ? 0 : 1);
        if (!opens)
        {
            w.Focused.Should().Be(area);
        }
    });

    [Theory]
    [InlineData(PlatformKind.MacOS, true)]
    [InlineData(PlatformKind.Windows, false)]
    public void It_opens_a_menu_the_system_draws(PlatformKind platform, bool opens) => On(PlatformConventions.For(platform), () =>
    {
        int clicks = 0;
        Node area = default, field = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            area = Div().W(300).H(200).Focusable().OnClick(_ => clicks++).NativeContextMenu(new NativeMenu("", NativeMenuItem.Run("Open", static () => { }))),
            field = Div().W(50).H(20).Focusable()));
        field.Focus();

        w.Click(new Point(200, 100), modifiers: Modifiers.Control);

        w.Host.Menus.Count.Should().Be(opens ? 1 : 0);
        clicks.Should().Be(opens ? 0 : 1);
        w.Focused.Should().Be(opens ? field : area);
    });

    [Fact]
    public void The_button_is_the_secondary_one_until_it_comes_up_whether_or_not_Control_is_still_held() => On(PlatformConventions.MacOS, () =>
    {
        var heard = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull()
            .OnClick(_ => heard.Add("click"))
            .OnMouseDown(d => heard.Add($"down {d.Button} {d.Modifiers}"))
            .OnMouseUp(u => heard.Add($"up {u.Button} {u.Modifiers}")));

        w.Press(new Point(50, 50), modifiers: Modifiers.Control).Release();
        w.Press(new Point(50, 50)).Release(modifiers: Modifiers.Control);

        heard.Should().Equal("down Right Control", "up Right None", "down Left None", "up Left Control", "click");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_the_system_has_judged_at_the_click_isnt_judged_again_by_the_keys_held_later(bool judged) => On(PlatformConventions.MacOS, () =>
    {
        var heard = new List<string>();
        var host = new OpenedWindowTests.Stand { JudgesClicks = judged };
        using var content = SignalWindow.Mount(host, () => Div().SizeFull().OnMouseDown(d => heard.Add($"down {d.Button}")).OnMouseUp(u => heard.Add($"up {u.Button}")));
        content.Draw();
        void Click(MouseButton button, PointerKind by)
        {
            content.Dispatch(new MouseDownEvent(new Point(9, 9), button, Modifiers.Control, 1, by));
            content.Dispatch(new MouseUpEvent(new Point(9, 9), button, Modifiers.Control, by));
        }

        Click(MouseButton.Left, PointerKind.Mouse);
        heard.Should().Equal(judged ? ["down Left", "up Left"] : ["down Right", "up Right"]);
        heard.Clear();
        Click(MouseButton.Right, PointerKind.Mouse);
        Click(MouseButton.Left, PointerKind.Pen);
        heard.Should().Equal(["down Right", "up Right", "down Right", "up Right"], "the system judges no pen");
    });

    [Fact]
    public void In_a_Macs_window_the_system_judges()
    {
        var window = (IOpenWindow)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlatformWindow));
        window.JudgesClicks.Should().Be(OperatingSystem.IsMacOS());
    }

    [Fact]
    public void A_press_whose_release_went_elsewhere_leaves_the_next_one_as_it_is() => On(PlatformConventions.MacOS, () =>
    {
        int clicks = 0;
        using var w = new TestWindow(() => Div().SizeFull().OnClick(_ => clicks++));
        w.Press(new Point(50, 50), modifiers: Modifiers.Control);
        w.Window.Dispatch(new WindowFocusEvent(false));
        w.Window.Dispatch(new WindowFocusEvent(true));

        w.Click(new Point(50, 50));

        clicks.Should().Be(1);
    });

    [Fact]
    public void It_leaves_a_fields_caret_and_selection_where_they_are() => On(PlatformConventions.MacOS, () =>
    {
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(field = TextField(Signal("some words to select")).W(300)));
        field.Focus();
        w.Key("secondary-a");

        w.Click(field, modifiers: Modifiers.Control).Key("secondary-c");

        w.Host.ClipboardText.Should().Be("some words to select");
    });

    [Theory]
    [InlineData(PointerKind.Touch)]
    [InlineData(PointerKind.Pen)]
    public void A_finger_and_what_presses_as_one_have_no_secondary_button(PointerKind by) => On(PlatformConventions.IOS, () =>
    {
        int clicks = 0;
        using var w = new TestWindow(() => Div().SizeFull().OnClick(_ => clicks++)) { PointerKind = by };
        w.Click(new Point(50, 50), modifiers: Modifiers.Control);
        clicks.Should().Be(1);
    });

    [Theory]
    [InlineData(PlatformKind.MacOS, true)]
    [InlineData(PlatformKind.Windows, false)]
    public unsafe void SDL_is_told_before_it_starts_by_the_conventions_the_app_follows(PlatformKind platform, bool on) => On(PlatformConventions.For(platform), () =>
    {
        Platform.SetHints();

        fixed (byte* hint = SDL_HINT_MAC_CTRL_CLICK_EMULATE_RIGHT_CLICK)
        {
            ((bool)SDL_GetHintBoolean(hint, !on)).Should().Be(on, "SDL knows from the click itself whether Control was down, where the window may not have heard of the key");
        }
    });
}
