using System.Buffers;
using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The accessibility tree, and the testing package that drives windows through it.</summary>
public class TestingTests
{
    static readonly Rgba Grey = Rgba.Hex(0x333333);

    [Fact]
    public void Roles_and_names_come_from_what_nodes_are_and_plain_boxes_are_left_out() => TestWindow.Run(() =>
    {
        var name = UI.Signal("");
        using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(6).Children(
            Text("Sign up").Heading(1),
            Div().Children(Div().Child(Text("Your details"))),
            TextField(name, placeholder: "Name").W(200),
            Div().W(80).H(30).OnClick(_ => { }).Child(Div().Child(Text("  Create \n account "))),
            Div().W(30).H(30).OnClick(_ => { }).Label("Close").Child(Text("×")),
            Div().W(20).H(20).Focusable().Role(Role.CheckBox).Label("Remember me").Checked(() => true),
            Div().AccessibilityHidden().Child(Text("decoration"))));
        w.Snapshot().Should().Be("""
            window
              heading "Sign up" level 1
              label "Your details"
              textbox value="" placeholder="Name" focusable
              button "Create account" focusable
              button "Close" focusable
              checkbox "Remember me" focusable checked

            """.Replace("\r", ""));
        var field = w.Get(Role.TextField);
        (field.Bounds.Width >= 200).Should().BeTrue();
        w.Click(field).Type("Ada");
        w.Get(Role.TextField).Value.Should().Be("Ada");
        w.Get(Role.TextField).Has(AccessStates.Focused).Should().BeTrue();
        (w.Tree.Focus?.Node).Should().Be(w.Get(Role.TextField).Node);
    });

    [Fact]
    public void A_value_that_is_written_makes_its_words_when_they_are_asked_for() => TestWindow.Run(() =>
    {
        var (speed, calm) = (UI.Signal(12.04), UI.Signal(false));
        using var w = new TestWindow(() => UI.Div().Child(UI.Div().Role(Role.Meter).Label("Wind").Size(20)
            .AccessValue(t => _ = calm.Value ? t : t.Append(speed.Value, "0.0").Append(" knots"))));
        w.Draw();
        w.CheckAllocations(i => speed.Value = 10 + i % 90 * 0.5, steps: 200);
        speed.Value = 12.04;
        var gauge = w.Get(Role.Meter, "Wind");
        gauge.Value.Should().Be("12.0 knots");
        var tree = w.Window.Accessibility();
        speed.Value = 12.01;
        w.Window.Accessibility().ChangedSince(tree).Should().BeEmpty("it reads the same");
        speed.Value = 112.5;
        w.Window.Accessibility().ChangedSince(tree).Should().ContainSingle().Which.Value.Should().Be("112.5 knots");
        w.Get(Role.Meter, "Wind").Value.Should().BeSameAs(w.Get(Role.Meter, "Wind").Value);
        calm.Value = true;
        w.Get(Role.Meter, "Wind").Value.Should().BeEmpty();
        gauge.Node.AccessValue(static () => "given");
        speed.Value = 3;
        w.Get(Role.Meter, "Wind").Value.Should().Be("given", "the last declaration wins");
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
        saved.Should().Be(1);
        w.Do(w.Get(Role.TextField), AccessAction.Focus).Do(w.Get(Role.TextField), AccessAction.SetValue, "bye");
        text.Value.Should().Be("bye");
        w.Key("secondary-z");
        text.Value.Should().Be("hello");
        w.Do(w.Get(Role.Slider, "Volume"), AccessAction.Increment);
        w.Get(Role.Slider).Range.Should().Be(new AccessRange(1, 0, 10));
        busy.Value = true;
        w.Get(Role.Button, "Save").Has(AccessStates.Disabled).Should().BeTrue();
        FluentActions.Invoking(() => w.Do(w.Get(Role.Button, "Save"), AccessAction.Click)).Should().ThrowExactly<InvalidOperationException>();
        saved.Should().Be(1);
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
        heard.Should().Equal([("Saved", LiveRegion.Polite)]);
        after.ChangedSince(before).Select(n => n.ToString()).Should().Equal(["label \"Saved\""]);
        w.Window.Announce("Upload finished", LiveRegion.Assertive);
        heard[^1].Should().Be(("Upload finished", LiveRegion.Assertive));
        after.ChangedSince(null).Count.Should().Be(after.Count);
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
        Node plain = default, cell = default, pane = default, clipped = default;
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
            Div().Heading(2).Child(Div().Focusable().Child(Div().Child(Text(() => text.Value)))),
            TextField(field, placeholder: "Name").W(200),
            Div().H(70).OverflowYScroll().FlexCol().For(items, s => Div().H(30).OnClick(_ => { }).Child(Text(s))),
            pane = Div().W(80).H(20).OverflowScroll().Label("Pane").Child(Div().H(60)),
            clipped = Div().W(80).H(20).OverflowHidden().Label("Clipped").Child(Div().H(60)),
            plain = Div().W(80).H(20).Child(Text("Plain"))));
        w.Window.Announced += (m, _) => heard.Add(m);

        void Check(string what)
        {
            w.Draw();
            var missed = w.Window.AccessMissed();
            (missed.Count == 0).Should().BeTrue($"after {what}, the kept tree missed: {string.Join("; ", missed)}");
        }
        Check("mounting");
        text.Value = "Goodbye"; Check("text in a label, a button, a live status and a cell");
        heard.Should().Equal(["Goodbye"]);
        text.Value = "   "; Check("text becoming blank");
        text.Value = "Back"; Check("text coming back");
        name.Value = "Other"; Check("a bound label");
        show.Value = false; Check("a Show hiding its node");
        show.Value = true; Check("a Show making a new one");
        hide.Value = true; Check("a hidden binding");
        hide.Value = false; Check("unhiding");
        off.Value = true; Check("disabling a box");
        w.Get(Role.Button, "Inside").Has(AccessStates.Disabled).Should().BeTrue();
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
        w.Get(Role.Cell).Name.Should().Be("Back !");
        w.Get(Role.Heading).Name.Should().Be("Back");
        w.Get(Role.Group, "Other").Name.Should().Be("Other");
        w.Get(Role.ScrollView, "Pane").Node.Should().Be(pane, "a named view says what it is before it has scrolled");
        w.Get(Role.Group, "Clipped").Node.Should().Be(clipped);
        pane.OverflowHidden(); Check("a named view that scrolls no more");
        w.Query(Role.ScrollView, "Pane").Should().BeNull();
        w.Get(Role.ScrollView).QueryAll(Role.Button).Select(b => b.Name).Should().Equal(["four", "two", "one", "five", "six"]);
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
            (missed.Count == 0).Should().BeTrue($"after {what}, the kept tree missed: {string.Join("; ", missed.Take(5))}");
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
        Summed(w.Window.InvalidatePaint).Should().Be(0);
        int all = Summed(() => top.Value = 60);
        Check("the first box growing, moving everything after it");
        (Summed(() => cols.Value = 100) < all / 2).Should().BeTrue();
        Check("a box in a row growing, moving its sibling");
        wide.Value = 200; Check("an absolute box's container narrowing");
        cols.Value = 140; Check("a grid's auto column following a box that grew");
        scroller.ScrollOffset = new Point(0, 50); Check("a scroll offset set");
        w.Wheel(w.Get(Role.Button, "Item 3"), 30); Check("the wheel");
        list.ScrollToIndex(150); Check("a virtual list scrolled far");
        rows.Value = [.. Enumerable.Range(0, 20)]; Check("its items cut short, so its view comes back");
        scroller.ScrollOffset = new Point(0, 500); Check("an offset past the end, held at the end by the next paint");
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
            (missed.Count == 0).Should().BeTrue($"after {what}, the kept tree missed: {string.Join("; ", missed.Take(5))}");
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
        w.Tree.Count.Should().Be(20 + 13);
    });

    [Fact]
    public void A_query_that_matches_nothing_or_too_much_says_so_and_shows_the_tree() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().W(80).H(30).OnClick(_ => { }).Child(Text("Add")),
            Div().W(80).H(30).OnClick(_ => { }).Child(Text("Add"))));
        var none = FluentActions.Invoking(() => w.Get(Role.Button, "Remove")).Should().ThrowExactly<InvalidOperationException>().Which;
        none.Message.Should().Contain("No nodes match Button \"Remove\"");
        none.Message.Should().Contain("button \"Add\"");
        var two = FluentActions.Invoking(() => w.Get(Role.Button, "Add")).Should().ThrowExactly<InvalidOperationException>().Which;
        two.Message.Should().Contain("2 nodes match");
        w.Query(Role.Button, "Remove").Should().BeNull();
        w.QueryAll(Role.Button, "add", exact: false).Count.Should().Be(2);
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
        w.Snapshot().Should().Be("""
            window
              list "Fruit"
                listitem "Apple"
                listitem "Pear"
                  button "Remove" focusable
              cell "42"
              heading "Totals" level 2

            """.Replace("\r", ""));
        w.Click(w.Get(Role.ListItem, "Pear").Get(Role.Button, "Remove"));
        removed.Should().Be(1);
    });

    [Fact]
    public void Run_hands_back_what_the_test_returns() =>
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Child(Div().W(40).H(20).OnClick(_ => { }).Child(Text("Go"))));
            return w.Get(Role.Button).ToString();
        }).Should().Be("button \"Go\" focusable");

    /// <summary>
    /// The runner gives each of its tests a pool thread, one for each core, and the test blocks it until it ends. Work a
    /// test waits on needs another, which must be there already: the pool adds one only after nothing has left its queue
    /// for a while, and a runner moving from test to test keeps taking from it. An image read waited five seconds once.
    /// </summary>
    [Fact]
    public void Work_a_test_waits_on_finds_a_pool_thread_free_whatever_the_runner_holds()
    {
        ThreadPool.GetMinThreads(out int workers, out _);
        workers.Should().BeGreaterThanOrEqualTo(2 * Environment.ProcessorCount, "the runner can hold one pool thread for each core");
    }

    /// <summary>
    /// A window borrows a text system some earlier window drew with. It starts with empty atlases, or when they fill would
    /// depend on which tests ran before: Tide Board's atlas filled while time passed once, after one began nearly full.
    /// </summary>
    [Fact]
    public void A_window_starts_with_empty_atlases_whatever_windows_before_it_drew() => TestWindow.Run(() =>
    {
        using (var first = new TestWindow(() => Text("Letters for the atlas")))
        {
            first.Host.Text.ColorAtlas.Add(0, 0, 1, 1, new byte[4]);
            first.Host.Text.Atlas.TileCount.Should().BePositive();
        }

        using var second = new TestWindow(() => Div().W(40).H(20));
        second.Host.Text.Atlas.TileCount.Should().Be(0);
        second.Host.Text.ColorAtlas.TileCount.Should().Be(0);
    });

    [Fact]
    public void The_services_page_reads_as_lists_of_cards_with_headings_and_buttons() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        var tree = w.Tree;
        tree.Get(Role.Heading, "Board").Name.Should().Be("Board");
        tree.QueryAll(Role.List).Select(l => l.Name).Should().Equal(["To do", "Doing", "Done"]);
        tree.Get(Role.List, "To do").QueryAll(Role.ListItem).Count.Should().Be(4);
        tree.Get(Role.List, "To do").QueryAll(Role.ListItem)[0].Name.Should().Be(page.Cards(0)[0].Title);
        tree.Get(Role.Button, "Clear done").Has(AccessStates.Disabled).Should().BeFalse();
        w.Click(w.Get(Role.Button, "Clear done"));
        w.Get(Role.Button, "Clear done").Has(AccessStates.Disabled).Should().BeTrue();
        w.Get(Role.List, "Done").QueryAll(Role.ListItem).Should().BeEmpty();
    });

    [Fact]
    public void A_card_dragged_by_role_lands_in_the_next_column() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        var card = w.Get(Role.List, "To do").QueryAll(Role.ListItem)[0];
        w.Drag(card, w.Get(Role.List, "Doing"));
        page.Cards(0).Count.Should().Be(3);
        page.Cards(1).Count.Should().Be(3);
        w.Get(Role.List, "Doing").QueryAll(Role.ListItem)[^1].Name.Should().Be(card.Name);
        w.Window.IsDragging.Should().BeFalse();
    });

    [Fact]
    public void Shortcuts_add_cards_and_switch_the_theme_and_the_boundary_breaks_and_retries() => TestWindow.Run(() =>
    {
        SignalsServicesApp page = null!;
        using var w = Mount(h => page = new SignalsServicesApp(h));
        Themes.System = SystemTheme.Light;
        w.Key("secondary-n");
        page.Cards(0).Count.Should().Be(5);
        w.Key("secondary-k secondary-t");
        Themes.IsDark.Should().BeTrue();
        w.Click(w.Get(Role.Button, "Break it"));
        w.GetByText("The chart's data went missing.").Name.Should().Be("The chart's data went missing.");
        w.Click(w.Get(Role.Button, "Retry"));
        w.Query(Role.Button, "Retry").Should().BeNull();
        w.Query(Role.Button, "Break it").Should().NotBeNull();
        w.Tab();
        (w.Tree.Focus?.Name).Should().Be("Break it", "Tab goes on from where the button that was clicked was");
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
        box.Layout.Width.Should().BeInRange(101, 299);
        w.Advance(TimeSpan.FromMilliseconds(400));
        box.Layout.Width.Should().Be(300);
        ticks.Should().Be(5);
    });

    static int Pushed(string update) => System.Text.RegularExpressions.Regex.Count(update, @"\(#\d+, Node \{");
    static ulong Id(TestWindow w, AccessNode n) => SignalWindow.AccessKitId(n.Node, w.Tree.Root.Node);

    [Fact]
    public void The_platform_adapter_gets_the_whole_tree_once_then_only_what_changed()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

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
            Pushed(full).Should().Be(6);
            full.Should().Contain("root: #1, toolkit_name: Some(\"Iodine\")");
            full.Should().Contain("role: Window");
            full.Should().Contain("transform: Affine([2.0, 0.0, 0.0, 2.0, 0.0, 0.0])");
            full.Should().Contain("role: Heading, actions: [ScrollIntoView], label: \"Sign up\", level: 1");
            full.Should().Contain("role: TextInput, actions: [Focus, ScrollIntoView, SetTextSelection, SetValue], children: [#");
            full.Should().Contain("], placeholder: \"Name\"");
            full.Should().Contain("role: Button, actions: [Click, Focus, ScrollIntoView], label: \"Create\", bounds: Rect { x0: 10.0, y0: 72.0, x1: 90.0, y1: 102.0 }");
            full.Should().Contain("label: \"Remember me\", toggled: True");

            Pushed(w.Window.AccessKitUpdate(full: false)).Should().Be(0);
            w.Click(w.Get(Role.TextField)).Type("Ada");
            var typed = w.Window.AccessKitUpdate(full: false);
            Pushed(typed).Should().Be(2);
            typed.Should().Contain("value: \"Ada\"");
            typed.Should().Contain($"focus: #{Id(w, w.Get(Role.TextField))} ");
            on.Value = false;
            w.Draw();
            w.Window.AccessKitUpdate(full: false).Should().Contain("toggled: False");
            w.Tab();
            Pushed(w.Window.AccessKitUpdate(full: false)).Should().Be(0);
        });
    }

    [Fact]
    public void Labels_name_what_they_label_and_meters_radio_groups_spin_buttons_and_orientation_reach_the_platform()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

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
            w.Get(Role.CheckBox).Name.Should().Be("Accept the terms");
            w.Get(Role.Separator).Has(AccessStates.Vertical).Should().BeTrue();
            var full = w.Window.AccessKitUpdate(full: true);
            full.Should().Contain("role: CheckBox");
            full.Should().Contain("label: \"Accept the terms\", toggled: False");
            full.Should().Contain("role: Meter");
            full.Should().Contain("role: RadioGroup");
            full.Should().Contain("role: SpinButton");
            full.Should().Contain("orientation: Vertical");

            words.Value = "Accept every term";
            w.Draw();
            var renamed = w.Window.AccessKitUpdate(full: false);
            renamed.Should().Contain("label: \"Accept every term\", toggled: False");
            w.Get(Role.CheckBox).Name.Should().Be("Accept every term");
        });
    }

    [Fact]
    public void A_screen_readers_requests_click_focus_and_set_values_and_stale_or_disabled_targets_are_refused()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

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
            w.Window.AccessKitUpdate(full: true).Should().Contain("role: Slider, actions: [Increment, ScrollIntoView], label: \"Volume\"");
            w.Window.AccessKitRequest(AccessKit.ActionClick, Id(w, w.Get(Role.Button, "Save")));
            clicks.Should().Be(1);
            w.Window.AccessKitRequest(AccessKit.ActionFocus, Id(w, w.Get(Role.TextField)));
            w.Window.AccessKitRequest(AccessKit.ActionSetValue, Id(w, w.Get(Role.TextField)), "Grace");
            text.Value.Should().Be("Grace");
            w.Window.Focused.Should().Be(w.Get(Role.TextField).Node);
            w.Window.AccessKitRequest(AccessKit.ActionIncrement, Id(w, w.Get(Role.Slider)));
            steps.Value.Should().Be(1);
            var stale = Id(w, w.Get(Role.Button, "Gone"));
            show.Value = false;
            w.Draw();
            w.Window.AccessKitRequest(AccessKit.ActionClick, stale);
            busy.Value = true;
            w.Draw();
            w.Window.AccessKitUpdate(full: false).Should().NotContain("Click");
            w.Window.AccessKitRequest(AccessKit.ActionClick, Id(w, w.Get(Role.Button, "Save")));
            clicks.Should().Be(1);
        });
    }

    [Fact]
    public void An_announcement_reaches_the_adapter_as_a_live_node_under_the_window()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Child(Text("Page")));
            w.Window.AccessKitUpdate(full: true);
            w.Window.Announce("Upload finished");
            var update = w.Window.AccessKitUpdate(full: false);
            update.Should().Contain("(#2, Node { role: Label, value: \"Upload finished\", live: Polite");
            update.Should().Contain(", #2]");
            Pushed(update).Should().Be(2);
            Pushed(w.Window.AccessKitUpdate(full: false)).Should().Be(0);
            w.Window.Announce("Disk full", LiveRegion.Assertive);
            w.Window.AccessKitUpdate(full: false).Should().Contain("value: \"Disk full\", live: Assertive");
        });
    }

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
        w.Window.InspectorOpen.Should().BeTrue();
        w.Window.InspectorPicking.Should().BeTrue();
        (w.Window.LastStats.Quads > quads).Should().BeTrue();
        w.Hover(new Point(card.WindowPosition.X + 200, card.WindowPosition.Y + 80));
        w.Window.Inspected.Should().Be(card);
        w.Hover(label);
        w.Window.Inspected.Should().Be(label);
        w.Key("up");
        w.Window.Inspected.Should().Be(inner);
        w.Key("down");
        w.Window.Inspected.Should().Be(label);
        w.Click(inner);
        clicks.Should().Be(0);
        w.Window.InspectorPicking.Should().BeFalse();
        w.Window.Inspected.Should().Be(inner);
        w.Click(inner);
        clicks.Should().Be(1);
        w.Window.Inspected.Should().Be(inner);
        w.Key("alt-secondary-i");
        w.Window.InspectorPicking.Should().BeTrue();
        w.Key("alt-secondary-i");
        w.Window.InspectorOpen.Should().BeFalse();
        w.Window.LastStats.Quads.Should().Be(quads);
        w.Tree.All.Should().NotContain(n => n.Name == "Inspector");
    });

    [Fact]
    public void A_step_that_takes_from_the_shared_pool_fails_the_allocation_check_every_time() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().W(40).H(20));
        w.Invoking(x => x.CheckAllocations(_ => ArrayPool<long>.Shared.Return(ArrayPool<long>.Shared.Rent(32)), steps: 100)).Should()
            .Throw<InvalidOperationException>("the suite runs as if memory were short, and a collection then empties the pool")
            .WithMessage("Iodine: 100 steps allocated * of them did, the first 280 bytes.");
    });

    [Fact]
    public void Steps_that_allocate_nothing_pass_the_allocation_check_and_others_fail_saying_how_much() => TestWindow.Run(() =>
    {
        var count = Signal(0);
        Node a = default, b = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            a = Div().W(100).H(30).Hover(static s => s.Bg(Grey)),
            b = Div().W(100).H(30).Hover(static s => s.Bg(Grey)).Opacity(() => count.Value % 2 == 0 ? 1f : 0.5f)));
        object? kept = null;
        w.CheckAllocations(i => w.Hover(i % 2 == 0 ? a : b)).Should().BeSameAs(w);
        w.CheckAllocations(_ => count.Value++);
        w.CheckAllocations(_ => kept = new byte[1000], budget: 1100);
        w.Invoking(x => x.CheckAllocations(_ => kept = new byte[1000], steps: 10)).Should()
            .Throw<InvalidOperationException>().WithMessage("Iodine: 10 steps allocated 10,240 bytes, 1,024 each, where 0 were allowed: 10 of them did, the first 1,024 bytes.");
        kept.Should().NotBeNull();
    });

    [Fact]
    public void The_allocation_check_draws_what_each_step_changed_and_then_checks_the_window() => TestWindow.Run(() =>
    {
        var wide = Signal(0);
        Node box = default;
        using var w = new TestWindow(() => Div().Child(box = Div().H(20).W(() => wide.Value % 50)));
        int undrawn = 0;
        w.CheckAllocations(i =>
        {
            undrawn += box.BoundsIn().Width == wide.Peek() % 50 ? 0 : 1;
            wide.Value = i + 1;
        });
        undrawn.Should().Be(0);
        w.Window.IsDirty.Should().BeFalse();
    });

    static TestWindow Mount(Func<IRenderHost, ISignalsPage> make) => TestWindow.Attach(h => make(h).Window);
}
