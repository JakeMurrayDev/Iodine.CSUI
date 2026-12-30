using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Popups built in a part of the window that is inert: one that shows over the window has to work.</summary>
public class InertPopupTests
{
    static readonly Size s_window = new(600, 400);

    static readonly string[] s_kinds = ["dialog", "alert", "drawer", "drawer on a spring", "popover", "modal popover"];

    public static TheoryData<string, bool> Popups()
    {
        var all = new TheoryData<string, bool>();
        foreach (string kind in s_kinds)
        {
            all.Add(kind, true);
            all.Add(kind, false);
        }

        return all;
    }

    static Node Content(Action pressed, Signal<string> text) => Div().W(200).H(120).FlexCol().Children(
        Div().W(80).H(30).Role(Role.Button).Label("Press").Focusable().OnClick(_ => pressed()),
        TextField(text).W(150).H(30).Label("Name"));

    /// <summary>A popup of a kind, built where it is called, and what opens it.</summary>
    static (Node Portal, Action Show) Popup(string kind, Func<Node> content)
    {
        switch (kind)
        {
            case "dialog" or "alert":
                var dialog = new Dialog();
                return (dialog.Portal(() => Div().Child(dialog.Viewport(Div().FlexCol().ItemsCenter().JustifyCenter()).Child(dialog.Popup(content().Bg(Rgba.White))))), () => dialog.Show());
            case "drawer" or "drawer on a spring":
                var drawer = new Drawer { Spring = kind == "drawer" ? null : new SpringOptions(400, 40, 1) };
                return (drawer.Portal(() => drawer.Popup(content().Bg(Rgba.White).Fixed().Left(0).Bottom(0))), () => drawer.Show());
            default:
                var popover = new Popover { Modal = kind == "popover" ? PopupModal.None : PopupModal.Modal };
                Node trigger = default;
                return (Div().Children(trigger = popover.Trigger(Div().W(80).H(30).Label("Opens")), popover.Portal(() => popover.Positioner(Div().Child(popover.Popup(content().Bg(Rgba.White)))))), () => popover.Show(trigger));
        }
    }

    static void Rest(TestWindow w)
    {
        for (int i = 0; i < 60; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        }
    }

    [Theory]
    [MemberData(nameof(Popups))]
    public void A_popup_that_shows_works_though_the_part_it_was_built_in_is_inert(string kind, bool already) => TestWindow.Run(() =>
    {
        var inert = Signal(already);
        var name = Signal("");
        int pressed = 0;
        Action show = null!;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().W(100).H(30).Role(Role.Button).Label("Beside").Focusable().OnClick(static _ => { }),
            Div().SizeFull().Inert(() => inert.Value).Children(
                Div().W(100).H(30).Role(Role.Button).Label("Under").Focusable().OnClick(static _ => { }),
                Div().Hidden().Child(Div().Size(20).Label("Never")),
                Div().Child(Popup(kind, () => Content(() => pressed++, name)) is var (portal, opens) && (show = opens) is not null ? portal : default))), s_window);
        show();
        w.Draw();
        Rest(w);
        inert.Value = true;
        w.Draw();
        w.QueryAll(Role.Button, "Under").Should().BeEmpty("it is inert");
        var button = w.Get(Role.Button, "Press");
        button.Node.IsInReach().Should().BeTrue();
        w.Click(button);
        pressed.Should().Be(1, "the pointer reaches it");
        w.Window.DoAccessAction(button.Node, AccessAction.Click);
        pressed.Should().Be(2, "a screen reader presses it");
        button.Node.Focus();
        w.Draw();
        w.Key(Key.Enter);
        pressed.Should().Be(3, "it has the focus");
        w.Key(Key.Tab);
        w.Type("Ab");
        name.Value.Should().Be("Ab", "Tab goes on to the field after it");
        w.Window.AccessMissed().Should().BeEmpty();
        w.Key(Key.Escape);
        Rest(w);
        w.QueryAll(Role.Button, "Press").Should().BeEmpty("Escape closes it");
        w.Window.AccessMissed().Should().BeEmpty();
    });

    [Theory]
    [InlineData(false, "After")]
    [InlineData(true, "Before")]
    public void Tab_goes_on_from_a_popup_in_an_inert_part_to_what_is_beside_that(bool back, string next) => TestWindow.Run(() =>
    {
        Action show = null!;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Size(30).Label("First").Focusable(),
            Div().Size(30).Label("Before").Focusable(),
            Div().Inert().Children(
                Div().Size(30).Label("Under").Focusable(),
                Div().Child(Popup("popover", static () => Div().Size(100).Child(Div().Size(20).Label("In it").Focusable())) is var (portal, opens) && (show = opens) is not null ? portal : default)),
            Div().Size(30).Label("After").Focusable(),
            Div().Size(30).Label("Last").Focusable()), s_window);
        show();
        w.Draw();
        Rest(w);
        w.Get(Role.Group, "In it").Node.Focus();
        w.Draw();
        w.Key(Key.Tab, back ? Modifiers.Shift : Modifiers.None).Draw();
        w.Tree.Focus?.Name.Should().Be(next);
    });

    [Fact]
    public void What_is_in_a_popup_that_closes_goes_with_it() => TestWindow.Run(() =>
    {
        int pressed = 0;
        var outer = new Dialog();
        Action show = null!;
        using var w = new TestWindow(() => Div().SizeFull().Child(outer.Portal(() => Div().Child(outer.Viewport(Div()).Child(outer.Popup(Div().Size(300)
            .Transition(StyleProps.Opacity, 200).When(NodeStates.Ending, static s => s.Opacity(0)).Child(
                Div().Child(Popup("popover", () => Content(() => pressed++, Signal(""))) is var (portal, opens) && (show = opens) is not null ? portal : default))))))), s_window);
        outer.Show();
        w.Draw();
        Rest(w);
        show();
        w.Draw();
        Rest(w);
        var button = w.Get(Role.Button, "Press");
        var at = button.Bounds;
        outer.Hide();
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(32)).Draw();
        button.Node.IsAlive.Should().BeTrue("it still fades");
        button.Node.IsInReach().Should().BeFalse();
        w.Click(new Point(at.X + 5, at.Y + 5));
        w.Window.DoAccessAction(button.Node, AccessAction.Click);
        pressed.Should().Be(0);
        w.QueryAll(Role.Button, "Press").Should().BeEmpty();
    });

    [Fact]
    public void What_the_pointer_passes_through_it_passes_through_with_its_popups() => TestWindow.Run(() =>
    {
        int pressed = 0;
        var passes = Signal(false);
        Action show = null!;
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Inert().PointerPassThrough(() => passes.Value).Child(
            Popup("dialog", () => Content(() => pressed++, Signal(""))) is var (portal, opens) && (show = opens) is not null ? portal : default)), s_window);
        show();
        w.Draw();
        Rest(w);
        w.Click(w.Get(Role.Button, "Press"));
        pressed.Should().Be(1);
        passes.Value = true;
        w.Draw();
        w.Click(w.Get(Role.Button, "Press"));
        pressed.Should().Be(1);
    });
}
