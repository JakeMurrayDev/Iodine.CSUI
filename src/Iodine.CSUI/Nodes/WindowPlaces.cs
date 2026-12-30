using System.Numerics;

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

    /// <summary>What the system covers of the window.</summary>
    public WindowInsets Insets;

    /// <summary>The box around the node as drawn.</summary>
    public readonly Bounds Drawn => Around(Box);

    /// <summary>The box around <paramref name="b"/>, a box beside <see cref="Box"/>, as drawn.</summary>
    public readonly Bounds Around(Bounds b)
    {
        if (!Transformed)
        {
            return b;
        }

        var p0 = Vector2.Transform(new Vector2(b.X, b.Y), Transform);
        var p1 = Vector2.Transform(new Vector2(b.Right, b.Y), Transform);
        var p2 = Vector2.Transform(new Vector2(b.X, b.Bottom), Transform);
        var p3 = Vector2.Transform(new Vector2(b.Right, b.Bottom), Transform);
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
    internal bool TransformsMoved
    {
        get;
        set
        {
            field = value;
            TransformVersion += value ? 1 : 0;
        }
    }

    /// <summary>How often a transform has changed, for an accessibility tree, which looks when it is asked for.</summary>
    internal int TransformVersion { get; private set; }

    /// <summary>Where the last layout, the scroll offsets and the transforms put a node, as paint draws it.</summary>
    internal DrawnPlace PlaceOf(int id)
    {
        DrawnPlace place = default;
        Place(id, ref place);
        return place;
    }

    void Place(int id, ref DrawnPlace d)
    {
        ref readonly var box = ref Tree.Box(id);
        int p = Tree.Parent(id);
        Point from = default;
        if (p == 0)
        {
            d.Window = new Size(box.Width, box.Height);
            d.Insets = _insetsSeen && _windows.TryGetValue(id, out var window) ? window.InsetsNow : default;
            d.Clip = d.Port = new Bounds(0, 0, box.Width, box.Height);
            d.Transform = Matrix3x2.Identity;
        }
        else
        {
            Place(p, ref d);
            ref readonly var ps = ref Tree.StyleOf(p);
            if (ps.ClipsContent)
            {
                d.Clip = d.Clip.Intersect(d.Around(Painter.Inner(ps, d.Box)));
            }

            if (HasSticky && LayoutTree.IsScrollContainer(ps))
            {
                d.Port = ClearOf(p, Painter.Inner(ps, d.Box));
            }

            var shift = ScrollShift(p);
            from = new Point(d.Box.X - shift.X, d.Box.Y - shift.Y);
        }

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
        if (fx.Transform is { } t)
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
