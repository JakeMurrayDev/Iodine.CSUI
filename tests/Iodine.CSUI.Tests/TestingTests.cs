using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The accessibility tree, and the testing package that drives windows through it.</summary>
public class TestingTests
{
    static readonly Rgba Grey = Rgba.Hex(0x333333);

    // ---------------------------------------------------------------- the accessibility tree

    [Fact]
    public void Roles_and_names_come_from_what_nodes_are_and_plain_boxes_are_left_out() => TestWindow.Run(() =>
    {
        var name = UI.Signal("");
        using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(6).Children(
            Text("Sign up").Heading(1),
            Div().Children(Div().Child(Text("Your details"))),                  // boxes in boxes: only the text shows
            TextField(name, placeholder: "Name").W(200),
            Div().W(80).H(30).OnClick(_ => { }).Child(Div().Child(Text("  Create \n account "))),
            Div().W(30).H(30).OnClick(_ => { }).Label("Close").Child(Text("×")),
            Div().W(20).H(20).Focusable().Role(Role.CheckBox).Label("Remember me").Checked(() => true),
            Div().AccessibilityHidden().Child(Text("decoration"))));
        Assert.Equal("""
            window
              heading "Sign up" level 1
              label "Your details"
              textbox value="" placeholder="Name" focusable
              button "Create account" focusable
              button "Close" focusable
              checkbox "Remember me" focusable checked

            """.Replace("\r", ""), w.Snapshot());
        var field = w.Get(Role.TextField);
        Assert.True(field.Bounds.Width >= 200);
        w.Click(field).Type("Ada");
        Assert.Equal("Ada", w.Get(Role.TextField).Value);
        Assert.True(w.Get(Role.TextField).Has(AccessStates.Focused));
        Assert.Equal(w.Get(Role.TextField).Node, w.Tree.Focus?.Node);
    });

    [Fact]
    public void Actions_click_focus_and_set_values_as_a_screen_reader_asks_and_a_disabled_node_refuses() => TestWindow.Run(() =>
    {
        int saved = 0;
        var steps = UI.Signal(0);
        var text = UI.Signal("hello");
        var busy = UI.Signal(false);
        using var w = new TestWindow(() => Div().SizeFull().Gap(6).Children(
            Div().W(80).H(30).OnClick(_ => saved++).Disabled(() => busy.Value).Child(Text("Save")),
            TextField(text).W(200),
            Div().W(100).H(10).Role(Role.Slider).Label("Volume").Range(() => steps.Value, 0, 10)
                .OnAccessAction(AccessAction.Increment, _ => steps.Value++)));
        var save = w.Get(Role.Button, "Save");
        w.Do(save, AccessAction.Click);
        Assert.Equal(1, saved);
        w.Do(w.Get(Role.TextField), AccessAction.Focus).Do(w.Get(Role.TextField), AccessAction.SetValue, "bye");
        Assert.Equal("bye", text.Value);
        w.Key("secondary-z");                                    // one undo step, like any edit
        Assert.Equal("hello", text.Value);
        w.Do(w.Get(Role.Slider, "Volume"), AccessAction.Increment);
        Assert.Equal(new AccessRange(1, 0, 10), w.Get(Role.Slider).Range);
        busy.Value = true;
        Assert.True(w.Get(Role.Button, "Save").Has(AccessStates.Disabled));
        Assert.Throws<InvalidOperationException>(() => w.Do(w.Get(Role.Button, "Save"), AccessAction.Click));
        Assert.Equal(1, saved);
    });

    [Fact]
    public void A_live_node_is_announced_when_its_text_changes_and_only_changed_nodes_count_as_changed() => TestWindow.Run(() =>
    {
        var status = UI.Signal("Ready");
        var heard = new List<(string, LiveRegion)>();
        using var w = new TestWindow(() => Div().SizeFull().Gap(6).Children(
            Div().Role(Role.Status).Live().Child(Text(() => status.Value)),
            Text("Other"),
            Div().W(80).H(30).OnClick(_ => { }).Child(Text("Go"))));
        w.Window.Announced += (m, p) => heard.Add((m, p));
        var before = w.Tree;
        status.Value = "Saved";
        var after = w.Tree;
        Assert.Equal([("Saved", LiveRegion.Polite)], heard);
        // The text changed, and so did the status that holds it (its child's name is part of what it says);
        // nothing else did.
        Assert.Equal(["label \"Saved\""], after.ChangedSince(before).Select(n => n.ToString()));
        w.Window.Announce("Upload finished", LiveRegion.Assertive);
        Assert.Equal(("Upload finished", LiveRegion.Assertive), heard[^1]);
        Assert.Equal(after.Count, after.ChangedSince(null).Count);
    });

    /// <summary>
    /// The window keeps its tree between requests and looks again only where the store's change marks lead (and at
    /// positions after a repaint). After each kind of change, walking every node afresh must find nothing it missed.
    /// </summary>
    [Fact]
    public void The_kept_tree_finds_what_a_walk_of_every_node_finds_after_each_kind_of_change() => TestWindow.Run(() =>
    {
        var text = UI.Signal("Hello");
        var name = UI.Signal("Name");
        var items = UI.Signal<IReadOnlyList<string>>(["one", "two", "three", "four"]);
        var show = UI.Signal(true);
        var hide = UI.Signal(false);
        var off = UI.Signal(false);
        var on = UI.Signal(false);
        var field = UI.Signal("");
        Node plain = default, cell = default;
        var heard = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Gap(4).Children(
            Text(() => text.Value),
            Div().W(120).H(24).OnClick(_ => { }).Child(Div().Child(Text(() => text.Value))),
            Div().Role(Role.Status).Live().Child(Text(() => text.Value)),
            Div().Label(() => name.Value).Focusable().W(100).H(20),
            Div().Show(() => show.Value, () => Div().W(60).H(20).OnClick(_ => { }).Child(Text("Shown"))),
            Div().Hidden(hide).Child(Text("Hideable")),
            Div().Disabled(() => off.Value).Child(Div().W(60).H(20).OnClick(_ => { }).Child(Text("Inside"))),
            Div().W(20).H(20).Role(Role.CheckBox).Label("Remember").Checked(() => on.Value),
            cell = Div().Role(Role.Cell).Child(Div().Child(Text(() => text.Value)).Child(Text("!"))),
            Div().Heading(2).Child(Div().Focusable().Child(Div().Child(Text(() => text.Value)))),   // a group between
            TextField(field, placeholder: "Name").W(200),
            Div().H(70).OverflowYScroll().FlexCol().For(items, s => Div().H(30).OnClick(_ => { }).Child(Text(s))),
            plain = Div().W(80).H(20).Child(Text("Plain"))));
        w.Window.Announced += (m, _) => heard.Add(m);

        void Check(string what)
        {
            w.Draw();
            var missed = w.Window.AccessMissed();
            Assert.True(missed.Count == 0, $"after {what}, the kept tree missed: {string.Join("; ", missed)}");
        }
        Check("mounting");
        text.Value = "Goodbye"; Check("text in a label, a button, a live status and a cell");
        Assert.Equal(["Goodbye"], heard);
        text.Value = "   "; Check("text becoming blank");
        text.Value = "Back"; Check("text coming back");
        name.Value = "Other"; Check("a bound label");
        show.Value = false; Check("a Show hiding its node");
        show.Value = true; Check("a Show making a new one");
        hide.Value = true; Check("a hidden binding");
        hide.Value = false; Check("unhiding");
        off.Value = true; Check("disabling a box");
        Assert.True(w.Get(Role.Button, "Inside").Has(AccessStates.Disabled));
        off.Value = false; Check("enabling it");
        on.Value = true; Check("a checked state");
        items.Value = ["four", "two", "three", "one"]; Check("a list reordered");
        items.Value = ["four", "two", "one"]; Check("a row removed");
        items.Value = ["four", "two", "one", "five", "six"]; Check("rows added, maybe in freed slots");
        w.Wheel(w.Get(Role.Button, "two"), 40); Check("scrolling, which makes the list a scroll view");
        w.Click(w.Get(Role.TextField)).Type("Ada"); Check("focus and typing");
        w.Window.Dispatch(new CompositionEvent("かな", 0, 2)); Check("an input method's text in progress");
        w.Window.Dispatch(new CompositionEvent("")); Check("the composition cancelled");
        w.Tab(); Check("focus moving");
        plain.OnClick(_ => { }); Check("a click handler added: a button now");
        plain.Label("Labelled"); Check("a label set");
        plain.Role(Role.Heading); Check("a role set");
        plain.AccessibilityHidden(); Check("hidden from assistive technology");
        cell.Description("A cell"); Check("a description");
        Assert.Equal("Back !", w.Get(Role.Cell).Name);
        Assert.Equal("Back", w.Get(Role.Heading).Name);
        Assert.Equal("Other", w.Get(Role.Group, "Other").Name);
        Assert.Equal(["four", "two", "one", "five", "six"], w.Get(Role.ScrollView).QueryAll(Role.Button).Select(b => b.Name));
    });

    [Fact]
    public void The_kept_trees_positions_follow_what_layout_and_scrolling_moved_and_skip_the_rest() => TestWindow.Run(() =>
    {
        var top = UI.Signal(40f);
        var wide = UI.Signal(300f);
        var cols = UI.Signal(80f);
        var rows = UI.Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 200)]);
        Node scroller = default, header = default, left = default, holder = default, built = default;
        var late = UI.Signal(false);
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Gap(4).Children(
            header = Div().W(100).OnClick(_ => { }).Child(Text("Header")),
            Div().FlexRow().Gap(4).Children(
                left = Div().W(60).H(20).OnClick(_ => { }).Child(Text("Left")),
                Div().H(20).OnClick(_ => { }).Child(Text("Right"))),
            holder = Div().Relative().H(60).Children(
                Div().Absolute().Right(10).Top(10).W(40).H(20).OnClick(_ => { }).Child(Text("Corner"))),
            Div().GridCols(GridTrack.Auto, GridTrack.Fr()).Gap(4).Children(
                Div().H(20).OnClick(_ => { }).Child(Text("Cell A")),
                Div().H(20).OnClick(_ => { }).Child(Text("Cell B"))),
            scroller = Div().H(60).OverflowYScroll().FlexCol().Children(
                Enumerable.Range(0, 6).Select(i => (Node)Div().H(30).OnClick(_ => { }).Child(Text($"Item {i}"))).ToArray()),
            list = UI.VirtualList(rows, 20, r => Div().H(20).OnClick(_ => { }).Child(Text(() => $"Row {r.Item}"))).W(300).H(100),
            Div().Show(() => late.Value, () =>
            {
                built = Div().H(40).W(200).OverflowYScroll().FlexCol().Children(
                    Enumerable.Range(0, 4).Select(i => (Node)Div().H(30).OnClick(_ => { }).Child(Text($"Late {i}"))).ToArray());
                built.ScrollOffset = new Point(0, 10);
                return built;
            })));
        Reactive.Bind(header, () => top.Value, static (n, v) => n.StyleRef.Height = v);
        Reactive.Bind(left, () => cols.Value, static (n, v) => n.StyleRef.Width = v);
        Reactive.Bind(holder, () => wide.Value, static (n, v) => n.StyleRef.Width = v);
        void Check(string what)
        {
            w.Draw();
            var missed = w.Window.AccessMissed();
            Assert.True(missed.Count == 0, $"after {what}, the kept tree missed: {string.Join("; ", missed.Take(5))}");
        }
        Check("mounting");
        int Summed(Action change)
        {
            w.Window.Accessibility();
            int before = w.Window.AccessPositionsSummed;
            change();
            w.Draw();
            w.Window.Accessibility();
            return w.Window.AccessPositionsSummed - before;
        }
        // A repaint that moves nothing sums no position; a box that grows moves what follows it, and only that.
        Assert.Equal(0, Summed(w.Window.InvalidatePaint));
        int all = Summed(() => top.Value = 60);
        Check("the first box growing, moving everything after it");
        Assert.True(Summed(() => cols.Value = 100) < all / 2);
        Check("a box in a row growing, moving its sibling");
        wide.Value = 200; Check("an absolute box's container narrowing");
        cols.Value = 140; Check("a grid's auto column following a box that grew");
        scroller.ScrollOffset = new Point(0, 50); Check("a scroll offset set");
        w.Wheel(w.Get(Role.Button, "Item 3"), 30); Check("the wheel");
        list.ScrollToIndex(150); Check("a virtual list scrolled far");
        rows.Value = [.. Enumerable.Range(0, 20)]; Check("its items cut short, so its view comes back");
        scroller.ScrollOffset = new Point(0, 500); Check("an offset past the end, held at the end by the next paint");
        // A box scrolled while it was built, before it joined the window: what scrolls in it later is still found.
        late.Value = true; Check("a scrolled box joining the window");
        built.ScrollOffset = new Point(0, 40); Check("that box scrolled again");
    });

    [Fact]
    public void The_kept_tree_keeps_up_with_the_table_through_each_of_its_operations() => TestWindow.Run(() =>
    {
        SignalsTableApp table = null!;
        using var w = TestWindow.Attach(h => (table = new SignalsTableApp(h)).Window);
        void Check(string what)
        {
            w.Draw();
            var missed = w.Window.AccessMissed();
            Assert.True(missed.Count == 0, $"after {what}, the kept tree missed: {string.Join("; ", missed.Take(5))}");
        }
        Check("mounting");
        table.Create(1000); Check("creating 1,000 rows");
        table.Select(3); Check("selecting a row");
        table.SwapRows(); Check("swapping two rows");
        table.UpdateEvery10th(); Check("relabelling every 10th row");
        table.Remove(2); Check("removing a row");
        table.Append(50); Check("appending 50");
        w.Click(w.Get(Role.Button, "+1")); Check("clicking +1");
        w.Wheel(w.QueryAll(Role.Button).First(b => b.Name.StartsWith($"{table.RowIdAt(4)} ")), 300); Check("scrolling the rows");
        table.Create(500); Check("replacing every row");
        table.Clear(); Check("clearing");
        table.Create(20); Check("creating again, in freed slots");
        Assert.Equal(20 + 13, w.Tree.Count);   // the rows, the window, its labels and buttons, and the list, a scroll view since it scrolled
    });

    [Fact]
    public void A_query_that_matches_nothing_or_too_much_says_so_and_shows_the_tree() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().W(80).H(30).OnClick(_ => { }).Child(Text("Add")),
            Div().W(80).H(30).OnClick(_ => { }).Child(Text("Add"))));
        var none = Assert.Throws<InvalidOperationException>(() => w.Get(Role.Button, "Remove"));
        Assert.Contains("No nodes match Button \"Remove\"", none.Message);
        Assert.Contains("button \"Add\"", none.Message);
        var two = Assert.Throws<InvalidOperationException>(() => w.Get(Role.Button, "Add"));
        Assert.Contains("2 nodes match", two.Message);
        Assert.Null(w.Query(Role.Button, "Remove"));
        Assert.Equal(2, w.QueryAll(Role.Button, "add", exact: false).Count);
    });

    [Fact]
    public void A_node_named_by_its_content_does_not_repeat_its_text_and_keeps_children_with_roles_of_their_own() => TestWindow.Run(() =>
    {
        int removed = 0;
        using var w = new TestWindow(() => Div().SizeFull().Gap(6).Children(
            Div().Role(Role.List).Label("Fruit").Children(
                Div().Role(Role.ListItem).Label("Apple").Child(Text("Apple")),
                Div().Role(Role.ListItem).Children(
                    Div().Child(Text("Pear")),
                    Div().W(60).H(20).OnClick(_ => removed++).Child(Text("Remove")))),
            Div().Role(Role.Cell).Child(Div().Child(Text("42"))),
            Div().Heading(2).Child(Text("Totals"))));
        Assert.Equal("""
            window
              list "Fruit"
                listitem "Apple"
                listitem "Pear"
                  button "Remove" focusable
              cell "42"
              heading "Totals" level 2

            """.Replace("\r", ""), w.Snapshot());
        w.Click(w.Get(Role.ListItem, "Pear").Get(Role.Button, "Remove"));
        Assert.Equal(1, removed);
    });

    [Fact]
    public void Run_hands_back_what_the_test_returns() =>
        Assert.Equal("button \"Go\" focusable", TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Child(Div().W(40).H(20).OnClick(_ => { }).Child(Text("Go"))));
            return w.Get(Role.Button).ToString();
        }));

    // ---------------------------------------------------------------- the testing package on the services page

    [Fact]
    public void The_services_page_reads_as_lists_of_cards_with_headings_and_buttons() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        var tree = w.Tree;
        Assert.Equal("Board", tree.Get(Role.Heading, "Board").Name);
        Assert.Equal(["To do", "Doing", "Done"], tree.QueryAll(Role.List).Select(l => l.Name));
        Assert.Equal(4, tree.Get(Role.List, "To do").QueryAll(Role.ListItem).Count);
        Assert.Equal(page.Cards(0)[0].Title, tree.Get(Role.List, "To do").QueryAll(Role.ListItem)[0].Name);
        Assert.False(tree.Get(Role.Button, "Clear done").Has(AccessStates.Disabled));
        w.Click(w.Get(Role.Button, "Clear done"));
        Assert.True(w.Get(Role.Button, "Clear done").Has(AccessStates.Disabled));
        Assert.Empty(w.Get(Role.List, "Done").QueryAll(Role.ListItem));
    });

    [Fact]
    public void A_card_dragged_by_role_lands_in_the_next_column() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        var card = w.Get(Role.List, "To do").QueryAll(Role.ListItem)[0];
        w.Drag(card, w.Get(Role.List, "Doing"));
        Assert.Equal(3, page.Cards(0).Count);
        Assert.Equal(3, page.Cards(1).Count);
        Assert.Equal(card.Name, w.Get(Role.List, "Doing").QueryAll(Role.ListItem)[^1].Name);
        Assert.False(w.Window.IsDragging);
    });

    [Fact]
    public void Shortcuts_add_cards_and_switch_the_theme_and_the_boundary_breaks_and_retries() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        Themes.System = SystemTheme.Light;
        w.Key("secondary-n");
        Assert.Equal(5, page.Cards(0).Count);
        w.Key("secondary-k secondary-t");
        Assert.True(Themes.IsDark);
        w.Click(w.Get(Role.Button, "Break it"));
        Assert.Equal("The chart's data went missing.", w.GetByText("The chart's data went missing.").Name);
        w.Click(w.Get(Role.Button, "Retry"));
        Assert.Null(w.Query(Role.Button, "Retry"));
        Assert.NotNull(w.Query(Role.Button, "Break it"));
        w.Tab();
        Assert.Equal("System", w.Tree.Focus?.Name);
    });

    [Fact]
    public void Advance_moves_time_in_frames_so_animations_finish_and_timers_fire() => TestWindow.Run(() =>
    {
        var width = UI.Animated(100f);
        int ticks = 0;
        Node box = default;
        using var w = new TestWindow(() =>
        {
            UI.Every(TimeSpan.FromMilliseconds(100), () => ticks++);
            box = Div().H(20).Bg(Grey);
            Reactive.Bind(box, () => width.Value, static (n, v) => n.StyleRef.Width = v);
            return Div().SizeFull().ItemsStart().Child(box);
        });
        width.AnimateTo(300, TimeSpan.FromMilliseconds(250));
        w.Advance(TimeSpan.FromMilliseconds(120));
        Assert.InRange(box.Layout.Width, 101, 299);
        w.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(300, box.Layout.Width);
        Assert.Equal(5, ticks);
    });

    // ---------------------------------------------------------------- the platform adapter (AccessKit)

    static int Pushed(string update) => System.Text.RegularExpressions.Regex.Count(update, @"\(#\d+, Node \{");
    static ulong Id(TestWindow w, AccessNode n) => SignalWindow.AccessKitId(n.Node, w.Tree.Root.Node);

    [Fact]
    public void The_platform_adapter_gets_the_whole_tree_once_then_only_what_changed()
    {
        if (!AccessKit.Available) Assert.Skip("AccessKit's native library isn't shipped for this platform yet");
        TestWindow.Run(() =>
        {
            var name = UI.Signal("");
            var on = UI.Signal(true);
            using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(6).Children(
                Text("Sign up").Heading(1),
                TextField(name, placeholder: "Name").W(200),
                Div().W(80).H(30).OnClick(_ => { }).Child(Text("Create")),
                Div().W(20).H(20).Focusable().Role(Role.CheckBox).Label("Remember me").Checked(() => on.Value)), scale: 2);
            var full = w.Window.AccessKitUpdate(full: true);
            Assert.Equal(5, Pushed(full));
            Assert.Contains("root: #1, toolkit_name: Some(\"Iodine\")", full);
            Assert.Contains("role: Window", full);
            Assert.Contains("transform: Affine([2.0, 0.0, 0.0, 2.0, 0.0, 0.0])", full);          // logical px to physical
            Assert.Contains("role: Heading, actions: [ScrollIntoView], label: \"Sign up\", level: 1", full);
            Assert.Contains("role: TextInput, actions: [Focus, ScrollIntoView, SetValue], value: \"\", placeholder: \"Name\"", full);
            Assert.Contains("role: Button, actions: [Click, Focus, ScrollIntoView], label: \"Create\", bounds: Rect { x0: 10.0, y0: 72.0, x1: 90.0, y1: 102.0 }", full);
            Assert.Contains("label: \"Remember me\", toggled: True", full);

            Assert.Equal(0, Pushed(w.Window.AccessKitUpdate(full: false)));      // nothing changed: just the focus
            w.Click(w.Get(Role.TextField)).Type("Ada");
            var typed = w.Window.AccessKitUpdate(full: false);
            Assert.Equal(1, Pushed(typed));
            Assert.Contains("value: \"Ada\"", typed);
            Assert.Contains($"focus: #{Id(w, w.Get(Role.TextField))} ", typed);
            on.Value = false;
            w.Draw();
            Assert.Contains("toggled: False", w.Window.AccessKitUpdate(full: false));
            w.Tab();
            Assert.Equal(0, Pushed(w.Window.AccessKitUpdate(full: false)));       // focus moved and nothing else
        });
    }

    [Fact]
    public void Labels_name_what_they_label_and_meters_radio_groups_spin_buttons_and_orientation_reach_the_platform()
    {
        if (!AccessKit.Available) Assert.Skip("AccessKit's native library isn't shipped for this platform yet");
        TestWindow.Run(() =>
        {
            var words = UI.Signal("Accept the terms");
            var label = Text(() => words.Value);
            using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(6).Children(
                Div().FlexRow().Gap(4).Children(
                    Div().W(20).H(20).Focusable().Role(Role.CheckBox).Label("ignored").LabelledBy(label).Checked(() => false),
                    label),
                Div().W(80).H(8).Role(Role.Meter).Label("Battery").Range(() => 0.4, 0, 1),
                Div().FlexRow().Role(Role.RadioGroup).Label("Size").Child(Div().W(20).H(20).Focusable().Role(Role.RadioButton).Label("Small")),
                Div().W(60).H(20).Focusable().Role(Role.SpinButton).Label("Quantity"),
                Div().W(1).H(20).Role(Role.Separator).AccessOrientation(Iodine.CSUI.Orientation.Vertical)));
            Assert.Equal("Accept the terms", w.Get(Role.CheckBox).Name);
            Assert.True(w.Get(Role.Separator).Has(AccessStates.Vertical));
            var full = w.Window.AccessKitUpdate(full: true);
            Assert.Contains("role: CheckBox", full);
            Assert.Contains("label: \"Accept the terms\", toggled: False", full);
            Assert.Contains("role: Meter", full);
            Assert.Contains("role: RadioGroup", full);
            Assert.Contains("role: SpinButton", full);
            Assert.Contains("orientation: Vertical", full);

            words.Value = "Accept every term";
            w.Draw();
            var renamed = w.Window.AccessKitUpdate(full: false);
            Assert.Contains("label: \"Accept every term\", toggled: False", renamed);
            Assert.Equal("Accept every term", w.Get(Role.CheckBox).Name);
        });
    }

    [Fact]
    public void A_screen_readers_requests_click_focus_and_set_values_and_stale_or_disabled_targets_are_refused()
    {
        if (!AccessKit.Available) Assert.Skip("AccessKit's native library isn't shipped for this platform yet");
        TestWindow.Run(() =>
        {
            int clicks = 0;
            var text = UI.Signal("");
            var steps = UI.Signal(0);
            var busy = UI.Signal(false);
            Node gone = default;
            var show = UI.Signal(true);
            using var w = new TestWindow(() => Div().SizeFull().Gap(6).Children(
                Div().W(80).H(30).OnClick(_ => clicks++).Disabled(() => busy.Value).Child(Text("Save")),
                TextField(text).W(200),
                Div().W(100).H(10).Role(Role.Slider).Label("Volume").Range(() => steps.Value, 0, 10)
                    .OnAccessAction(AccessAction.Increment, _ => steps.Value++),
                Div().Show(() => show.Value, () => gone = Div().W(40).H(20).OnClick(_ => clicks += 100).Child(Text("Gone")))));
            Assert.Contains("role: Slider, actions: [Increment, ScrollIntoView], label: \"Volume\"", w.Window.AccessKitUpdate(full: true));
            w.Window.AccessKitRequest(AccessKit.ActionClick, Id(w, w.Get(Role.Button, "Save")));
            Assert.Equal(1, clicks);
            w.Window.AccessKitRequest(AccessKit.ActionFocus, Id(w, w.Get(Role.TextField)));
            w.Window.AccessKitRequest(AccessKit.ActionSetValue, Id(w, w.Get(Role.TextField)), "Grace");
            Assert.Equal("Grace", text.Value);
            Assert.Equal(w.Get(Role.TextField).Node, w.Window.Focused);
            w.Window.AccessKitRequest(AccessKit.ActionIncrement, Id(w, w.Get(Role.Slider)));
            Assert.Equal(1, steps.Value);
            var stale = Id(w, w.Get(Role.Button, "Gone"));
            show.Value = false;
            w.Draw();
            w.Window.AccessKitRequest(AccessKit.ActionClick, stale);
            busy.Value = true;
            w.Draw();
            Assert.DoesNotContain("Click", w.Window.AccessKitUpdate(full: false));   // disabled: no actions offered
            w.Window.AccessKitRequest(AccessKit.ActionClick, Id(w, w.Get(Role.Button, "Save")));
            Assert.Equal(1, clicks);
        });
    }

    [Fact]
    public void An_announcement_reaches_the_adapter_as_a_live_node_under_the_window()
    {
        if (!AccessKit.Available) Assert.Skip("AccessKit's native library isn't shipped for this platform yet");
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Child(Text("Page")));
            w.Window.AccessKitUpdate(full: true);
            w.Window.Announce("Upload finished");
            var update = w.Window.AccessKitUpdate(full: false);
            Assert.Contains("(#2, Node { role: Label, value: \"Upload finished\", live: Polite", update);
            Assert.Contains(", #2]", update);                                        // a child of the window
            Assert.Equal(2, Pushed(update));
            Assert.Equal(0, Pushed(w.Window.AccessKitUpdate(full: false)));
            w.Window.Announce("Disk full", LiveRegion.Assertive);
            Assert.Contains("value: \"Disk full\", live: Assertive", w.Window.AccessKitUpdate(full: false));
        });
    }

    // ---------------------------------------------------------------- the inspector

    [Fact]
    public void The_inspector_picks_any_node_under_the_pointer_without_the_app_seeing_the_click() => TestWindow.Run(() =>
    {
        int clicks = 0;
        Node card = default, inner = default, label = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
            card = Div().W(300).H(120).P(10).M(8).Bg(Grey).OnClick(_ => clicks++).Children(
                inner = Div().H(40).Children(label = Text("Title")))));
        int quads = w.Window.LastStats.Quads;
        w.Key("alt-secondary-i");
        Assert.True(w.Window.InspectorOpen);
        Assert.True(w.Window.InspectorPicking);
        Assert.True(w.Window.LastStats.Quads > quads);              // the panel
        w.Hover(new Point(card.WindowPosition.X + 200, card.WindowPosition.Y + 80));
        Assert.Equal(card, w.Window.Inspected);                       // a box, though only its parent handles input
        w.Hover(label);
        Assert.Equal(label, w.Window.Inspected);
        w.Key("up");
        Assert.Equal(inner, w.Window.Inspected);
        w.Key("down");
        Assert.Equal(label, w.Window.Inspected);
        w.Click(inner);
        Assert.Equal(0, clicks);                                      // picking took the click
        Assert.False(w.Window.InspectorPicking);
        Assert.Equal(inner, w.Window.Inspected);
        w.Click(inner);
        Assert.Equal(1, clicks);                                      // once picked, the app has its input back
        Assert.Equal(inner, w.Window.Inspected);
        w.Key("alt-secondary-i");                                     // pick again
        Assert.True(w.Window.InspectorPicking);
        w.Key("alt-secondary-i");                                     // and close
        Assert.False(w.Window.InspectorOpen);
        Assert.Equal(quads, w.Window.LastStats.Quads);
        Assert.DoesNotContain(w.Tree.All, n => n.Name == "Inspector");
    });

    static TestWindow Mount(Func<IRenderHost, ISignalsPage> make) => TestWindow.Attach(h => make(h).Window);
}
