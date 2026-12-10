namespace Iodine.CSUI.Tests;

/// <summary>Slot allocation in the shared layout tree.</summary>
public class LayoutTreeTests
{
    [Fact]
    public void Freed_slots_are_reused_lowest_first()
    {
        var t = new LayoutTree();
        var ids = Enumerable.Range(0, 300).Select(_ => t.Alloc()).ToArray();
        Assert.Equal(Enumerable.Range(1, 300), ids);
        foreach (int id in new[] { 150, 7, 290, 8, 64, 130 }) t.Free(id);
        Assert.Equal([7, 8, 64, 130, 150, 290, 301], Enumerable.Range(0, 7).Select(_ => t.Alloc()));
    }

    [Fact]
    public void An_emptied_tree_starts_again_from_the_front_and_old_ids_stay_stale()
    {
        var t = new LayoutTree();
        int a = t.Alloc(), b = t.Alloc(), c = t.Alloc();
        int ga = t.Generation(a);
        t.Free(b);
        t.Free(c);
        t.Free(a);
        Assert.Equal(0, t.LiveCount);
        int d = t.Alloc();
        Assert.Equal(a, d);
        Assert.False(t.IsLive(a, ga));
        Assert.True(t.IsLive(d, t.Generation(d)));
        Assert.Equal(b, t.Alloc());   // not the slot freed last
    }

    [Fact]
    public void Growing_past_the_initial_capacity_keeps_the_free_map_in_step()
    {
        var t = new LayoutTree();
        var ids = Enumerable.Range(0, 5000).Select(_ => t.Alloc()).ToList();
        for (int i = 0; i < ids.Count; i += 3) t.Free(ids[i]);
        var again = Enumerable.Range(0, ids.Count / 3 + 1).Select(_ => t.Alloc()).ToList();
        Assert.Equal(again.OrderBy(x => x), again);
        Assert.Equal(ids.Count, t.LiveCount);
        Assert.Equal(ids.Count + 1, t.Alloc());
    }
}
