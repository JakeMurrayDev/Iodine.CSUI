namespace Iodine.CSUI.Tests;

/// <summary>Slot allocation in the shared layout tree.</summary>
public class LayoutTreeTests
{
    [Fact]
    public void Freed_slots_are_reused_lowest_first()
    {
        var t = new LayoutTree();
        var ids = Enumerable.Range(0, 300).Select(_ => t.Alloc()).ToArray();
        ids.Should().Equal(Enumerable.Range(1, 300));
        foreach (int id in new[] { 150, 7, 290, 8, 64, 130 })
        {
            t.Free(id);
        }

        Enumerable.Range(0, 7).Select(_ => t.Alloc()).Should().Equal([7, 8, 64, 130, 150, 290, 301]);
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
        t.LiveCount.Should().Be(0);
        int d = t.Alloc();
        d.Should().Be(a);
        t.IsLive(a, ga).Should().BeFalse();
        t.IsLive(d, t.Generation(d)).Should().BeTrue();
        t.Alloc().Should().Be(b);
    }

    [Fact]
    public void Taking_a_nodes_change_marks_leaves_everything_else_known_of_it()
    {
        const LayoutTree.RecordFlags marks = LayoutTree.RecordFlags.Changed | LayoutTree.RecordFlags.ChangedBelow
            | LayoutTree.RecordFlags.States | LayoutTree.RecordFlags.StatesWithin;
        var t = new LayoutTree();
        int id = t.Alloc();
        foreach (var flag in Enum.GetValues<LayoutTree.RecordFlags>())
        {
            t.Nodes[id].Flags |= flag;
        }

        var before = t.Nodes[id].Flags;
        t.TakeChanges(id).Should().Be(ChangeMarks.Changed | ChangeMarks.Below | ChangeMarks.States | ChangeMarks.StatesWithin);
        t.Nodes[id].Flags.Should().Be(before & ~marks);
        t.TakeChanges(id).Should().Be(ChangeMarks.None);
    }

    [Fact]
    public void Growing_past_the_initial_capacity_keeps_the_free_map_in_step()
    {
        var t = new LayoutTree();
        var ids = Enumerable.Range(0, 5000).Select(_ => t.Alloc()).ToList();
        for (int i = 0; i < ids.Count; i += 3)
        {
            t.Free(ids[i]);
        }

        var again = Enumerable.Range(0, ids.Count / 3 + 1).Select(_ => t.Alloc()).ToList();
        again.Should().Equal(again.OrderBy(x => x));
        t.LiveCount.Should().Be(ids.Count);
        t.Alloc().Should().Be(ids.Count + 1);
    }
}
