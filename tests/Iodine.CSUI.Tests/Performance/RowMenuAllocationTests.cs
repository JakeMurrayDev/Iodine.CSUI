using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A list of 10,000 rows with a context menu on each, which follows its items' removal and starts over with another thing,
/// allocates nothing on a key, a press, a wheel's step or a move of the pointer once warm.
/// </summary>
[Collection(AllocationBudgets.Name)]
public sealed class RowMenuAllocationTests
{
    const int Rows = 10_000;
    static readonly int[] s_keys = [.. Enumerable.Range(0, Rows)];

    static TestWindow Build(out ListBox<int> list)
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var rows = new ListCollection<int, int>(static () => s_keys, static k => k);
        var made = list = new ListBox<int>(rows, new SelectionModel<int>(SelectionMode.Multiple))
        {
            RowMenu = static key => new NativeMenu("Row", NativeMenuItem.Run("Delete", static () => { })),
            SelectOnRemoval = true,
        };
        return new TestWindow(() =>
        {
            var view = VirtualList<int>(() => rows.Items, 20, row => made.Item(Div().H(20).Child(Text(t => t.Append(row.Item))), row, static k => k));
            made.Layout = view.StartsOverWith(static () => "all");
            return made.Root(view.Node.H(400));
        });
    }

    [Fact]
    public void Arrow_keys_allocate_nothing() => TestWindow.Run(() =>
    {
        using var w = Build(out var list);
        w.Click(list.List.RowOf(1));
        w.CheckAllocations(i => w.Key(i % 1000 < 500 ? Key.Down : Key.Up), steps: 1000);
        w.CheckAllocations(i => w.Key(i % 2 == 0 ? Key.PageDown : Key.PageUp, i % 6 < 3 ? Modifiers.None : Modifiers.Control), steps: 200);
    });

    [Fact]
    public void Selecting_allocates_nothing() => TestWindow.Run(() =>
    {
        using var w = Build(out var list);
        Node a = list.List.RowOf(1), b = list.List.RowOf(4);
        w.CheckAllocations(i => w.Click(i % 2 == 0 ? a : b), steps: 400);
        w.CheckAllocations(i => w.Click(i % 2 == 0 ? a : b, modifiers: Modifiers.Control), steps: 400);
        w.CheckAllocations(i => w.Key(i % 40 < 20 ? Key.Down : Key.Up, Modifiers.Shift), steps: 400);
        w.Key(Key.A, Modifiers.Control).Draw();
        w.CheckAllocations(i => w.Key(i % 400 < 200 ? Key.Down : Key.Up, Modifiers.Control), steps: 400);
    });

    [Fact]
    public void Scrolling_and_hovering_allocate_nothing() => TestWindow.Run(() =>
    {
        using var w = Build(out var list);
        var view = list.List.RowOf(1).Parent;
        w.CheckAllocations(i => view.ScrollOffset = new Point(0, i % 400 * 97), steps: 400);
        w.CheckAllocations(i => w.Hover(new Point(8 + i * 7 % 480, 5 + i * 11 % 380)), steps: 300);
    });
}
