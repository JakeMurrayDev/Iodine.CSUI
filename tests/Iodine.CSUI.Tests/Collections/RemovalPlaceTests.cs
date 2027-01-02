using System.Collections.Immutable;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What is in the place of an item that has gone, for focus and for what is selected: told by the keys that were around it, not by its index.</summary>
public sealed class RemovalPlaceTests
{
    sealed class Rows : IDisposable
    {
        public readonly Signal<IReadOnlyList<int>> Shown;
        public readonly HashSet<int> Disabled = [];
        public readonly List<(ChangeReason Reason, int[] Keys)> Heard = [];
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public Node Elsewhere;

        public Rows(int count = 200, bool rowsAsNeeded = true, bool virtualFocus = false, SelectionMode mode = SelectionMode.Multiple, bool selects = true,
            bool counts = true, bool disallowEmpty = false, Func<int>? subject = null, Signal<bool>? shows = null)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            Shown = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, count)]);
            IKeyedCollection<int> rows = counts ? new ListCollection<int, int>(() => Shown.Value, static k => k, static k => $"Row {k}", Disabled.Contains) : new Plain(() => Shown.Value);
            List = new SelectableList<int>(rows, new SelectionModel<int>(mode)
            {
                DisallowEmpty = disallowEmpty,
                OnChange = (keys, ref d) => Heard.Add((d.Reason, keys.ToArray())),
            }) { SelectOnRemoval = selects, UsesVirtualFocus = virtualFocus };
            Window = new TestWindow(() =>
            {
                Node body;
                if (rowsAsNeeded)
                {
                    var view = VirtualList<int>(() => Shown.Value, 20, row => List.Row(Div().H(20), row, static k => k));
                    List.Layout = subject is null ? view : view.StartsOverWith(subject);
                    body = view;
                }
                else
                {
                    body = Div().FlexCol().OverflowYScroll().For(() => Shown.Value, k => List.Row(Div().H(20).FlexNone(), k));
                }

                var root = List.Root(body.H(200));
                return Div().FlexCol().Children(Elsewhere = Div().H(20).Focusable(), shows is null ? root : root.Hidden(() => !shows.Value));
            });
            Window.Draw();
        }

        public int[] Selected => List.Selection.Keys.Keys.ToArray();

        public int Focused => List.TryGetFocused(out int key) ? key : 0;

        public Rows Show(params IReadOnlyList<int> keys)
        {
            Shown.Value = keys;
            Window.Draw();
            return this;
        }

        public Rows Remove(params int[] gone) => Show([.. Shown.Peek().Where(k => !gone.Contains(k))]);

        public void Dispose() => Window.Dispose();
    }

    /// <summary>A collection of an app's own, which says nothing of how often it changed.</summary>
    sealed class Plain(Func<IReadOnlyList<int>> items) : IKeyedCollection<int>
    {
        public int Count => items().Count;

        public int KeyAt(int index) => items()[index];

        public int IndexOf(int key) => items().ToList().IndexOf(key);

        public string? TextAt(int index) => null;

        public bool IsDisabled(int index) => false;
    }

    [Theory]
    [InlineData(false, false, SelectionMode.Single, true)]
    [InlineData(false, false, SelectionMode.Multiple, true)]
    [InlineData(true, false, SelectionMode.Single, true)]
    [InlineData(true, false, SelectionMode.Multiple, true)]
    [InlineData(true, true, SelectionMode.Multiple, true)]
    [InlineData(true, false, SelectionMode.Multiple, false)]
    public void Whatever_else_goes_or_comes_the_item_that_followed_is_next(bool rowsAsNeeded, bool virtualFocus, SelectionMode mode, bool counts) => TestWindow.Run(() =>
    {
        foreach (bool focus in new[] { true, false })
        {
            using var s = new Rows(8, rowsAsNeeded, virtualFocus, mode, counts: counts);
            void Choose(int key)
            {
                if (focus)
                {
                    s.Window.Click(s.List.RowOf(key)).Draw();
                }
                else
                {
                    s.List.Selection.Replace(key);
                    s.Window.Draw();
                }
            }

            void IsNext(int key)
            {
                s.Selected.Should().Equal(key);
                s.Focused.Should().Be(focus ? key : 0);
            }

            Choose(3);
            s.Remove(1, 2, 3);
            IsNext(4);
            s.Show(21, 22, 23, 5, 6, 7, 8);
            IsNext(5);
            s.Show(21, 22, 23, 30, 6, 7, 8);
            IsNext(6);
            Choose(8);
            s.Show(21, 22, 7, 40, 41);
            IsNext(7);
            s.Show(50, 22, 51);
            IsNext(22);
        }
    });

    [Fact]
    public void Focus_goes_by_the_same_keys_in_a_list_that_selects_nothing_next() => TestWindow.Run(() =>
    {
        using var s = new Rows(selects: false);
        s.Window.Click(s.List.RowOf(3)).Draw();
        s.Show([101, 102, 103, .. Enumerable.Range(4, 100)]);
        s.Focused.Should().Be(4);
        s.Selected.Should().Equal(3);
    });

    /// <summary>A delete that gives the list focus back in the same handler, as a toolbar's button does, has found the item before the selection does.</summary>
    [Fact]
    public void Focus_given_in_the_change_that_removes_leads_the_selection() => TestWindow.Run(() =>
    {
        using var s = new Rows();
        s.Window.Click(s.List.RowOf(3)).Click(s.List.RowOf(7), modifiers: Modifiers.Control).Click(s.Elsewhere).Draw();
        s.Selected.Should().Equal(3, 7);
        using (Reactive.BatchScope())
        {
            s.Shown.Value = [.. s.Shown.Peek().Where(static k => k is not (3 or 7))];
            s.List.Focus();
        }

        s.Window.Draw();
        s.Focused.Should().Be(8);
        s.Selected.Should().Equal(8);
        s.Window.Focused.Should().Be(s.List.RowOf(8));
    });

    [Fact]
    public void Focus_that_left_the_selection_stays_and_the_selection_finds_its_own_place() => TestWindow.Run(() =>
    {
        using var s = new Rows();
        s.Window.Click(s.List.RowOf(3)).Key(Key.Down, Modifiers.Control).Key(Key.Down, Modifiers.Control).Draw();
        s.Remove(3);
        (s.Focused, s.Selected[0]).Should().Be((5, 4));
        s.Remove(4, 5);
        (s.Focused, s.Selected[0]).Should().Be((6, 6));
    });

    /// <summary>More than the list notes on either side of an item.</summary>
    [Fact]
    public void A_long_selection_and_a_long_run_that_goes_around_it_leave_the_next_one() => TestWindow.Run(() =>
    {
        foreach (bool selects in new[] { true, false })
        {
            using var s = new Rows(1000, selects: selects);
            s.Window.Click(s.List.RowOf(3)).Draw();
            s.List.Focus(300);
            s.Window.Draw().Draw().Click(s.List.RowOf(300), modifiers: Modifiers.Shift);
            for (int i = 0; i < 100; i++)
            {
                s.Window.Key(Key.Up, Modifiers.Control);
            }

            s.Window.Draw();
            s.Focused.Should().Be(200);
            s.Selected.Should().HaveCount(298);
            s.Remove([.. Enumerable.Range(3, 298)]);
            s.Focused.Should().Be(301, "it is the first that wasn't selected");
            s.Window.Key(Key.Home).Key(Key.Home, Modifiers.Shift).Draw();

            s.List.Focus(600);
            s.Window.Draw().Draw().Key(Key.Space).Draw();
            s.Remove([.. Enumerable.Range(590, 200)]);
            s.Focused.Should().Be(790, "one that is left before it says where the others were");
            s.Remove([.. Enumerable.Range(400, 190), .. Enumerable.Range(790, 100)]);
            s.Focused.Should().BeInRange(890, 950, "with all that were near gone on both sides it is a farther one that followed");
            if (selects)
            {
                s.Selected.Should().Equal(s.Focused);
            }
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void In_any_change_both_find_the_nearest_that_followed_or_else_that_went_before(int seed) => TestWindow.Run(() =>
    {
        var random = new Random(seed);
        int fresh = 1000;
        using var s = new Rows(40, rowsAsNeeded: seed % 2 == 0);
        for (int step = 0; step < 400; step++)
        {
            int[] old = [.. s.Shown.Peek()];
            if (old.Length < 5)
            {
                s.Show([.. old, .. Enumerable.Range(fresh, 40)]);
                fresh += 40;
                continue;
            }

            int[] enabled = [.. old.Where(k => !s.Disabled.Contains(k))];
            s.List.Selection.Set(random.Next(4) == 0 ? Run(old, random) : [.. enabled.Where(_ => random.Next(6) == 0)]);
            if (random.Next(3) > 0)
            {
                s.List.SetCurrent(random.Next(3) > 0 && s.Selected.Length > 0 ? s.Selected[random.Next(s.Selected.Length)] : enabled[random.Next(enabled.Length)]);
            }

            s.Window.Draw();
            for (int i = random.Next(12); i > 0 && s.Focused != 0; i--)
            {
                s.Window.Key(random.Next(2) == 0 ? Key.Down : Key.Up, Modifiers.Control);
            }

            int focused = s.Focused;
            int[] selected = s.Selected;
            double share = random.NextDouble() * 0.5;
            bool all = random.Next(2) == 0;
            var now = old.Where(k => !(all && (selected.Contains(k) || k == focused && random.Next(2) == 0)) && random.NextDouble() > share).ToList();
            for (int i = random.Next(6); i > 0; i--)
            {
                now.Insert(random.Next(now.Count + 1), fresh++);
                if (random.Next(5) == 0)
                {
                    s.Disabled.Add(fresh - 1);
                }
            }

            string told = $"seed {seed}, step {step}: [{string.Join(",", old)}] with [{string.Join(",", selected)}] selected and {focused} focused became [{string.Join(",", now)}]";
            s.Show([.. now]);
            int next = focused == 0 || now.Contains(focused) ? focused : Next(old, now, focused, s.Disabled);
            if (next != 0 || focused == 0)
            {
                s.Focused.Should().Be(next, told);
            }

            int[] stay = [.. selected.Where(now.Contains)];
            if (stay.Length == 0 && selected.Length > 0)
            {
                int from = selected.Contains(focused) ? focused : old.First(selected.Contains);
                stay = Next(old, now, from, s.Disabled) is var heir and not 0 ? [heir] : [];
            }

            s.Selected.Should().Equal(stay, told);
        }

        static int[] Run(int[] old, Random random)
        {
            int from = random.Next(old.Length);
            return old[from..random.Next(from + 1, old.Length + 1)];
        }

        static int Next(int[] old, List<int> now, int gone, HashSet<int> disabled)
        {
            int at = Array.IndexOf(old, gone);
            int after = now.IndexOf(old.Skip(at + 1).FirstOrDefault(now.Contains)), before = now.IndexOf(old.Take(at).LastOrDefault(now.Contains));
            return after >= 0 && now.Skip(after).FirstOrDefault(k => !disabled.Contains(k)) is var follows and not 0 ? follows
                : now.Take((before >= 0 ? before : after) + 1).LastOrDefault(k => !disabled.Contains(k));
        }
    });

    sealed class Pair : IDisposable
    {
        public readonly SelectionModel<string> Selection;
        public readonly List<string> Heard = [];
        public readonly Signal<IReadOnlyList<string>> A = Signal<IReadOnlyList<string>>(["a1", "a2", "a3"]), B = Signal<IReadOnlyList<string>>(["b1", "b2", "b3"]);
        public readonly TestWindow Window;

        public Pair(Func<string?>? query = null)
        {
            Selection = new SelectionModel<string>(SelectionMode.Multiple) { OnChange = (keys, ref d) => Heard.Add($"{d.Reason}: {string.Join(",", keys.ToArray())}") };
            Window = new TestWindow(() => Div().FlexCol().Children(Of(A, null), Of(B, query)));
            Window.Draw();
        }

        Node Of(Signal<IReadOnlyList<string>> items, Func<string?>? query)
        {
            IKeyedCollection<string> rows = new ListCollection<string, string>(() => items.Value, static k => k, static k => k);
            var list = new SelectableList<string>(query is null ? rows : new FilteredCollection<string>(rows, query), Selection) { SelectOnRemoval = true };
            return list.Root(Div().FlexCol().For(() => items.Value, k => list.Row(Div().H(20), k)));
        }

        public string Selected => string.Join(",", Selection.Keys.Keys.ToArray());

        public void Select(params string[] keys)
        {
            Selection.Set(keys);
            Window.Draw();
            Heard.Clear();
        }

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public void Lists_that_share_a_selection_take_only_their_own_items_out_of_it() => TestWindow.Run(() =>
    {
        using var s = new Pair();
        s.Select("a1", "b2");
        s.A.Value = ["a2", "a3"];
        s.Window.Draw();
        s.Selected.Should().Be("b2");
        s.Heard.Should().Equal("Missing: b2");

        s.B.Value = ["b1", "b3"];
        s.Window.Draw();
        s.Selected.Should().Be("b3", "nothing else is selected now");

        s.Select("a2", "b1", "b3");
        using (Reactive.BatchScope())
        {
            s.A.Value = ["a3"];
            s.B.Value = ["b4"];
        }

        s.Window.Draw();
        s.Selected.Should().Be("", "the other list has none of what was in it, so nothing is in the place of the last that went");

        s.B.Value = ["b4", "b5", "b6"];
        s.Select("a3", "b5");
        using (Reactive.BatchScope())
        {
            s.A.Value = [];
            s.B.Value = ["b4", "b6"];
        }

        s.Window.Draw();
        s.Selected.Should().Be("b6");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_item_that_moves_to_another_list_in_one_change_stays_selected(bool filteredOut) => TestWindow.Run(() =>
    {
        using var s = new Pair(filteredOut ? static () => "b" : null);
        s.Select("a1");
        using (Reactive.BatchScope())
        {
            s.A.Value = ["a2", "a3"];
            s.B.Value = ["b1", "a1", "b2"];
        }

        s.Window.Draw();
        s.Selected.Should().Be("a1");
        s.Heard.Should().BeEmpty();
        if (!filteredOut)
        {
            s.B.Value = ["b1", "b2"];
            s.Window.Draw();
            s.Selected.Should().Be("b2", "it is the other list's now");
        }
    });

    sealed record File(string Name, ImmutableArray<File> Inside = default);

    sealed class Files : IDisposable
    {
        public readonly Signal<IReadOnlyList<File>> Roots = Signal<IReadOnlyList<File>>(
            [new("docs", [new("a"), new("deep", [new("b"), new("c")]), new("d")]), new("src", [new("e"), new("f")]), new("tests")]);
        public readonly TreeCollection<File, string> Tree;
        public readonly SelectableList<string> List;
        public readonly TestWindow Window;

        public Files(bool filtered)
        {
            Tree = new TreeCollection<File, string>(() => Roots.Value, static f => f.Inside.IsDefault ? null : f.Inside, static f => f.Name, static f => f.Name);
            IKeyedCollection<string> shown = filtered ? new FilteredCollection<string>(new FilteredCollection<string>(Tree, static () => null), static () => "") : Tree;
            List = new SelectableList<string>(shown, new SelectionModel<string>(SelectionMode.Multiple)) { Role = Role.Tree, SelectOnRemoval = true };
            foreach (string name in new[] { "docs", "deep", "src" })
            {
                Tree.Expanded.Add(name);
            }

            Window = new TestWindow(() => List.Root(Div().H(300).FlexCol().For(() => Tree.Items, f => List.Row(Div().H(20), f.Name))));
            Window.Draw();
        }

        public void Delete(params string[] names)
        {
            Roots.Value = Without(Roots.Peek(), names);
            Window.Draw();
        }

        static ImmutableArray<File> Without(IEnumerable<File> files, string[] names) =>
            [.. files.Where(f => !names.Contains(f.Name)).Select(f => f.Inside.IsDefault ? f : f with { Inside = Without(f.Inside, names) })];

        public string Selected => string.Join(",", List.Selection.Keys.Keys.ToArray());

        public void Select(params string[] names)
        {
            List.Selection.Set(names);
            Window.Draw();
        }

        public void Collapse(string name)
        {
            Tree.Expanded.Remove(name);
            Window.Draw();
        }

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_collapsed_branch_hides_isnt_removed_whichever_of_several_it_is(bool filtered) => TestWindow.Run(() =>
    {
        using (var s = new Files(filtered))
        {
            s.Select("a", "f");
            s.Collapse("docs");
            s.Selected.Should().Be("a,f");
            s.Delete("f");
            s.Selected.Should().Be("a", "only f has gone");
        }

        using (var s = new Files(filtered))
        {
            s.Select("e", "b", "c");
            s.Collapse("deep");
            s.Collapse("docs");
            s.Collapse("src");
            s.Selected.Should().Be("e,b,c");
        }

        using (var s = new Files(filtered))
        {
            s.Select("b", "c", "e");
            using (Reactive.BatchScope())
            {
                s.Tree.Expanded.Remove("src");
                s.Roots.Value = [new("docs", [new("a"), new("d")]), .. s.Roots.Peek().Skip(1)];
            }

            s.Window.Draw();
            s.Selected.Should().Be("e", "the branch of b and c is deleted, and that of e collapsed");
        }

        using (var s = new Files(filtered))
        {
            s.Select("b", "c");
            s.Delete("deep");
            s.Selected.Should().Be("d");
        }
    });

    [Fact]
    public void Another_folders_items_in_a_list_with_a_row_for_each_leave_nothing_selected_unless_the_app_selects() => TestWindow.Run(() =>
    {
        using var s = new Rows(10, rowsAsNeeded: false);
        s.Window.Click(s.List.RowOf(2)).Draw();
        s.Show([.. Enumerable.Range(1001, 10)]);
        s.Selected.Should().BeEmpty();
        s.Heard[^1].Reason.Should().Be(ChangeReason.Missing);
        s.Focused.Should().Be(1002, "the view stays where it is");

        s.Window.Click(s.List.RowOf(1003)).Draw();
        using (Reactive.BatchScope())
        {
            s.Shown.Value = [.. Enumerable.Range(1, 10)];
            s.List.Selection.Replace(1);
        }

        s.Window.Draw();
        s.Selected.Should().Equal(1);
    });

    [Fact]
    public void What_the_list_never_showed_selected_keeps_its_key_once_it_goes() => TestWindow.Run(() =>
    {
        using (var s = new Rows())
        {
            using (Reactive.BatchScope())
            {
                s.List.Selection.Replace(3);
                s.Shown.Value = [1, 2, 4];
            }

            s.Window.Draw();
            s.Selected.Should().Equal(3);
        }

        using (var s = new Rows(disallowEmpty: true))
        {
            s.Window.Click(s.List.RowOf(2)).Draw();
            s.Show();
            s.Show(7, 8, 9);
            s.Selected.Should().Equal(2);
            s.Heard.Should().ContainSingle();
        }
    });

    /// <summary>A list that is hidden makes no rows, and so never showed that it had started over.</summary>
    [Fact]
    public void A_list_hidden_as_it_starts_over_follows_what_is_removed_later() => TestWindow.Run(() =>
    {
        var folder = Signal(0);
        var shows = Signal(true);
        using var s = new Rows(subject: () => folder.Value, shows: shows);
        s.Window.Click(s.List.RowOf(5)).Draw();
        shows.Value = false;
        s.Window.Draw();
        using (Reactive.BatchScope())
        {
            folder.Value = 1;
            s.Shown.Value = [.. Enumerable.Range(1001, 50)];
            s.List.Selection.Replace(1005);
        }

        s.Window.Draw();
        s.List.SetCurrent(1005);
        s.Window.Draw();
        s.Remove(1005);
        s.Selected.Should().Equal(1006);
        s.Focused.Should().Be(1006);
    });
}
