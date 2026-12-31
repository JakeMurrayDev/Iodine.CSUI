namespace Iodine.CSUI;

/// <summary>
/// Nodes a transform takes out of what layout knows is drawn around them. Layout works out what each node draws with all it
/// holds, its ink, and knows no transforms, so paint would skip a node outside the window whose transform brings part of it in.
/// </summary>
internal sealed partial class UiStore
{
    /// <summary>The nodes with a transform, and those that lost theirs since the last paint.</summary>
    readonly List<(int Id, int Gen)> _transformed = [];

    /// <summary>The nodes around a stray, whose ink it is out of.</summary>
    readonly HashSet<int> _holdStrays = [];

    void NoteTransformed(int id, ref NodeEffects e)
    {
        if (!e.Listed)
        {
            e.Listed = true;
            _transformed.Add((id, Tree.Generation(id)));
        }
    }

    void TrimStrays()
    {
        _transformed.TrimExcess();
        _holdStrays.TrimExcess();
    }

    /// <summary>Before a paint: which nodes hold a stray. It looks at the nodes that have a transform and at no others.</summary>
    internal void FindStrays()
    {
        if (_transformed.Count == 0 && _holdStrays.Count == 0)
        {
            return;
        }

        _holdStrays.Clear();
        int kept = 0;
        for (int i = 0; i < _transformed.Count; i++)
        {
            var (id, gen) = _transformed[i];
            if (!Tree.IsLive(id, gen))
            {
                continue;
            }

            ref var e = ref EffectsOf(id);
            if (e.Transform is null)
            {
                e.Listed = false;
                continue;
            }

            _transformed[kept++] = (id, gen);
            var drawn = Tree.Ink![id];
            for (int n = id; LeavesInk(n, ref drawn); n = Tree.Parent(n))
            {
                _holdStrays.Add(Tree.Parent(n));
            }
        }

        _transformed.RemoveRange(kept, _transformed.Count - kept);
    }

    /// <summary>Whether something in a node is drawn out of its ink, so that paint can't go by that.</summary>
    internal bool HoldsStray(int id) => _holdStrays.Count > 0 && _holdStrays.Contains(id);

    /// <summary>
    /// Whether a node that wasn't painted has strayed since from one around it that was skipped for its ink, so that it takes a
    /// paint to show it. <paramref name="stamp"/> is the last paint's.
    /// </summary>
    internal bool HasStrayed(int id, int stamp)
    {
        var drawn = Tree.Ink![id];
        bool skipped = false;
        int last = id;
        for (; LeavesInk(last, ref drawn); last = Tree.Parent(last))
        {
            skipped |= Ui[Tree.Parent(last)].PaintStamp != stamp;
        }

        if (!skipped)
        {
            return false;
        }

        for (int n = id; n != last; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden)
            {
                return false;
            }
        }

        int around = Tree.Parent(last);
        return !Tree.StyleOf(last).Hidden && (around == 0 || Ui[around].PaintStamp == stamp);
    }

    /// <summary>
    /// Whether what is drawn in a node is out of the ink of the node around it, which it isn't where that one clips it.
    /// <paramref name="drawn"/> counts from the node's corner, and from that of the node around it after.
    /// </summary>
    bool LeavesInk(int id, ref Bounds drawn)
    {
        const float Rounding = 1;
        ref readonly var box = ref Tree.Box(id);
        int around = Tree.Parent(id);
        if (around == 0 || Tree.StyleOf(around).ClipsContent || Tree.StyleOf(id).Position == Position.Fixed)
        {
            return false;
        }

        if ((Ui[id].Flags & UiFlags.Effects) != 0)
        {
            ref var e = ref EffectsOf(id);
            if (e.Overlay)
            {
                return false;
            }

            if (e.Transform is { } t)
            {
                drawn = Scene.Transform(drawn, t.ToDevice(new Bounds(0, 0, box.Width, box.Height), 1));
            }
        }

        drawn = drawn.Offset(new Point(box.X, box.Y));
        ref readonly var ink = ref Tree.Ink![around];
        return drawn.X < ink.X - Rounding || drawn.Y < ink.Y - Rounding || drawn.Right > ink.Right + Rounding || drawn.Bottom > ink.Bottom + Rounding;
    }
}
