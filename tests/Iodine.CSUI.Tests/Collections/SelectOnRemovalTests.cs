using System.Collections.Immutable;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Once all that was selected has been removed from a list, the item in its place is selected.</summary>
public sealed class SelectOnRemovalTests
{
    sealed class Screen : IDisposable
    {
        public readonly Signal<IReadOnlyList<int>> Shown = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 200)]);
        public readonly List<(ChangeReason Reason, int[] Keys)> Heard = [];
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public Node Elsewhere;
        public bool Refuses;

        public Screen(bool rowsAsNeeded = true, bool selects = true, bool virtualFocus = false, SelectionMode mode = SelectionMode.Multiple,
            bool disallowEmpty = false, Func<string?>? query = null, Func<int>? subject = null)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            IKeyedCollection<int> rows = new ListCollection<int, int>(() => Shown.Value, static k => k, static k => $"Row {k}", static k => k == 150);
            rows = query is null ? rows : new FilteredCollection<int>(rows, query);
            List = new SelectableList<int>(rows, new SelectionModel<int>(mode)
            {
                DisallowEmpty = disallowEmpty,
                OnChange = (keys, ref d) =>
                {
                    Heard.Add((d.Reason, keys.ToArray()));
                    if (Refuses)
                    {
                        d.Cancel();
                    }
                },
            }) { SelectOnRemoval = selects, UsesVirtualFocus = virtualFocus };
            Window = new TestWindow(() =>
            {
                Node body;
                if (rowsAsNeeded)
                {
                    var view = VirtualList<int>(() => Shown.Value, 20, row => List.Row(Div().H(20).Child(Text(() => $"Row {row.Item}")), row, static k => k));
                    List.Layout = subject is null ? view : view.StartsOverWith(subject);
                    body = view;
                }
                else
                {
                    body = Div().FlexCol().OverflowYScroll().For(() => Shown.Value, k => List.Row(Div().H(20).FlexNone().Child(Text($"Row {k}")), k));
                }

                return Div().FlexCol().Children(Elsewhere = Div().H(20).Focusable(), List.Root(body.H(200).Label("Rows")));
            });
        }

        public int[] Selected => List.Selection.Keys.Keys.ToArray();

        public Screen Remove(params int[] gone)
        {
            Shown.Value = [.. Shown.Peek().Where(k => !gone.Contains(k))];
            Window.Draw();
            return this;
        }

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void The_item_in_the_place_of_the_ones_removed_is_selected_and_has_focus(bool rowsAsNeeded, bool virtualFocus) => TestWindow.Run(() =>
    {
        using var s = new Screen(rowsAsNeeded, virtualFocus: virtualFocus);
        s.Window.Click(s.List.RowOf(3)).Key(Key.Down, Modifiers.Shift).Key(Key.Down, Modifiers.Shift).Draw();
        s.Selected.Should().Equal(3, 4, 5);
        s.Heard.Clear();

        s.Remove(3, 4, 5).Selected.Should().Equal(6);
        s.Heard.Should().ContainSingle().Which.Reason.Should().Be(ChangeReason.Missing);
        s.List.TryGetFocused(out int focused).Should().BeTrue();
        focused.Should().Be(6);
        s.Window.Key(Key.Down);
        s.Selected.Should().Equal(7);

        s.Window.Hover(s.Elsewhere).Key(Key.End).Draw();
        s.Remove(200).Selected.Should().Equal(199);
        s.List.FocusedIndex.Should().Be(s.Shown.Peek().Count - 1);
    });

    [Fact]
    public void Without_it_the_selection_keeps_what_went() => TestWindow.Run(() =>
    {
        using var s = new Screen(selects: false);
        s.Window.Click(s.List.RowOf(3)).Draw();
        s.Remove(3).Selected.Should().Equal(3);
        s.Heard.Should().ContainSingle();
    });

    [Fact]
    public void One_selected_by_the_app_is_followed_without_focus_in_the_list() => TestWindow.Run(() =>
    {
        using var s = new Screen(mode: SelectionMode.Single);
        s.Window.Click(s.Elsewhere);
        s.List.Selection.Replace(10);
        s.Remove(10).Selected.Should().Equal(11);
        s.Remove(11, 12).Selected.Should().Equal(13);
        s.Window.Focused.Should().Be(s.Elsewhere);

        s.Window.Click(s.List.RowOf(2)).Click(s.Elsewhere);
        s.List.Selection.Replace(20);
        s.Remove(20).Selected.Should().Equal(21);
    });

    [Fact]
    public void Several_selected_in_any_order_leave_their_place_to_the_first_item_after_the_first() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.List.Selection.Set([9, 7, 8]);
        s.Window.Draw();
        s.Remove(7, 8, 9).Selected.Should().Equal(10);
    });

    [Fact]
    public void While_some_stay_only_what_went_leaves_the_selection_and_a_change_of_the_apps_own_stands() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.List.Selection.Set([3, 4, 5]);
        s.Window.Draw();
        s.Remove(3, 4).Selected.Should().Equal(5);
        s.Heard.Should().HaveCount(2);
        s.Heard[1].Should().BeEquivalentTo((ChangeReason.Missing, new[] { 5 }));
        s.Heard.Clear();

        using (Reactive.BatchScope())
        {
            s.Shown.Value = [.. s.Shown.Peek().Where(static k => k != 5)];
            s.List.Selection.Replace(40);
        }

        s.Window.Draw();
        s.Selected.Should().Equal(40);

        using (Reactive.BatchScope())
        {
            s.Shown.Value = [.. s.Shown.Peek().Where(static k => k != 40)];
            s.List.Selection.Clear();
        }

        s.Window.Draw();
        s.Selected.Should().BeEmpty();
        s.Heard.Should().NotContain(static h => h.Reason == ChangeReason.Missing);
    });

    [Fact]
    public void Keys_the_list_has_yet_to_hold_wait_for_it() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.List.Selection.Replace(3);
        s.Window.Draw();
        s.List.Selection.Replace(500);
        s.Window.Draw();
        s.Remove(3).Selected.Should().Equal(500);
        s.Shown.Value = [.. s.Shown.Peek(), 500, 501];
        s.Window.Draw();
        s.Selected.Should().Equal(500);
        s.Remove(500).Selected.Should().Equal(501);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_no_item_left_nothing_is_selected_unless_something_has_to_be(bool disallowEmpty) => TestWindow.Run(() =>
    {
        using var s = new Screen(disallowEmpty: disallowEmpty);
        s.Remove([.. Enumerable.Range(3, 198)]);
        s.List.Selection.Set([1, 2]);
        s.Window.Draw();
        s.Remove(1, 2).Selected.Should().Equal(disallowEmpty ? [1, 2] : []);
    });

    [Fact]
    public void A_disabled_item_is_passed_over_and_a_refusal_holds() => TestWindow.Run(() =>
    {
        using var s = new Screen();
        s.List.Selection.Replace(149);
        s.Window.Draw();
        s.Remove(149).Selected.Should().Equal(151);
        s.Refuses = true;
        s.Remove(151).Selected.Should().Equal(151);
        s.Heard[^1].Keys.Should().Equal(152);
    });

    [Fact]
    public void A_filter_hides_items_and_removes_none() => TestWindow.Run(() =>
    {
        var query = Signal("");
        using var s = new Screen(rowsAsNeeded: false, query: () => query.Value);
        s.List.Selection.Replace(3);
        s.Window.Draw();
        query.Value = "Row 4";
        s.Window.Draw();
        s.List.Selected.Should().BeEmpty();
        s.Selected.Should().Equal(3);
        query.Value = "";
        s.Window.Draw();
        s.Remove(3).Selected.Should().Equal(4);
    });

    [Fact]
    public void Another_thing_in_the_list_takes_no_items_place() => TestWindow.Run(() =>
    {
        var folder = Signal(0);
        using var s = new Screen(subject: () => folder.Value);
        s.Window.Click(s.List.RowOf(5)).Draw();
        using (Reactive.BatchScope())
        {
            folder.Value = 1;
            s.Shown.Value = [.. Enumerable.Range(1001, 50)];
        }

        s.Window.Draw();
        s.Selected.Should().Equal(5);
        s.List.Selected.Should().BeEmpty();
        s.List.FocusedIndex.Should().Be(0);
    });

    sealed record File(string Name, ImmutableArray<File> Inside = default);

    [Fact]
    public void A_branch_that_collapses_removes_nothing_and_a_deleted_one_does() => TestWindow.Run(() =>
    {
        var roots = Signal<IReadOnlyList<File>>([new("docs", [new("a"), new("deep", [new("b")])]), new("src"), new("tests")]);
        var files = new TreeCollection<File, string>(() => roots.Value, static f => f.Inside.IsDefault ? null : f.Inside, static f => f.Name);
        var tree = new SelectableList<string>(files) { Role = Role.Tree, SelectOnRemoval = true };
        files.Expanded.Add("docs");
        files.Expanded.Add("deep");
        using var w = new TestWindow(() => tree.Root(Div().H(200).FlexCol().For(() => files.Items, f => tree.Row(Div().H(20).Child(Text(f.Name)), f.Name))));
        tree.Selection.Replace("b");
        w.Draw();

        files.Expanded.Remove("docs");
        w.Draw();
        tree.Selection.IsSelected("b").Should().BeTrue();
        files.Expanded.Add("docs");
        w.Draw();
        files.Expanded.Remove("deep");
        w.Draw();
        tree.Selection.IsSelected("b").Should().BeTrue();
        files.Expanded.Add("deep");
        w.Draw();

        roots.Value = [roots.Peek()[1], roots.Peek()[2]];
        w.Draw();
        tree.Selection.Keys.Keys.ToArray().Should().Equal("src");
    });
}
