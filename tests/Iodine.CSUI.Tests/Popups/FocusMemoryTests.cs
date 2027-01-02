using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A popup that opens while an item of a list has focus is about the item, and not the row: rows are used again for other
/// items, also while the popup is open.
/// </summary>
public sealed class FocusMemoryTests
{
    sealed record Remove;

    sealed class Rig : IDisposable
    {
        public readonly Signal<int[]> Items = Signal<int[]>([.. Enumerable.Range(1, 100)]);
        public readonly List<string> Log = [];
        public readonly ListBox<int> Box;
        public readonly Signal<string?> Asked = Signal<string?>(null);
        public readonly TestWindow W;
        public Node Root;

        public Rig(bool reuses, bool selectsOnRemoval = false, Func<Rig, Node, Node>? around = null)
        {
            var items = new ListCollection<int, int>(() => Items.Value, static k => k, static k => $"Item {k}");
            Box = new ListBox<int>(items, new SelectionModel<int>(SelectionMode.Multiple)) { SelectOnRemoval = selectsOnRemoval };
            W = new TestWindow(() =>
            {
                if (reuses)
                {
                    var rows = VirtualList<int>(() => Items.Value, 20, row => Box.Item(
                        Div().H(20).Child(Text(() => $"Item {row.Item}")).OnAction<Remove>(_ => Log.Add($"{row.Item}")), row, static k => k));
                    Box.Layout = rows;
                    Root = Box.Root(rows.Node.H(200).W(300));
                }
                else
                {
                    Root = Box.Root(Div().FlexCol().W(300).H(200).OverflowScroll()).For(() => Items.Value, k => Box.Item(
                        Div().H(20).FlexNone().Child(Text($"Item {k}")).OnAction<Remove>(_ => Log.Add($"{k}")), k));
                }

                return Div().SizeFull().FlexCol().OnAction<Remove>(_ => Log.Add("window")).Children(
                    around?.Invoke(this, Root) ?? Root,
                    Adw.AlertDialog(Asked, static _ => "Really?", static what => what, [new AdwResponse<string>("Cancel")]));
            }, new Size(600, 500));
            W.Draw();
        }

        public int Current => Box.List.Collection.KeyAt(Box.List.FocusedIndex);

        public void Settle() => W.Draw().Advance(TimeSpan.FromMilliseconds(500)).Draw();

        public void Dispose() => W.Dispose();
    }

    static NativeMenu? Made(Rig r) => r.Box.List.TrySelectForMenu(out _) ? new NativeMenu("", NativeMenuItem.For("Delete", new Remove()), NativeMenuItem.Run("Tell", () => r.Log.Add("told"))) : null;

    static int[] Changed(string how) => how switch
    {
        "two before it" => [-1, 0, .. Enumerable.Range(1, 100)],
        "two fewer before it" => [3, 4, .. Enumerable.Range(5, 96)],
        "the other way round" => [8, 7, 6, 5, 4, 3, 2, 1, .. Enumerable.Range(9, 92)],
        "further down" => [1, 2, 3, 5, 6, 4, .. Enumerable.Range(7, 94)],
        "out of view" => [.. Enumerable.Range(-50, 54), 4, .. Enumerable.Range(5, 96)],
        "gone" => [1, 2, 3, .. Enumerable.Range(5, 96)],
        _ => [.. Enumerable.Range(1, 100)],
    };

    static readonly string[] s_kept = ["nothing", "two before it", "two fewer before it", "the other way round", "further down"];

    public static TheoryData<bool, string> Kept => [.. from reuses in new[] { true, false } from how in s_kept select (reuses, how)];

    [Theory]
    [MemberData(nameof(Kept))]
    public void A_drawn_menu_acts_on_the_item_it_opened_for(bool reuses, string how) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        using var r = new Rig(reuses, around: static (r, list) => Adw.ContextMenu(list, () => Made(r)));
        r.W.Click(r.Box.List.RowOf(4), MouseButton.Right);
        r.Settle();
        r.Items.Value = Changed(how);
        r.W.Draw();
        r.W.Key(Key.Down).Key(Key.Enter);
        r.Settle();
        r.Log.Should().Equal("4");
        r.Box.List.Selected.Should().Equal(4);
        r.W.Focused.Should().Be(r.Box.List.RowOf(4));
        r.Current.Should().Be(4);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_drawn_menu_does_nothing_once_its_item_has_gone(bool reuses, bool selectsOnRemoval) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        using var r = new Rig(reuses, selectsOnRemoval, static (r, list) => Adw.ContextMenu(list, () => Made(r)));
        r.W.Click(r.Box.List.RowOf(4), MouseButton.Right);
        r.Settle();
        r.Items.Value = Changed("gone");
        r.W.Draw();
        r.W.Click(r.W.Get(Role.MenuItem, "Delete"));
        r.Settle();
        r.Log.Should().BeEmpty("neither the item in its place nor what is around the list was meant");
        r.W.Key(Key.Escape);
        r.Settle();
        r.Current.Should().Be(5, "it is in the place of the one that went");
        r.W.Focused.Should().Be(r.Box.List.RowOf(5));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_menus_own_items_act_on_the_item_too(bool reuses) => TestWindow.Run(() =>
    {
        ContextMenu<string> menu = new(new ListCollection<string, string>(static () => ["Delete"], static s => s, static s => s));
        using var r = new Rig(reuses, around: (r, list) => Div().Children(
            menu.Trigger(Div().Child(list)),
            menu.Popover(() => Div().Child(menu.ActionItem(Div().H(30).W(100).Child(Text("Delete")), "Delete", new Remove())))));
        foreach (string how in s_kept)
        {
            r.Items.Value = Changed("nothing");
            r.W.Draw();
            r.W.Click(r.Box.List.RowOf(4)).Click(r.Box.List.RowOf(4), MouseButton.Right).Draw();
            r.Items.Value = Changed(how);
            r.W.Draw();
            r.W.Click(r.W.Get(Role.MenuItem, "Delete")).Draw();
        }

        r.Log.Should().Equal("4", "4", "4", "4", "4");
        r.Items.Value = Changed("nothing");
        r.W.Draw();
        r.W.Click(r.Box.List.RowOf(4)).Click(r.Box.List.RowOf(4), MouseButton.Right).Draw();
        r.Items.Value = Changed("gone");
        r.W.Draw();
        r.W.Click(r.W.Get(Role.MenuItem, "Delete")).Draw();
        r.Log.Should().HaveCount(5);
    });

    [Theory]
    [MemberData(nameof(Kept))]
    public void Focus_goes_back_to_the_item_as_an_alert_closes(bool reuses, string how) => TestWindow.Run(() =>
    {
        using var r = new Rig(reuses);
        r.W.Click(r.Box.List.RowOf(4));
        r.Asked.Value = "4";
        r.Settle();
        r.Root.Contains(r.W.Focused).Should().BeFalse();
        r.Items.Value = Changed(how);
        r.W.Draw();
        r.W.Click(r.W.Get(Role.Button, "Cancel"));
        r.Settle();
        r.Box.List.Selected.Should().Equal(4);
        r.W.Focused.Should().Be(r.Box.List.RowOf(4));
        r.W.Key(Key.Down);
        r.Box.List.Selected.Should().Equal(Changed(how)[Array.IndexOf(Changed(how), 4) + 1]);
    });

    [Fact]
    public void Focus_goes_back_to_an_item_that_is_out_of_view_by_now() => TestWindow.Run(() =>
    {
        using var r = new Rig(reuses: true);
        r.W.Click(r.Box.List.RowOf(4));
        r.Asked.Value = "4";
        r.Settle();
        r.Items.Value = Changed("out of view");
        r.Root.ScrollTo(default);
        r.Settle();
        r.W.Click(r.W.Get(Role.Button, "Cancel"));
        r.Settle();
        r.Current.Should().Be(4);
        r.Root.Contains(r.W.Focused).Should().BeTrue();
        r.W.Key(Key.Down).Draw();
        r.Box.List.Selected.Should().Equal(5);
    });

    [Fact]
    public void A_menu_bar_acts_on_the_item_that_had_focus_before_it() => TestWindow.Run(() =>
    {
        var bar = new Menubar();
        var menu = new Menu<string>(new ListCollection<string, string>(static () => ["Delete"], static s => s, static s => s)) { Bar = bar };
        using var r = new Rig(reuses: true, around: (_, list) => Div().FlexCol().Children(
            bar.Root(Div().H(30).FlexRow().Children(
                menu.Trigger(Div().W(60).H(30).Label("Edit")),
                menu.Popover(() => Div().Child(menu.ActionItem(Div().H(30).W(100).Child(Text("Delete")), "Delete", new Remove()))))),
            list));
        r.W.Click(r.Box.List.RowOf(4)).Click(r.W.Get(Role.MenuItem, "Edit")).Draw();
        r.Items.Value = Changed("two before it");
        r.W.Draw();
        r.W.Click(r.W.Get(Role.MenuItem, "Delete"));
        r.Settle();
        r.Log.Should().Equal("4");
    });

    [Fact]
    public void A_memory_follows_a_control_in_the_items_row_while_the_row_is_its() => TestWindow.Run(() =>
    {
        var items = Signal<int[]>([1, 2, 3, 4, 5]);
        var list = new SelectableList<int>(new ListCollection<int, int>(() => items.Value, static k => k), new SelectionModel<int>());
        var boxes = new Dictionary<Node, Node>();
        Node outside = default, root = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            outside = Div().H(20).Focusable(),
            root = list.Root(Div().FlexCol()).For(() => items.Value, k =>
            {
                Node box = Div().W(20).H(20).Focusable(), row = list.Row(Div().H(20).Child(box), k);
                boxes[row] = box;
                return row;
            })));
        w.Draw();
        var memory = new FocusMemory();
        memory.Node.IsAlive.Should().BeFalse();

        memory.Note(outside);
        (memory.Node, memory.ItemHasGone).Should().Be((outside, false));
        memory.Note(root);
        memory.Node.Should().Be(root);

        var box = boxes[list.RowOf(3)];
        memory.Note(box);
        memory.Node.Should().Be(box);
        items.Value = [0, 1, 2, 3, 4, 5];
        w.Draw();
        memory.Node.Should().Be(box);
        items.Value = [1, 2, 4, 5];
        w.Draw();
        (memory.Node.IsAlive, memory.ItemHasGone).Should().Be((false, true));
        items.Value = [1, 2, 3];
        w.Draw();
        (memory.Node, memory.ItemHasGone).Should().Be((list.RowOf(3), false));

        memory.Clear();
        (memory.Node.IsAlive, memory.ItemHasGone).Should().Be((false, false));
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Noting_what_has_focus_in_one_list_after_another_allocates_nothing() => TestWindow.Run(() =>
        {
            using var r = new Rig(reuses: true);
            var memory = new FocusMemory();
            Node row = r.Box.List.RowOf(4), outside = r.Root;
            long Cost()
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    memory.Note(row);
                    _ = memory.Node;
                    memory.Note(outside);
                    _ = memory.ItemHasGone;
                    memory.Clear();
                }

                return GC.GetAllocatedBytesForCurrentThread() - before;
            }

            Cost();
            Cost().Should().Be(0);
        });
    }
}
