using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Where a node is drawn: its box as laid out, scrolled and stuck, and the transforms on it and around it.</summary>
internal struct DrawnPlace
{
    /// <summary>The border box before <see cref="Transform"/>, in logical px.</summary>
    public Bounds Box;

    /// <summary>The transforms on the node and around it, from where <see cref="Box"/> is to the window.</summary>
    public Matrix3x2 Transform;

    /// <summary>Whether there is any transform: without one, <see cref="Box"/> is where the node is drawn.</summary>
    public bool Transformed;

    /// <summary>The view a sticky node inside sticks to, before <see cref="Transform"/>.</summary>
    public Bounds Port;

    /// <summary>The part of the window the boxes around the node let it show in.</summary>
    public Bounds Clip;

    /// <summary>The window's size.</summary>
    public Size Window;

    /// <summary>Whether what a transition or a stack of screens moves counts as where that takes it, and not as where it is now.</summary>
    public bool AtRest;

    /// <summary>The box around the node as drawn.</summary>
    public readonly Bounds Drawn => Around(Box);

    /// <summary>The box around <paramref name="b"/>, a box beside <see cref="Box"/>, as drawn.</summary>
    public readonly Bounds Around(Bounds b) => Transformed ? Around(b, Transform) : b;

    /// <summary>The upright box around <paramref name="b"/> drawn through <paramref name="m"/>.</summary>
    public static Bounds Around(Bounds b, in Matrix3x2 m)
    {
        var p0 = Vector2.Transform(new Vector2(b.X, b.Y), m);
        var p1 = Vector2.Transform(new Vector2(b.Right, b.Y), m);
        var p2 = Vector2.Transform(new Vector2(b.X, b.Bottom), m);
        var p3 = Vector2.Transform(new Vector2(b.Right, b.Bottom), m);
        var min = Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3));
        var max = Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3));
        return new Bounds(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    /// <summary>A point in the window, taken back through the transforms: where it is beside <see cref="Box"/>.</summary>
    /// <remarks>Through a transform nothing shows through, such as a scale of 0, the point stays where it is.</remarks>
    public readonly Point Untransformed(Point window)
    {
        if (!Transformed || !Matrix3x2.Invert(Transform, out var inverse))
        {
            return window;
        }

        var p = Vector2.Transform(new Vector2(window.X, window.Y), inverse);
        return new Point(p.X, p.Y);
    }

    /// <summary>A point in the window, from the node's top-left corner.</summary>
    public readonly Point ToLocal(Point window)
    {
        var p = Untransformed(window);
        return new Point(p.X - Box.X, p.Y - Box.Y);
    }

    /// <summary>A point from the node's top-left corner, in the window.</summary>
    public readonly Point ToWindow(Point local)
    {
        var p = new Vector2(Box.X + local.X, Box.Y + local.Y);
        if (Transformed)
        {
            p = Vector2.Transform(p, Transform);
        }

        return new Point(p.X, p.Y);
    }
}

internal sealed partial class UiStore
{
    /// <summary>Whether any node has had a transform: without one, no place needs its way through them worked out.</summary>
    internal bool HasTransforms;

    /// <summary>A transform changed since the bindings watching where nodes are drawn last heard.</summary>
    internal bool TransformsMoved;

    /// <summary>
    /// How long a transform stays as it is before it counts as at rest, unless it is known to have <see cref="Arrived"/>. A
    /// spinner that turns in steps rests between them, for 125 ms in the slowest the skins have, and is on its way all the same.
    /// </summary>
    internal static readonly long Rest = Dispatcher.Ticks(TimeSpan.FromMilliseconds(250));

    /// <summary>
    /// The nodes whose transform changed and hasn't rested since, and when they will have, for the accessibility trees, which
    /// place what a transform moves once it rests. Empty while no tree is kept.
    /// </summary>
    internal readonly List<(Node Node, long Rests)> InMotion = [];

    /// <summary>Where the app says a node's transform comes to rest. A node that has one is marked in its effects.</summary>
    Dictionary<int, Transform>? _transformGoals;

    readonly Animator _animator = Animator.Current;

    /// <summary>A node's transform changed: what it holds is drawn somewhere else.</summary>
    internal void TransformMoved(int id, ref NodeEffects e)
    {
        TransformsMoved = true;
        (e.MovedIn, e.Arrived) = (_animator.Running, false);
        if (!Tree.TracksMoves)
        {
            return;
        }

        if (!e.InMotion)
        {
            InMotion.Add((NodeOf(id), 0));
        }

        e.InMotion = e.JustMoved = true;
    }

    /// <summary>The app says where the transform of a node that it moves comes to rest, or that it doesn't know any more.</summary>
    internal void SetTransformGoal(Node n, Transform? goal)
    {
        int id = Check(n);
        ref var had = ref EffectsOf(id);
        bool has = !Unsafe.IsNullRef(ref had) && had.HasGoal;
        if (goal is not { } to ? !has : has && _transformGoals![id] == to)
        {
            return;
        }

        ref var e = ref EffectsRef(id);
        e.HasGoal = goal is not null;
        TransformMoved(id, ref e);
        if (goal is { } now)
        {
            HasTransforms = true;
            (_transformGoals ??= [])[id] = now;
            e.Sets = Tree.TracksMoves;
        }
        else
        {
            _transformGoals!.Remove(id);
        }
    }

    /// <summary>
    /// How a node's own transform moves what is in its box, from the box's corner, once it is at rest, or null without one. One
    /// that a transition runs on, or its first state holds, counts as where it goes. One an animation of the app's moves counts as
    /// none, since where that goes isn't known; so does a screen's of a stack. One set just now, by whatever else, is where the
    /// node is.
    /// </summary>
    internal Matrix3x2? RestsThrough(int id)
    {
        ref var e = ref EffectsOf(id);
        if (Unsafe.IsNullRef(ref e))
        {
            return null;
        }

        if (!GoesTo(id, ref e, out var rests) && rests is not null && (_animator.WasLast(e.MovedIn) || IsAnimated(id, Declared.Transform)))
        {
            return null;
        }

        ref readonly var box = ref Tree.Box(id);
        return rests?.ToDevice(new Bounds(0, 0, box.Width, box.Height), 1);
    }

    /// <summary>
    /// Whether something the framework knows the end of moves a node's transform, and what the transform is then: a transition,
    /// the node's first state, a stack its screen is in, or what the app says of the node's own transform, which one that a state
    /// holds is drawn instead of. Without any it is what it is now.
    /// </summary>
    bool GoesTo(int id, ref NodeEffects e, out Transform? to)
    {
        to = null;
        if (e.Travels)
        {
            return true;
        }

        bool held = StateHoldsTransform(id, out var own);
        if (e.HasGoal)
        {
            own = _transformGoals![id] is { IsIdentity: false } said ? said : null;
            if (!held)
            {
                to = own;
                return true;
            }
        }

        if (TransformGoal(id) is { } goal)
        {
            to = goal;
            return true;
        }

        if (held && (StatesNow(id) & NodeStates.Starting) != 0)
        {
            to = own;
            return true;
        }

        to = e.Transform;
        return false;
    }

    /// <summary>
    /// Leaves a move mark on the nodes of a window whose transform has been at rest for long enough by <paramref name="now"/>:
    /// on all of them if that is <see cref="long.MaxValue"/>. Returns when the next of them will have been, or
    /// <see cref="long.MaxValue"/> if none is in motion.
    /// </summary>
    internal long SettleTransforms(SignalWindow window, long now)
    {
        long next = long.MaxValue;
        for (int i = InMotion.Count - 1; i >= 0; i--)
        {
            var (node, rests) = InMotion[i];
            if (node.IsAlive)
            {
                if (_windows.TryGetValue(RootOf(node.Id), out var its) && its != window)
                {
                    continue;
                }

                ref var e = ref EffectsOf(node.Id);
                if (now != long.MaxValue)
                {
                    if (e.JustMoved)
                    {
                        bool told = e.Sets ? SetsOut(ref e, now) : Arrived(node.Id, ref e, now);
                        e.JustMoved = e.Sets = false;
                        InMotion[i] = (node, rests = told ? now : now + Rest);
                    }

                    if (now < rests)
                    {
                        next = Math.Min(next, rests);
                        continue;
                    }
                }

                e.InMotion = e.JustMoved = e.Sets = false;
                Tree.MarkMoved(node.Id);
            }

            InMotion.RemoveAt(i);
        }

        return next;
    }

    /// <summary>
    /// Whether a transform that just changed is known to go no further: a transition is over, a stack's screen is in its place, or
    /// an animation changed it and none runs any more. One that had stopped so shortly before may be turning in steps, and has to
    /// stay still like any other.
    /// </summary>
    bool Arrived(int id, ref NodeEffects e, long now)
    {
        if (!e.Arrived && !TransitionIsOver(id) && (e.MovedIn == 0 || _animator.HasActive))
        {
            return false;
        }

        long last = Math.Max(e.Stopped, e.SetOut);
        e.Stopped = now;
        return last == 0 || now - last >= Rest;
    }

    /// <summary>Whether a transition that just began is told where it goes: not if another began so shortly before, as in a spinner that turns by them.</summary>
    static bool SetsOut(ref NodeEffects e, long now)
    {
        long last = e.SetOut;
        e.SetOut = now;
        return last == 0 || now - last >= Rest;
    }

    /// <summary>Where the last layout, the scroll offsets and the transforms put a node, as paint draws it.</summary>
    internal DrawnPlace PlaceOf(int id)
    {
        DrawnPlace place = default;
        Place(id, ref place);
        return place;
    }

    /// <summary>
    /// Where a node is for assistive technology: as <see cref="PlaceOf"/> has it, but with what opens or slides in already where
    /// it is to be, as a reader reads it out at once and is told of nothing it passes on the way.
    /// </summary>
    internal DrawnPlace RestingPlaceOf(int id)
    {
        DrawnPlace place = new() { AtRest = true };
        Place(id, ref place);
        return place;
    }

    /// <summary>What the system covers of the window a node is in.</summary>
    internal WindowInsets InsetsAround(int id) => _insetsSeen && _windows.TryGetValue(RootOf(id), out var window) ? window.InsetsNow : default;

    void Place(int id, ref DrawnPlace d)
    {
        int p = Tree.Parent(id);
        Point from = default;
        if (p == 0)
        {
            ref readonly var box = ref Tree.Box(id);
            d.Window = new Size(box.Width, box.Height);
            d.Clip = d.Port = new Bounds(0, 0, box.Width, box.Height);
            d.Transform = Matrix3x2.Identity;
        }
        else
        {
            Place(p, ref d);
            from = Enter(p, ref d);
        }

        PlaceIn(id, from, ref d);
    }

    /// <summary>Goes into a node that <paramref name="d"/> is the place of: what clips and scrolls its children is noted, and where their boxes count from is given.</summary>
    internal Point Enter(int id, ref DrawnPlace d)
    {
        ref readonly var style = ref Tree.StyleOf(id);
        if (style.ClipsContent)
        {
            d.Clip = d.Clip.Intersect(d.Around(Painter.Inner(style, d.Box)));
        }

        if (HasSticky && LayoutTree.IsScrollContainer(style))
        {
            d.Port = ClearOf(id, Painter.Inner(style, d.Box));
        }

        var shift = ScrollShift(id);
        return new Point(d.Box.X - shift.X, d.Box.Y - shift.Y);
    }

    /// <summary>Makes <paramref name="d"/>, gone into the parent of a node, the node's own place. Its box counts from <paramref name="from"/>.</summary>
    internal void PlaceIn(int id, Point from, ref DrawnPlace d)
    {
        ref readonly var box = ref Tree.Box(id);
        var at = new Point(from.X + box.X, from.Y + box.Y);
        bool pinned = Tree.StyleOf(id).Position == Position.Fixed;
        if (pinned)
        {
            at = new Point(box.X, box.Y);
            d.Clip = new Bounds(0, 0, d.Window.Width, d.Window.Height);
        }

        if ((Ui[id].Flags & UiFlags.Effects) == 0)
        {
            d.Box = new Bounds(at.X, at.Y, box.Width, box.Height);
            return;
        }

        ref var fx = ref EffectsOf(id);
        if (fx.Overlay)
        {
            d.Transform = Matrix3x2.Identity;
            d.Transformed = false;
            d.Clip = d.Port = new Bounds(0, 0, d.Window.Width, d.Window.Height);
            if (fx.Snap)
            {
                at = Snapped(at, box.Width, box.Height, d.Window);
            }
        }
        else if (fx.Sticky && !pinned)
        {
            at = Stuck(id, fx.StickTo, d.Port, from, in box, at);
        }

        d.Box = new Bounds(at.X, at.Y, box.Width, box.Height);
        var moved = fx.Transform;
        if (d.AtRest)
        {
            GoesTo(id, ref fx, out moved);
        }

        if (moved is { } t)
        {
            d.Transform = t.ToDevice(d.Box, 1) * d.Transform;
            d.Transformed = true;
        }
    }

    /// <summary>Where an overlay that stays in the window is drawn: moved, never resized, its top-left corner kept in if it is too big.</summary>
    internal static Point Snapped(Point at, float width, float height, Size window) =>
        new(at.X + MathF.Max(-at.X, MathF.Min(0, window.Width - (at.X + width))),
            at.Y + MathF.Max(-at.Y, MathF.Min(0, window.Height - (at.Y + height))));

    /// <summary>
    /// Where a sticky node is drawn: where layout put it, moved to stay the distances it asks from the edges of
    /// <paramref name="port"/>, the view that scrolls it, but never out of the box that holds it, nor past where layout
    /// put it away from that edge.
    /// </summary>
    internal Point Stuck(int id, Edges edges, Bounds port, Point parentOrigin, in LayoutBox box, Point at)
    {
        int parent = Tree.Parent(id);
        Bounds holder;
        if (parent == 0)
        {
            holder = port;
        }
        else
        {
            ref readonly var pst = ref Tree.StyleOf(parent);
            ref readonly var pbox = ref Tree.Box(parent);
            if (LayoutTree.IsScrollContainer(pst))
            {
                var content = Tree.ContentSize(parent);
                holder = new Bounds(parentOrigin.X, parentOrigin.Y, MathF.Max(content.Width, pbox.Width), MathF.Max(content.Height, pbox.Height));
            }
            else
            {
                holder = Painter.Inner(pst, new Bounds(parentOrigin.X, parentOrigin.Y, pbox.Width, pbox.Height));
                var p = pst.Padding;
                holder = new Bounds(holder.X + p.Left, holder.Y + p.Top, MathF.Max(0, holder.Width - p.Horizontal), MathF.Max(0, holder.Height - p.Vertical));
            }
        }

        float x = at.X, y = at.Y;
        if (!float.IsNaN(edges.Top) && y < port.Y + edges.Top)
        {
            y = MathF.Max(at.Y, MathF.Min(port.Y + edges.Top, holder.Bottom - box.Height));
        }
        else if (!float.IsNaN(edges.Bottom) && y + box.Height > port.Bottom - edges.Bottom)
        {
            y = MathF.Min(at.Y, MathF.Max(port.Bottom - edges.Bottom - box.Height, holder.Y));
        }

        if (!float.IsNaN(edges.Left) && x < port.X + edges.Left)
        {
            x = MathF.Max(at.X, MathF.Min(port.X + edges.Left, holder.Right - box.Width));
        }
        else if (!float.IsNaN(edges.Right) && x + box.Width > port.Right - edges.Right)
        {
            x = MathF.Min(at.X, MathF.Max(port.Right - edges.Right - box.Width, holder.X));
        }

        return new Point(x, y);
    }
}
