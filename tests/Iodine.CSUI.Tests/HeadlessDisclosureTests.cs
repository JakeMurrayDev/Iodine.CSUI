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
        Assert.False(panel.IsAlive);
        Assert.True(w.Get(Role.Button, "Details").Has(AccessStates.Collapsed));

        w.Click(trigger);
        Assert.True(details.Open);
        Assert.True(w.Get(Role.Button, "Details").Has(AccessStates.Expanded));
        Assert.True(panel.IsAlive);
        Assert.Equal(0, panel.Layout.Height);                        // its first frame is its Starting one
        Assert.True((root.States & NodeStates.Starting) != 0);
        w.Advance(TimeSpan.FromMilliseconds(70));
        Assert.InRange(panel.Layout.Height, 1, 59);                  // sliding open
        Assert.Equal(60, details.PanelSize.Height);
        w.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(60, panel.Layout.Height);
        Assert.True(float.IsNaN(details.PanelSize.Height));         // auto again once open
        Assert.Equal(TransitionStatus.None, details.Status);

        w.Click(trigger);
        Assert.False(details.Open);
        Assert.True(panel.IsAlive);
        w.Advance(TimeSpan.FromMilliseconds(70));
        Assert.InRange(panel.Layout.Height, 1, 59);                  // sliding shut
        Assert.True((root.States & NodeStates.Ending) != 0);
        w.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(panel.IsAlive);
        Assert.False((root.States & NodeStates.Ending) != 0);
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
        Assert.Equal(0, panel.Layout.Height);
        w.Advance(TimeSpan.FromMilliseconds(70));
        Assert.Equal(40, details.PanelSize.Height);                   // two rows of two, measured as a grid
        Assert.InRange(panel.Layout.Height, 1, 39);
        w.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(40, panel.Layout.Height);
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
        Assert.Equal(60, panel.Layout.Height);
        Assert.False((panel.States & NodeStates.Starting) != 0);
        w.Advance(TimeSpan.FromMilliseconds(50));
        rows.Value = 4;
        w.Draw();
        Assert.Equal(80, panel.Layout.Height);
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
        Assert.InRange(mid, 1, 59);
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(34));
        Assert.True(panel.IsAlive);
        Assert.InRange(panel.Layout.Height, mid, 60);                // turned back, growing
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(60, panel.Layout.Height);
        Assert.True(float.IsNaN(details.PanelSize.Height));
    });

    [Fact]
    public void A_collapsible_can_refuse_and_a_disabled_one_takes_no_press() => TestWindow.Run(() =>
    {
        bool refuse = true, off = false;
        int asked = 0;
        var details = new Collapsible
        {
            Disabled = () => off,
            OnChange = (bool open, ref ChangeDetails d) => { asked++; Assert.Equal(ChangeReason.TriggerPress, d.Reason); if (refuse) d.Cancel(); },
        };
        Node trigger = default;
        using var w = new TestWindow(() => details.Root(Div().SizeFull().Children(
            trigger = details.Trigger(Box(40).Label("Details")),
            details.Panel(Div(), () => Box()))));
        w.Click(trigger);
        Assert.Equal(1, asked);
        Assert.False(details.Open);
        refuse = false;
        w.Tab().Key(Key.Enter);
        Assert.True(details.Open);
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        Assert.True(details.Open);                                   // Space acts on release
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        Assert.False(details.Open);
        off = true;
        w.Click(trigger);
        Assert.Equal(3, asked);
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
        Assert.Equal(1, built);
        Assert.True(panel.IsAlive);
        Assert.True(panel.Style.Hidden);
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(panel.Style.Hidden);
        w.Click(trigger).Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(panel.Style.Hidden);
        Assert.Equal(1, built);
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
                item.Panel(Div(), () => { var p = Sliding(Div()); if (panels != null) panels[v] = p; return p; }))));
        }
        return root;
    }

    [Fact]
    public void An_accordion_opens_one_item_at_a_time_and_the_one_closing_slides_shut_as_the_next_opens() => TestWindow.Run(() =>
    {
        var faq = new Accordion<string>();
        var panels = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Sections(faq, ["a", "b", "c"], panels));
        Assert.Empty(faq.Value.Value);
        Assert.Equal(3, w.QueryAll(Role.Heading).Count);
        Assert.Equal(3, w.QueryAll(Role.Heading)[0].Level);

        w.Click(w.Get(Role.Button, "A")).Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(["a"], faq.Value.Value);
        Assert.True(w.Get(Role.Button, "A").Has(AccessStates.Expanded));
        Assert.Equal("A", w.Get(Role.Region).Name);                  // the panel is a region the trigger names
        Assert.Equal(60, panels["a"].Layout.Height);

        w.Click(w.Get(Role.Button, "B")).Advance(TimeSpan.FromMilliseconds(70));
        Assert.Equal(["b"], faq.Value.Value);
        Assert.True(panels["a"].IsAlive);                            // A slides shut while B slides open
        Assert.True((panels["a"].States & NodeStates.Ending) != 0);
        Assert.InRange(panels["a"].Layout.Height, 1, 59);
        Assert.InRange(panels["b"].Layout.Height, 1, 59);
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.False(panels["a"].IsAlive);
        Assert.Equal(60, panels["b"].Layout.Height);

        w.Click(w.Get(Role.Button, "B")).Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(faq.Value.Value);                               // pressing the open one closes it
        Assert.False(panels["b"].IsAlive);
    });

    [Fact]
    public void An_accordion_of_several_holds_them_in_the_order_opened() => TestWindow.Run(() =>
    {
        var faq = new Accordion<int>(2) { Multiple = true };
        using var w = new TestWindow(() => Sections(faq, [1, 2, 3]));
        w.Click(w.Get(Role.Button, "3")).Click(w.Get(Role.Button, "1"));
        Assert.Equal([2, 3, 1], faq.Value.Value);
        w.Click(w.Get(Role.Button, "3"));
        Assert.Equal([2, 1], faq.Value.Value);
        Assert.True(w.Get(Role.Button, "2").Has(AccessStates.Expanded));
        Assert.True(w.Get(Role.Button, "3").Has(AccessStates.Collapsed));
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
                if (rootRefuses) d.Cancel();
            },
        };
        using var w = new TestWindow(() => Sections(faq, ["a", "b"], onOpenChange: (bool open, ref ChangeDetails d) =>
        {
            log.Add($"item {open}");
            if (itemRefuses) d.Cancel();
        }));
        w.Click(w.Get(Role.Button, "A"));
        Assert.Equal(["item True", "root a TriggerPress"], log);
        Assert.Equal(["a"], faq.Value.Value);
        log.Clear();
        itemRefuses = true;
        w.Click(w.Get(Role.Button, "B"));
        Assert.Equal(["item True"], log);                            // refused by the item: the accordion isn't asked
        Assert.Equal(["a"], faq.Value.Value);
        itemRefuses = false;
        rootRefuses = true;
        w.Click(w.Get(Role.Button, "B"));
        Assert.Equal(["a"], faq.Value.Value);
    });

    [Fact]
    public void Accordion_triggers_are_each_a_Tab_stop_take_Enter_and_Space_and_ignore_the_arrows() => TestWindow.Run(() =>
    {
        var off = Signal(false);
        var faq = new Accordion<string> { Disabled = () => off.Value };
        using var w = new TestWindow(() => Sections(faq, ["a", "b", "c"], disabled: v => v == "c" ? () => true : null));
        w.Tab();
        Assert.Equal("A", FocusedName(w));
        w.Key(Key.Down);
        Assert.Equal("A", FocusedName(w));                           // no arrow keys between triggers
        w.Tab();
        Assert.Equal("B", FocusedName(w));
        w.Tab();
        Assert.NotEqual("C", FocusedName(w));                         // a disabled trigger isn't a stop
        w.Tab(backward: true);
        w.Key(Key.Enter);
        Assert.Equal(["b"], faq.Value.Value);
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        Assert.Equal(["b"], faq.Value.Value);                        // Space acts on release
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        Assert.Empty(faq.Value.Value);
        w.Click(w.Get(Role.Button, "C"));
        Assert.Empty(faq.Value.Value);
        off.Value = true;
        w.Click(w.Get(Role.Button, "A"));
        Assert.Empty(faq.Value.Value);                               // the whole accordion is disabled
        Assert.True(w.Get(Role.Button, "A").Has(AccessStates.Disabled));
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
            tabs.Panel(root, v, () => { var p = Box().Label("Panel " + v); if (panels != null) panels[v] = p; return p; }, keepMounted);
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
        Assert.Equal(new Bounds(40, 0, 60, 20), tabs.SelectedTabBounds);
        Assert.Equal(60, ind.Layout.Width);
        w.Click(w.Get(Role.Tab, "A"));
        Assert.Equal(40, ind.Layout.Width);
    });

    [Fact]
    public void A_tab_list_is_one_Tab_stop_whose_arrows_move_focus_and_whose_Enter_Space_and_clicks_select() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        var panels = new Dictionary<string, Node>();
        using var w = new TestWindow(() => TabSet(tabs, panels));
        Assert.True(w.Get(Role.Tab, "A").Has(AccessStates.Selected));
        Assert.Equal("A", w.Get(Role.TabPanel).Name);               // the panel is named by its tab
        Assert.True(panels["a"].IsAlive);
        Assert.False(panels.ContainsKey("b"));

        w.Tab();
        Assert.Equal("A", FocusedName(w));
        w.Key(Key.Right);
        Assert.Equal("B", FocusedName(w));
        Assert.Equal("a", tabs.Value.Value);                         // moving focus selects nothing
        w.Key(Key.End);
        Assert.Equal("C", FocusedName(w));
        w.Key(Key.Right);
        Assert.Equal("A", FocusedName(w));                           // wraps
        w.Key(Key.Left).Key(Key.Enter);
        Assert.Equal("c", tabs.Value.Value);
        Assert.Equal(ActivationDirection.Right, tabs.ActivationDirection);
        w.Key(Key.Home).Key(Key.Space);
        Assert.Equal("a", tabs.Value.Value);                         // Space selects on key down here
        Assert.Equal(ActivationDirection.Left, tabs.ActivationDirection);
        w.Click(w.Get(Role.Tab, "B"));
        Assert.Equal("b", tabs.Value.Value);
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(panels["a"].IsAlive);
        Assert.Equal("B", w.Get(Role.TabPanel).Name);

        w.Tab();
        Assert.Equal(Role.TabPanel, w.Tree.Focus?.Role);             // the open panel is the next stop
        Assert.Equal("B", FocusedName(w));
        w.Tab(backward: true);
        Assert.Equal("B", FocusedName(w));
    });

    [Fact]
    public void A_disabled_tab_takes_focus_but_is_never_selected() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        using var w = new TestWindow(() => TabSet(tabs, disabled: v => v == "b" ? () => true : null));
        w.Tab().Key(Key.Right);
        Assert.Equal("B", FocusedName(w));
        Assert.True(w.Get(Role.Tab, "B").Has(AccessStates.Disabled));
        w.Key(Key.Enter).Key(Key.Space).Click(w.Get(Role.Tab, "B"));
        Assert.Equal("a", tabs.Value.Value);
        w.Key(Key.Right);
        Assert.Equal("C", FocusedName(w));                           // the arrows still go on from it
    });

    [Fact]
    public void Tabs_that_select_on_focus_select_as_the_arrows_move_and_can_refuse() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var reasons = new List<ChangeReason>();
        var tabs = new Tabs<string?>("a")
        {
            ActivateOnFocus = true,
            OnChange = (string? v, ref ChangeDetails d) => { reasons.Add(d.Reason); if (refuse) d.Cancel(); },
        };
        using var w = new TestWindow(() => TabSet(tabs));
        w.Tab().Key(Key.Right);
        Assert.Equal("b", tabs.Value.Value);
        refuse = true;
        w.Key(Key.Right);
        Assert.Equal("C", FocusedName(w));
        Assert.Equal("b", tabs.Value.Value);
        Assert.Equal([ChangeReason.None, ChangeReason.None], reasons);
    });

    [Fact]
    public void A_vertical_tab_list_takes_Up_and_Down_and_a_right_to_left_one_swaps_Left_and_Right() => TestWindow.Run(() =>
    {
        var down = new Tabs<string?>("a") { Orientation = Orientation.Vertical };
        var rtl = new Tabs<string?>("a") { Direction = TextDirection.RightToLeft };
        using var w = new TestWindow(() => Div().SizeFull().Children(TabSet(down), TabSet(rtl)));
        Assert.True(w.QueryAll(Role.TabList)[0].Has(AccessStates.Vertical));
        w.Tab().Key(Key.Right);
        Assert.Equal("A", FocusedName(w));
        w.Key(Key.Down);
        Assert.Equal("B", FocusedName(w));
        w.Tab().Tab();                                               // past the open panel to the second list
        Assert.Equal("A", FocusedName(w));
        w.Key(Key.Left);
        Assert.Equal("B", FocusedName(w));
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
        Assert.Equal("b", tabs.Value.Value);
        Assert.Equal(["b Initial"], log);

        tabs.Select("c");
        w.Advance(TimeSpan.FromMilliseconds(17));
        Assert.Equal("c", tabs.Value.Value);
        showC.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(34));
        Assert.Equal("b", tabs.Value.Value);                         // its tab gone: the first enabled one
        Assert.Equal(ActivationDirection.None, tabs.ActivationDirection);
        offA.Value = false;
        tabs.Select("a");
        w.Advance(TimeSpan.FromMilliseconds(17));
        offA.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(34));
        Assert.Equal("b", tabs.Value.Value);                         // its tab disabled
        Assert.Equal(["b Initial", "c None", "b Missing", "a None", "b Disabled"], log);
    });

    [Fact]
    public void A_value_given_at_a_disabled_tab_stays_selected() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("b");
        using var w = new TestWindow(() => TabSet(tabs, disabled: v => v == "b" ? () => true : null));
        w.Draw();
        Assert.Equal("b", tabs.Value.Value);
        Assert.True(w.Get(Role.Tab, "B").Has(AccessStates.Selected));
    });

    static float Moved(Node n) => n.Store.EffectsOf(n.Id).Transform is { } t ? t.Matrix.M31 : 0;

    [Fact]
    public void The_indicator_sits_under_the_selected_tab_in_the_frame_it_changes() => TestWindow.Run(() =>
    {
        var tabs = new Tabs<string?>("a");
        Node indicator = default;
        using var w = new TestWindow(() => TabSet(tabs, indicator: n => indicator = n));
        Assert.Equal(new Bounds(0, 0, 40, 20), tabs.SelectedTabBounds);
        Assert.Equal(40, indicator.Layout.Width);
        Assert.Equal(new Point(0, 18), indicator.WindowPosition);   // at the list's start, moved by a translation
        Assert.Equal(0, Moved(indicator));
        tabs.Select("c");
        w.Draw();
        Assert.Equal(new Bounds(100, 0, 80, 20), tabs.SelectedTabBounds);
        Assert.Equal(80, indicator.Layout.Width);
        Assert.Equal(100, Moved(indicator));
        tabs.Value.Value = null;
        w.Draw();
        Assert.Null(tabs.SelectedTabBounds);
        Assert.True(indicator.Style.Hidden);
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
        Assert.True(w.Get(Role.Toolbar).Has(AccessStates.Horizontal));
        Assert.True(w.Get(Role.Separator).Has(AccessStates.Vertical));   // across the toolbar
        w.Tab();
        Assert.Equal("Bold", FocusedName(w));
        w.Key(Key.Right);
        Assert.Equal("Cut", FocusedName(w));                         // disabled, still reachable
        w.Key(Key.Enter).Key(Key.Space);
        Assert.Equal(0, clicks);
        w.Key(Key.Right);
        Assert.Equal("Share", FocusedName(w));                       // past the one that can't take focus disabled
        w.Key(Key.Space);
        Assert.Equal(1, clicks);                                     // Space clicks on key down here
        int below = keysBelow;
        w.Key(Key.Right).Key(Key.Down).Key(Key.Home);
        Assert.Equal("Share", FocusedName(w));
        Assert.Equal(below + 3, keysBelow);                          // the end, the other axis and Home go on up
        w.Tab(backward: true).Tab();
        Assert.Equal("Share", FocusedName(w));                       // the stop stayed where focus was
        cutOff.Value = false;
        w.Key(Key.Left).Key(Key.Enter);
        Assert.Equal(2, clicks);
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
        Assert.Equal("Bold", FocusedName(w));
        w.Key(Key.Space).Key(Key.Right);
        Assert.Equal(["bold"], format.Value.Value);
        Assert.Equal("Italic", FocusedName(w));                      // a disabled toggle is passed over
        w.Key(Key.Right);
        Assert.Equal("Copy", FocusedName(w));
        w.Tab();
        Assert.NotEqual("Paste", FocusedName(w));                    // one stop for all of it
        w.Tab(backward: true).Key(Key.Right).Key(Key.Right);
        Assert.Equal("Help", FocusedName(w));
        Assert.Equal(Role.Link, w.Tree.Focus?.Role);
        w.Key(Key.Space);
        Assert.False(groupOff.Value);                                // a link follows on Enter, not Space
        w.Key(Key.Enter);
        Assert.True(groupOff.Value);
        Assert.True(w.Get(Role.Button, "Copy").Has(AccessStates.Disabled));
        Assert.True(w.Get(Role.Button, "Paste").Has(AccessStates.Disabled));
        Assert.Equal(2, w.QueryAll(Role.Group).Count);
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
        Assert.Equal("Zoom", FocusedName(w));
        Assert.Equal((0, 3), w.Focused.Selection);                   // arriving selects it all
        w.Key(Key.Right);
        Assert.Equal("Zoom", FocusedName(w));                        // the first arrow ends the selection
        Assert.Equal((3, 3), w.Focused.Selection);
        w.Key(Key.Left);
        Assert.Equal("Zoom", FocusedName(w));                        // the caret moves
        w.Key(Key.Right).Key(Key.Right);
        Assert.Equal("Reset", FocusedName(w));                       // at the end, the arrow moves on
        w.Key(Key.Left);
        Assert.Equal("Zoom", FocusedName(w));
        w.Key(Key.Left);                                             // arriving selected it all: Left goes to its start
        Assert.Equal((0, 0), w.Focused.Selection);
        w.Key(Key.Left);
        Assert.Equal("Fit", FocusedName(w));
        zoom.Value = "";
        w.Key(Key.Right).Key(Key.Right);
        Assert.Equal("Reset", FocusedName(w));                       // an empty field passes at once
    });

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
            for (int i = 0; i < 4; i++) tools.Child(bar.Button(Box().Label($"Tool {i}").OnClick(_ => { })));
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
            "collapsible" => _ => { details.Toggle(); w.Advance(TimeSpan.FromMilliseconds(150)); },
            "accordion" => i => { faq.Value.Value = faq.Value.Value[0] == 0 ? Opened1 : Opened0; w.Advance(TimeSpan.FromMilliseconds(150)); },
            "tabs" => i => { w.Key(i % 3 == 2 ? Key.Enter : Key.Right); w.Advance(TimeSpan.FromMilliseconds(17)); },
            _ => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
        };
        if (scenario == "tabs") w.Click(w.Get(Role.Tab, "A"));
        if (scenario == "toolbar") w.Click(w.Get(Role.Button, "Tool 0"));
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 60 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 60; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 60 steps");
    });

    static readonly ImmutableArray<int> Opened0 = [0], Opened1 = [1];
}
