using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Menus with a filter field, driven as a person would: typing to narrow the items while focus stays in the field, the
/// arrow keys moving a highlight the field announces, choosing with Enter or a press, the clear button, the empty part,
/// and the query emptied as the menu closes.
/// </summary>
public class HeadlessMenuFilterTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static readonly string[] Commands = ["Copy", "Cut", "Paste", "Paste and match style", "Select all", "Delete"];

    sealed class App
    {
        public Node Trigger, Input, Clear, Empty, Popup, Edit, Format, Bold;
        public readonly Dictionary<string, Node> Items = new();
        public readonly List<string> Chosen = new();
    }

    static Node Item(string text) => Div().W(180).H(24).Child(Text(text));

    static TestWindow Window(Menu menu, out App app, Menu? format = null, bool keepMounted = false)
    {
        var a = app = new App();
        Node Command(string name) => a.Items[name] = menu.Item(Item(name), _ => a.Chosen.Add(name));
        return new TestWindow(() => Div().SizeFull().P(60).FlexCol().Gap(20).ItemsStart().Children(
            menu.Trigger(a.Trigger = Div().W(80).H(30).Label("Commands")),
            menu.Portal(() => menu.Positioner(Div()).Child(
                a.Popup = menu.Popup(Div().W(220).P(6).FlexCol().Children(
                    Div().FlexRow().Children(
                        a.Input = menu.Input(TextField()).Flex1().H(24).Label("Search commands"),
                        a.Clear = menu.Clear(Div().W(20).H(20).Child(Text("×")))),
                    a.Empty = menu.Empty(Div().H(24).Child(Text("No commands"))),
                    a.Edit = menu.Group(Div().FlexCol().Children(Commands.Select(Command).ToArray())),
                    format is null ? Div() : (a.Format = format.Trigger(Item("Format"))),
                    format is null ? Div() : format.Portal(() => format.Positioner(Div()).Child(format.Popup(Div().W(140).P(6)
                        .FlexCol().Child(a.Bold = format.Item(Item("Bold"), _ => a.Chosen.Add("Bold"))))))))),
                keepMounted)));
    }

    static string[] Shown(TestWindow w) => w.Get(Role.Menu).QueryAll(Role.MenuItem).Select(i => i.Name).ToArray();

    [Fact]
    public void Opening_focuses_the_field_a_search_box_and_typing_narrows_the_items() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter();
        var menu = new Menu { Filter = filter };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        Assert.True(menu.Open);
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.Equal(Role.SearchBox, w.Tree.Focus!.Role);
        Assert.Equal(Commands, Shown(w));
        w.Type("paste");
        Assert.Equal("paste", filter.Value);
        Assert.Equal(["Paste", "Paste and match style"], Shown(w));
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.False(menu.Highlighted.IsAlive);                   // no automatic highlight by default
        w.Type("andm");                                            // typing goes to the field, never to typeahead
        Assert.Equal("pasteandm", filter.Value);
        Assert.Equal(["Paste and match style"], Shown(w));        // spaces count for nothing
    });

    [Fact]
    public void The_arrows_move_a_highlight_the_field_announces_and_Enter_chooses_it() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger).Type("c");
        Assert.Equal(["Copy", "Cut", "Paste and match style", "Select all"], Shown(w));
        w.Key(Key.Down);
        Assert.Equal(a.Items["Copy"], menu.Highlighted);
        Assert.Equal(a.Input, w.Window.Focused);                   // focus stays in the field
        Assert.Equal("Copy", w.Tree.Focus!.ActiveDescendant?.Name);
        Assert.True(a.Items["Copy"].States.HasFlag(NodeStates.Highlighted));
        w.Key(Key.Down).Key(Key.Down);
        Assert.Equal(a.Items["Paste and match style"], menu.Highlighted);   // Paste, hidden, is passed over
        w.Key(Key.Enter);
        Assert.Equal(["Paste and match style"], a.Chosen);
        Assert.False(menu.Open);
        w.Advance(Ms(300));
        Assert.Equal(a.Trigger, w.Window.Focused);                // focus back to the trigger
    });

    [Fact]
    public void Without_auto_highlight_the_arrows_pass_through_no_highlight_between_the_ends() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger).Type("cu");
        w.Key(Key.Down);
        Assert.Equal(a.Items["Cut"], menu.Highlighted);
        w.Key(Key.Down);
        Assert.False(menu.Highlighted.IsAlive);                    // back to the field
        w.Key(Key.Down);
        Assert.Equal(a.Items["Cut"], menu.Highlighted);
    });

    [Fact]
    public void Auto_highlight_highlights_the_first_match_as_the_user_types() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter { AutoHighlight = true } };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        Assert.False(menu.Highlighted.IsAlive);
        w.Type("se");
        Assert.Equal(a.Items["Select all"], menu.Highlighted);
        w.Key(Key.Backspace).Key(Key.Backspace);
        Assert.False(menu.Highlighted.IsAlive);                    // an empty query: no automatic highlight
        w.Type("d");
        Assert.Equal(a.Items["Paste and match style"], menu.Highlighted);   // "and" comes before "Delete"
        w.Type("el").Key(Key.Enter);
        Assert.Equal(["Delete"], a.Chosen);
    });

    [Fact]
    public void Always_highlighted_the_first_item_is_highlighted_as_the_menu_opens_from_the_keyboard() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter { AlwaysHighlight = true } };
        using var w = Window(menu, out var a);
        a.Trigger.Focus();
        w.Draw();
        w.Key(Key.Down);
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.Equal(a.Items["Copy"], menu.Highlighted);
        w.Hover(a.Items["Cut"]).Hover(new Point(900, 700));
        Assert.Equal(a.Items["Cut"], menu.Highlighted);            // the pointer leaving keeps it
        w.Type("zzz");
        Assert.False(menu.Highlighted.IsAlive);                    // nothing matches
        w.Key(Key.Backspace).Key(Key.Backspace).Key(Key.Backspace);
        Assert.Equal(a.Items["Copy"], menu.Highlighted);
    });

    [Fact]
    public void The_pointer_highlights_items_without_taking_focus_and_a_press_chooses() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        w.Hover(a.Items["Cut"]);
        Assert.Equal(a.Items["Cut"], menu.Highlighted);
        Assert.Equal(a.Input, w.Window.Focused);
        w.Hover(new Point(900, 700));
        Assert.False(menu.Highlighted.IsAlive);
        w.Click(a.Items["Select all"]);
        Assert.Equal(["Select all"], a.Chosen);
        Assert.False(menu.Open);
    });

    [Fact]
    public void The_empty_part_shows_while_nothing_matches_and_groups_hide_with_their_items() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        Assert.True(a.Empty.Style.Hidden);
        w.Type("xyz");
        Assert.Empty(Shown(w));
        Assert.False(a.Empty.Style.Hidden);
        Assert.True(a.Edit.Style.Hidden);
        Assert.Equal("No commands", w.Get(Role.Status).Children[0].Name);
    });

    [Fact]
    public void The_clear_button_shows_with_a_query_and_empties_it_focus_staying_in_the_field() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter();
        var menu = new Menu { Filter = filter };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        Assert.True(a.Clear.Style.Hidden);
        w.Type("cut");
        Assert.False(a.Clear.Style.Hidden);
        Assert.Null(w.Tree.Query(Role.Button, "×"));               // hidden from assistive technology
        w.Click(a.Clear);
        Assert.Equal("", filter.Value);
        Assert.Equal(Commands, Shown(w));
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.True(menu.Open);
    });

    [Fact]
    public void Closing_empties_the_query_asking_with_popup_close_while_the_closing_menu_keeps_showing_it() => TestWindow.Run(() =>
    {
        var reasons = new List<(string, ChangeReason)>();
        var filter = new MenuFilter { OnChange = (string q, ref ChangeDetails d) => reasons.Add((q, d.Reason)) };
        var menu = new Menu { Filter = filter };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger).Type("cu");
        Assert.Equal(("cu", ChangeReason.InputChange), reasons[^1]);
        w.Key(Key.Escape);
        Assert.False(menu.Open);
        Assert.Equal(("", ChangeReason.PopupClose), reasons[^1]);
        Assert.Equal("", filter.Value);
        Assert.Equal("cu", a.Input.Text);                          // still showing what it closed with
        w.Advance(Ms(300));
        w.Click(a.Trigger);
        Assert.Equal("", a.Input.Text);
        Assert.Equal(Commands, Shown(w));
    });

    [Fact]
    public void A_refused_query_change_keeps_the_query() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter { OnChange = (string q, ref ChangeDetails d) => { if (q.Contains('x')) d.Cancel(); } };
        var menu = new Menu { Filter = filter };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger).Type("cxu");
        Assert.Equal("cu", filter.Value);
        Assert.Equal("cu", a.Input.Text);
    });

    [Fact]
    public void A_custom_match_and_labels_decide_what_shows() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter { Match = (text, q) => text.StartsWith(q, StringComparison.OrdinalIgnoreCase) } };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger).Type("p");
        Assert.Equal(["Paste", "Paste and match style"], Shown(w));   // "Copy" has a p, but doesn't start with one
    });

    [Fact]
    public void Shift_Tab_in_the_field_closes_the_menu_back_on_its_trigger() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        w.Click(a.Trigger);
        w.Key("shift-tab");
        Assert.False(menu.Open);
        Assert.Equal(a.Trigger, w.Window.Focused);
    });

    [Fact]
    public void A_touch_opens_it_without_focusing_the_field() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a);
        var at = new Point(a.Trigger.WindowPosition.X + 10, a.Trigger.WindowPosition.Y + 10);
        w.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Advance(Ms(50));
        Assert.True(menu.Open);
        Assert.NotEqual(a.Input, w.Window.Focused);
    });

    [Fact]
    public void The_arrow_toward_a_highlighted_submenu_opens_it_and_the_other_comes_back_to_the_field() => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        var format = new Menu { Parent = menu };
        using var w = Window(menu, out var a, format);
        w.Click(a.Trigger).Type("for");
        Assert.Equal(["Format"], Shown(w));
        w.Key(Key.Down);
        Assert.Equal(a.Format, menu.Highlighted);
        w.Key(Key.Right);
        Assert.True(format.Open);
        w.Advance(Ms(50));
        Assert.Equal(a.Bold, w.Window.Focused);
        w.Key(Key.Left);
        Assert.False(format.Open);
        w.Advance(Ms(300));
        Assert.Equal(a.Input, w.Window.Focused);
        Assert.Equal(a.Format, menu.Highlighted);
        w.Key(Key.Enter);                                           // Enter on it opens it too
        Assert.True(format.Open);
    });

    [Fact]
    public void A_plain_menu_reads_its_labels_again_only_when_they_change() => TestWindow.Run(() =>
    {
        var menu = new Menu();
        var label = Signal("Cut");
        Node trigger = default, popup = default;
        using var w = new TestWindow(() => Div().P(40).Children(
            trigger = menu.Trigger(Div().W(80).H(30).Label("Edit")),
            menu.Portal(() => menu.Positioner(Div()).Child(popup = menu.Popup(Div().W(140).FlexCol().Children(
                menu.Item(Item("Copy")),
                menu.Item(Div().W(140).H(24).Child(Text(label)))))), keepMounted: true)));
        w.Click(trigger).Type("c");
        Assert.Equal("Copy", w.Tree.Focus!.Name);
        w.Key(Key.Escape).Advance(Ms(300));
        label.Value = "Crop";                                       // changed while closed: typed for, it is found
        w.Click(trigger).Type("cr");
        Assert.Equal("Crop", w.Tree.Focus!.Name);
    });

    [Theory]
    [InlineData("type")]
    [InlineData("arrows")]
    [InlineData("hover")]
    public void Typing_moving_and_hovering_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
    {
        var menu = new Menu { Filter = new MenuFilter() };
        using var w = Window(menu, out var a, keepMounted: true);
        w.Click(a.Trigger).Advance(Ms(300));
        if (scenario is "arrows" or "hover") w.Type("a");
        Action<int> step = scenario switch
        {
            "type" => i => { if ((i & 1) == 0) w.Type("t"); else w.Key(Key.Backspace); },
            "arrows" => i => w.Key((i & 8) == 0 ? Key.Down : Key.Up),
            _ => i => w.Hover((i & 1) == 0 ? a.Items["Paste"] : a.Items["Select all"]),
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 40; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        long budget = scenario == "type" ? 20 * 24 : 0;            // the query's one string per edit
        Assert.True(bytes <= budget, $"{scenario}: {bytes} bytes over 40 steps");
    });
}
