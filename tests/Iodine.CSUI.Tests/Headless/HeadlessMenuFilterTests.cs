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

    static readonly string[] WithFormat = [.. Commands, "Format"];

    sealed class App
    {
        public Node Trigger, Input, Clear, Empty, Popup, List, Edit, Format, Bold;
        public readonly Dictionary<string, Node> Items = new();
        public readonly List<string> Chosen = new();

        public void Act(string key, ChangeDetails details) => Chosen.Add(key);
    }

    static ListCollection<string, string> Keys(params string[] names) => new(() => names, n => n, n => n);

    static string? Highlighted(MenuBase<string> menu) => menu.TryGetHighlighted(out var key) ? key : null;

    static Node Item(string text) => Div().W(180).H(24).Child(Text(text));

    static Menu<string> Commanding(App a, MenuFilter filter, bool format = false) =>
        new(Keys(format ? WithFormat : Commands)) { Filter = filter, OnAction = a.Act };

    static TestWindow Window(Menu<string> menu, App a, Menu<string>? format = null, bool keepMounted = false, string? named = null,
        bool openOnHover = false)
    {
        Node Command(string name) => a.Items[name] = menu.Item(Item(name), name);
        return new TestWindow(() => Div().SizeFull().P(60).FlexCol().Gap(20).ItemsStart().Children(
            menu.Trigger(a.Trigger = Div().W(80).H(30).Label("Commands"), openOnHover: openOnHover),
            menu.Popover(() => a.Popup = (named is null ? Div() : Div().Label(named)).W(220).P(6).FlexCol().Children(
                Div().FlexRow().Children(
                    a.Input = menu.Input(TextField()).Flex1().H(24).Label("Search commands"),
                    a.Clear = menu.Clear(Div().W(20).H(20).Child(Text("×")))),
                a.Empty = menu.Empty(Div().H(24).Child(Text("No commands"))),
                a.List = menu.List(Div().FlexCol().Children(
                    a.Edit = menu.Group(Div().FlexCol().Children(Commands.Select(Command).ToArray())),
                    format is null ? Div() : (a.Format = format.Trigger(menu.Item(Item("Format"), "Format"))),
                    format is null ? Div() : format.Popover(() => Div().W(140).P(6).FlexCol().Child(
                        a.Bold = format.Item(Item("Bold"), "Bold")))))),
                keepMounted: keepMounted)));
    }

    static string[] Shown(TestWindow w) => w.Get(Role.Menu).QueryAll(Role.MenuItem).Select(i => i.Name).ToArray();

    [Fact]
    public void Opening_focuses_the_field_a_search_box_and_typing_narrows_the_items() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter();
        var a = new App();
        var menu = Commanding(a, filter);
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        menu.Open.Should().BeTrue();
        w.Window.Focused.Should().Be(a.Input);
        w.Tree.Focus!.Role.Should().Be(Role.SearchBox);
        Shown(w).Should().Equal(Commands);
        w.Type("paste");
        filter.Value.Should().Be("paste");
        Shown(w).Should().Equal(["Paste", "Paste and match style"]);
        w.Window.Focused.Should().Be(a.Input);
        Highlighted(menu).Should().BeNull();
        w.Type("andm");
        filter.Value.Should().Be("pasteandm");
        Shown(w).Should().Equal(["Paste and match style"]);
    });

    [Fact]
    public void Typing_on_a_trigger_a_hover_opened_goes_on_into_the_field() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter();
        var a = new App();
        var menu = Commanding(a, filter);
        using var w = Window(menu, a, openOnHover: true);
        a.Trigger.Focus();
        w.Draw().Hover(a.Trigger).Advance(TimeSpan.FromMilliseconds(150));
        menu.Open.Should().BeTrue();
        w.Window.Focused.Should().Be(a.Trigger);
        w.Type("pas");
        w.Window.Focused.Should().Be(a.Input);
        filter.Value.Should().Be("pas");
        Shown(w).Should().Equal(["Paste", "Paste and match style"]);
    });

    [Fact]
    public void The_box_around_the_field_and_the_list_is_named_as_the_list_is_unless_the_app_names_it() => TestWindow.Run(() =>
    {
        foreach (string? own in new[] { null, "Everything you can do" })
        {
            var a = new App();
            var menu = Commanding(a, new MenuFilter());
            using var w = Window(menu, a, named: own);
            w.Click(a.Trigger);
            w.Get(Role.Menu).Name.Should().Be("Commands");
            w.Tree.All.Single(n => n.Node == a.Popup).Name.Should().Be(own ?? "Commands");
        }
    });

    [Fact]
    public void The_arrows_move_a_highlight_the_field_announces_and_Enter_chooses_it() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("c");
        Shown(w).Should().Equal(["Copy", "Cut", "Paste and match style", "Select all"]);
        w.Key(Key.Down);
        Highlighted(menu).Should().Be("Copy");
        w.Window.Focused.Should().Be(a.Input);
        (w.Tree.Focus!.ActiveDescendant?.Name).Should().Be("Copy");
        a.Items["Copy"].States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
        w.Key(Key.Down).Key(Key.Down);
        Highlighted(menu).Should().Be("Paste and match style");
        w.Key(Key.Enter);
        a.Chosen.Should().Equal(["Paste and match style"]);
        menu.Open.Should().BeFalse();
        w.Advance(Ms(300));
        w.Window.Focused.Should().Be(a.Trigger);
    });

    [Fact]
    public void Without_auto_highlight_the_arrows_pass_through_no_highlight_between_the_ends() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("cu");
        w.Key(Key.Down);
        Highlighted(menu).Should().Be("Cut");
        w.Key(Key.Down);
        Highlighted(menu).Should().BeNull();
        w.Key(Key.Down);
        Highlighted(menu).Should().Be("Cut");
    });

    [Fact]
    public void Auto_highlight_highlights_the_first_match_as_the_user_types() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter { AutoHighlight = true });
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        Highlighted(menu).Should().BeNull();
        w.Type("se");
        Highlighted(menu).Should().Be("Select all");
        w.Key(Key.Backspace).Key(Key.Backspace);
        Highlighted(menu).Should().BeNull();
        w.Type("d");
        Highlighted(menu).Should().Be("Paste and match style");
        w.Type("el").Key(Key.Enter);
        a.Chosen.Should().Equal(["Delete"]);
    });

    [Fact]
    public void Always_highlighted_the_first_item_is_highlighted_as_the_menu_opens_from_the_keyboard() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter { AlwaysHighlight = true });
        using var w = Window(menu, a);
        a.Trigger.Focus();
        w.Draw();
        w.Key(Key.Down);
        w.Window.Focused.Should().Be(a.Input);
        Highlighted(menu).Should().Be("Copy");
        w.Hover(a.Items["Cut"]).Hover(new Point(900, 700));
        Highlighted(menu).Should().Be("Cut");
        w.Type("zzz");
        Highlighted(menu).Should().BeNull();
        w.Key(Key.Backspace).Key(Key.Backspace).Key(Key.Backspace);
        Highlighted(menu).Should().Be("Copy");
    });

    [Fact]
    public void The_pointer_highlights_items_without_taking_focus_and_a_press_chooses() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        w.Hover(a.Items["Cut"]);
        Highlighted(menu).Should().Be("Cut");
        w.Window.Focused.Should().Be(a.Input);
        w.Hover(new Point(900, 700));
        Highlighted(menu).Should().BeNull();
        w.Click(a.Items["Select all"]);
        a.Chosen.Should().Equal(["Select all"]);
        menu.Open.Should().BeFalse();
    });

    [Fact]
    public void The_empty_part_shows_while_nothing_matches_and_groups_hide_with_their_items() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        a.Empty.Style.Hidden.Should().BeTrue();
        w.Type("xyz");
        Shown(w).Should().BeEmpty();
        a.Empty.Style.Hidden.Should().BeFalse();
        a.Edit.Style.Hidden.Should().BeTrue();
        w.Get(Role.Status).Children[0].Name.Should().Be("No commands");
    });

    [Fact]
    public void The_clear_button_shows_with_a_query_and_empties_it_focus_staying_in_the_field() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter();
        var a = new App();
        var menu = Commanding(a, filter);
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        a.Clear.Style.Hidden.Should().BeTrue();
        w.Type("cut");
        a.Clear.Style.Hidden.Should().BeFalse();
        w.Tree.Query(Role.Button, "×").Should().BeNull();
        w.Click(a.Clear);
        filter.Value.Should().Be("");
        Shown(w).Should().Equal(Commands);
        w.Window.Focused.Should().Be(a.Input);
        menu.Open.Should().BeTrue();
    });

    [Fact]
    public void Closing_empties_the_query_asking_with_popup_close_while_the_closing_menu_keeps_showing_it() => TestWindow.Run(() =>
    {
        var reasons = new List<(string, ChangeReason)>();
        var filter = new MenuFilter { OnChange = (string q, ref ChangeDetails d) => reasons.Add((q, d.Reason)) };
        var a = new App();
        var menu = Commanding(a, filter);
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("cu");
        reasons[^1].Should().Be(("cu", ChangeReason.InputChange));
        w.Key(Key.Escape);
        menu.Open.Should().BeFalse();
        reasons[^1].Should().Be(("", ChangeReason.PopupClose));
        filter.Value.Should().Be("");
        a.Input.Text.Should().Be("cu");
        w.Advance(Ms(300));
        w.Click(a.Trigger);
        a.Input.Text.Should().Be("");
        Shown(w).Should().Equal(Commands);
    });

    [Fact]
    public void A_refused_query_change_keeps_the_query() => TestWindow.Run(() =>
    {
        var filter = new MenuFilter { OnChange = (string q, ref ChangeDetails d) => { if (q.Contains('x')) { d.Cancel(); } } };
        var a = new App();
        var menu = Commanding(a, filter);
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("cxu");
        filter.Value.Should().Be("cu");
        a.Input.Text.Should().Be("cu");
    });

    [Fact]
    public void A_custom_match_decides_what_shows_given_the_collections_text() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter { Match = (text, q) => text.StartsWith(q, StringComparison.OrdinalIgnoreCase) });
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("p");
        Shown(w).Should().Equal(["Paste", "Paste and match style"]);
        menu.Shown.Count.Should().Be(2);
    });

    [Fact]
    public void The_filter_reads_the_collections_text_not_the_items_nodes() => TestWindow.Run(() =>
    {
        var a = new App();
        var keys = new ListCollection<string, string>(() => Commands, n => n, n => n == "Cut" ? "Scissors" : n);
        var menu = new Menu<string>(keys) { Filter = new MenuFilter(), OnAction = a.Act };
        using var w = Window(menu, a);
        w.Click(a.Trigger).Type("sciss");
        Shown(w).Should().Equal(["Cut"]);
        w.Key(Key.Down).Key(Key.Enter);
        a.Chosen.Should().Equal(["Cut"]);
    });

    [Fact]
    public void Shift_Tab_in_the_field_closes_the_menu_back_on_its_trigger() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        w.Click(a.Trigger);
        w.Key("shift-tab");
        menu.Open.Should().BeFalse();
        w.Window.Focused.Should().Be(a.Trigger);
    });

    [Fact]
    public void A_touch_opens_it_without_focusing_the_field() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter());
        using var w = Window(menu, a);
        var at = new Point(a.Trigger.WindowPosition.X + 10, a.Trigger.WindowPosition.Y + 10);
        w.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: PointerKind.Touch));
        w.Advance(Ms(50));
        menu.Open.Should().BeTrue();
        w.Window.Focused.Should().NotBe(a.Input);
    });

    [Fact]
    public void A_submenu_with_a_filter_of_its_own_takes_focus_into_its_field_and_gives_it_back_to_the_parents() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = new Menu<string>(Keys("Format")) { Filter = new MenuFilter(), OnAction = a.Act };
        var styles = new MenuFilter();
        var format = new Menu<string>(Keys("Bold", "Italic", "Underline")) { Parent = menu, OnAction = a.Act, Filter = styles };
        Node inner = default;
        var styleItems = new Dictionary<string, Node>();
        using var w = new TestWindow(() => Div().SizeFull().P(60).FlexCol().ItemsStart().Children(
            menu.Trigger(a.Trigger = Div().W(80).H(30).Label("Commands")),
            menu.Popover(() => Div().W(220).P(6).FlexCol().Children(
                a.Input = menu.Input(TextField()).H(24).Label("Search commands"),
                menu.List(Div().FlexCol().Children(
                    a.Format = format.Trigger(menu.Item(Item("Format"), "Format")),
                    format.Popover(() => Div().W(160).P(6).FlexCol().Children(
                        inner = format.Input(TextField()).H(24).Label("Search styles"),
                        format.List(Div().FlexCol().Children(
                            new[] { "Bold", "Italic", "Underline" }.Select(n => styleItems[n] = format.Item(Item(n), n)).ToArray()))))))))));
        w.Click(a.Trigger).Key(Key.Down);
        Highlighted(menu).Should().Be("Format");
        w.Key(Key.Right).Advance(Ms(50));
        format.Open.Should().BeTrue();
        w.Window.Focused.Should().Be(inner);
        w.Type("it");
        styles.Value.Should().Be("it");
        w.Get(Role.SearchBox, "Search styles").Should().NotBeNull();
        format.TryGetHighlighted(out _).Should().BeFalse();
        w.Key(Key.Down).Key(Key.Enter);
        a.Chosen.Should().Equal("Italic");
        menu.Open.Should().BeFalse();

        w.Click(a.Trigger).Key(Key.Down).Key(Key.Right).Advance(Ms(50));
        w.Window.Focused.Should().Be(inner);
        styles.Value.Should().BeEmpty();
        w.Key(Key.Escape).Advance(Ms(300));
        format.Open.Should().BeFalse();
        menu.Open.Should().BeTrue();
        w.Window.Focused.Should().Be(a.Input);
    });

    [Fact]
    public void The_arrow_toward_a_highlighted_submenu_opens_it_and_the_other_comes_back_to_the_field() => TestWindow.Run(() =>
    {
        var a = new App();
        var menu = Commanding(a, new MenuFilter(), format: true);
        var format = new Menu<string>(Keys("Bold")) { Parent = menu, OnAction = a.Act };
        using var w = Window(menu, a, format);
        w.Click(a.Trigger).Type("for");
        Shown(w).Should().Equal(["Format"]);
        w.Key(Key.Down);
        Highlighted(menu).Should().Be("Format");
        w.Key(Key.Right);
        format.Open.Should().BeTrue();
        w.Advance(Ms(50));
        w.Window.Focused.Should().Be(a.Bold);
        w.Key(Key.Left);
        format.Open.Should().BeFalse();
        w.Advance(Ms(300));
        w.Window.Focused.Should().Be(a.Input);
        Highlighted(menu).Should().Be("Format");
        w.Key(Key.Enter);
        format.Open.Should().BeTrue();
    });

    [Fact]
    public void A_plain_menu_types_to_the_collections_text_as_it_changes() => TestWindow.Run(() =>
    {
        var label = Signal("Cut");
        var keys = new ListCollection<string, string>(() => ["copy", "second"], k => k, k => k == "copy" ? "Copy" : label.Value);
        var menu = new Menu<string>(keys);
        Node trigger = default;
        using var w = new TestWindow(() => Div().P(40).Children(
            trigger = menu.Trigger(Div().W(80).H(30).Label("Edit")),
            menu.Popover(() => Div().W(140).FlexCol().Children(
                menu.Item(Item("Copy"), "copy"),
                menu.Item(Div().W(140).H(24).Child(Text(label)), "second")), keepMounted: true)));
        w.Click(trigger).Type("c");
        w.Tree.Focus!.Name.Should().Be("Copy");
        w.Key(Key.Escape).Advance(Ms(1100));
        label.Value = "Crop";
        w.Click(trigger).Type("cr");
        w.Tree.Focus!.Name.Should().Be("Crop");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("type")]
        [InlineData("arrows")]
        [InlineData("hover")]
        public void Typing_moving_and_hovering_allocate_nothing_once_warm(string scenario) => TestWindow.Run(() =>
        {
            var a = new App();
            var menu = Commanding(a, new MenuFilter());
            using var w = Window(menu, a, keepMounted: true);
            w.Click(a.Trigger).Advance(Ms(300));
            if (scenario is "arrows" or "hover")
            {
                w.Type("a");
            }

            Action<int> step = scenario switch
            {
                "type" => i =>
                {
                    if ((i & 1) == 0)
                    {
                        w.Type("t");
                    }
                    else
                    {
                        w.Key(Key.Backspace);
                    }
                }
                ,
                "arrows" => i => w.Key((i & 8) == 0 ? Key.Down : Key.Up),
                _ => i => w.Hover((i & 1) == 0 ? a.Items["Paste"] : a.Items["Select all"]),
            };
            long budget = scenario == "type" ? 20 * 24 : 0;
            long bytes = Allocation.Steady(step, 40, 40, budget);
            (bytes <= budget).Should().BeTrue($"{scenario}: {bytes} bytes over 40 steps");
        });
    }
}
