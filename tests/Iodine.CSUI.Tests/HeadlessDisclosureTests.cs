using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless families that show and hide and group: collapsibles, accordions, tabs and toolbars, driven as a
/// person would.
/// </summary>
public class HeadlessDisclosureTests
{
    static Node Box(int w = 20) => Div().W(w).H(20);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    // A panel of three 20-high boxes that slides by its height over 100 ms.
    static Node Sliding(Node panel) => panel.OverflowHidden().Children(Box(), Box(), Box())
        .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
        .Transition(StyleProps.Height, 100, Easing.Linear);

    // ---------------------------------------------------------------- collapsible

    [Fact]
    public void A_collapsible_slides_its_panel_open_to_its_content_height_and_shut_again() => TestWindow.Run(() =>
    {
        var details = new Collapsible();
        Node root = default, trigger = default, panel = default;
        using var w = new TestWindow(() => root = details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => panel = Sliding(Div())))));
        panel.IsAlive.Should().BeFalse();
        w.Get(Role.Button, "Details").Has(AccessStates.Collapsed).Should().BeTrue();

        w.Click(trigger);
        details.Open.Should().BeTrue();
        w.Get(Role.Button, "Details").Has(AccessStates.Expanded).Should().BeTrue();
        panel.IsAlive.Should().BeTrue();
        panel.Layout.Height.Should().Be(0);                        // its first frame is its Starting one
        ((root.States & NodeStates.Starting) != 0).Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(70));
        panel.Layout.Height.Should().BeInRange(1, 59);                  // sliding open
        details.PanelSize.Height.Should().Be(60);
        w.Advance(TimeSpan.FromMilliseconds(100));
        panel.Layout.Height.Should().Be(60);
        float.IsNaN(details.PanelSize.Height).Should().BeTrue();         // auto again once open
        details.Status.Should().Be(TransitionStatus.None);

        w.Click(trigger);
        details.Open.Should().BeFalse();
        panel.IsAlive.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(70));
        panel.Layout.Height.Should().BeInRange(1, 59);                  // sliding shut
        ((root.States & NodeStates.Ending) != 0).Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(100));
        panel.IsAlive.Should().BeFalse();
        ((root.States & NodeStates.Ending) != 0).Should().BeFalse();
    });

    [Fact]
    public void A_grid_panel_slides_open_to_its_content_height() => TestWindow.Run(() =>
    {
        var details = new Collapsible();
        Node trigger = default, panel = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => panel = Div().GridCols(2).OverflowHidden().Children(Box(), Box(), Box(), Box())
                .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
                .Transition(StyleProps.Height, 100, Easing.Linear)))));
        w.Click(trigger);
        panel.Layout.Height.Should().Be(0);
        w.Advance(TimeSpan.FromMilliseconds(70));
        details.PanelSize.Height.Should().Be(40);                   // two rows of two, measured as a grid
        panel.Layout.Height.Should().BeInRange(1, 39);
        w.Advance(TimeSpan.FromMilliseconds(100));
        panel.Layout.Height.Should().Be(40);
    });

    [Fact]
    public void A_collapsible_open_when_made_shows_open_and_its_panel_follows_its_content() => TestWindow.Run(() =>
    {
        var details = new Collapsible(open: true);
        var rows = Signal(3);
        Node panel = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => panel = Div().OverflowHidden()
                .Children(Box(), Box(), Box()).Show(() => rows.Value > 3, () => Box())
                .When(NodeStates.Ending, s => s.H(0)).Transition(StyleProps.Height, 100)))));
        panel.Layout.Height.Should().Be(60);
        ((panel.States & NodeStates.Starting) != 0).Should().BeFalse();
        w.Advance(TimeSpan.FromMilliseconds(50));
        rows.Value = 4;
        w.Draw();
        panel.Layout.Height.Should().Be(80);
    });

    [Fact]
    public void A_collapsible_reopened_as_it_closes_turns_back_from_where_it_is() => TestWindow.Run(() =>
    {
        var details = new Collapsible();
        Node trigger = default, panel = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => panel = Sliding(Div())))));
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(200));
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(70));
        float mid = panel.Layout.Height;
        mid.Should().BeInRange(1, 59);
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(34));
        panel.IsAlive.Should().BeTrue();
        panel.Layout.Height.Should().BeInRange(mid, 60);                // turned back, growing
        w.Advance(TimeSpan.FromMilliseconds(200));
        panel.Layout.Height.Should().Be(60);
        float.IsNaN(details.PanelSize.Height).Should().BeTrue();
    });

    [Fact]
    public void A_collapsible_can_refuse_and_a_disabled_one_takes_no_press() => TestWindow.Run(() =>
    {
        bool refuse = true, off = false;
        int asked = 0;
        var details = new Collapsible
        {
            Disabled = () => off,
            OnChange = (bool open, ref ChangeDetails d) => { asked++; d.Reason.Should().Be(ChangeReason.TriggerPress); if (refuse) { d.Cancel(); } },
        };
        Node trigger = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => Box()))));
        w.Click(trigger);
        asked.Should().Be(1);
        details.Open.Should().BeFalse();
        refuse = false;
        w.Tab().Key(Key.Enter);
        details.Open.Should().BeTrue();
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        details.Open.Should().BeTrue();                                   // Space acts on release
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        details.Open.Should().BeFalse();
        off = true;
        w.Click(trigger);
        asked.Should().Be(3);
    });

    [Fact]
    public void A_kept_panel_is_built_once_and_hidden_while_closed() => TestWindow.Run(() =>
    {
        var details = new Collapsible();
        int built = 0;
        Node trigger = default, panel = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => { built++; return panel = Box().Label("Panel"); }, keepMounted: true))));
        built.Should().Be(1);
        panel.IsAlive.Should().BeTrue();
        panel.Style.Hidden.Should().BeTrue();
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(50));
        panel.Style.Hidden.Should().BeFalse();
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(50));
        panel.Style.Hidden.Should().BeTrue();
        built.Should().Be(1);
    });

    // ---------------------------------------------------------------- accordion

    // An accordion of items "a", "b", "c": headed triggers named A, B, C over sliding panels named by them.
    static Node Sections<T>(Accordion<T> accordion, T[] values, Dictionary<T, Node>? panels = null,
        Func<T, Func<bool>?>? disabled = null, ChangeHandler<bool>? onOpenChange = null) where T : notnull
    {
        var root = accordion.Root(Div().SizeFull());
        foreach (var v in values)
        {
            var item = accordion.Item(v, disabled?.Invoke(v), onOpenChange);
            var name = v.ToString()!.ToUpperInvariant();
            root.Child(item.Root(Div().Children(
                item.Header(Div().Child(item.Trigger(Box(40).Label(name)))),
                item.Panel(Div(), () => { var p = Sliding(Div()); if (panels != null) { panels[v] = p; } return p; }))));
        }
        return root;
    }

    [Fact]
    public void An_accordion_opens_one_item_at_a_time_and_the_one_closing_slides_shut_as_the_next_opens() => TestWindow.Run(() =>
    {
        var faq = new Accordion<string>();
        var panels = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Sections(faq, ["a", "b", "c"], panels));
        faq.Value.Value.Should().BeEmpty();
        w.QueryAll(Role.Heading).Count.Should().Be(3);
        w.QueryAll(Role.Heading)[0].Level.Should().Be(3);

        w.Click(w.Get(Role.Button, "A")).Advance(TimeSpan.FromMilliseconds(200));
        faq.Value.Value.Should().Equal(["a"]);
        w.Get(Role.Button, "A").Has(AccessStates.Expanded).Should().BeTrue();
        w.Get(Role.Region).Name.Should().Be("A");                  // the panel is a region the trigger names
        panels["a"].Layout.Height.Should().Be(60);

        w.Click(w.Get(Role.Button, "B")).Advance(TimeSpan.FromMilliseconds(70));
        faq.Value.Value.Should().Equal(["b"]);
        panels["a"].IsAlive.Should().BeTrue();                            // A slides shut while B slides open
        ((panels["a"].States & NodeStates.Ending) != 0).Should().BeTrue();
        panels["a"].Layout.Height.Should().BeInRange(1, 59);
        panels["b"].Layout.Height.Should().BeInRange(1, 59);
        w.Advance(TimeSpan.FromMilliseconds(200));
        panels["a"].IsAlive.Should().BeFalse();
        panels["b"].Layout.Height.Should().Be(60);

        w.Click(w.Get(Role.Button, "B")).Advance(TimeSpan.FromMilliseconds(200));
        faq.Value.Value.Should().BeEmpty();                               // pressing the open one closes it
        panels["b"].IsAlive.Should().BeFalse();
    });

    [Fact]
    public void An_accordion_of_several_holds_them_in_the_order_opened() => TestWindow.Run(() =>
    {
        var faq = new Accordion<int>(2) { Multiple = true };
        using var w = new TestWindow(() => Sections(faq, [1, 2, 3]));
        w.Click(w.Get(Role.Button, "3")).Click(w.Get(Role.Button, "1"));
        faq.Value.Value.Should().Equal([2, 3, 1]);
        w.Click(w.Get(Role.Button, "3"));
        faq.Value.Value.Should().Equal([2, 1]);
        w.Get(Role.Button, "2").Has(AccessStates.Expanded).Should().BeTrue();
        w.Get(Role.Button, "3").Has(AccessStates.Collapsed).Should().BeTrue();
    });

    [Fact]
    public void An_accordion_asks_the_item_then_itself_and_either_can_refuse() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        bool itemRefuses = false, rootRefuses = false;
        var faq = new Accordion<string>
        {
            OnChange = (ImmutableArray<string> next, ref ChangeDetails d) =>
            {
                log.Add($"root {string.Join(",", next)} {d.Reason}");
                if (rootRefuses)
                {
                    d.Cancel();
                }
            },
        };
        using var w = new TestWindow(() => Sections(faq, ["a", "b"], onOpenChange: (bool open, ref ChangeDetails d) =>
        {
            log.Add($"item {open}");
            if (itemRefuses)
            {
                d.Cancel();
            }
        }));
        w.Click(w.Get(Role.Button, "A"));
        log.Should().Equal(["item True", "root a TriggerPress"]);
        faq.Value.Value.Should().Equal(["a"]);
        log.Clear();
        itemRefuses = true;
        w.Click(w.Get(Role.Button, "B"));
        log.Should().Equal(["item True"]);                            // refused by the item: the accordion isn't asked
        faq.Value.Value.Should().Equal(["a"]);
        itemRefuses = false;
        rootRefuses = true;
        w.Click(w.Get(Role.Button, "B"));
        faq.Value.Value.Should().Equal(["a"]);
    });

    [Fact]
    public void Accordion_triggers_are_each_a_Tab_stop_take_Enter_and_Space_and_ignore_the_arrows() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var faq = new Accordion<string> { Disabled = () => off.Value };
        using var w = new TestWindow(() => Sections(faq, ["a", "b", "c"], disabled: v => v == "c" ? () => true : null));
        w.Tab();
        FocusedName(w).Should().Be("A");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("A");                           // no arrow keys between triggers
        w.Tab();
        FocusedName(w).Should().Be("B");
        w.Tab();
        FocusedName(w).Should().NotBe("C");                         // a disabled trigger isn't a stop
        w.Tab(backward: true);
        w.Key(Key.Enter);
        faq.Value.Value.Should().Equal(["b"]);
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        faq.Value.Value.Should().Equal(["b"]);                        // Space acts on release
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        faq.Value.Value.Should().BeEmpty();
        w.Click(w.Get(Role.Button, "C"));
        faq.Value.Value.Should().BeEmpty();
        off.Value = true;
        w.Click(w.Get(Role.Button, "A"));
        faq.Value.Value.Should().BeEmpty();                               // the whole accordion is disabled
        w.Get(Role.Button, "A").Has(AccessStates.Disabled).Should().BeTrue();
    });

    // ---------------------------------------------------------------- tabs

    // Tabs "a", "b", "c" (widths 40, 60, 80, labelled A, B, C) over panels built on selection, with an indicator.
    static Node TabSet(Tabs<string?> tabs, Dictionary<string, Node>? panels = null, Func<string, Func<bool>?>? disabled = null,
        Action<Node>? indicator = null, bool keepMounted = false)
    {
        var list = tabs.List(Div().FlexRow());
        int width = 40;
        foreach (var v in new[] { "a", "b", "c" })
        {
            list.Child(tabs.Tab(Box(width).Label(v.ToUpperInvariant()), v, disabled?.Invoke(v)));
            width += 20;
        }
        var ind = tabs.Indicator(Div().Bottom(0).H(2));
        indicator?.Invoke(ind);
        list.Child(ind);
        var root = tabs.Root(Div().SizeFull().Child(list));
        foreach (var v in new[] { "a", "b", "c" })
        {
            tabs.Panel(root, v, () => { var p = Box().Label("Panel " + v); if (panels != null) { panels[v] = p; } return p; }, keepMounted);
        }

        return root;
    }

    [Fact]
    public void An_indicator_made_before_its_list_and_tabs_still_finds_the_selected_tab() => TestWindow.Run(() =>
    {
        // Nested as it reads, the indicator is made first: its arguments are built before the list is named, and here
        // before the tabs. It found no list, read nothing that changes when one is named, and stayed hidden.
        var tabs = new Tabs<string>("b");
        Node ind = default;
        using var w = new TestWindow(() => tabs.Root(Div().SizeFull().Child(
            tabs.List(Div().FlexRow().Children(
                ind = tabs.Indicator(Div().Bottom(0).H(2)),
                tabs.Tab(Box(40).Label("A"), "a"),
                tabs.Tab(Box(60).Label("B"), "b"))))));
        tabs.SelectedTabBounds.Should().Be(new Bounds(40, 0, 60, 20));
        ind.Layout.Width.Should().Be(60);
        w.Click(w.Get(Role.Tab, "A"));
        ind.Layout.Width.Should().Be(40);
    });

    [Fact]
    public void A_tab_list_is_one_Tab_stop_whose_arrows_move_focus_and_whose_Enter_Space_and_clicks_select() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        var panels = new Dictionary<string, Node>();
        using var w = new TestWindow(() => TabSet(tabs, panels));
        w.Get(Role.Tab, "A").Has(AccessStates.Selected).Should().BeTrue();
        w.Get(Role.TabPanel).Name.Should().Be("A");               // the panel is named by its tab
        panels["a"].IsAlive.Should().BeTrue();
        panels.ContainsKey("b").Should().BeFalse();

        w.Tab();
        FocusedName(w).Should().Be("A");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("B");
        tabs.Value.Value.Should().Be("a");                         // moving focus selects nothing
        w.Key(Key.End);
        FocusedName(w).Should().Be("C");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("A");                           // wraps
        w.Key(Key.Left).Key(Key.Enter);
        tabs.Value.Value.Should().Be("c");
        tabs.ActivationDirection.Should().Be(ActivationDirection.Right);
        w.Key(Key.Home).Key(Key.Space);
        tabs.Value.Value.Should().Be("a");                         // Space selects on key down here
        tabs.ActivationDirection.Should().Be(ActivationDirection.Left);
        w.Click(w.Get(Role.Tab, "B"));
        tabs.Value.Value.Should().Be("b");
        w.Advance(TimeSpan.FromMilliseconds(50));
        panels["a"].IsAlive.Should().BeFalse();
        w.Get(Role.TabPanel).Name.Should().Be("B");

        w.Tab();
        (w.Tree.Focus?.Role).Should().Be(Role.TabPanel);             // the open panel is the next stop
        FocusedName(w).Should().Be("B");
        w.Tab(backward: true);
        FocusedName(w).Should().Be("B");
    });

    [Fact]
    public void A_disabled_tab_takes_focus_but_is_never_selected() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        using var w = new TestWindow(() => TabSet(tabs, disabled: v => v == "b" ? () => true : null));
        w.Tab().Key(Key.Right);
        FocusedName(w).Should().Be("B");
        w.Get(Role.Tab, "B").Has(AccessStates.Disabled).Should().BeTrue();
        w.Key(Key.Enter).Key(Key.Space).Click(w.Get(Role.Tab, "B"));
        tabs.Value.Value.Should().Be("a");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("C");                           // the arrows still go on from it
    });

    [Fact]
    public void Tabs_that_select_on_focus_select_as_the_arrows_move_and_can_refuse() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var reasons = new List<ChangeReason>();
        var tabs = new Tabs<string?>("a")
        {
            ActivateOnFocus = true,
            OnChange = (string? v, ref ChangeDetails d) => { reasons.Add(d.Reason); if (refuse) { d.Cancel(); } },
        };
        using var w = new TestWindow(() => TabSet(tabs));
        w.Tab().Key(Key.Right);
        tabs.Value.Value.Should().Be("b");
        refuse = true;
        w.Key(Key.Right);
        FocusedName(w).Should().Be("C");
        tabs.Value.Value.Should().Be("b");
        reasons.Should().Equal([ChangeReason.None, ChangeReason.None]);
    });

    [Fact]
    public void A_vertical_tab_list_takes_Up_and_Down_and_a_right_to_left_one_swaps_Left_and_Right() => TestWindow.Run(() =>
    {
        var down = new Tabs<string?>("a") { Orientation = Orientation.Vertical };
        var rtl = new Tabs<string?>("a") { Direction = TextDirection.RightToLeft };
        using var w = new TestWindow(() => Div().SizeFull().Children(TabSet(down), TabSet(rtl)));
        w.QueryAll(Role.TabList)[0].Has(AccessStates.Vertical).Should().BeTrue();
        w.Tab().Key(Key.Right);
        FocusedName(w).Should().Be("A");
        w.Key(Key.Down);
        FocusedName(w).Should().Be("B");
        w.Tab().Tab();                                               // past the open panel to the second list
        FocusedName(w).Should().Be("A");
        w.Key(Key.Left);
        FocusedName(w).Should().Be("B");
    });

    [Fact]
    public void A_tab_list_with_no_value_selects_its_first_enabled_tab_and_chooses_again_when_that_tab_goes() => TestWindow.Run(() =>
    {
        var log = new List<string>();
        var offA = Signal(true);
        var showC = Signal(true);
        var tabs = new Tabs<string?> { OnChange = (string? v, ref ChangeDetails d) => log.Add($"{v} {d.Reason}") };
        using var w = new TestWindow(() =>
        {
            var list = tabs.List(Div().FlexRow().Children(
                tabs.Tab(Box().Label("A"), "a", () => offA.Value),
                tabs.Tab(Box().Label("B"), "b")));
            list.Show(() => showC.Value, () => tabs.Tab(Box().Label("C"), "c"));
            return tabs.Root(Div().SizeFull().Child(list));
        });
        tabs.Value.Value.Should().Be("b");
        log.Should().Equal(["b Initial"]);

        tabs.Select("c");
        w.Advance(TimeSpan.FromMilliseconds(17));
        tabs.Value.Value.Should().Be("c");
        showC.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(34));
        tabs.Value.Value.Should().Be("b");                         // its tab gone: the first enabled one
        tabs.ActivationDirection.Should().Be(ActivationDirection.None);
        offA.Value = false;
        tabs.Select("a");
        w.Advance(TimeSpan.FromMilliseconds(17));
        offA.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(34));
        tabs.Value.Value.Should().Be("b");                         // its tab disabled
        log.Should().Equal(["b Initial", "c None", "b Missing", "a None", "b Disabled"]);
    });

    [Fact]
    public void A_value_given_at_a_disabled_tab_stays_selected() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("b");
        using var w = new TestWindow(() => TabSet(tabs, disabled: v => v == "b" ? () => true : null));
        w.Draw();
        tabs.Value.Value.Should().Be("b");
        w.Get(Role.Tab, "B").Has(AccessStates.Selected).Should().BeTrue();
    });

    static float Moved(Node n) => n.Store.EffectsOf(n.Id).Transform is { } t ? t.Matrix.M31 : 0;

    [Fact]
    public void The_indicator_sits_under_the_selected_tab_in_the_frame_it_changes() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        Node indicator = default;
        using var w = new TestWindow(() => TabSet(tabs, indicator: n => indicator = n));
        tabs.SelectedTabBounds.Should().Be(new Bounds(0, 0, 40, 20));
        indicator.Layout.Width.Should().Be(40);
        indicator.WindowPosition.Should().Be(new Point(0, 18));   // at the list's start, moved by a translation
        Moved(indicator).Should().Be(0);
        tabs.Select("c");
        w.Draw();
        tabs.SelectedTabBounds.Should().Be(new Bounds(100, 0, 80, 20));
        indicator.Layout.Width.Should().Be(80);
        Moved(indicator).Should().Be(100);
        tabs.Value.Value = null;
        w.Draw();
        tabs.SelectedTabBounds.Should().BeNull();
        indicator.Style.Hidden.Should().BeTrue();
    });

    // ---------------------------------------------------------------- toolbar

    [Fact]
    public void A_toolbar_is_one_Tab_stop_whose_axis_arrows_move_and_whose_other_keys_are_left_alone() => TestWindow.Run(() =>
    {
        var bar = new Toolbar { Loop = false };
        int clicks = 0, keysBelow = 0;
        var cutOff = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().OnKeyDown(_ => { keysBelow++; return false; }).TabStop(false).Child(
            bar.Root(Div().FlexRow().Children(
                bar.Button(Box().Label("Bold").OnClick(_ => clicks++)),
                bar.Button(Box().Label("Cut").OnClick(_ => clicks++), () => cutOff.Value),
                bar.Button(Box().Label("Hidden").OnClick(_ => clicks++), () => true, focusableWhenDisabled: false),
                bar.Separator(Div().W(1)),
                bar.Button(Box().Label("Share").OnClick(_ => clicks++))))));
        w.Get(Role.Toolbar).Has(AccessStates.Horizontal).Should().BeTrue();
        w.Get(Role.Separator).Has(AccessStates.Vertical).Should().BeTrue();   // across the toolbar
        w.Tab();
        FocusedName(w).Should().Be("Bold");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Cut");                         // disabled, still reachable
        w.Key(Key.Enter).Key(Key.Space);
        clicks.Should().Be(0);
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Share");                       // past the one that can't take focus disabled
        w.Key(Key.Space);
        clicks.Should().Be(1);                                     // Space clicks on key down here
        int below = keysBelow;
        w.Key(Key.Right).Key(Key.Down).Key(Key.Home);
        FocusedName(w).Should().Be("Share");
        keysBelow.Should().Be(below + 3);                          // the end, the other axis and Home go on up
        w.Tab(backward: true).Tab();
        FocusedName(w).Should().Be("Share");                       // the stop stayed where focus was
        cutOff.Value = false;
        w.Key(Key.Left).Key(Key.Enter);
        clicks.Should().Be(2);
    });

    [Fact]
    public void A_toggle_group_in_a_toolbar_joins_its_arrow_keys_and_a_group_disables_its_buttons() => TestWindow.Run(() =>
    {
        var bar = new Toolbar();
        var groupOff = Signal(false);
        var format = new ToggleGroup<string> { Toolbar = bar, Multiple = true };
        ToolbarGroup edit = null!;
        using var w = new TestWindow(() =>
        {
            edit = bar.Group(() => groupOff.Value);
            return bar.Root(Div().FlexRow().Children(
                format.Root(Div().FlexRow().Children(
                    format.Toggle("bold").Root(Box().Label("Bold")),
                    format.Toggle("strike", () => true).Root(Box().Label("Strike")),
                    format.Toggle("italic").Root(Box().Label("Italic")))),
                edit.Root(Div().FlexRow().Children(
                    edit.Button(Box().Label("Copy").OnClick(_ => { })),
                    edit.Button(Box().Label("Paste").OnClick(_ => { })))),
                bar.Link(Box().Label("Help").OnClick(_ => groupOff.Value = !groupOff.Value))));
        });
        w.Tab();
        FocusedName(w).Should().Be("Bold");
        w.Key(Key.Space).Key(Key.Right);
        format.Value.Value.Should().Equal(["bold"]);
        FocusedName(w).Should().Be("Italic");                      // a disabled toggle is passed over
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Copy");
        w.Tab();
        FocusedName(w).Should().NotBe("Paste");                    // one stop for all of it
        w.Tab(backward: true).Key(Key.Right).Key(Key.Right);
        FocusedName(w).Should().Be("Help");
        (w.Tree.Focus?.Role).Should().Be(Role.Link);
        w.Key(Key.Space);
        groupOff.Value.Should().BeFalse();                                // a link follows on Enter, not Space
        w.Key(Key.Enter);
        groupOff.Value.Should().BeTrue();
        w.Get(Role.Button, "Copy").Has(AccessStates.Disabled).Should().BeTrue();
        w.Get(Role.Button, "Paste").Has(AccessStates.Disabled).Should().BeTrue();
        w.QueryAll(Role.Group).Count.Should().Be(2);
    });

    [Fact]
    public void A_text_field_in_a_toolbar_gives_up_an_arrow_only_at_the_end_of_its_text() => TestWindow.Run(() =>
    {
        var bar = new Toolbar();
        var zoom = Signal("100");
        using var w = new TestWindow(() => bar.Root(Div().FlexRow().Children(
            bar.Button(Box().Label("Fit").OnClick(_ => { })),
            bar.Input(TextField(zoom).W(80).Label("Zoom")),
            bar.Button(Box().Label("Reset").OnClick(_ => { })))));
        w.Tab().Key(Key.Right);
        FocusedName(w).Should().Be("Zoom");
        w.Focused.Selection.Should().Be((0, 3));                   // arriving selects it all
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Zoom");                        // the first arrow ends the selection
        w.Focused.Selection.Should().Be((3, 3));
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Zoom");                        // the caret moves
        w.Key(Key.Right).Key(Key.Right);
        FocusedName(w).Should().Be("Reset");                       // at the end, the arrow moves on
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Zoom");
        w.Key(Key.Left);                                             // arriving selected it all: Left goes to its start
        w.Focused.Selection.Should().Be((0, 0));
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Fit");
        zoom.Value = "";
        w.Key(Key.Right).Key(Key.Right);
        FocusedName(w).Should().Be("Reset");                       // an empty field passes at once
    });

    static readonly ImmutableArray<int> Opened0 = [0], Opened1 = [1];

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {

        // ---------------------------------------------------------------- allocation

        /// <summary>
        /// Opening and closing kept panels as they slide, switching an accordion's open item, moving through and selecting
        /// tabs as their indicator follows, and moving through a toolbar allocate nothing: frames included.
        /// </summary>
        [Theory]
        [InlineData("collapsible"), InlineData("accordion"), InlineData("tabs"), InlineData("toolbar")]
        public void Opening_selecting_and_moving_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var details = new Collapsible();
            var faq = new Accordion<int>(0) { KeepMounted = true };
            var tabs = new Tabs<string?>("a");
            var bar = new Toolbar();
            Node trigger = default;
            using var w = new TestWindow(() =>
            {
                var sections = faq.Root(Div());
                for (int i = 0; i < 3; i++)
                {
                    var item = faq.Item(i);
                    sections.Child(item.Root(Div().Children(
                        item.Header(Div().Child(item.Trigger(Box(40).Label($"Item {i}")))),
                        item.Panel(Div(), () => Sliding(Div())))));
                }
                var tools = bar.Root(Div().FlexRow());
                for (int i = 0; i < 4; i++)
                {
                    tools.Child(bar.Button(Box().Label($"Tool {i}").OnClick(_ => { })));
                }

                return Div().SizeFull().Children(
                    details.Root(Div().Children(
                        trigger = details.Trigger(Box(40).Label("Details")),
                        details.Panel(Div(), () => Sliding(Div()), keepMounted: true))),
                    sections,
                    TabSet(tabs, indicator: n => n.Transition(StyleProps.Transform | StyleProps.Width, 50), keepMounted: true),
                    tools);
            });
            Action<int> step = scenario switch
            {
                "collapsible" => _ => { details.Toggle(); w.Advance(TimeSpan.FromMilliseconds(150)); }
                ,
                "accordion" => i => { faq.Value.Value = faq.Value.Value[0] == 0 ? Opened1 : Opened0; w.Advance(TimeSpan.FromMilliseconds(150)); }
                ,
                "tabs" => i => { w.Key(i % 3 == 2 ? Key.Enter : Key.Right); w.Advance(TimeSpan.FromMilliseconds(17)); }
                ,
                _ => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
            };
            if (scenario == "tabs")
            {
                w.Click(w.Get(Role.Tab, "A"));
            }

            if (scenario == "toolbar")
            {
                w.Click(w.Get(Role.Button, "Tool 0"));
            }

            long bytes = Allocation.Steady(step, 60, 60);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 60 steps");
        });
    }
}
