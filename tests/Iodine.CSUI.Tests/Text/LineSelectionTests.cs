using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Text selected across lines, each a node of its own, most of them rows a virtual list hasn't made.</summary>
public class LineSelectionTests
{
    const float RowHeight = 20;

    sealed class Fixture : IDisposable
    {
        public Fixture(int count, Func<int, string>? text = null, Func<int, int, int, string>? copy = null)
        {
            string[] lines = [.. Enumerable.Range(0, count).Select(text ?? (static i => $"line {i} of the text"))];
            Lines = Signal<IReadOnlyList<string>>(lines);
            Selection = new LineSelection(() => Lines.Value.Count, i => Lines.Value[i]) { CopyLine = copy };
            VirtualList<string> list = null!;
            Window = new TestWindow(() => Div().FlexCol().P(10).Child(Selection.Root(
                list = VirtualList(Lines, RowHeight, row => Div().H(RowHeight).FlexRow().Children(
                    Div().W(40),
                    Selection.Line(Text(() => row.Item).H(RowHeight).NoWrap().Flex1(), row)))).H(200).Label("Log")),
                new Size(400, 300));
            Selection.Layout = List = list;
            Window.Draw();
        }

        public Signal<IReadOnlyList<string>> Lines { get; }

        public LineSelection Selection { get; }

        public VirtualList<string> List { get; }

        public TestWindow Window { get; }

        public Node LineAt(int line) => Window.GetByText(Lines.Peek()[line]).Node;

        /// <summary>The place in the window just before a character of a line that shows.</summary>
        public Point PointAt(int line, int column)
        {
            var node = LineAt(line);
            float x = column == 0 ? 0 : Untrack(() => node.TextBounds(0, column, node)).Right;
            return node.WindowPosition + new Point(x, RowHeight / 2);
        }

        public void Dispose() => Window.Dispose();
    }

    static void Down(Fixture f, Point at, int clicks = 1, Modifiers modifiers = Modifiers.None) => f.Window.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, modifiers, clicks));

    static void MoveTo(Fixture f, Point at) => f.Window.Window.Dispatch(new MouseMoveEvent(at));

    static void Up(Fixture f, Point at) => f.Window.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left));

    static IEnumerable<QuadPrim> Quads(Fixture f) => Enumerable.Range(0, f.Window.Window.Scene.QuadCount).Select(i => f.Window.Window.Scene.Quad(i));

    [Fact]
    public void A_drag_selects_from_character_to_character_across_lines_and_copies_them() => TestWindow.Run(() =>
    {
        using var f = new Fixture(1000);
        Down(f, f.PointAt(1, 5));
        MoveTo(f, f.PointAt(3, 6));
        Up(f, f.PointAt(3, 6));
        (f.Selection.Start, f.Selection.End).Should().Be((new LinePosition(1, 5), new LinePosition(3, 6)));
        f.Selection.GetText().Should().Be("1 of the text\nline 2 of the text\nline 3");
        f.Window.Key("secondary-c");
        f.Window.Window.Clipboard.GetText().Should().Be(f.Selection.GetText());
        MoveTo(f, f.PointAt(5, 0));
        f.Selection.End.Should().Be(new LinePosition(3, 6), "the button is up");
    });

    [Fact]
    public void A_drag_backwards_a_press_beside_the_text_and_shift_select_what_lies_between() => TestWindow.Run(() =>
    {
        using var f = new Fixture(1000);
        Down(f, f.PointAt(4, 4));
        MoveTo(f, f.PointAt(2, 5));
        Up(f, f.PointAt(2, 5));
        (f.Selection.Anchor, f.Selection.Caret).Should().Be((new LinePosition(4, 4), new LinePosition(2, 5)));
        f.Selection.GetText().Should().Be("2 of the text\nline 3 of the text\nline");
        var beside = f.LineAt(6).WindowPosition + new Point(250, 10);
        Down(f, beside, modifiers: Modifiers.Shift);
        Up(f, beside);
        (f.Selection.Anchor, f.Selection.Caret).Should().Be((new LinePosition(4, 4), new LinePosition(6, "line 6 of the text".Length)));
        Down(f, f.PointAt(1, 1));
        Up(f, f.PointAt(1, 1));
        f.Selection.IsEmpty.Should().BeTrue();
        f.Selection.Copy().Should().BeFalse();
    });

    [Fact]
    public void A_second_press_takes_the_word_and_a_third_the_line() => TestWindow.Run(() =>
    {
        using var f = new Fixture(20);
        var at = f.PointAt(2, 12);
        Down(f, at);
        Up(f, at);
        Down(f, at, 2);
        Up(f, at);
        f.Selection.GetText().Should().Be("the");
        Down(f, at, 3);
        Up(f, at);
        f.Selection.GetText().Should().Be("line 2 of the text");
    });

    [Fact]
    public void Dragging_past_the_edge_scrolls_and_selects_until_the_button_comes_up() => TestWindow.Run(() =>
    {
        using var f = new Fixture(5000);
        Down(f, f.PointAt(2, 0));
        MoveTo(f, new Point(100, 290));
        for (int i = 0; i < 60; i++)
        {
            f.Window.Advance(TimeSpan.FromMilliseconds(16));
        }

        float down = f.List.Node.ScrollOffset.Y;
        down.Should().BeGreaterThan(300);
        f.Selection.Start.Should().Be(new LinePosition(2, 0));
        f.Selection.End.Line.Should().BeInRange((int)(down / RowHeight) + 8, (int)(down / RowHeight) + 10);
        f.Selection.GetText().Split('\n').Should().HaveCount(f.Selection.End.Line - 1);
        Up(f, new Point(100, 290));
        f.Window.Advance(TimeSpan.FromMilliseconds(100));
        f.List.Node.ScrollOffset.Y.Should().Be(down);
        f.Window.Window.IsDirty.Should().BeFalse();
        Down(f, new Point(100, 100));
        MoveTo(f, new Point(100, -400));
        for (int i = 0; i < 60; i++)
        {
            f.Window.Advance(TimeSpan.FromMilliseconds(16));
        }

        f.List.Node.ScrollOffset.Y.Should().Be(0);
        f.Selection.Start.Line.Should().Be(0);
        Up(f, new Point(100, -400));
    });

    [Fact]
    public void Everything_is_selected_and_copied_far_past_the_rows_there_are_nodes_for() => TestWindow.Run(() =>
    {
        using var f = new Fixture(20_000);
        Down(f, f.PointAt(0, 0));
        Up(f, f.PointAt(0, 0));
        f.Window.Key("secondary-a");
        f.Selection.End.Line.Should().Be(19_999);
        f.List.Rendered.End.Should().BeLessThan(40);
        f.Window.Window.CanDispatch<Edit.Copy>().Should().BeTrue();
        f.Window.Window.DispatchAction(new Edit.Copy());
        f.Window.Window.Clipboard.GetText().Should().Be(string.Join('\n', f.Lines.Peek()));
    });

    [Fact]
    public void Shift_with_the_arrows_home_and_end_extends_over_line_ends_and_scrolls_along() => TestWindow.Run(() =>
    {
        using var f = new Fixture(500);
        f.List.Node.Focus();
        f.Selection.Select(new LinePosition(0, 0), new LinePosition(0, 0));
        f.Window.Key("shift-end");
        f.Selection.GetText().Should().Be("line 0 of the text");
        f.Window.Key("shift-right");
        f.Selection.Caret.Should().Be(new LinePosition(1, 0));
        f.Window.Key("shift-left");
        f.Selection.Caret.Should().Be(new LinePosition(0, 18));
        f.Window.Key("shift-home");
        f.Selection.IsEmpty.Should().BeTrue();
        for (int i = 0; i < 30; i++)
        {
            f.Window.Key("shift-down");
        }

        f.Selection.Caret.Should().Be(new LinePosition(30, 0));
        f.List.Node.ScrollOffset.Y.Should().Be((31 * RowHeight) - 200);
        f.Window.Key("shift-up");
        f.Selection.Caret.Should().Be(new LinePosition(29, 0));
    });

    [Fact]
    public void What_is_copied_can_differ_from_what_shows_and_lines_can_go_away_under_a_selection() => TestWindow.Run(() =>
    {
        using var f = new Fixture(50, static i => "    x" + i, static (line, start, end) => $"[{line}:{start}-{end}]");
        f.Selection.Select(new LinePosition(3, 4), new LinePosition(5, 2));
        f.Selection.GetText().Should().Be("[3:4-6]\n[4:0-6]\n[5:0-2]");
        f.Selection.SelectAll();
        f.Lines.Value = ["one", "two"];
        f.Window.Draw();
        f.Selection.GetText().Should().Be("[0:0-3]\n[1:0-3]");
        f.Selection.Clear();
        f.Selection.GetText().Should().BeEmpty();
    });

    /// <summary>Every line in the middle of a selection is marked to the far edge of its box, and touches the next one's mark.</summary>
    [Fact]
    public void Marks_on_lines_one_under_another_touch() => TestWindow.Run(() =>
    {
        using var f = new Fixture(50);
        f.List.Node.Focus();
        f.Selection.Select(new LinePosition(1, 3), new LinePosition(4, 2));
        f.Window.Draw();
        var color = Themes.Current.Selection;
        var marks = Quads(f).Where(q => q.Background == color).Select(static q => q.Bounds).OrderBy(static b => b.Y).ToList();
        marks.Should().HaveCount(4);
        for (int i = 1; i < marks.Count; i++)
        {
            marks[i].Y.Should().Be(marks[i - 1].Bottom);
        }

        marks[0].Right.Should().Be(marks[1].Right).And.Be(marks[2].Right);
        marks[1].X.Should().Be(marks[3].X).And.BeLessThan(marks[0].X);
        marks[3].Right.Should().BeLessThan(marks[2].Right);
        f.Window.Window.ClearFocus();
        f.Window.Draw();
        var paler = color with { A = color.A * 0.5f };
        Quads(f).Count(q => q.Background == paler).Should().Be(4);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Dragging_a_selection_over_lines_and_scrolling_through_it_allocate_nothing() => TestWindow.Run(() =>
        {
            using var f = new Fixture(5000);
            Down(f, f.PointAt(1, 2));
            var from = f.PointAt(2, 1);
            long bytes = Allocation.Steady(i =>
            {
                MoveTo(f, from + new Point(i * 7 % 90, i * 13 % 140));
                f.Window.Draw();
            }, 300, 300);
            bytes.Should().Be(0);
            Up(f, from);
            f.Selection.SelectAll();
            bytes = Allocation.Steady(i => f.Window.Wheel(f.List.Node, i / 40 % 2 == 0 ? 33 : -33), 300, 300);
            bytes.Should().Be(0);
        });
    }
}
