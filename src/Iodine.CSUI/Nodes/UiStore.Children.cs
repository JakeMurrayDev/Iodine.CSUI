using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal void AddChild(Node parent, Node child)
    {
        int p = Check(parent), c = Check(child);
        if (Tree.Parent(c) != 0)
        {
            throw new InvalidOperationException("Iodine: This node already has a parent.");
        }

        if ((Ui[p].Flags & UiFlags.Text) != 0)
        {
            JoinText(c);
            MakeInline(p).Stale = true;
            PartChanged(p);
        }

        Tree.ShareStyle(c);
        if ((Ui[p].Flags & UiFlags.Plan) != 0)
        {
            _plans[p].Entries.Add((c, null));
        }

        Tree.AppendChild(p, c);
        Tree.MarkLinked(c, joined: true);
        Tree.MarkDirty(p);
        if (HasFollowers)
        {
            LinkFollowers(c);
        }
    }

    /// <summary>Takes a child that <see cref="AddChild"/> added out of its parent. It is the caller's to free.</summary>
    internal void TakeOut(Node child)
    {
        int parent = Tree.Parent(Check(child));
        if ((Ui[parent].Flags & UiFlags.Plan) != 0)
        {
            _plans[parent].Entries.Remove((child.Id, null));
        }

        Tree.RemoveChild(child.Id);
        Tree.MarkDirty(parent);
    }

    internal void AddSegment(Node parent, Segment segment)
    {
        int p = Check(parent);
        if ((Ui[p].Flags & UiFlags.Text) != 0)
        {
            MakeInline(p);
        }

        if ((Ui[p].Flags & UiFlags.Plan) == 0)
        {
            var plan = new ChildPlan();
            for (int c = Tree.FirstChild(p); c != 0; c = Tree.NextSibling(c))
            {
                plan.Entries.Add((c, null));
            }

            _plans[p] = plan;
            Ui[p].Flags |= UiFlags.Plan;
        }
        _plans[p].Entries.Add((0, segment));
    }

    internal IEnumerable<Node> ChildrenOf(Node parent)
    {
        for (int c = Tree.FirstChild(Check(parent)); c != 0; c = Tree.NextSibling(c))
        {
            yield return new Node(this, c, Tree.Generation(c));
        }
    }

    /// <summary>Relink a node's children from its plan.</summary>
    internal void RebuildChildren(int parent)
    {
        if (Tree.TracksMoves)
        {
            RebuildTracked(parent);
            return;
        }
        Tree.RemoveAllChildren(parent);
        foreach (var (single, segment) in _plans[parent].Entries)
        {
            if (segment == null)
            {
                Tree.AppendChild(parent, single);
                if (HasFollowers)
                {
                    LinkFollowers(single);
                }

                continue;
            }
            var nodes = segment.NodeSpan;
            for (int i = 0; i < nodes.Length; i++)
            {
                Tree.AppendChild(parent, nodes[i].Id);
                if (HasFollowers)
                {
                    LinkFollowers(nodes[i].Id);
                }
            }
        }

        ChildrenRelinked(parent);
    }

    void ChildrenRelinked(int parent)
    {
        if ((Ui[parent].Flags & UiFlags.Text) != 0)
        {
            PartsRelinked(parent);
        }

        Tree.MarkDirty(parent);
    }

    /// <summary>As <see cref="RebuildChildren"/>, while something reads move marks: each child's marks are passed up, and one new to the parent is marked as joined.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void RebuildTracked(int parent)
    {
        Tree.RemoveAllChildren(parent);
        foreach (var (single, segment) in _plans[parent].Entries)
        {
            if (segment == null)
            {
                Link(parent, single);
                continue;
            }
            var nodes = segment.NodeSpan;
            for (int i = 0; i < nodes.Length; i++)
            {
                Link(parent, nodes[i].Id);
            }
        }

        ChildrenRelinked(parent);

        void Link(int parent, int child)
        {
            bool joined = !Tree.WasChild(child);
            Tree.AppendChild(parent, child);
            Tree.MarkLinked(child, joined);
            if (HasFollowers)
            {
                LinkFollowers(child);
            }
        }
    }
}
