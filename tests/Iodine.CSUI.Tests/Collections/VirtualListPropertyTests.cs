using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Random walks over virtual lists whose rows are reused for other items. In one, each row holds a text field bound to
/// its item's draft, and the walk focuses fields, types, scrolls, reorders, filters and writes drafts: a key typed into
/// a field only ever edits the item the field was focused for, and does so while only scrolling has happened since.
/// In the other, a selectable list picks items by click, Shift, the platform's toggle modifier and the keyboard while
/// the items are reordered and filtered: a row shows itself selected exactly when its item's key is selected, a
/// reorder keeps the selection and the focused item, and the focused item is always one the list has. And a list whose
/// rows inherit their text's look, inside a list that does too, always stands as one made afresh does.
/// </summary>
public class VirtualListPropertyTests
{
    public static TheoryData<int> Seeds() => FuzzSeeds.Range(12);

    sealed record Fruit(int Id, string Name);

    sealed class Fields
    {
        public readonly Signal<IReadOnlyList<string>> Items;
        public readonly RowState<string, string, string> Drafts = RowState("", (string s) => s);
        public readonly List<(VirtualRow<string> Row, Node RowNode, Node Field)> Rows = new();
        public readonly TestWindow Window;
        public VirtualList<string> View = null!;

        public Fields(IReadOnlyList<string> items)
        {
            Items = Signal(items);
            Window = new TestWindow(() => Div().SizeFull().Child(
                View = VirtualList(Items, 24, r =>
                {
                    var field = TextField(Drafts.For(r));
                    var node = Div().H(24).Child(field.W(300));
                    Rows.Add((r, node, field));
                    return node;
                }, overscan: 2).W(400).H(200)));
        }

        public List<(string Item, Node Field)> Shown()
        {
            var tree = UiStore.Current.Tree;
            var children = new HashSet<int>();
            for (int child = tree.FirstChild(View.Node.Id); child != 0; child = tree.NextSibling(child))
            {
                children.Add(child);
            }

            return Rows.Where(x => x.RowNode.IsAlive && children.Contains(x.RowNode.Id)).Select(x => (x.Row.ItemSignal.Peek(), x.Field)).ToList();
        }

        public Node FieldFor(string item)
        {
            var shown = Shown().Where(x => x.Item == item).ToList();
            shown.Should().ContainSingle($"{item} shows in one row");
            return shown[0].Field;
        }
    }

    static readonly string[] Keys = Enumerable.Range(0, 60).Select(i => "K" + i).ToArray();

    [Fact]
    public void A_row_kept_out_of_view_gives_its_draft_back_when_focus_has_left_and_the_list_changes() => TestWindow.Run(() =>
    {
        var f = new Fields(Keys);
        using var w = f.Window;
        f.FieldFor("K2").Focus();
        w.Type("zy");
        f.View.ScrollToIndex(30, ScrollAlign.Start);
        w.Draw();
        w.Window.ClearFocus();
        w.Draw();

        f.Items.Value = [.. Keys.Where(k => k != "K2").Take(31), "K2", .. Keys.Where(k => k != "K2").Skip(31)];
        w.Draw();

        f.Drafts["K2"].Should().Be("zy");
        f.FieldFor("K2").Text.Should().Be("zy");
    });

    [Fact]
    public void A_focused_row_kept_out_of_view_takes_its_items_place_when_the_list_brings_the_item_into_view() => TestWindow.Run(() =>
    {
        var f = new Fields(Keys);
        using var w = f.Window;
        f.FieldFor("K2").Focus();
        w.Type("zy");
        f.View.ScrollToIndex(30, ScrollAlign.Start);
        w.Draw();

        f.Items.Value = [.. Keys.Where(k => k != "K2").Take(31), "K2", .. Keys.Where(k => k != "K2").Skip(31)];
        w.Draw();
        w.Type("x");
        w.Draw();

        f.Drafts["K2"].Should().Be("zyx");
        f.FieldFor("K2").Text.Should().Be("zyx");
    });

    [Fact]
    public void A_focused_row_whose_index_falls_past_a_shorter_list_is_not_kept_beside_its_item() => TestWindow.Run(() =>
    {
        var f = new Fields(Keys);
        using var w = f.Window;
        f.View.ScrollToIndex(12, ScrollAlign.Start);
        w.Draw();
        f.FieldFor("K14").Focus();
        w.Type("v");

        f.Items.Value = ["K36", "K14", "K31"];
        w.Draw();

        f.Drafts["K14"].Should().Be("v");
        f.FieldFor("K14").Text.Should().Be("v");
    });

    sealed class Inherited
    {
        public readonly Signal<float> Size = Signal(13f);
        public readonly Signal<bool> Bold = Signal(false);
        public readonly Signal<float> Height = Signal(200f);
        public readonly Signal<IReadOnlyList<string>> Items = Signal<IReadOnlyList<string>>(["even", "odd"]);
        public readonly TestWindow Window;
        public VirtualList<string> View = null!;

        public Inherited()
        {
            Window = new TestWindow(() => Div().SizeFull().Bind(() => Size.Value, static (n, v) => n.TextSize(v)).Bind(() => Bold.Value, static (n, bold) => n.Weight(bold ? FontWeight.Bold : FontWeight.Normal)).Child(
                (View = VirtualList(Items, 60, outer => Div().FlexCol().ItemsStart().FlexNone().Children(
                    Text(() => outer.Item),
                    VirtualList(() => Items.Value, 24, inner => Div().FlexNone().FlexRow().Children(Text(() => inner.Item), Text("same")), overscan: 0).H(() => Height.Value / 4)), overscan: 1))
                .W(400).H(() => Height.Value)));
        }

        public List<(string Text, Size Size)> Texts()
        {
            var all = new List<(string, Size)>();
            Add(View.Node);
            return all;

            void Add(Node node)
            {
                if ((UiStore.Current.Ui[node.Id].Flags & UiFlags.Text) != 0)
                {
                    all.Add((node.Text, new Size(node.Layout.Width, node.Layout.Height)));
                }

                for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
                {
                    Add(child);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Rows_put_aside_while_the_texts_look_changed_come_back_in_the_new_one(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var f = new Inherited();
        using var w = f.Window;
        for (int step = 0; step < FuzzSeeds.Steps(120); step++)
        {
            switch (rng.Next(5))
            {
                case 0:
                    f.Size.Value = 10 + rng.Next(4) * 6;
                    break;
                case 1:
                    f.Bold.Value = !f.Bold.Peek();
                    break;
                case 2:
                    f.Height.Value = 80 + rng.Next(5) * 80;
                    break;
                case 3:
                    f.View.ScrollToIndex(rng.Next(f.Items.Peek().Count), ScrollAlign.Start);
                    break;
                default:
                    f.Items.Value = [.. Enumerable.Range(0, 1 + rng.Next(30)).Select(static i => i % 2 == 0 ? "even" : "odd")];
                    break;
            }

            w.Draw();
            w.Window.CheckInvariants();
            float tall = f.Texts().Max(t => t.Size.Height);
            f.Texts().Where(t => t.Size.Height != tall).Should().BeEmpty($"seed {seed}, step {step}: every text is {f.Size.Peek()} px");
            foreach (var same in f.Texts().GroupBy(t => t.Text))
            {
                same.Select(t => t.Size.Width).Distinct().Should().ContainSingle($"seed {seed}, step {step}: \"{same.Key}\" is as wide in every row");
            }
        }
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_focused_field_edits_only_the_item_it_was_focused_for(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var all = Keys;
        var f = new Fields(all.Take(30).ToArray());
        using var w = f.Window;
        var items = f.Items;
        var drafts = f.Drafts;
        var view = f.View;
        var model = new Dictionary<string, string>();
        string? focusedFor = null;
        bool onlyScrolled = false;
        int edits = 0;
        string Expected(string item) => model.GetValueOrDefault(item, "");
        List<(string Item, Node Field)> Shown() => f.Shown();

        var trail = new List<string>();
        for (int step = 0; step < FuzzSeeds.Steps(1500); step++)
        {
            string at = $"seed {seed}, step {step}, after [{string.Join("; ", trail.TakeLast(8))}]";
            var current = items.Peek();
            switch (rng.Next(10))
            {
                case 0 or 1:
                {
                    var shown = Shown().Where(x => current.Contains(x.Item)).ToList();
                    if (shown.Count > 0)
                    {
                        var (item, field) = shown[rng.Next(shown.Count)];
                        field.Focus();
                        focusedFor = item;
                        onlyScrolled = true;
                        trail.Add($"{step} focus {item}");
                    }

                    break;
                }
                case 2 or 3:
                {
                    var before = all.ToDictionary(i => i, i => drafts[i]);
                    string typed = ((char)('a' + rng.Next(26))).ToString();
                    trail.Add($"{step} type {typed}");
                    w.Type(typed);
                    var changed = all.Where(i => drafts[i] != before[i]).ToList();
                    changed.Should().BeSubsetOf(focusedFor is null ? [] : [focusedFor], $"{at}: typing edits only the item its field was focused for ({focusedFor ?? "none"})");
                    if (focusedFor is not null && onlyScrolled)
                    {
                        changed.Should().Equal([focusedFor], $"{at}: a field focused for {focusedFor}, then only scrolled, still takes typing");
                    }

                    foreach (var item in changed)
                    {
                        model[item] = drafts[item];
                        edits++;
                    }

                    break;
                }
                case 4 or 5:
                    if (rng.Next(2) == 0)
                    {
                        int index = rng.Next(Math.Max(1, current.Count));
                        trail.Add($"{step} scroll to {index}");
                        view.ScrollToIndex(index, ScrollAlign.Start);
                    }
                    else
                    {
                        int dy = rng.Next(-300, 300);
                        trail.Add($"{step} wheel {dy}");
                        w.Window.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, dy), Precise: true));
                    }

                    break;
                case 6:
                    items.Value = current.OrderBy(_ => rng.Next()).ToArray();
                    trail.Add($"{step} reorder to {string.Join(",", items.Peek().Take(8))}…");
                    onlyScrolled = false;
                    break;
                case 7:
                    items.Value = all.Where(_ => rng.Next(3) != 0).OrderBy(_ => rng.Next()).Take(rng.Next(0, 40)).ToArray();
                    trail.Add($"{step} filter to {string.Join(",", items.Peek().Take(8))}…");
                    onlyScrolled = false;
                    if (focusedFor is not null && !items.Peek().Contains(focusedFor))
                    {
                        focusedFor = null;
                    }

                    break;
                case 8:
                    w.Window.ClearFocus();
                    focusedFor = null;
                    trail.Add($"{step} blur");
                    break;
                default:
                {
                    var item = all[rng.Next(all.Length)];
                    string value = rng.Next(4) == 0 ? "" : "w" + step;
                    drafts[item] = value;
                    model[item] = value;
                    trail.Add($"{step} write {item}={value}");
                    break;
                }
            }

            w.Draw();
            at = $"seed {seed}, step {step}, after [{string.Join("; ", trail.TakeLast(8))}]";
            foreach (var item in all)
            {
                drafts[item].Should().Be(Expected(item), $"{at}: {item} keeps its draft");
            }

            var shownNow = Shown();
            shownNow.GroupBy(x => x.Item).Where(x => x.Count() > 1).Select(x => x.Key).Should().BeEmpty($"{at}: no item shows in two rows");
            foreach (var (item, field) in shownNow)
            {
                field.Text.Should().Be(Expected(item), $"{at}: the field shown for {item} shows its draft");
            }
        }

        edits.Should().BePositive($"seed {seed} typed into a field");
    });

    sealed class WaitingRow : IDisposable
    {
        public readonly Signal<IReadOnlyList<Fruit>> Items = Signal<IReadOnlyList<Fruit>>(Enumerable.Range(1, 35).Select(i => new Fruit(i, $"Item {i}")).ToArray());
        public readonly SelectableList<int> List;
        public readonly TestWindow Window;
        public VirtualList<Fruit> View = null!;
        public Node After;

        public WaitingRow()
        {
            List = new SelectableList<int>(new ListCollection<Fruit, int>(() => Items.Value, static f => f.Id, static f => f.Name));
            Window = new TestWindow(() =>
            {
                View = VirtualList(Items, 20, row => List.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
                List.Layout = View;
                return Div().FlexCol().Children(List.Root(View.Node).H(200).Label("Items"), After = Div().H(20).Focusable().Label("After"));
            });
        }

        public int Focused => List.TryGetFocused(out int key) ? key : -1;

        public void Order(Func<int, float> place)
        {
            Items.Value = Items.Peek().OrderBy(f => place(f.Id)).ToArray();
            Window.Draw();
        }

        public void Wait()
        {
            Window.Click(Window.Get(Role.Option, "Item 2"));
            View.ScrollToIndex(2, ScrollAlign.Start);
            Window.Draw();
            Order(static id => id == 2 ? 99 : id);
            int top = Items.Peek()[2].Id;
            Order(id => id == top ? 99 : id == 2 ? 1.5f : id);
            View.Node.ScrollState().Offset.Y.Should().Be(500, "the list stays with the item it showed first, now the last");
            Focused.Should().Be(2);
        }

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public void A_row_waiting_for_focus_out_of_view_passes_it_to_the_row_its_item_moves_to() => TestWindow.Run(() =>
    {
        using var rows = new WaitingRow();
        rows.Wait();
        rows.Order(static id => id == 2 ? 32.5f : id);
        rows.Focused.Should().Be(2, "a reorder keeps the focused item");
        rows.Window.Focused.Should().Be(rows.List.RowOf(2));
    });

    [Fact]
    public void A_row_waiting_for_focus_takes_none_once_focus_went_elsewhere() => TestWindow.Run(() =>
    {
        using var rows = new WaitingRow();
        rows.Wait();
        rows.After.Focus();
        rows.Window.Draw();
        rows.View.ScrollToIndex(0, ScrollAlign.Start);
        rows.Window.Draw();
        rows.List.RowOf(2).IsInWindow().Should().BeTrue();
        rows.Window.Focused.Should().Be(rows.After);
    });

    [Fact]
    public void A_row_not_made_yet_takes_no_focus_once_focus_went_elsewhere() => TestWindow.Run(() =>
    {
        using var rows = new WaitingRow();
        rows.Window.Click(rows.Window.Get(Role.Option, "Item 2"));
        rows.List.MoveFocus(34);
        rows.After.Focus();
        rows.Window.Draw();
        rows.Focused.Should().Be(35);
        rows.List.RowOf(35).IsInWindow().Should().BeTrue();
        rows.Window.Focused.Should().Be(rows.After);
    });

    [Fact]
    public void A_row_that_comes_back_with_the_item_it_had_is_that_items_row_again() => TestWindow.Run(() =>
    {
        using var rows = new WaitingRow();
        var rng = new Random(1);
        for (int step = 0; step < 300; step++)
        {
            if (rng.Next(3) == 0)
            {
                rows.Order(_ => rng.NextSingle());
            }
            else
            {
                rows.View.ScrollToIndex(rng.Next(35), ScrollAlign.Start);
                rows.Window.Draw();
            }

            foreach (var option in rows.Window.QueryAll(Role.Option))
            {
                rows.List.RowOf(int.Parse(option.Name.AsSpan(5))).IsAlive.Should().BeTrue($"step {step}: {option.Name} shows");
            }
        }
    });

    [Fact]
    public void Tab_reaches_a_list_whose_current_item_is_scrolled_out_of_view() => TestWindow.Run(() =>
    {
        using var rows = new WaitingRow();
        rows.Window.Tab();
        rows.Window.Focused.Should().Be(rows.List.RowOf(1));
        rows.After.Focus();
        rows.View.ScrollToIndex(25, ScrollAlign.Start);
        rows.Window.Draw();
        rows.Window.Tab();
        rows.Window.Draw();
        rows.View.Node.Contains(rows.Window.Focused).Should().BeTrue("Tab goes into the list");
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Selection_follows_keys_through_reorders_filters_and_reused_rows(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var all = Enumerable.Range(1, 200).Select(i => new Fruit(i, $"Item {i}")).ToArray();
        var items = Signal<IReadOnlyList<Fruit>>(all.Take(120).ToArray());
        var list = new SelectableList<int>(new ListCollection<Fruit, int>(() => items.Value, static f => f.Id, static f => f.Name), new SelectionModel<int>(SelectionMode.Multiple));
        VirtualList<Fruit> view = null!;
        using var w = new TestWindow(() =>
        {
            view = VirtualList(items, 20, row => list.Row(Div().H(20).Child(Text(() => row.Item.Name)), row, static f => f.Id));
            list.Layout = view;
            return Div().FlexCol().Children(list.Root(view.Node).H(200).Label("Items"), Div().H(20).Focusable().Label("After"));
        });
        var keys = new[] { Key.Down, Key.Up, Key.PageDown, Key.PageUp, Key.Home, Key.End, Key.Space };
        int selections = 0;
        for (int step = 0; step < FuzzSeeds.Steps(600); step++)
        {
            string at = $"seed {seed}, step {step}";
            var current = items.Peek();
            switch (rng.Next(9))
            {
                case 0 or 1:
                {
                    var options = w.QueryAll(Role.Option);
                    if (options.Count > 0)
                    {
                        var modifiers = rng.Next(4) switch
                        {
                            0 => Modifiers.Shift,
                            1 => PlatformConventions.Current.ToggleModifier,
                            _ => Modifiers.None,
                        };
                        w.Click(options[rng.Next(options.Count)], modifiers: modifiers);
                    }

                    break;
                }
                case 2 or 3:
                    if (w.Focused.IsAlive && list.TryGetFocused(out _))
                    {
                        w.Key(keys[rng.Next(keys.Length)], rng.Next(3) == 0 ? Modifiers.Shift : Modifiers.None);
                    }

                    break;
                case 4:
                {
                    var held = w.Focused;
                    bool outside = !held.IsAlive || !view.Node.Contains(held);
                    view.ScrollToIndex(rng.Next(Math.Max(1, current.Count)), ScrollAlign.Start);
                    w.Draw();
                    if (outside)
                    {
                        w.Focused.Should().Be(held, $"{at}: scrolling takes no focus from elsewhere");
                    }

                    break;
                }
                case 5:
                {
                    var selected = list.Selection.ToImmutableArray().ToHashSet();
                    bool hadFocus = list.TryGetFocused(out int focused);
                    items.Value = current.OrderBy(_ => rng.Next()).ToArray();
                    w.Draw();
                    list.Selection.ToImmutableArray().ToHashSet().Should().BeEquivalentTo(selected, $"{at}: a reorder keeps the selection");
                    if (hadFocus)
                    {
                        list.TryGetFocused(out int after).Should().BeTrue($"{at}: a reorder keeps the focused item");
                        after.Should().Be(focused, $"{at}: a reorder keeps the focused item");
                    }

                    break;
                }
                case 6:
                    items.Value = all.Where(_ => rng.Next(4) != 0).OrderBy(_ => rng.Next()).Take(rng.Next(1, 150)).ToArray();
                    break;
                case 7:
                    w.Key(Key.Escape);
                    break;
                default:
                    w.Tab();
                    break;
            }

            w.Draw();
            selections += list.Selection.Count;
            var present = items.Peek().Select(f => f.Id).ToHashSet();
            if (list.TryGetFocused(out int key))
            {
                present.Should().Contain(key, $"{at}: the focused item is one the list has");
            }

            if (w.Focused.IsAlive && list.TryGetKey(w.Focused, out int shown))
            {
                shown.Should().Be(key, $"{at}: the row with focus shows the focused item");
            }

            foreach (var option in w.QueryAll(Role.Option))
            {
                int id = int.Parse(option.Name.AsSpan(5));
                option.Has(AccessStates.Selected).Should().Be(list.Selection.IsSelected(id), $"{at}: {option.Name} shows itself selected exactly when its key is");
            }
        }

        selections.Should().BePositive($"seed {seed} selected something");
    });
}
