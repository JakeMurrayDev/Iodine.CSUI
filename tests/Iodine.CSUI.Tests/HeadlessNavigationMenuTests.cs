using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The navigation menu driven as a person would: resting on and crossing its triggers, clicking and tapping, the arrow
/// keys and Tab, and what assistive technology hears; and its popup changing size from one panel to the next.
/// </summary>
public class HeadlessNavigationMenuTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    sealed class NavApp
    {
        public Node Before, After, Products, Docs, Account, Blog, Icon, Positioner, Popup, Viewport;
        public Node ProductsPanel, DocsPanel, Phones, Laptops, Tablets, Guides, Api;
        public NavigationMenuItem ProductsItem = null!, DocsItem = null!, AccountItem = null!;
        public readonly List<string> Followed = new();
        public int ProductsBuilt;
    }

    static readonly Rgba Opaque = new(1, 1, 1, 1), Clear = new(1, 1, 1, 0);

    static Node Link(NavigationMenu nav, NavApp a, string name, bool close = false) =>
        nav.Link(Div().W(100).H(24).Label(name), _ => a.Followed.Add(name), closeOnClick: close);

    // Products (a 300×120 panel of three links), Docs (200×80, two links), Account (disabled), and a Blog link, in a row
    // (or a column) between two focusable boxes. The popup moves its size over 100 ms; with fade, a panel leaving
    // shrinks over 100 ms and the popup fades out as it closes.
    static TestWindow NavWindow(NavigationMenu nav, out NavApp app, bool keepMounted = false, bool vertical = false,
        bool fade = false)
    {
        var a = app = new NavApp();
        Node Panel(Node n) => fade ? n.When(NodeStates.Ending, s => s.H(0)).Transition(StyleProps.Height, 100, Easing.Linear) : n;
        a.ProductsItem = nav.Item(() =>
        {
            a.ProductsBuilt++;
            return a.ProductsPanel = Panel(Div().W(300).H(120).FlexCol().Children(
                a.Phones = Link(nav, a, "Phones"),
                a.Laptops = Link(nav, a, "Laptops", close: true),
                a.Tablets = Link(nav, a, "Tablets")));
        }, keepMounted);
        a.DocsItem = nav.Item(() => a.DocsPanel = Panel(Div().W(200).H(80).FlexCol().Children(
            a.Guides = Link(nav, a, "Guides"),
            a.Api = Link(nav, a, "API"))), keepMounted);
        a.AccountItem = nav.Item(() => Div().W(100).H(40), keepMounted);
        return new TestWindow(() => Div().SizeFull().P(40).FlexCol().Gap(10).ItemsStart().Children(
            a.Before = Div().W(60).H(30).Focusable().Label("Before"),
            nav.Root(Div().FlexCol().Children(
                nav.List((vertical ? Div().FlexCol() : Div().FlexRow()).Children(
                    a.ProductsItem.Root(Div().Child(a.Products = a.ProductsItem.Trigger(Div().W(100).H(30).Label("Products")
                        .Child(a.Icon = a.ProductsItem.Icon(Div().W(8).H(8)))))),
                    a.DocsItem.Root(Div().Child(a.Docs = a.DocsItem.Trigger(Div().W(100).H(30).Label("Docs")))),
                    a.AccountItem.Root(Div().Child(a.Account = a.AccountItem.Trigger(Div().W(100).H(30).Label("Account"),
                        disabled: () => true))),
                    nav.Item().Root(Div().Child(a.Blog = nav.Link(Div().W(80).H(30).Label("Blog"), _ => a.Followed.Add("Blog"),
                        active: () => true))))),
                nav.Portal(() => a.Positioner = nav.Positioner(Div(), new() { SideOffset = 8 }).Child(
                    a.Popup = nav.Popup(Div().Bg(Opaque).When(NodeStates.Ending, s => s.Bg(fade ? Clear : Opaque))
                        .Transition(StyleProps.Width | StyleProps.Height | StyleProps.Background, 100, Easing.Linear)
                        .Child(a.Viewport = nav.Viewport(Div())))),
                    keepMounted: keepMounted))),
            a.After = Div().W(60).H(30).Focusable().Label("After")));
    }

    static void Tap(TestWindow w, Node node)
    {
        var p = ((Target)node).Point;
        w.Window.Dispatch(new MouseDownEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(p, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Draw();
    }

    // ---------------------------------------------------------------- the parts

    [Fact]
    public void Its_parts_are_a_navigation_landmark_a_list_of_items_buttons_and_links() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Get(Role.Navigation);
        var list = w.Get(Role.List);
        Assert.Equal(4, list.Children.Count);
        Assert.All(list.Children, item => Assert.Equal(Role.ListItem, item.Role));
        var products = w.Get(Role.Button, "Products");
        Assert.True(products.Has(AccessStates.Collapsed));
        Assert.True(w.Get(Role.Button, "Account").Has(AccessStates.Disabled));
        Assert.True(w.Get(Role.Link, "Blog").Current);           // the page the app is on
        Assert.Null(w.Query(Role.Link, "Phones"));               // the panels build as they show
        Assert.Equal(0, a.ProductsBuilt);
    });

    // ---------------------------------------------------------------- the pointer

    [Fact]
    public void Resting_on_a_trigger_opens_its_panel_below_it_and_focus_stays_where_it_was() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Hover(a.Products).Advance(Ms(30));
        Assert.False(nav.Open);
        w.Advance(Ms(30));
        Assert.True(nav.Open);
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.True(a.ProductsItem.IsActive);
        Assert.Equal(ChangeReason.TriggerHover, nav.Reason);
        Assert.Equal(ActivationDirection.None, nav.ActivationDirection);
        Assert.Equal("Before", FocusedName(w));                  // opening never moves focus
        Assert.True(w.Get(Role.Button, "Products").Has(AccessStates.Expanded));
        Assert.True((a.Icon.States & NodeStates.Open) != 0);
        Assert.Equal(2, w.QueryAll(Role.Navigation).Count);      // the popup is one too
        w.Get(Role.Link, "Phones");
        Assert.Equal(a.Products.WindowPosition.Y + 30 + 8, a.Positioner.WindowPosition.Y);
        Assert.Equal(300, a.Popup.Layout.Width);                  // no size moving as it opens
        Assert.Equal(120, a.Popup.Layout.Height);
    });

    [Fact]
    public void Touch_never_opens_it_by_hovering_and_a_tap_does() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Window.Dispatch(new MouseMoveEvent(((Target)a.Products).Point, Pointer: PointerKind.Touch));
        w.Advance(Ms(200));
        Assert.False(nav.Open);
        Tap(w, a.Products);
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.Equal(ChangeReason.TriggerPress, nav.Reason);
        Tap(w, a.Docs);                                          // another trigger: it moves, never closes
        Assert.Same(a.DocsItem, nav.Value);
    });

    [Fact]
    public void Once_shown_another_trigger_takes_it_at_once_and_says_which_way_it_lies() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products);
        Assert.Equal(ChangeReason.TriggerPress, nav.Reason);
        w.Hover(a.Docs);                                         // pressed open: leaving the trigger holds nothing back
        Assert.Same(a.DocsItem, nav.Value);
        Assert.Equal(ChangeReason.TriggerHover, nav.Reason);     // and now the pointer has it
        Assert.Equal(ActivationDirection.Right, nav.ActivationDirection);
        w.Hover(a.Products).Advance(Ms(50));
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.Equal(ActivationDirection.Left, nav.ActivationDirection);
        w.Click(a.Docs);                                         // a click on another trigger moves it, never closes
        Assert.Same(a.DocsItem, nav.Value);
        Assert.Equal(ChangeReason.TriggerPress, nav.Reason);
    });

    [Fact]
    public void On_its_way_to_the_popup_the_pointer_may_cross_another_trigger_without_moving_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(60));
        var p = a.Products.WindowPosition;
        w.Hover(new Point(p.X + 102, p.Y + 28));                 // onto Docs, heading down to the popup
        Assert.Same(a.ProductsItem, nav.Value);
        w.Hover(new Point(p.X + 106, p.Y + 31));                 // between the row and the popup
        Assert.Same(a.ProductsItem, nav.Value);
        w.Hover(a.Phones).Advance(Ms(100));                      // there
        Assert.Same(a.ProductsItem, nav.Value);
        w.Hover(a.Docs);                                         // from the popup to a trigger: at once
        Assert.Same(a.DocsItem, nav.Value);

        // Stopping on the other trigger on the way moves it there, once the corridor gives up on the popup.
        w.Hover(a.Products).Advance(Ms(50));
        Assert.Same(a.ProductsItem, nav.Value);
        w.Hover(new Point(p.X + 102, p.Y + 28));
        Assert.Same(a.ProductsItem, nav.Value);
        w.Advance(Ms(50));
        Assert.Same(a.DocsItem, nav.Value);
        Assert.Equal(ChangeReason.TriggerHover, nav.Reason);
    });

    [Fact]
    public void The_pointer_leaving_a_menu_it_opened_closes_it_after_50_ms_and_one_pressed_open_stays() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Hover(a.Products).Advance(Ms(60));
        w.Hover(new Point(700, 500)).Advance(Ms(30));
        Assert.True(nav.Open);
        w.Advance(Ms(30));
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.TriggerHover, nav.Reason);
        Assert.Equal("Before", FocusedName(w));
        w.Advance(Ms(200));

        w.Click(a.Products).Hover(new Point(700, 500)).Advance(Ms(200));
        Assert.True(nav.Open);
        w.Hover(a.Phones).Hover(new Point(700, 500)).Advance(Ms(200));
        Assert.True(nav.Open);
    });

    [Fact]
    public void A_click_soon_after_the_pointer_opened_it_keeps_it_open_and_a_later_one_closes_it() => TestWindow.Run(() =>
    {
        int heard = 0;
        var nav = new NavigationMenu { OnChange = (NavigationMenuItem? _, ref ChangeDetails _) => heard++ };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(60));
        Assert.Equal(1, heard);
        w.Click(a.Products);                                      // within 500 ms: it stays, pressed open now
        Assert.True(nav.Open);
        Assert.Equal(1, heard);
        Assert.Equal(ChangeReason.TriggerPress, nav.Reason);
        w.Click(a.Products);
        Assert.False(nav.Open);
        Assert.Equal(2, heard);

        w.Advance(Ms(200)).Hover(new Point(700, 500)).Hover(a.Products).Advance(Ms(600));
        Assert.True(nav.Open);
        w.Click(a.Products);                                      // after 500 ms: it closes
        Assert.False(nav.Open);
    });

    [Fact]
    public void A_click_outside_closes_it_as_the_button_comes_up() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products);
        w.Press(new Point(700, 500));
        Assert.True(nav.Open);                                    // focus let go to nothing doesn't close it
        w.Release();
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.OutsidePress, nav.Reason);
        Assert.Equal("", FocusedName(w));                         // focus stays where the press put it
    });

    [Fact]
    public void A_disabled_trigger_opens_nothing_and_stays_focusable() => TestWindow.Run(() =>
    {
        int heard = 0;
        var nav = new NavigationMenu { OnChange = (NavigationMenuItem? _, ref ChangeDetails _) => heard++ };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Account).Advance(Ms(200)).Click(a.Account);
        Tap(w, a.Account);
        Assert.False(nav.Open);
        Assert.Equal("Account", FocusedName(w));
        w.Key(Key.Down).Key(Key.Enter).Key(Key.Space);
        Assert.False(nav.Open);
        Assert.Equal(0, heard);
        w.Click(a.Products).Hover(a.Account).Advance(Ms(100)).Click(a.Account);
        Assert.Same(a.ProductsItem, nav.Value);                  // nor moves it there
    });

    // ---------------------------------------------------------------- keys

    [Fact]
    public void Down_Enter_and_Space_open_a_trigger_and_focus_stays_on_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down);
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.Equal(ChangeReason.ListNavigation, nav.Reason);
        Assert.Equal("Products", FocusedName(w));
        w.Key(Key.Down);
        Assert.True(nav.Open);
        w.Key(Key.Right).Key(Key.Enter);                         // the next trigger: Enter moves it there
        Assert.Same(a.DocsItem, nav.Value);
        Assert.Equal(ChangeReason.TriggerPress, nav.Reason);
        Assert.Equal(PopupInstant.Click, nav.Instant);
        Assert.Equal("Docs", FocusedName(w));
        w.Key(Key.Space);                                         // Space on the open trigger closes it
        Assert.False(nav.Open);
        Assert.Equal("Docs", FocusedName(w));
    });

    [Fact]
    public void The_arrows_along_the_list_reach_every_trigger_and_link_and_stop_at_the_ends() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw();
        Assert.True(w.Window.Dispatch(new KeyDownEvent(Key.Left, Modifiers.None)));   // held at the start
        Assert.Equal("Products", FocusedName(w));
        w.Key(Key.Right).Key(Key.Right);
        Assert.Equal("Account", FocusedName(w));                  // disabled, and reached
        w.Key(Key.Right);
        Assert.Equal("Blog", FocusedName(w));
        Assert.True(w.Window.Dispatch(new KeyDownEvent(Key.Right, Modifiers.None)));  // held at the end, no wrapping
        Assert.Equal("Blog", FocusedName(w));
        Assert.False(w.Window.Dispatch(new KeyDownEvent(Key.Up, Modifiers.None)));    // across the list: not its
        w.Key(Key.Home);
        Assert.Equal("Blog", FocusedName(w));
        Assert.False(nav.Open);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_list_down_the_side_moves_with_Up_and_Down_and_opens_toward_the_reading_end(bool rtl) => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu
        {
            Orientation = Orientation.Vertical,
            Direction = rtl ? TextDirection.RightToLeft : TextDirection.LeftToRight,
        };
        using var w = NavWindow(nav, out var a, vertical: true);
        a.Products.Focus();
        w.Draw().Key(Key.Down);
        Assert.Equal("Docs", FocusedName(w));
        Assert.False(nav.Open);
        w.Key(Key.Up).Key(rtl ? Key.Right : Key.Left);
        Assert.False(nav.Open);
        w.Key(rtl ? Key.Left : Key.Right);
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.Equal(ChangeReason.ListNavigation, nav.Reason);
        Assert.Equal("Products", FocusedName(w));
        w.Key(Key.Down).Key(Key.Enter);
        Assert.Equal(ActivationDirection.Down, nav.ActivationDirection);
    });

    [Fact]
    public void Tab_goes_from_the_open_trigger_into_its_panel_and_on_to_what_follows_the_trigger() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Tab();
        Assert.Equal("Products", FocusedName(w));
        w.Key(Key.Down).Tab();
        Assert.Equal("Phones", FocusedName(w));
        w.Tab().Tab().Tab();
        Assert.Equal("Docs", FocusedName(w));                     // still in the menu: it stays open
        Assert.Same(a.ProductsItem, nav.Value);
        w.Tab(backward: true);
        Assert.Equal("Tablets", FocusedName(w));
        w.Tab(backward: true).Tab(backward: true).Tab(backward: true);
        Assert.Equal("Products", FocusedName(w));
        w.Tab(backward: true);                                    // out of the menu: it closes
        Assert.Equal("Before", FocusedName(w));
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.FocusOut, nav.Reason);
        Assert.Equal(PopupInstant.Focus, nav.Instant);

        w.Tab().Key(Key.Right).Key(Key.Down).Tab();               // Docs open: its panel comes after it
        Assert.Equal("Guides", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("Account", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("After", FocusedName(w));
        Assert.False(nav.Open);
    });

    [Fact]
    public void A_panels_links_move_with_every_arrow_round_from_the_last_to_the_first() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Tab();
        w.Key(Key.Down).Key(Key.Down);
        Assert.Equal("Tablets", FocusedName(w));
        w.Key(Key.Down);
        Assert.Equal("Phones", FocusedName(w));
        w.Key(Key.Left);
        Assert.Equal("Tablets", FocusedName(w));
        w.Key(Key.Right).Key(Key.Up);
        Assert.Equal("Tablets", FocusedName(w));
        Assert.Same(a.ProductsItem, nav.Value);
    });

    [Fact]
    public void Escape_closes_it_and_gives_focus_back_to_the_trigger_from_the_panel() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Tab().Tab();
        Assert.Equal("Laptops", FocusedName(w));
        w.Key(Key.Escape);
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.EscapeKey, nav.Reason);
        Assert.Equal(PopupInstant.Dismiss, nav.Instant);
        Assert.Equal("Products", FocusedName(w));
        w.Key(Key.Down).Key(Key.Escape);
        Assert.Equal("Products", FocusedName(w));
    });

    // ---------------------------------------------------------------- links

    [Fact]
    public void A_link_follows_on_a_click_or_Enter_and_closes_the_menu_only_when_told_to() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products).Click(a.Phones);
        Assert.Equal(["Phones"], a.Followed);
        Assert.True(nav.Open);
        w.Key(Key.Enter);
        Assert.Equal(["Phones", "Phones"], a.Followed);
        w.Click(a.Laptops);
        Assert.False(nav.Open);
        Assert.Equal(ChangeReason.LinkPress, nav.Reason);
        w.Click(a.Blog);
        Assert.Equal(["Phones", "Phones", "Laptops", "Blog"], a.Followed);
    });

    // ---------------------------------------------------------------- the value

    [Fact]
    public void The_app_hears_each_change_and_can_refuse_it_and_its_own_writes_open_move_and_close_it() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        var complete = new List<bool>();
        bool refuse = false;
        var value = Signal<NavigationMenuItem?>(null);
        NavApp a = null!;
        string Name(NavigationMenuItem? item) => item is null ? "none" : item == a.ProductsItem ? "Products" : "Docs";
        var nav = new NavigationMenu(value)
        {
            OnChange = (NavigationMenuItem? item, ref ChangeDetails d) =>
            {
                log.Add($"{Name(item)} {d.Reason}");
                if (refuse) d.Cancel();
            },
            OnChangeComplete = complete.Add,
        };
        using var w = NavWindow(nav, out a);
        refuse = true;
        w.Click(a.Products);
        Assert.False(nav.Open);
        Assert.Null(value.Value);
        refuse = false;
        w.Click(a.Products).Advance(Ms(50));
        Assert.Same(a.ProductsItem, value.Value);
        Assert.Equal([true], complete);
        w.Click(a.Products).Advance(Ms(50));
        Assert.Null(value.Value);
        Assert.Equal([true, false], complete);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Key(Key.Down);                     // once
        Assert.Equal(["Products TriggerPress", "Products TriggerPress", "none TriggerPress", "Products ListNavigation"], log);

        value.Value = a.DocsItem;                                 // the app's own: nothing is asked
        w.Draw();
        Assert.True(a.DocsItem.IsActive);
        Assert.Equal(ActivationDirection.Right, nav.ActivationDirection);
        value.Value = null;
        w.Draw();
        Assert.False(nav.Open);
        Assert.Equal(ActivationDirection.None, nav.ActivationDirection);
        Assert.Equal(4, log.Count);
        value.Value = a.ProductsItem;
        w.Draw();
        Assert.Same(a.ProductsItem, nav.Value);
        Assert.True(nav.Open);
    });

    [Fact]
    public void Its_delays_can_be_set() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu { Delay = Ms(200), CloseDelay = Ms(300) };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(150));
        Assert.False(nav.Open);
        w.Advance(Ms(60));
        Assert.True(nav.Open);
        w.Hover(new Point(700, 500)).Advance(Ms(250));
        Assert.True(nav.Open);
        w.Advance(Ms(60));
        Assert.False(nav.Open);
    });

    // ---------------------------------------------------------------- panels and size

    [Fact]
    public void Moving_between_panels_the_popup_goes_from_one_size_to_the_next_and_back_to_its_content() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products).Advance(Ms(20));
        Assert.Equal(300, a.Popup.Layout.Width);
        w.Click(a.Docs);
        Assert.Equal(300, a.Popup.Layout.Width);                  // held where it was
        Assert.Equal(120, a.Popup.Layout.Height);
        Assert.Equal(200, a.Positioner.Layout.Width);             // placed for where it is going
        Assert.Equal(80, a.Positioner.Layout.Height);
        var docs = a.Docs.WindowPosition;
        Assert.Equal(docs.X + 50 - 100, a.Positioner.WindowPosition.X);
        Assert.Equal(a.Positioner.WindowPosition.X, a.Popup.WindowPosition.X);   // growing from its start edge
        w.Advance(Ms(67));
        Assert.InRange(a.Popup.Layout.Width, 201, 299);
        Assert.InRange(a.Popup.Layout.Height, 81, 119);
        w.Advance(Ms(100));
        Assert.Equal(200, a.Popup.Layout.Width);
        Assert.Equal(80, a.Popup.Layout.Height);
        Assert.Equal(LengthKind.Auto, a.Popup.Style.Width.Kind); // its content's size again
        Assert.Equal(LengthKind.Auto, a.Positioner.Style.Width.Kind);
        Assert.False(a.ProductsPanel.IsAlive);
    });

    [Fact]
    public void A_panel_leaving_lies_over_the_next_one_and_the_popup_keeps_its_size_as_it_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a, fade: true);
        w.Click(a.Products).Advance(Ms(20)).Click(a.Docs).Advance(Ms(30));
        Assert.Equal(TransitionStatus.Ending, a.ProductsItem.Status);
        Assert.Equal(Position.Absolute, a.ProductsPanel.Style.Position);
        Assert.Equal(a.Viewport.WindowPosition, a.ProductsPanel.WindowPosition);
        Assert.Equal(Position.Relative, a.DocsPanel.Style.Position);
        Assert.Null(w.Query(Role.Link, "Phones"));                // gone for assistive technology
        w.Advance(Ms(150));
        Assert.False(a.ProductsPanel.IsAlive);

        w.Click(new Point(700, 500)).Advance(Ms(30));             // closing: the panel leaves, the popup holds
        Assert.Equal(TransitionStatus.Ending, nav.Status);
        Assert.Equal(200, a.Popup.Layout.Width);
        Assert.Equal(80, a.Popup.Layout.Height);
        w.Advance(Ms(150));
        Assert.False(a.Popup.IsAlive);

        w.Click(a.Products).Advance(Ms(20));                      // and opens at its content's size again
        Assert.Equal(300, a.Popup.Layout.Width);
        Assert.Equal(LengthKind.Auto, a.Popup.Style.Width.Kind);
    });

    [Fact]
    public void Kept_panels_are_built_once_and_hidden_while_they_dont_show() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a, keepMounted: true);
        Assert.Equal(1, a.ProductsBuilt);
        var products = a.ProductsPanel;
        Assert.True(products.Style.Hidden);
        w.Click(a.Products).Advance(Ms(20));
        Assert.False(products.Style.Hidden);
        Assert.Equal(300, a.Popup.Layout.Width);
        w.Click(a.Docs).Advance(Ms(200));
        Assert.True(products.Style.Hidden);
        Assert.Equal(200, a.Popup.Layout.Width);
        w.Click(a.Products).Advance(Ms(200)).Key(Key.Escape).Advance(Ms(200));
        Assert.Equal(1, a.ProductsBuilt);
        Assert.Equal(products, a.ProductsPanel);
    });

    // ---------------------------------------------------------------- allocation

    [Theory]
    [InlineData("hover")]
    [InlineData("keys")]
    [InlineData("tab")]
    [InlineData("open")]
    public void Moving_tabbing_opening_and_closing_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a, keepMounted: true);
        Action<int> step;
        switch (scenario)
        {
            case "hover":
                w.Click(a.Products);
                step = i => w.Hover((i & 1) == 0 ? a.Docs : a.Products).Advance(Ms(50));
                break;
            case "keys":
                a.Products.Focus();
                w.Draw().Key(Key.Down);
                step = i => w.Key((i & 1) == 0 ? Key.Right : Key.Left).Key(Key.Enter).Advance(Ms(17));
                break;
            case "tab":
                a.Products.Focus();
                w.Draw().Key(Key.Down);
                step = i => w.Tab(backward: (i & 2) != 0);
                break;
            default:
                step = i => { w.Click(a.Products).Advance(Ms(17)); w.Key(Key.Escape).Advance(Ms(17)); };
                break;
        }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 40 steps");
    });
}
