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
        Assert.True(sub.Nested);
        Assert.False(nav.Nested);
        w.Click(a.Products);
        Assert.Equal(2, w.Tree.QueryAll(Role.Navigation).Count);                      // nav's root and its popup, not the nested root
        Assert.True(w.Get(Role.Button, "Phones").Has(AccessStates.Collapsed));
        w.Hover(a.Phones).Advance(Ms(30));
        Assert.False(sub.Open);
        w.Advance(Ms(30));
        Assert.True(sub.Open);
        Assert.True(nav.Open);                                                    // the menu it is nested in stays
        Assert.Same(a.PhonesItem, sub.Value);
        Assert.Equal(3, w.Tree.QueryAll(Role.Navigation).Count);                      // and the nested popup
        Assert.True(a.IPhone.WindowPosition.X >= a.Phones.WindowPosition.X + 100);   // beside its trigger
        w.Hover(a.Laptops);                                                       // its own triggers, once the corridor
        Assert.Same(a.PhonesItem, sub.Value);                                     // to its popup gives up
        w.Advance(Ms(50));
        Assert.Same(a.LaptopsItem, sub.Value);
        Assert.Equal(ActivationDirection.Down, sub.ActivationDirection);
        w.Key(Key.Down);                                                          // no arrow opens a nested trigger
        Assert.Same(a.LaptopsItem, sub.Value);
    });

    [Fact]
    public void Escape_closes_the_nested_popup_first_then_the_menu_it_is_nested_in() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Click(a.Phones);
        Assert.True(sub.Open);
        Assert.Equal("Phones", FocusedName(w));
        w.Key(Key.Escape);
        Assert.False(sub.Open);
        Assert.True(nav.Open);
        Assert.Equal(ChangeReason.EscapeKey, sub.Reason);
        w.Key(Key.Escape);
        Assert.False(nav.Open);
        Assert.Equal("Products", FocusedName(w));                                 // back from the panel to the trigger
    });

    [Fact]
    public void The_nested_popup_closes_as_the_pointer_leaves_it_and_as_its_parent_moves_or_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        Assert.True(sub.Open);
        w.Hover(a.IPhone).Advance(Ms(100));                                       // into its popup
        Assert.True(sub.Open);
        w.Hover(a.All).Advance(Ms(60));                                           // back into the parent's panel
        Assert.False(sub.Open);
        Assert.True(nav.Open);
        Assert.Equal(ChangeReason.TriggerHover, sub.Reason);

        w.Hover(a.Phones).Advance(Ms(60));
        Assert.True(sub.Open);
        w.Hover(a.Docs);                                                          // the parent moves: it closes, for the
        Assert.Same(a.DocsItem, nav.Value);                                       // same reason
        Assert.False(sub.Open);
        Assert.Equal(ChangeReason.TriggerHover, sub.Reason);

        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        Assert.True(sub.Open);
        w.Click(new Point(700, 500));                                             // outside both
        Assert.False(sub.Open);
        Assert.False(nav.Open);
    });

    [Fact]
    public void A_link_in_the_nested_popup_that_closes_closes_every_menu() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        w.Click(a.Products).Click(a.Phones).Click(a.IPhone);
        Assert.True(sub.Open);                                                    // a plain link closes nothing
        w.Click(a.Pixel);
        Assert.Equal(["iPhone", "Pixel"], a.Followed);
        Assert.False(sub.Open);
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.LinkPress, sub.Reason);
        Assert.Equal(ChangeReason.LinkPress, nav.Reason);
    });

    [Fact]
    public void Tab_goes_from_a_nested_trigger_into_its_popup_and_on_to_what_follows_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: false);
        a.Products.Focus();
        w.Draw().Key(Key.Down);
        Assert.True(nav.Open);
        w.Tab();
        Assert.Equal("Phones", FocusedName(w));
        w.Key(Key.Enter);
        Assert.True(sub.Open);
        Assert.Equal("Phones", FocusedName(w));                                   // opening never moves focus
        w.Tab();
        Assert.Equal("iPhone", FocusedName(w));
        w.Tab();
        Assert.Equal("Pixel", FocusedName(w));
        w.Tab();
        Assert.Equal("Laptops", FocusedName(w));                                  // on past it, still open
        Assert.True(sub.Open);
        w.Tab(backward: true);
        Assert.Equal("Pixel", FocusedName(w));
        w.Tab(backward: true).Tab(backward: true);
        Assert.Equal("Phones", FocusedName(w));
        w.Tab().Tab().Tab().Tab();
        Assert.Equal("All products", FocusedName(w));
        Assert.False(sub.Open);                                                   // focus left it
        Assert.True(nav.Open);
        w.Tab();
        Assert.Equal("Docs", FocusedName(w));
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
        Assert.True(sub!.Open);
        Assert.True(iphone.IsAlive);
        var first = sub;
        w.Key(Key.Escape).Key(Key.Escape);
        Assert.False(nav.Open);
        w.Advance(Ms(50)).Click(products);
        Assert.NotSame(first, sub);                                               // made again with the panel
        Assert.False(sub.Open);
        w.Click(phones);
        Assert.True(sub.Open);
    });

    // ---------------------------------------------------------------- in place

    [Fact]
    public void A_nested_menu_without_a_portal_shows_its_panels_in_place() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products);
        Assert.Equal(2, w.Tree.QueryAll(Role.Navigation).Count);
        w.Hover(a.Phones).Advance(Ms(30));
        Assert.False(sub.Open);
        w.Advance(Ms(30));
        Assert.True(sub.Open);
        Assert.True(nav.Open);
        Assert.Equal(2, w.Tree.QueryAll(Role.Navigation).Count);                      // no popup of its own
        var viewport = a.Viewport.WindowBounds().Box;
        var iphone = a.IPhone.WindowPosition;
        Assert.True(iphone.X >= viewport.X && iphone.Y >= viewport.Y);            // in its viewport, beside the list
        Assert.True(viewport.X >= a.Phones.WindowPosition.X + 100);
        w.Hover(a.IPhone).Hover(a.Laptops);                                       // shown: from its panel, at once
        Assert.Same(a.LaptopsItem, sub.Value);
        w.Hover(a.All).Advance(Ms(600));                                          // the pointer leaving doesn't close it
        Assert.Same(a.LaptopsItem, sub.Value);
        w.Click(a.Laptops);                                                       // a click on its trigger does, once
                                                                                  // past the 500 ms of a hover
        Assert.Null(sub.Value);
        Assert.True(nav.Open);
        w.Click(a.Phones);
        Assert.Same(a.PhonesItem, sub.Value);
        Assert.Equal(ChangeReason.TriggerPress, sub.Reason);
    });

    [Fact]
    public void In_place_it_has_no_closing_of_its_own_and_keeps_its_value_while_its_parent_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Click(a.Phones);
        Assert.Same(a.PhonesItem, sub.Value);
        w.Key(Key.Escape);                                                        // the menu it is nested in closes
        Assert.False(nav.Open);
        Assert.Same(a.PhonesItem, sub.Value);
        w.Advance(Ms(50)).Click(a.Products);
        Assert.Same(a.PhonesItem, sub.Value);                                     // shown again as it was
        Assert.True(a.IPhone.IsAlive && a.IPhone.IsInWindow());
        Assert.True(w.Get(Role.Button, "Phones").Has(AccessStates.Expanded));     // on the trigger built again
        w.Click(new Point(700, 500));
        Assert.False(nav.Open);
        Assert.Same(a.PhonesItem, sub.Value);
    });

    [Fact]
    public void In_place_Tab_goes_from_the_open_trigger_into_its_panel_and_on_to_the_next_trigger() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Click(a.Phones);
        Assert.Equal("Phones", FocusedName(w));
        w.Tab();
        Assert.Equal("iPhone", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("Laptops", FocusedName(w));
        Assert.Same(a.PhonesItem, sub.Value);                                     // Tab onto a trigger opens nothing
        w.Tab(backward: true);
        Assert.Equal("Pixel", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("All products", FocusedName(w));
        Assert.Same(a.PhonesItem, sub.Value);
        Assert.True(nav.Open);
        w.Key(Key.Up);                                                            // the parent's panel's arrows
        Assert.Equal("All products", FocusedName(w));
        a.Laptops.Focus();
        w.Draw().Key(Key.Up);                                                     // its own list's
        Assert.Equal("Phones", FocusedName(w));
        w.Key(Key.Up);                                                            // not round
        Assert.Equal("Phones", FocusedName(w));
    });

    [Fact]
    public void In_place_the_pointer_may_cross_another_trigger_on_its_way_to_the_viewport() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        var sub = Sub(nav);
        using var w = NestWindow(nav, sub, out var a, inline: true);
        w.Click(a.Products).Hover(a.Phones).Advance(Ms(60));
        Assert.Same(a.PhonesItem, sub.Value);
        var p = a.Phones.WindowPosition;
        w.Hover(new Point(p.X + 90, p.Y + 31));                                   // onto Laptops' far end, heading right
        Assert.Same(a.PhonesItem, sub.Value);
        w.Hover(new Point(p.X + 104, p.Y + 34));                                  // the viewport
        Assert.Same(a.PhonesItem, sub.Value);
        w.Hover(a.IPhone).Advance(Ms(100));
        Assert.Same(a.PhonesItem, sub.Value);

        // Stopping on it on the way: it moves there once the corridor gives up on the viewport.
        w.Hover(a.Phones);
        w.Hover(new Point(p.X + 90, p.Y + 31));
        Assert.Same(a.PhonesItem, sub.Value);
        w.Advance(Ms(50));
        Assert.Same(a.LaptopsItem, sub.Value);
        Assert.True(nav.Open);
    });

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
            Assert.Same(a.LaptopsItem, sub.Value);
            step(1);
            Assert.Same(a.PhonesItem, sub.Value);
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{(inline ? "inline" : "portaled")} {scenario}: {bytes} bytes over 40 steps");
    });
}
