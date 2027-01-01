using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class ListFocusTests
{
    sealed class Screen : IDisposable
    {
        public readonly Signal<IReadOnlyList<int>> Shown = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 200)]);
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public Node Delete, Elsewhere;

        public Screen(bool rowsAsNeeded, bool virtualFocus = false)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            var rows = new ListCollection<int, int>(() => Shown.Value, static k => k, static k => $"Row {k}", static k => k == 150);
            List = new SelectableList<int>(rows, new SelectionModel<int>(SelectionMode.Multiple)) { UsesVirtualFocus = virtualFocus };
            Window = new TestWindow(() =>
            {
                Node body;
                if (rowsAsNeeded)
                {
                    var view = VirtualList<int>(() => Shown.Value, 20, row => List.Row(Div().H(20).Child(Text(() => $"Row {row.Item}")), row, static k => k));
                    List.Layout = view;
                    body = view;
                }
                else
                {
                    body = Div().FlexCol().OverflowYScroll().For(() => Shown.Value, k => List.Row(Div().H(20).FlexNone().Child(Text($"Row {k}")), k));
                }

                return Div().FlexCol().Children(
                    Elsewhere = Div().H(20).Focusable(),
                    Div().H(30).Show(() => List.Selected.Count > 0, () => Delete = Div().H(20).OnClick(_ =>
                    {
                        var gone = List.Selected.ToImmutableArray();
                        Shown.Value = [.. Shown.Peek().Where(k => !gone.Contains(k))];
                        List.Focus();
                    }).Label("Delete")),
                    List.Root(body.H(200).Label("Rows")));
            });
        }

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_given_to_an_item_comes_from_elsewhere_and_waits_for_its_row(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        s.Window.Click(s.Elsewhere);
        s.List.Focus(3).Should().BeTrue();
        s.Window.Draw().Focused.Should().Be(s.List.RowOf(3));
        s.Window.Click(s.Elsewhere);
        s.List.Focus(120).Should().BeTrue();
        s.Window.Draw();
        s.List.RowOf(120).IsAlive.Should().BeTrue();
        s.Window.Focused.Should().Be(s.List.RowOf(120));
        s.Window.Get(Role.Option, "Row 120").Node.Should().Be(s.Window.Focused);
        s.List.Selection.IsEmpty.Should().BeTrue();
        s.List.Focus(150).Should().BeFalse();
        s.List.Focus(999).Should().BeFalse();
        s.Window.Draw().Focused.Should().Be(s.List.RowOf(120));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_effect_that_makes_an_item_current_does_not_follow_the_list(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        var at = Signal(3);
        int runs = 0;
        var follow = Effect(() =>
        {
            runs++;
            s.List.SetCurrent(at.Value);
        });
        s.Window.Draw().Click(s.List.RowOf(3)).Key(Key.Down).Draw();
        s.Window.Focused.Should().Be(s.List.RowOf(4));
        s.Window.Key(Key.A, Modifiers.Control).Key(Key.Down).Draw();
        s.Window.Focused.Should().Be(s.List.RowOf(5));
        runs.Should().Be(1);
        at.Value = 7;
        s.Window.Draw().Focused.Should().Be(s.List.RowOf(7));
        runs.Should().Be(2);
        follow.Dispose();
    });

    [Fact]
    public void Making_an_item_current_leaves_focus_elsewhere() => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded: true);
        s.Window.Click(s.Elsewhere);
        s.List.SetCurrent(120);
        s.Window.Draw().Focused.Should().Be(s.Elsewhere);
        s.List.CurrentRow.Should().Be(s.List.RowOf(120));
        s.Window.Tab();
        s.Window.Focused.Should().Be(s.List.RowOf(120));
    });

    [Fact]
    public void Under_virtual_focus_the_list_takes_focus_and_the_item_the_highlight() => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded: true, virtualFocus: true);
        s.Window.Click(s.Elsewhere);
        s.List.Focus(120).Should().BeTrue();
        s.Window.Draw().Focused.Should().Be(s.Window.Get(Role.ListBox, "Rows").Node);
        s.List.RowOf(120).States.HasFlag(NodeStates.Highlighted).Should().BeTrue();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_what_is_selected_goes_one_call_focuses_the_row_now_in_its_place(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        var w = s.Window;
        w.Click(s.List.RowOf(3)).Key(Key.Down, Modifiers.Shift).Key(Key.Down, Modifiers.Shift).Draw();
        s.List.Selected.Should().Equal(3, 4, 5);
        w.Click(s.Delete).Draw();
        w.Query(Role.Button, "Delete").Should().BeNull();
        w.Focused.Should().Be(s.List.RowOf(6));
        w.Get(Role.Option, "Row 6").Node.Should().Be(w.Focused);
        s.List.FocusedIndex.Should().Be(2);

        w.Click(s.List.RowOf(1)).Click(s.List.RowOf(7), modifiers: Modifiers.Control).Draw();
        w.Click(s.Delete).Draw();
        w.Focused.Should().Be(s.List.RowOf(8));
        w.Key(Key.Down);
        w.Focused.Should().Be(s.List.RowOf(9));

        w.Key(Key.End).Draw();
        s.List.Selected.Should().Equal(200);
        w.Click(s.Delete).Draw();
        w.Focused.Should().Be(s.List.RowOf(199));
        w.Get(Role.Option, "Row 199").Node.Should().Be(w.Focused);

        w.Key(Key.A, Modifiers.Control).Draw();
        s.Shown.Value = [.. Enumerable.Range(1, 3).Concat([150])];
        w.Draw().Key(Key.A, Modifiers.Control).Draw();
        w.Click(s.Delete).Draw();
        s.List.Collection.Count.Should().Be(1);
        w.Focused.Should().Be(w.Get(Role.ListBox, "Rows").Node);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_place_of_what_is_selected_is_right_though_only_which_rows_it_is_changed(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        var w = s.Window;
        w.Click(s.List.RowOf(5)).Click(s.List.RowOf(3), modifiers: Modifiers.Shift).Draw();
        s.List.Selected.Should().Equal(3, 4, 5);
        w.Click(s.List.RowOf(7), modifiers: Modifiers.Shift).Draw();
        s.List.Selected.Should().Equal(5, 6, 7);
        w.Click(s.Delete).Draw();
        w.Focused.Should().Be(s.List.RowOf(8));
        s.List.FocusedIndex.Should().Be(4);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_stays_with_its_item_as_the_rows_around_it_come_and_go(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        void At(int key)
        {
            s.Window.Draw();
            s.List.TryGetFocused(out int current).Should().BeTrue();
            current.Should().Be(key);
            s.List.TryGetKey(s.Window.Focused, out int on).Should().BeTrue();
            on.Should().Be(key);
        }

        s.Window.Click(s.List.RowOf(5));
        At(5);
        s.Shown.Value = [.. s.Shown.Peek().Where(static k => k != 2)];
        At(5);
        s.Shown.Value = [500, 501, .. s.Shown.Peek()];
        At(5);
        s.Shown.Value = [.. s.Shown.Peek().Where(static k => k != 5)];
        At(6);
        s.Shown.Value = [.. s.Shown.Peek().Reverse().Where(static k => k < 9 || k > 490)];
        At(6);
        s.List.Focus(3);
        s.Shown.Value = [.. s.Shown.Peek().Where(static k => k != 501)];
        At(3);
        s.Window.Key(Key.Down);
        At(1);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_only_the_current_one_of_what_is_selected_goes_the_one_now_in_its_place_has_focus(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        var w = s.Window;
        void Remove(params int[] gone)
        {
            s.Shown.Value = [.. s.Shown.Peek().Where(k => !gone.Contains(k))];
            w.Draw().Draw();
        }

        w.Click(s.List.RowOf(5)).Key(Key.Up, Modifiers.Shift).Key(Key.Up, Modifiers.Shift).Draw();
        s.List.Selected.Should().Equal(3, 4, 5);
        w.Focused.Should().Be(s.List.RowOf(3));
        Remove(3);
        w.Focused.Should().Be(s.List.RowOf(4), "it came up in the place of 3, though it is selected");
        Remove(4, 5);
        w.Focused.Should().Be(s.List.RowOf(6));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_is_selected_and_filtered_out_has_no_say_in_what_takes_focus(bool rowsAsNeeded) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded);
        var w = s.Window;
        w.Click(s.List.RowOf(2));
        foreach (int k in new[] { 1, 3, 5, 6, 10, 4 })
        {
            w.Click(s.List.RowOf(k), modifiers: Modifiers.Control);
        }

        s.Shown.Value = [2, 4, 7, 8, 9];
        w.Draw().Draw();
        s.List.Selected.Should().Equal(2, 4);
        w.Focused.Should().Be(s.List.RowOf(4));
        s.Shown.Value = [7, 8, 9];
        w.Draw().Draw();
        w.Focused.Should().Be(s.List.RowOf(7));
    });

    [Fact]
    public void A_row_waiting_to_be_made_lets_go_as_something_else_in_the_list_takes_focus() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        int[] numbers = [.. Enumerable.Range(1, 200)];
        var list = new SelectableList<int>(new ListCollection<int, int>(() => numbers, static k => k), new SelectionModel<int>(SelectionMode.Multiple));
        Node search = default;
        using var w = new TestWindow(() =>
        {
            var view = VirtualList<int>(() => numbers, 20, row => list.Row(Div().H(20), row, static k => k));
            list.Layout = view;
            return list.Root(Div().FlexCol().Children(search = Div().H(20).Focusable(), ((Node)view).H(200)));
        });
        w.Click(list.RowOf(2));
        list.Focus(120).Should().BeTrue();
        search.Focus();
        w.Draw().Draw().Focused.Should().Be(search);
        list.RowOf(120).IsAlive.Should().BeTrue();
    });

    sealed class Counted(int count) : IKeyedCollection<int>
    {
        public int Calls;

        public int Count => count;

        public int KeyAt(int index)
        {
            Calls++;
            return index;
        }

        public int IndexOf(int key)
        {
            Calls++;
            return key >= 0 && key < count ? key : -1;
        }

        public string? TextAt(int index) => null;

        public bool IsDisabled(int index)
        {
            Calls++;
            return false;
        }
    }

    [Fact]
    public void A_key_costs_what_is_selected_and_not_what_the_list_holds() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        (int Extending, int Moving) Cost(int count)
        {
            var rows = new Counted(count);
            int[] items = [.. Enumerable.Range(0, count)];
            var list = new SelectableList<int>(rows, new SelectionModel<int>(SelectionMode.Multiple));
            using var w = new TestWindow(() =>
            {
                var view = VirtualList<int>(() => items, 20, row => list.Row(Div().H(20), row, static k => k));
                list.Layout = view;
                return Div().FlexCol().Children(Text(() => $"{list.Selected.Count} selected"), list.Root(((Node)view).H(200)));
            });
            int Of(Key key, Modifiers modifiers)
            {
                rows.Calls = 0;
                for (int i = 0; i < 10; i++)
                {
                    w.Key(key, modifiers);
                }

                return rows.Calls;
            }

            w.Click(list.RowOf(1));
            Of(Key.Down, Modifiers.Shift);
            Of(Key.Down, Modifiers.Shift);
            Of(Key.Down, Modifiers.Shift);
            Of(Key.Down, Modifiers.Shift);
            int extending = Of(Key.Down, Modifiers.Shift);
            list.Selected.Should().HaveCount(51);

            w.Key(Key.A, Modifiers.Control).Key(Key.Home, Modifiers.Control).Draw();
            w.Click(list.RowOf(0), modifiers: Modifiers.Control).Key(Key.Down, Modifiers.Control).Key(Key.Down, Modifiers.Control);
            list.Selected.Should().HaveCount(count - 1);
            return (extending, Of(Key.Down, Modifiers.Control));
        }

        var few = Cost(1_000);
        var many = Cost(50_000);
        many.Should().Be(few);
    });
}
