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
        list.Children.Count.Should().Be(4);
        list.Children.Should().AllSatisfy(item => item.Role.Should().Be(Role.ListItem));
        var products = w.Get(Role.Button, "Products");
        products.Has(AccessStates.Collapsed).Should().BeTrue();
        w.Get(Role.Button, "Account").Has(AccessStates.Disabled).Should().BeTrue();
        w.Get(Role.Link, "Blog").Current.Should().BeTrue();           // the page the app is on
        w.Query(Role.Link, "Phones").Should().BeNull();               // the panels build as they show
        a.ProductsBuilt.Should().Be(0);
    });

    // ---------------------------------------------------------------- the pointer

    [Fact]
    public void Resting_on_a_trigger_opens_its_panel_below_it_and_focus_stays_where_it_was() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Hover(a.Products).Advance(Ms(30));
        nav.Open.Should().BeFalse();
        w.Advance(Ms(30));
        nav.Open.Should().BeTrue();
        nav.Value.Should().BeSameAs(a.ProductsItem);
        a.ProductsItem.IsActive.Should().BeTrue();
        nav.Reason.Should().Be(ChangeReason.TriggerHover);
        nav.ActivationDirection.Should().Be(ActivationDirection.None);
        FocusedName(w).Should().Be("Before");                  // opening never moves focus
        w.Get(Role.Button, "Products").Has(AccessStates.Expanded).Should().BeTrue();
        ((a.Icon.States & NodeStates.Open) != 0).Should().BeTrue();
        w.QueryAll(Role.Navigation).Count.Should().Be(2);      // the popup is one too
        w.Get(Role.Link, "Phones");
        a.Positioner.WindowPosition.Y.Should().Be(a.Products.WindowPosition.Y + 30 + 8);
        a.Popup.Layout.Width.Should().Be(300);                  // no size moving as it opens
        a.Popup.Layout.Height.Should().Be(120);
    });

    [Fact]
    public void Touch_never_opens_it_by_hovering_and_a_tap_does() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Window.Dispatch(new MouseMoveEvent(((Target)a.Products).Point, Pointer: PointerKind.Touch));
        w.Advance(Ms(200));
        nav.Open.Should().BeFalse();
        Tap(w, a.Products);
        nav.Value.Should().BeSameAs(a.ProductsItem);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
        Tap(w, a.Docs);                                          // another trigger: it moves, never closes
        nav.Value.Should().BeSameAs(a.DocsItem);
    });

    [Fact]
    public void Once_shown_another_trigger_takes_it_at_once_and_says_which_way_it_lies() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Hover(a.Docs);                                         // pressed open: leaving the trigger holds nothing back
        nav.Value.Should().BeSameAs(a.DocsItem);
        nav.Reason.Should().Be(ChangeReason.TriggerHover);     // and now the pointer has it
        nav.ActivationDirection.Should().Be(ActivationDirection.Right);
        w.Hover(a.Products).Advance(Ms(50));
        nav.Value.Should().BeSameAs(a.ProductsItem);
        nav.ActivationDirection.Should().Be(ActivationDirection.Left);
        w.Click(a.Docs);                                         // a click on another trigger moves it, never closes
        nav.Value.Should().BeSameAs(a.DocsItem);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
    });

    [Fact]
    public void On_its_way_to_the_popup_the_pointer_may_cross_another_trigger_without_moving_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(60));
        var p = a.Products.WindowPosition;
        w.Hover(new Point(p.X + 102, p.Y + 28));                 // onto Docs, heading down to the popup
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Hover(new Point(p.X + 106, p.Y + 31));                 // between the row and the popup
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Hover(a.Phones).Advance(Ms(100));                      // there
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Hover(a.Docs);                                         // from the popup to a trigger: at once
        nav.Value.Should().BeSameAs(a.DocsItem);

        // Stopping on the other trigger on the way moves it there, once the corridor gives up on the popup.
        w.Hover(a.Products).Advance(Ms(50));
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Hover(new Point(p.X + 102, p.Y + 28));
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Advance(Ms(50));
        nav.Value.Should().BeSameAs(a.DocsItem);
        nav.Reason.Should().Be(ChangeReason.TriggerHover);
    });

    [Fact]
    public void The_pointer_leaving_a_menu_it_opened_closes_it_after_50_ms_and_one_pressed_open_stays() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Hover(a.Products).Advance(Ms(60));
        w.Hover(new Point(700, 500)).Advance(Ms(30));
        nav.Open.Should().BeTrue();
        w.Advance(Ms(30));
        nav.Open.Should().BeFalse();
        nav.Reason.Should().Be(ChangeReason.TriggerHover);
        FocusedName(w).Should().Be("Before");
        w.Advance(Ms(200));

        w.Click(a.Products).Hover(new Point(700, 500)).Advance(Ms(200));
        nav.Open.Should().BeTrue();
        w.Hover(a.Phones).Hover(new Point(700, 500)).Advance(Ms(200));
        nav.Open.Should().BeTrue();
    });

    [Fact]
    public void A_click_soon_after_the_pointer_opened_it_keeps_it_open_and_a_later_one_closes_it() => TestWindow.Run(() =>
    {
        int heard = 0;
        var nav = new NavigationMenu { OnChange = (NavigationMenuItem? _, ref ChangeDetails _) => heard++ };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(60));
        heard.Should().Be(1);
        w.Click(a.Products);                                      // within 500 ms: it stays, pressed open now
        nav.Open.Should().BeTrue();
        heard.Should().Be(1);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
        w.Click(a.Products);
        nav.Open.Should().BeFalse();
        heard.Should().Be(2);

        w.Advance(Ms(200)).Hover(new Point(700, 500)).Hover(a.Products).Advance(Ms(600));
        nav.Open.Should().BeTrue();
        w.Click(a.Products);                                      // after 500 ms: it closes
        nav.Open.Should().BeFalse();
    });

    [Fact]
    public void A_click_outside_closes_it_as_the_button_comes_up() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products);
        w.Press(new Point(700, 500));
        nav.Open.Should().BeTrue();                                    // focus let go to nothing doesn't close it
        w.Release();
        nav.Open.Should().BeFalse();
        nav.Reason.Should().Be(ChangeReason.OutsidePress);
        FocusedName(w).Should().Be("");                         // focus stays where the press put it
    });

    [Fact]
    public void A_disabled_trigger_opens_nothing_and_stays_focusable() => TestWindow.Run(() =>
    {
        int heard = 0;
        var nav = new NavigationMenu { OnChange = (NavigationMenuItem? _, ref ChangeDetails _) => heard++ };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Account).Advance(Ms(200)).Click(a.Account);
        Tap(w, a.Account);
        nav.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Account");
        w.Key(Key.Down).Key(Key.Enter).Key(Key.Space);
        nav.Open.Should().BeFalse();
        heard.Should().Be(0);
        w.Click(a.Products).Hover(a.Account).Advance(Ms(100)).Click(a.Account);
        nav.Value.Should().BeSameAs(a.ProductsItem);                  // nor moves it there
    });

    // ---------------------------------------------------------------- keys

    [Fact]
    public void Down_Enter_and_Space_open_a_trigger_and_focus_stays_on_it() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down);
        nav.Value.Should().BeSameAs(a.ProductsItem);
        nav.Reason.Should().Be(ChangeReason.ListNavigation);
        FocusedName(w).Should().Be("Products");
        w.Key(Key.Down);
        nav.Open.Should().BeTrue();
        w.Key(Key.Right).Key(Key.Enter);                         // the next trigger: Enter moves it there
        nav.Value.Should().BeSameAs(a.DocsItem);
        nav.Reason.Should().Be(ChangeReason.TriggerPress);
        nav.Instant.Should().Be(PopupInstant.Click);
        FocusedName(w).Should().Be("Docs");
        w.Key(Key.Space);                                         // Space on the open trigger closes it
        nav.Open.Should().BeFalse();
        FocusedName(w).Should().Be("Docs");
    });

    [Fact]
    public void The_arrows_along_the_list_reach_every_trigger_and_link_and_stop_at_the_ends() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw();
        w.Window.Dispatch(new KeyDownEvent(Key.Left, Modifiers.None)).Should().BeTrue();   // held at the start
        FocusedName(w).Should().Be("Products");
        w.Key(Key.Right).Key(Key.Right);
        FocusedName(w).Should().Be("Account");                  // disabled, and reached
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Blog");
        w.Window.Dispatch(new KeyDownEvent(Key.Right, Modifiers.None)).Should().BeTrue();  // held at the end, no wrapping
        FocusedName(w).Should().Be("Blog");
        w.Window.Dispatch(new KeyDownEvent(Key.Up, Modifiers.None)).Should().BeFalse();    // across the list: not its
        w.Key(Key.Home);
        FocusedName(w).Should().Be("Blog");
        nav.Open.Should().BeFalse();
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
        FocusedName(w).Should().Be("Docs");
        nav.Open.Should().BeFalse();
        w.Key(Key.Up).Key(rtl ? Key.Right : Key.Left);
        nav.Open.Should().BeFalse();
        w.Key(rtl ? Key.Left : Key.Right);
        nav.Value.Should().BeSameAs(a.ProductsItem);
        nav.Reason.Should().Be(ChangeReason.ListNavigation);
        FocusedName(w).Should().Be("Products");
        w.Key(Key.Down).Key(Key.Enter);
        nav.ActivationDirection.Should().Be(ActivationDirection.Down);
    });

    [Fact]
    public void Tab_goes_from_the_open_trigger_into_its_panel_and_on_to_what_follows_the_trigger() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Before.Focus();
        w.Draw().Tab();
        FocusedName(w).Should().Be("Products");
        w.Key(Key.Down).Tab();
        FocusedName(w).Should().Be("Phones");
        w.Tab().Tab().Tab();
        FocusedName(w).Should().Be("Docs");                     // still in the menu: it stays open
        nav.Value.Should().BeSameAs(a.ProductsItem);
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Tablets");
        w.Tab(backward: true).Tab(backward: true).Tab(backward: true);
        FocusedName(w).Should().Be("Products");
        w.Tab(backward: true);                                    // out of the menu: it closes
        FocusedName(w).Should().Be("Before");
        nav.Open.Should().BeFalse();
        nav.Reason.Should().Be(ChangeReason.FocusOut);
        nav.Instant.Should().Be(PopupInstant.Focus);

        w.Tab().Key(Key.Right).Key(Key.Down).Tab();               // Docs open: its panel comes after it
        FocusedName(w).Should().Be("Guides");
        w.Tab().Tab();
        FocusedName(w).Should().Be("Account");
        w.Tab().Tab();
        FocusedName(w).Should().Be("After");
        nav.Open.Should().BeFalse();
    });

    [Fact]
    public void A_panels_links_move_with_every_arrow_round_from_the_last_to_the_first() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Tab();
        w.Key(Key.Down).Key(Key.Down);
        FocusedName(w).Should().Be("Tablets");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("Phones");
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Tablets");
        w.Key(Key.Right).Key(Key.Up);
        FocusedName(w).Should().Be("Tablets");
        nav.Value.Should().BeSameAs(a.ProductsItem);
    });

    [Fact]
    public void Escape_closes_it_and_gives_focus_back_to_the_trigger_from_the_panel() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Tab().Tab();
        FocusedName(w).Should().Be("Laptops");
        w.Key(Key.Escape);
        nav.Open.Should().BeFalse();
        nav.Reason.Should().Be(ChangeReason.EscapeKey);
        nav.Instant.Should().Be(PopupInstant.Dismiss);
        FocusedName(w).Should().Be("Products");
        w.Key(Key.Down).Key(Key.Escape);
        FocusedName(w).Should().Be("Products");
    });

    // ---------------------------------------------------------------- links

    [Fact]
    public void A_link_follows_on_a_click_or_Enter_and_closes_the_menu_only_when_told_to() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products).Click(a.Phones);
        a.Followed.Should().Equal(["Phones"]);
        nav.Open.Should().BeTrue();
        w.Key(Key.Enter);
        a.Followed.Should().Equal(["Phones", "Phones"]);
        w.Click(a.Laptops);
        nav.Open.Should().BeFalse();
        nav.Reason.Should().Be(ChangeReason.LinkPress);
        w.Click(a.Blog);
        a.Followed.Should().Equal(["Phones", "Phones", "Laptops", "Blog"]);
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
                if (refuse)
                {
                    d.Cancel();
                }
            },
            OnChangeComplete = complete.Add,
        };
        using var w = NavWindow(nav, out a);
        refuse = true;
        w.Click(a.Products);
        nav.Open.Should().BeFalse();
        value.Value.Should().BeNull();
        refuse = false;
        w.Click(a.Products).Advance(Ms(50));
        value.Value.Should().BeSameAs(a.ProductsItem);
        complete.Should().Equal([true]);
        w.Click(a.Products).Advance(Ms(50));
        value.Value.Should().BeNull();
        complete.Should().Equal([true, false]);
        a.Products.Focus();
        w.Draw().Key(Key.Down).Key(Key.Down);                     // once
        log.Should().Equal(["Products TriggerPress", "Products TriggerPress", "none TriggerPress", "Products ListNavigation"]);

        value.Value = a.DocsItem;                                 // the app's own: nothing is asked
        w.Draw();
        a.DocsItem.IsActive.Should().BeTrue();
        nav.ActivationDirection.Should().Be(ActivationDirection.Right);
        value.Value = null;
        w.Draw();
        nav.Open.Should().BeFalse();
        nav.ActivationDirection.Should().Be(ActivationDirection.None);
        log.Count.Should().Be(4);
        value.Value = a.ProductsItem;
        w.Draw();
        nav.Value.Should().BeSameAs(a.ProductsItem);
        nav.Open.Should().BeTrue();
    });

    [Fact]
    public void Its_delays_can_be_set() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu { Delay = Ms(200), CloseDelay = Ms(300) };
        using var w = NavWindow(nav, out var a);
        w.Hover(a.Products).Advance(Ms(150));
        nav.Open.Should().BeFalse();
        w.Advance(Ms(60));
        nav.Open.Should().BeTrue();
        w.Hover(new Point(700, 500)).Advance(Ms(250));
        nav.Open.Should().BeTrue();
        w.Advance(Ms(60));
        nav.Open.Should().BeFalse();
    });

    // ---------------------------------------------------------------- panels and size

    [Fact]
    public void Moving_between_panels_the_popup_goes_from_one_size_to_the_next_and_back_to_its_content() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a);
        w.Click(a.Products).Advance(Ms(20));
        a.Popup.Layout.Width.Should().Be(300);
        w.Click(a.Docs);
        a.Popup.Layout.Width.Should().Be(300);                  // held where it was
        a.Popup.Layout.Height.Should().Be(120);
        a.Positioner.Layout.Width.Should().Be(200);             // placed for where it is going
        a.Positioner.Layout.Height.Should().Be(80);
        var docs = a.Docs.WindowPosition;
        a.Positioner.WindowPosition.X.Should().Be(docs.X + 50 - 100);
        a.Popup.WindowPosition.X.Should().Be(a.Positioner.WindowPosition.X);   // growing from its start edge
        w.Advance(Ms(67));
        a.Popup.Layout.Width.Should().BeInRange(201, 299);
        a.Popup.Layout.Height.Should().BeInRange(81, 119);
        w.Advance(Ms(100));
        a.Popup.Layout.Width.Should().Be(200);
        a.Popup.Layout.Height.Should().Be(80);
        a.Popup.Style.Width.Kind.Should().Be(LengthKind.Auto); // its content's size again
        a.Positioner.Style.Width.Kind.Should().Be(LengthKind.Auto);
        a.ProductsPanel.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_panel_leaving_lies_over_the_next_one_and_the_popup_keeps_its_size_as_it_closes() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a, fade: true);
        w.Click(a.Products).Advance(Ms(20)).Click(a.Docs).Advance(Ms(30));
        a.ProductsItem.Status.Should().Be(TransitionStatus.Ending);
        a.ProductsPanel.Style.Position.Should().Be(Position.Absolute);
        a.ProductsPanel.WindowPosition.Should().Be(a.Viewport.WindowPosition);
        a.DocsPanel.Style.Position.Should().Be(Position.Relative);
        w.Query(Role.Link, "Phones").Should().BeNull();                // gone for assistive technology
        w.Advance(Ms(150));
        a.ProductsPanel.IsAlive.Should().BeFalse();

        w.Click(new Point(700, 500)).Advance(Ms(30));             // closing: the panel leaves, the popup holds
        nav.Status.Should().Be(TransitionStatus.Ending);
        a.Popup.Layout.Width.Should().Be(200);
        a.Popup.Layout.Height.Should().Be(80);
        w.Advance(Ms(150));
        a.Popup.IsAlive.Should().BeFalse();

        w.Click(a.Products).Advance(Ms(20));                      // and opens at its content's size again
        a.Popup.Layout.Width.Should().Be(300);
        a.Popup.Style.Width.Kind.Should().Be(LengthKind.Auto);
    });

    [Fact]
    public void Kept_panels_are_built_once_and_hidden_while_they_dont_show() => TestWindow.Run(() =>
    {
        var nav = new NavigationMenu();
        using var w = NavWindow(nav, out var a, keepMounted: true);
        a.ProductsBuilt.Should().Be(1);
        var products = a.ProductsPanel;
        products.Style.Hidden.Should().BeTrue();
        w.Click(a.Products).Advance(Ms(20));
        products.Style.Hidden.Should().BeFalse();
        a.Popup.Layout.Width.Should().Be(300);
        w.Click(a.Docs).Advance(Ms(200));
        products.Style.Hidden.Should().BeTrue();
        a.Popup.Layout.Width.Should().Be(200);
        w.Click(a.Products).Advance(Ms(200)).Key(Key.Escape).Advance(Ms(200));
        a.ProductsBuilt.Should().Be(1);
        a.ProductsPanel.Should().Be(products);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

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
            long bytes = Allocation.Steady(step, 40, 40);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
