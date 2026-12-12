using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Navigation menus nested in a panel of another: with a popup of their own beside their triggers, or showing their
/// panels in place; driven by the pointer, the keys and Tab, against the menu they are nested in.
/// </summary>
public class HeadlessNestedNavigationMenuTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    sealed class NestApp
    {
        public Node Products, Docs, After, Phones, Laptops, All, Viewport, SubPopup;
        public Node IPhone, Pixel, MacBook, ThinkPad, Guides;
        public NavigationMenuItem ProductsItem = null!, DocsItem = null!;
        public NavigationMenuItem PhonesItem = null!, LaptopsItem = null!;
        public readonly List<string> Followed = new();
    }

    static Node Link(NavigationMenu nav, NestApp a, string name, bool close = false) =>
        nav.Link(Div().W(100).H(24).Label(name), _ => a.Followed.Add(name), closeOnClick: close);

    // Products opens a panel holding a nested menu (Phones and Laptops, down the side) above an "All products" link;
    // Docs a panel with one link. The nested menu opens its panels in a popup to the right of its triggers, or, inline,
    // in a 200×100 viewport beside them. Pixel and ThinkPad close every menu as they are followed.
    static TestWindow NestWindow(NavigationMenu nav, NavigationMenu sub, out NestApp app, bool inline, bool keepMounted = false)
    {
        var a = app = new NestApp();
        Node Panel(Node first, Node second) => (inline ? Div().W(200).H(100) : Div().W(120)).FlexCol().Children(first, second);
        a.PhonesItem = sub.Item(() => Panel(a.IPhone = Link(sub, a, "iPhone"), a.Pixel = Link(sub, a, "Pixel", close: true)),
            keepMounted);
        a.LaptopsItem = sub.Item(() => Panel(a.MacBook = Link(sub, a, "MacBook"), a.ThinkPad = Link(sub, a, "ThinkPad", close: true)),
            keepMounted);
        a.ProductsItem = nav.Item(() => Div().FlexCol().Children(
            sub.Root(Div().FlexRow().Children(
                sub.List(Div().FlexCol().Children(
                    a.PhonesItem.Root(Div().Child(a.Phones = a.PhonesItem.Trigger(Div().W(100).H(30).Label("Phones")))),
                    a.LaptopsItem.Root(Div().Child(a.Laptops = a.LaptopsItem.Trigger(Div().W(100).H(30).Label("Laptops"))))
                )),
                inline
                    ? a.Viewport = sub.Viewport(Div())
                    : sub.Portal(() => sub.Positioner(Div(), new() { Side = Side.InlineEnd }).Child(
                        a.SubPopup = sub.Popup(Div().Child(a.Viewport = sub.Viewport(Div()))))))),
            a.All = Link(nav, a, "All products")), keepMounted);
        a.DocsItem = nav.Item(() => Div().W(150).Child(a.Guides = Link(nav, a, "Guides")), keepMounted);
        return new TestWindow(() => Div().SizeFull().P(40).FlexCol().Gap(10).ItemsStart().Children(
            nav.Root(Div().FlexCol().Children(
                nav.List(Div().FlexRow().Children(
                    a.ProductsItem.Root(Div().Child(a.Products = a.ProductsItem.Trigger(Div().W(100).H(30).Label("Products")))),
                    a.DocsItem.Root(Div().Child(a.Docs = a.DocsItem.Trigger(Div().W(100).H(30).Label("Docs")))))),
                nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 8 }).Child(
                    nav.Popup(Div().Child(nav.Viewport(Div())))), keepMounted))),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    static NavigationMenu Sub(NavigationMenu nav) => new() { Parent = nav, Orientation = Orientation.Vertical };

    // ---------------------------------------------------------------- with a popup of its own

    [Fact]
    public void A_nested_menu_is_a_plain_container_whose_triggers_open_their_own_popup_beside_them() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        sub.Nested.Should().BeTrue();
        nav.Nested.Should().BeFalse();
        w.Click(a.Products);
        w.Tree.QueryAll(Role.Navigation).Count.Should().Be(2);                      // nav's root and its popup, not the nested root
        w.Get(Role.Button, "Phones").Has(AccessStates.Collapsed).Should().BeTrue();
        w.Hover(a.Phones).Advance(Ms(30));
        sub.Open.Should().BeFalse();
        w.Advance(Ms(30));
        sub.Open.Should().BeTrue();
        nav.Open.Should().BeTrue();                                                    // the menu it is nested in stays
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Tree.QueryAll(Role.Navigation).Count.Should().Be(3);                      // and the nested popup
        (a.IPhone.WindowPosition.X >= a.Phones.WindowPosition.X + 100).Should().BeTrue();   // beside its trigger
        w.Hover(a.Laptops);                                                       // its own triggers, once the corridor
        sub.Value.Should().BeSameAs(a.PhonesItem);                                     // to its popup gives up
        w.Advance(Ms(50));
        sub.Value.Should().BeSameAs(a.LaptopsItem);
        sub.ActivationDirection.Should().Be(ActivationDirection.Down);
        w.Key(Key.Down);                                                          // no arrow opens a nested trigger
        sub.Value.Should().BeSameAs(a.LaptopsItem);
    });

    [Fact]
    public void Escape_closes_the_nested_popup_first_then_the_menu_it_is_nested_in() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Click(a.Phones);
        sub.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Phones");
        w.Key(Key.Escape);
        sub.Open.Should().BeFalse();
        nav.Open.Should().BeTrue();
        sub.Reason.Should().Be(ChangeReason.EscapeKey);
        w.Key(Key.Escape);
        nav.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Products");                                 // back from the panel to the trigger
    });

    [Fact]
    public void The_nested_popup_closes_as_the_pointer_leaves_it_and_as_its_parent_moves_or_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        sub.Open.Should().BeTrue();
        w.Hover(a.IPhone).Advance(Ms(100));                                       // into its popup
        sub.Open.Should().BeTrue();
        w.Hover(a.All).Advance(Ms(60));                                           // back into the parent's panel
        sub.Open.Should().BeFalse();
        nav.Open.Should().BeTrue();
        sub.Reason.Should().Be(ChangeReason.TriggerHover);

        w.Hover(a.Phones).Advance(Ms(60));
        sub.Open.Should().BeTrue();
        w.Hover(a.Docs);                                                          // the parent moves: it closes, for the
        nav.Value.Should().BeSameAs(a.DocsItem);                                       // same reason
        sub.Open.Should().BeFalse();
        sub.Reason.Should().Be(ChangeReason.TriggerHover);

        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        sub.Open.Should().BeTrue();
        w.Click(new Point(700, 500));                                             // outside both
        sub.Open.Should().BeFalse();
        nav.Open.Should().BeFalse();
    });

    [Fact]
    public void A_link_in_the_nested_popup_that_closes_closes_every_menu() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Click(a.Phones).Click(a.IPhone);
        sub.Open.Should().BeTrue();                                                    // a plain link closes nothing
        w.Click(a.Pixel);
        a.Followed.Should().Equal(["iPhone", "Pixel"]);
        sub.Open.Should().BeFalse();
        nav.Open.Should().BeFalse();
        sub.Reason.Should().Be(ChangeReason.LinkPress);
        nav.Reason.Should().Be(ChangeReason.LinkPress);
    });

    [Fact]
    public void Tab_goes_from_a_nested_trigger_into_its_popup_and_on_to_what_follows_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        a.Products.Focus();
        w.Draw().Key(Key.Down);
        nav.Open.Should().BeTrue();
        w.Tab();
        FocusedName(w).Should().Be("Phones");
        w.Key(Key.Enter);
        sub.Open.Should().BeTrue();
        FocusedName(w).Should().Be("Phones");                                   // opening never moves focus
        w.Tab();
        FocusedName(w).Should().Be("iPhone");
        w.Tab();
        FocusedName(w).Should().Be("Pixel");
        w.Tab();
        FocusedName(w).Should().Be("Laptops");                                  // on past it, still open
        sub.Open.Should().BeTrue();
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Pixel");
        w.Tab(backward: true).Tab(backward: true);
        FocusedName(w).Should().Be("Phones");
        w.Tab().Tab().Tab().Tab();
        FocusedName(w).Should().Be("All products");
        sub.Open.Should().BeFalse();                                                   // focus left it
        nav.Open.Should().BeTrue();
        w.Tab();
        FocusedName(w).Should().Be("Docs");
    });

    [Fact]
    public void A_nested_menu_made_as_its_parents_panel_builds_works_the_same() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        NavigationMenu? sub = null;
        Node phones = default, iphone = default, products = default;
        using var w = new TestWindow(() => nav.Root(Div().Children(
            nav.List(Div().FlexRow().Children(
                nav.Item(() =>
                {
                    sub = Sub(nav);
                    var item = sub.Item(() => Div().W(120).Child(iphone = sub.Link(Div().W(100).H(24).Label("iPhone"))));
                    return sub.Root(Div().Children(
                        sub.List(Div().Child(item.Root(Div().Child(phones = item.Trigger(Div().W(100).H(30).Label("Phones")))))),
                        sub.Portal(() => sub.Positioner(Div(), new() { Side = Side.InlineEnd }).Child(
                            sub.Popup(Div().Child(sub.Viewport(Div())))))));
                }) is var p ? p.Root(Div().Child(products = p.Trigger(Div().W(100).H(30).Label("Products")))) : default)),
            nav.Portal(() => nav.Positioner(Div()).Child(nav.Popup(Div().Child(nav.Viewport(Div()))))))));
        w.Click(products).Click(phones);
        sub!.Open.Should().BeTrue();
        iphone.IsAlive.Should().BeTrue();
        var first = sub;
        w.Key(Key.Escape).Key(Key.Escape);
        nav.Open.Should().BeFalse();
        w.Advance(Ms(50)).Click(products);
        sub.Should().NotBeSameAs(first);                                               // made again with the panel
        sub.Open.Should().BeFalse();
        w.Click(phones);
        sub.Open.Should().BeTrue();
    });

    // ---------------------------------------------------------------- in place

    [Fact]
    public void A_nested_menu_without_a_portal_shows_its_panels_in_place() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products);
        w.Tree.QueryAll(Role.Navigation).Count.Should().Be(2);
        w.Hover(a.Phones).Advance(Ms(30));
        sub.Open.Should().BeFalse();
        w.Advance(Ms(30));
        sub.Open.Should().BeTrue();
        nav.Open.Should().BeTrue();
        w.Tree.QueryAll(Role.Navigation).Count.Should().Be(2);                      // no popup of its own
        var viewport = a.Viewport.WindowBounds().Box;
        var iphone = a.IPhone.WindowPosition;
        (iphone.X >= viewport.X && iphone.Y >= viewport.Y).Should().BeTrue();            // in its viewport, beside the list
        (viewport.X >= a.Phones.WindowPosition.X + 100).Should().BeTrue();
        w.Hover(a.IPhone).Hover(a.Laptops);                                       // shown: from its panel, at once
        sub.Value.Should().BeSameAs(a.LaptopsItem);
        w.Hover(a.All).Advance(Ms(600));                                          // the pointer leaving doesn't close it
        sub.Value.Should().BeSameAs(a.LaptopsItem);
        w.Click(a.Laptops);                                                       // a click on its trigger does, once
                                                                                  // past the 500 ms of a hover
        sub.Value.Should().BeNull();
        nav.Open.Should().BeTrue();
        w.Click(a.Phones);
        sub.Value.Should().BeSameAs(a.PhonesItem);
        sub.Reason.Should().Be(ChangeReason.TriggerPress);
    });

    [Fact]
    public void In_place_it_has_no_closing_of_its_own_and_keeps_its_value_while_its_parent_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Click(a.Phones);
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Key(Key.Escape);                                                        // the menu it is nested in closes
        nav.Open.Should().BeFalse();
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Advance(Ms(50)).Click(a.Products);
        sub.Value.Should().BeSameAs(a.PhonesItem);                                     // shown again as it was
        (a.IPhone.IsAlive && a.IPhone.IsInWindow()).Should().BeTrue();
        w.Get(Role.Button, "Phones").Has(AccessStates.Expanded).Should().BeTrue();     // on the trigger built again
        w.Click(new Point(700, 500));
        nav.Open.Should().BeFalse();
        sub.Value.Should().BeSameAs(a.PhonesItem);
    });

    [Fact]
    public void In_place_Tab_goes_from_the_open_trigger_into_its_panel_and_on_to_the_next_trigger() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Click(a.Phones);
        FocusedName(w).Should().Be("Phones");
        w.Tab();
        FocusedName(w).Should().Be("iPhone");
        w.Tab().Tab();
        FocusedName(w).Should().Be("Laptops");
        sub.Value.Should().BeSameAs(a.PhonesItem);                                     // Tab onto a trigger opens nothing
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Pixel");
        w.Tab().Tab();
        FocusedName(w).Should().Be("All products");
        sub.Value.Should().BeSameAs(a.PhonesItem);
        nav.Open.Should().BeTrue();
        w.Key(Key.Up);                                                            // the parent's panel's arrows
        FocusedName(w).Should().Be("All products");
        a.Laptops.Focus();
        w.Draw().Key(Key.Up);                                                     // its own list's
        FocusedName(w).Should().Be("Phones");
        w.Key(Key.Up);                                                            // not round
        FocusedName(w).Should().Be("Phones");
    });

    [Fact]
    public void In_place_the_pointer_may_cross_another_trigger_on_its_way_to_the_viewport() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        sub.Value.Should().BeSameAs(a.PhonesItem);
        var p = a.Phones.WindowPosition;
        w.Hover(new Point(p.X + 90, p.Y + 31));                                   // onto Laptops' far end, heading right
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Hover(new Point(p.X + 104, p.Y + 34));                                  // the viewport
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Hover(a.IPhone).Advance(Ms(100));
        sub.Value.Should().BeSameAs(a.PhonesItem);

        // Stopping on it on the way: it moves there once the corridor gives up on the viewport.
        w.Hover(a.Phones);
        w.Hover(new Point(p.X + 90, p.Y + 31));
        sub.Value.Should().BeSameAs(a.PhonesItem);
        w.Advance(Ms(50));
        sub.Value.Should().BeSameAs(a.LaptopsItem);
        nav.Open.Should().BeTrue();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

        // ---------------------------------------------------------------- allocation

        [Theory]
        [InlineData(false, "hover")]
        [InlineData(true, "hover")]
        [InlineData(true, "tab")]
        public void Nested_menus_move_and_tab_allocating_nothing_once_warm(bool inline, string scenario) => TestWindow.Run(() =>
        {
            var nav = new NavigationMenu();
            var sub = Sub(nav);
            using var w = NestWindow(nav, sub, out var a, inline, keepMounted: true);
            w.Click(a.Products).Click(a.Phones);
            // From the open panel's first link to the other trigger: the panel moves.
            Action<int> step = scenario == "hover"
                ? i => w.Hover((i & 1) == 0 ? a.IPhone : a.MacBook).Hover((i & 1) == 0 ? a.Laptops : a.Phones).Advance(Ms(17))
                : i => w.Tab(backward: (i & 2) != 0);
            if (scenario == "hover")
            {
                step(0);
                sub.Value.Should().BeSameAs(a.LaptopsItem);
                step(1);
                sub.Value.Should().BeSameAs(a.PhonesItem);
            }
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{(inline ? "inline" : "portaled")} {scenario}: {bytes} bytes over 40 steps");
        });
    }
}
