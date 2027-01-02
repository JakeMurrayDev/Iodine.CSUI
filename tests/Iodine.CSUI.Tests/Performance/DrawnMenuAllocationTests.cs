using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A list of 10,000 rows whose menus the skin would draw, as on Linux, allocates nothing for that on a key, a press, a wheel's
/// step or a move of the pointer, before a menu has opened and after it, nor in the open menu, and holds nothing for a row.
/// </summary>
[Collection(AllocationBudgets.Name)]
public sealed class DrawnMenuAllocationTests
{
    static readonly int[] s_keys = [.. Enumerable.Range(0, 10_000)];

    static TestWindow Build(out ListBox<int> list, bool draws = true, float height = 400)
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Linux);
        var made = list = new ListBox<int>(new ListCollection<int, int>(static () => s_keys, static k => k), new SelectionModel<int>(SelectionMode.Multiple))
        {
            RowMenu = static key => new NativeMenu("Row", NativeMenuItem.Run("Copy", static () => { }), NativeMenuItem.Run("Delete", static () => { })),
        };
        var w = new TestWindow(() =>
        {
            var view = VirtualList<int>(static () => s_keys, 20, row => made.Item(Div().H(20).Child(Text(t => t.Append(row.Item))), row, static k => k));
            made.Layout = view;
            var page = Div().SizeFull().Child(made.Root(view.Node.H(height)));
            return draws ? Adw.Root(page) : page;
        });
        w.Host.ShowsMenus = false;
        return w.Draw();
    }

    static void Use(TestWindow w, ListBox<int> list)
    {
        Node a = list.List.RowOf(1), b = list.List.RowOf(4);
        var view = a.Parent;
        w.CheckAllocations(i => w.Click(i % 2 == 0 ? a : b), steps: 200);
        w.CheckAllocations(i => w.Hover(new Point(8 + i * 7 % 480, 5 + i * 11 % 380)), steps: 300);
        w.CheckAllocations(i => w.Key(i % 400 < 200 ? Key.Down : Key.Up), steps: 400);
        w.CheckAllocations(i => view.ScrollOffset = new Point(0, i % 400 * 97), steps: 400);
        view.ScrollOffset = default;
        w.Draw();
    }

    [Fact]
    public void A_list_whose_menus_are_drawn_allocates_nothing_before_one_opened_and_after() => TestWindow.Run(() =>
    {
        using var w = Build(out var list);
        Use(w, list);
        w.Click(list.List.RowOf(3), MouseButton.Right).Advance(TimeSpan.FromMilliseconds(500));
        w.Get(Role.MenuItem, "Delete");
        w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(500));
        w.Query(Role.Menu).Should().BeNull();
        Use(w, list);
    });

    [Fact]
    public void Moving_in_an_open_one_allocates_nothing() => TestWindow.Run(() =>
    {
        using var w = Build(out var list);
        w.Click(list.List.RowOf(3), MouseButton.Right).Advance(TimeSpan.FromMilliseconds(500));
        Node copy = w.Get(Role.MenuItem, "Copy").Node, delete = w.Get(Role.MenuItem, "Delete").Node;
        w.CheckAllocations(i => w.Hover(i % 2 == 0 ? copy : delete), steps: 200);
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.Down : Key.Up), steps: 200);
    });

    [Fact]
    public void Before_a_menu_opens_a_window_holds_one_owner_for_them_and_a_row_nothing() => TestWindow.Run(() =>
    {
        static (int Graph, int Nodes, int Watches) Counts(bool draws, float height)
        {
            using var w = Build(out _, draws, height);
            return (Reactive.LiveCounts.Item1, UI.LiveCounts.Item1, UI.LiveCounts.Item4);
        }

        Counts(true, 400);
        foreach (float height in new[] { 100f, 400f })
        {
            var (graph, nodes, watches) = Counts(draws: false, height);
            Counts(draws: true, height).Should().Be((graph + 1, nodes, watches + 1));
        }
    });
}
