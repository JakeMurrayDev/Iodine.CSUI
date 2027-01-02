using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What an item of a menu allocates each time the menu is built, which a menu that uses nothing more than items shouldn't see grow.</summary>
[Collection(AllocationBudgets.Name)]
public sealed class MenuItemBytesTests
{
    static readonly TimeSpan s_frame = TimeSpan.FromMilliseconds(1000 / 60.0);

    /// <summary>The bytes of opening a menu of this many items and closing it again, once the code is warm.</summary>
    static long Opened(int count)
    {
        string[] keys = [.. Enumerable.Range(0, count).Select(static i => "Item " + i)];
        var menu = new Menu<string>(new ListCollection<string, string>(() => keys, static k => k, static k => k));
        using var w = new TestWindow(() => Div().Children(
            menu.Trigger(Div().Size(40).Label("Open")),
            menu.Popover(() => Div().FlexCol().For(() => keys, k => menu.Item(Div().Size(4), k)))));
        var trigger = w.Get(Role.Button, "Open");
        void Once(int round)
        {
            w.Click(trigger).Key(Key.Escape);
            w.Advance(s_frame);
            w.Advance(s_frame);
        }

        Allocation.WarmUp(Once, 200);
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Once(i);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }

    [Fact]
    public void An_item_costs_no_closure_of_its_own() => TestWindow.Run(() =>
    {
        long few = Opened(5), many = Opened(25);
        ((many - few) / 20).Should().BeLessThan(60, "the list's own row is 40, and a closure is at least 24 more");
    });
}
