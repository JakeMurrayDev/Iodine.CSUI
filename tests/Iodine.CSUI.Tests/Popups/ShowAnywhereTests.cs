using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A popup opened by code beside a node that isn't a trigger of its own, as an editor over the cell that was double
/// clicked: it goes there, treats the node as its trigger while it is open, and closes if the node goes or shows
/// something else.
/// </summary>
public class ShowAnywhereTests
{
    static Node Cell(string name) => Div().W(80).H(30).FlexNone().Label(name).Role(Role.Button).Focusable();

    sealed class Page
    {
        public readonly Popover Editor;
        public readonly List<(bool Open, ChangeReason Why)> Heard = [];
        public Node A, B;

        public Page() => Editor = new Popover { OnChange = (open, ref d) => Heard.Add((open, d.Reason)) };

        public Node Portal() => Editor.Portal(() => Editor.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 })
            .Child(Editor.Popup(Div().W(120).H(40).Child(Cell("Field")))));

        public TestWindow Open() => new(() => Div().SizeFull().P(40).FlexCol().ItemsStart().Gap(100).Children(
            A = Cell("a").OnClick(e => ShowOnSecond(e, A)), B = Cell("b").OnClick(e => ShowOnSecond(e, B)), Portal()));

        void ShowOnSecond(ClickEvent e, Node cell)
        {
            if (e.ClickCount == 2)
            {
                Editor.Show(cell);
            }
        }
    }

    static Bounds Surface(TestWindow w) => w.Get(Role.Button, "Field").Bounds;

    [Fact]
    public void A_double_click_opens_it_beside_the_node_and_focus_goes_in_and_back() => TestWindow.Run(() =>
    {
        var page = new Page();
        using var w = page.Open();
        w.Click(page.A);
        page.Editor.Open.Should().BeFalse("one click opens nothing");
        w.Click(page.A, count: 2).Draw();
        page.Editor.Open.Should().BeTrue();
        page.Editor.ActiveTrigger.Should().Be(page.A);
        Surface(w).Y.Should().Be(page.A.WindowPosition.Y + 34);
        w.Tree.Focus!.Name.Should().Be("Field");
        w.Key(Key.Escape).Draw();
        page.Editor.Open.Should().BeFalse();
        w.Tree.Focus!.Name.Should().Be("a");
    });

    [Fact]
    public void A_press_on_its_node_is_not_outside_one_elsewhere_is_and_it_moves_to_the_next_node() => TestWindow.Run(() =>
    {
        var page = new Page();
        using var w = page.Open();
        page.Editor.Show(page.A);
        w.Draw().Click(page.A).Draw();
        page.Editor.Open.Should().BeTrue("the node is as its trigger");
        page.Editor.Show(page.B);
        w.Draw().Draw();
        page.Editor.ActiveTrigger.Should().Be(page.B);
        Surface(w).Y.Should().Be(page.B.WindowPosition.Y + 34);
        w.Click(new Point(900, 600)).Draw();
        page.Editor.Open.Should().BeFalse();
        page.Heard[^1].Should().Be((false, ChangeReason.OutsidePress));
    });

    [Fact]
    public void It_closes_when_its_node_is_freed_and_a_freed_node_opens_nothing() => TestWindow.Run(() =>
    {
        var page = new Page();
        var there = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().P(40).FlexCol().Children(
            page.B = Cell("b"), Div().Show(() => there.Value, () => page.A = Cell("a")), page.Portal()));
        page.Editor.Show(page.A);
        w.Draw();
        there.Value = false;
        w.Draw().Advance(TimeSpan.FromMilliseconds(20));
        page.Editor.Open.Should().BeFalse();
        page.Heard[^1].Should().Be((false, ChangeReason.Missing));
        FluentActions.Invoking(() => page.Editor.Show(page.A)).Should().Throw<ArgumentException>();
        page.Editor.Open.Should().BeFalse();
        page.Editor.Show(page.B);
        w.Draw();
        page.Editor.Open.Should().BeTrue();
        page.Heard.Should().HaveCount(3);
    });

    [Fact]
    public void It_closes_when_its_row_of_a_virtual_list_is_put_aside_or_given_another_item() => TestWindow.Run(() =>
    {
        var page = new Page();
        var cells = new List<Node>();
        int[] items = [.. Enumerable.Range(0, 1000)];
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            list = VirtualList(() => items, 30, _ =>
            {
                cells.Add(Cell("row"));
                return cells[^1];
            }).W(200).H(300), page.Portal()));
        page.Editor.Show(cells[2]);
        w.Draw();
        page.Editor.Open.Should().BeTrue();
        w.Wheel(list, 3000).Draw().Advance(TimeSpan.FromMilliseconds(20));
        page.Editor.Open.Should().BeFalse();
        page.Heard[^1].Should().Be((false, ChangeReason.Missing));
    });

    [Fact]
    public void A_dialog_shown_on_a_node_gives_focus_back_to_it() => TestWindow.Run(() =>
    {
        var dialog = new Dialog();
        Node row = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            row = Cell("row"), other = Cell("other"), dialog.Portal(() => dialog.Popup(Div().Child(dialog.Close(Cell("Done")))))));
        w.Click(other);
        dialog.Show(row);
        w.Draw();
        w.Tree.Focus!.Name.Should().Be("Done");
        w.Key(Key.Escape).Draw();
        w.Tree.Focus!.Name.Should().Be("row");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dialog_shown_on_a_row_stays_as_the_list_changes(bool alert) => TestWindow.Run(() =>
    {
        var (dialog, sure) = (new Dialog(), new AlertDialog());
        var cells = new List<Node>();
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var name = Signal("");
        Node Content() => Div().Child(TextField(name).W(100).Label("Name"));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            VirtualList(() => items.Value, 30, _ =>
            {
                cells.Add(Cell("row"));
                return cells[^1];
            }).W(200).H(300),
            dialog.Portal(() => dialog.Popup(Content())), sure.Portal(() => sure.Popup(Content()))));
        w.Draw();
        if (alert)
        {
            sure.Show(cells[2]);
        }
        else
        {
            dialog.Show(cells[2]);
        }

        w.Draw().Type("half");
        items.Value = [-1, .. items.Peek()];
        w.Draw().Advance(TimeSpan.FromMilliseconds(20)).Draw();
        (alert ? sure.Open : dialog.Open).Should().BeTrue();
        w.Type(" done");
        name.Value.Should().Be("half done");
    });

    [Fact]
    public void A_dialog_whose_node_is_gone_gives_focus_back_to_what_had_it() => TestWindow.Run(() =>
    {
        var dialog = new Dialog();
        var there = Signal(true);
        Node row = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            other = Cell("other"), Div().Show(() => there.Value, () => row = Cell("row")), dialog.Portal(() => dialog.Popup(Div().Child(dialog.Close(Cell("Done")))))));
        w.Click(other);
        dialog.Show(row);
        w.Draw();
        there.Value = false;
        w.Draw().Advance(TimeSpan.FromMilliseconds(20)).Draw();
        dialog.Open.Should().BeTrue();
        w.Click(w.Get(Role.Button, "Done")).Draw();
        dialog.Open.Should().BeFalse();
        w.Tree.Focus!.Name.Should().Be("other");
    });

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_chosen_menu_item_shows_it_and_focus_goes_in_and_back(bool keyboard, bool takesFocus) => TestWindow.Run(() =>
    {
        var page = new Page();
        var menu = new Menu<string>(new ListCollection<string, string>(static () => ["Edit"], static k => k, static k => k))
        {
            OnAction = (_, _) => page.Editor.Show(page.A),
        };
        using var w = new TestWindow(() => Div().SizeFull().P(40).FlexCol().ItemsStart().Gap(100).Children(
            page.A = takesFocus ? Cell("a") : Div().W(80).H(30).FlexNone(), menu.Trigger(Cell("Actions")),
            menu.Popover(() => Div().W(120).Child(menu.Item(Div().W(100).H(24).Child(Text("Edit")), "Edit"))), page.Portal()));
        w.Click(w.Get(Role.Button, "Actions")).Draw();
        if (keyboard)
        {
            w.Key(Key.Down).Draw().Key(Key.Enter);
        }
        else
        {
            w.Advance(TimeSpan.FromMilliseconds(600)).Click(w.Get(Role.MenuItem, "Edit"));
        }

        w.Draw().Draw();
        (menu.Open, page.Editor.Open).Should().Be((false, true));
        page.Heard.Should().Equal((true, ChangeReason.ImperativeAction));
        w.Tree.Focus!.Name.Should().Be("Field");
        w.Key(Key.Escape).Draw();
        page.Editor.Open.Should().BeFalse();
        w.Tree.Focus!.Name.Should().Be(takesFocus ? "a" : "Actions");
    });

    [Fact]
    public void A_context_menus_item_shows_it_over_a_row_that_has_focus() => TestWindow.Run(() =>
    {
        var page = new Page();
        var menu = new ContextMenu<string>(new ListCollection<string, string>(static () => ["Edit"], static k => k, static k => k))
        {
            OnAction = (_, _) => page.Editor.Show(page.A),
        };
        using var w = new TestWindow(() => Div().SizeFull().P(40).FlexCol().ItemsStart().Children(
            menu.Trigger(Cell("row").Child(page.A = Div().W(40).H(20))),
            menu.Popover(() => Div().W(120).Child(menu.Item(Div().W(100).H(24).Child(Text("Edit")), "Edit"))), page.Portal()));
        w.Click(page.A).Draw();
        w.Tree.Focus!.Name.Should().Be("row");
        w.Click(page.A, MouseButton.Right).Advance(TimeSpan.FromMilliseconds(600)).Draw();
        w.Click(w.Get(Role.MenuItem, "Edit")).Draw().Draw();
        page.Editor.Open.Should().BeTrue();
        w.Tree.Focus!.Name.Should().Be("Field");
        w.Key(Key.Escape).Draw();
        w.Tree.Focus!.Name.Should().Be("row");
    });

    [Fact]
    public void The_pointer_on_it_does_not_keep_it_once_its_row_shows_another_item() => TestWindow.Run(() =>
    {
        var page = new Page();
        var cells = new List<Node>();
        int[] items = [.. Enumerable.Range(0, 1000)];
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            VirtualList(() => items, 30, _ =>
            {
                cells.Add(Cell("row"));
                return cells[^1];
            }).W(200).H(300), page.Portal()));
        page.Editor.Show(cells[2]);
        w.Draw().Wheel(new Point(20, 280), 3000).Draw();
        page.Editor.Open.Should().BeTrue("it closes once what runs now is done");
        var field = Surface(w);
        w.Hover(new Point(field.X + 5, field.Y + 5)).Advance(TimeSpan.FromMilliseconds(20)).Draw();
        page.Editor.Open.Should().BeFalse();
        page.Heard[^1].Should().Be((false, ChangeReason.Missing));
    });

    sealed class Nest
    {
        public readonly Popover Outer, Inner;
        public readonly List<string> Heard = [];
        public Node Open, Inside;
        readonly bool _innerFirst;

        public Nest(bool innerFirst)
        {
            _innerFirst = innerFirst;
            Outer = new Popover { OnChange = (open, ref d) => Heard.Add($"outer {open} {d.Reason}") };
            Inner = new Popover { OnChange = (open, ref d) => Heard.Add($"inner {open} {d.Reason}") };
        }

        public TestWindow Window()
        {
            var w = new TestWindow(() =>
            {
                Open = Outer.Trigger(Cell("open"));
                Func<Node>[] portals =
                [
                    () => Outer.Portal(() => Outer.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start }).Child(
                        Outer.Popup(Div().P(20).Child(Inside = Cell("inside").OnClick(_ => Inner.Show(Inside)))))),
                    () => Inner.Portal(() => Inner.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start }).Child(
                        Inner.Popup(Div().P(20).Child(Cell("deep"))))),
                ];
                return Div().SizeFull().P(40).FlexCol().ItemsStart().Children(Open, portals[_innerFirst ? 1 : 0](), portals[_innerFirst ? 0 : 1]());
            });
            w.Click(Open).Draw().Click(Inside).Draw().Draw();
            (Outer.Open, Inner.Open).Should().Be((true, true));
            w.Tree.Focus!.Name.Should().Be("deep");
            return w;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_shown_on_a_node_in_another_is_as_inside_it_wherever_its_portal_is(bool innerFirst) => TestWindow.Run(() =>
    {
        var nest = new Nest(innerFirst);
        using var w = nest.Window();
        w.Click(w.Get(Role.Button, "deep")).Draw();
        (nest.Outer.Open, nest.Inner.Open).Should().Be((true, true), "a press in it is no press outside the other");
        w.Key(Key.Escape).Draw();
        (nest.Outer.Open, nest.Inner.Open).Should().Be((true, false), "Escape closes the inner one first");
        w.Tree.Focus!.Name.Should().Be("inside");
        w.Key(Key.Escape).Draw();
        nest.Outer.Open.Should().BeFalse();
        w.Tree.Focus!.Name.Should().Be("open");
        nest.Heard.Should().Equal("outer True TriggerPress", "inner True ImperativeAction", "inner False EscapeKey", "outer False EscapeKey");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_closes_before_the_one_it_was_shown_from_and_for_the_same_reason(bool innerFirst) => TestWindow.Run(() =>
    {
        var nest = new Nest(innerFirst);
        using var w = nest.Window();
        nest.Outer.Hide();
        w.Draw().Advance(TimeSpan.FromMilliseconds(20)).Draw();
        nest.Heard[2..].Should().Equal("outer False ImperativeAction", "inner False ImperativeAction");
        (nest.Outer.Open, nest.Inner.Open).Should().Be((false, false));
        w.Tree.Focus!.Name.Should().Be("open");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_press_outside_both_closes_both_and_one_in_the_outer_closes_the_inner(bool innerFirst) => TestWindow.Run(() =>
    {
        var nest = new Nest(innerFirst);
        using var w = nest.Window();
        var outer = nest.Inside.WindowPosition;
        w.Click(new Point(outer.X - 10, outer.Y - 10)).Draw();
        (nest.Outer.Open, nest.Inner.Open).Should().Be((true, false));
        w.Click(nest.Inside).Draw().Draw();
        w.Click(new Point(900, 700)).Draw();
        (nest.Outer.Open, nest.Inner.Open).Should().Be((false, false));
    });

    [Fact]
    public void One_opened_from_a_popover_the_pointer_opened_keeps_it_as_the_pointer_goes_over() => TestWindow.Run(() =>
    {
        var (outer, inner) = (new Popover(), new Popover());
        Node open = default, inside = default;
        using var w = new TestWindow(() => Div().SizeFull().P(40).FlexCol().ItemsStart().Children(
            open = outer.Trigger(Cell("open"), openOnHover: true),
            outer.Portal(() => outer.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start }).Child(
                outer.Popup(Div().P(20).Child(inside = inner.Trigger(Cell("inside")))))),
            inner.Portal(() => inner.Positioner(Div(), new PositionerOptions { Side = Side.Right, SideOffset = 40 }).Child(inner.Popup(Div().P(20).Child(Cell("deep")))))));
        w.Hover(open).Advance(TimeSpan.FromMilliseconds(400)).Draw();
        outer.Open.Should().BeTrue();
        w.Click(inside).Draw().Draw();
        w.Hover(w.Get(Role.Button, "deep")).Advance(TimeSpan.FromSeconds(1)).Draw();
        (outer.Open, inner.Open).Should().Be((true, true));
        w.Key(Key.Escape).Draw();
        (outer.Open, inner.Open).Should().Be((true, false));
    });

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void One_moved_to_a_node_in_one_shown_from_it_still_closes(int count) => TestWindow.Run(() =>
    {
        var popovers = new Popover[count];
        var nodes = new Node[count];
        Node Portal(int i)
        {
            var popover = popovers[i] = new Popover();
            return popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().P(20).Child(nodes[i] = Cell("in " + i)))));
        }

        using var w = new TestWindow(() => Div().SizeFull().P(40).Children([.. Enumerable.Range(0, count).Select(Portal)]));
        popovers[0].Show();
        w.Draw();
        for (int i = 1; i < count; i++)
        {
            popovers[i].Show(nodes[i - 1]);
            w.Draw();
        }

        popovers[0].Show(nodes[^1]);
        popovers[0].Hide();
        popovers[0].Open.Should().BeFalse("each is in the other, and closing one still ends");
    });
}
