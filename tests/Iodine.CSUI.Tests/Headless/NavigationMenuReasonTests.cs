using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a navigation menu says made it open, move or close where the app did, by the value it holds.</summary>
public sealed class NavigationMenuReasonTests
{
    [Fact]
    public void A_value_the_app_sets_is_the_apps_own_change() => TestWindow.Run(() =>
    {
        var value = Signal<NavigationMenuItem?>(null);
        var nav = new NavigationMenu(value);
        var first = nav.Item(static () => Div().W(100).H(40));
        var second = nav.Item(static () => Div().W(100).H(40));
        using var w = new TestWindow(() => nav.Root(Div().FlexCol().Children(
            nav.List(Div().FlexRow().Children(
                first.Root(Div().Child(first.Trigger(Div().W(100).H(30).Label("First")))),
                second.Root(Div().Child(second.Trigger(Div().W(100).H(30).Label("Second")))))),
            nav.Portal(() => nav.Positioner(Div()).Child(nav.Popup(Div().Child(nav.Viewport(Div()))))))));
        w.Draw();
        foreach (var item in new[] { first, second, null })
        {
            value.Value = item;
            w.Draw();
            nav.Open.Should().Be(item is not null);
            nav.Reason.Should().Be(ChangeReason.ImperativeAction);
        }

        w.Click(w.Get(Role.Button, "First").Node);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
    });
}
