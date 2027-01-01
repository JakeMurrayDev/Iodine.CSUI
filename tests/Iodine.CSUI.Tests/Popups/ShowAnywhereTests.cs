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
}
