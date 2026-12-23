using System.Diagnostics;
using System.Numerics;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>How far the pointer goes before a press is a drag, and how far it may stray in a long press.</summary>
    const float DragSlop = 4, HoldSlop = 10;

    static readonly TimeSpan s_holdTime = TimeSpan.FromMilliseconds(500);

    enum DragKind : byte
    {
        None,
        Pan,
        Source,
        Scroll,
        Held,
    }

    readonly record struct Contender(Node Node, DragKind Kind, Orientation? Along = null, Func<PanEvent, bool>? Pan = null);

    /// <summary>
    /// Who a drag belongs to. A press notes every node it went through that could take a drag: one that pans, one that can be
    /// picked up, a view that scrolls by dragging. Once the pointer has gone far enough to say which way it is going, the
    /// innermost that goes that way has the drag until the button comes up. Every other node the press went through is told the
    /// press ended, and nothing is clicked.
    /// </summary>
    sealed class DragContest
    {
        public readonly List<Contender> Contenders = new(4);
        public readonly (long T, Point P)[] Samples = new (long, Point)[8];
        public int SampleCount;
        public Contender Owner;

        /// <summary>What a finger picks up by a long press, because dragging it scrolls the view around it.</summary>
        public Node Waits;
        public Point Start, ScrollStart;
        public PointerKind Pointer;

        /// <summary>Whether one node alone wants the drag and nothing wants the press itself, so the first move begins it.</summary>
        public bool Alone;
        public TimerHandle Hold;
        public Action? Held;

        /// <summary>Which press this is. A handler can end the press it hears about, by opening a dialog that takes the window's focus.</summary>
        public int Press;

        public void Clear()
        {
            Press++;
            Contenders.Clear();
            Owner = default;
            Waits = default;
            Alone = false;
            Hold.Cancel();
            Hold = default;
        }

        public void Sample(long now, Point p)
        {
            if (SampleCount == Samples.Length)
            {
                Array.Copy(Samples, 1, Samples, 0, Samples.Length - 1);
                SampleCount--;
            }

            Samples[SampleCount++] = (now, p);
        }
    }

    DragContest? _contest;

    /// <summary>Note what could take the drag a press may become, innermost first, and start counting a long press.</summary>
    void Contend(in MouseDownEvent d)
    {
        var c = _contest ??= new();
        c.Clear();
        (c.Start, c.Pointer, c.SampleCount) = (d.Position, d.Pointer, 0);
        if (d.Button != MouseButton.Left)
        {
            return;
        }

        c.Sample(Now, d.Position);
        bool drags = true, clicks = false, holds = false;
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            var flags = _store.Ui[n.Id].Flags;
            bool enabled = !_store.IsDisabled(n.Id);
            if (enabled)
            {
                clicks |= _store.HasClick(n.Id);
                holds |= _store.LongPressHandler(n.Id) != null;
            }

            if (!drags)
            {
                continue;
            }

            if (enabled)
            {
                for (var pan = _store.PanHandlerOf(n.Id); pan != null; pan = pan.Earlier)
                {
                    c.Contenders.Add(new(n, DragKind.Pan, pan.Along, pan.Handler));
                }

                if ((flags & UiFlags.Draggable) != 0)
                {
                    c.Contenders.Add(new(n, DragKind.Source));
                }

                drags = (flags & (UiFlags.Editor | UiFlags.Selectable)) == 0;
            }

            if ((flags & UiFlags.Effects) != 0 && _store.EffectsOf(n.Id).DragScroll && LayoutTree.IsScrollContainer(_store.Tree.StyleOf(n.Id)))
            {
                _motion.Stop(n.Id);
                if (Room(n.Id, out var along))
                {
                    c.Contenders.Add(new(n, DragKind.Scroll, along));
                }
            }
        }

        if (d.Pointer == PointerKind.Touch && c.Contenders.FindIndex(static x => x.Kind == DragKind.Source) is var source and >= 0
            && c.Contenders.FindIndex(static x => x.Kind == DragKind.Scroll) >= 0)
        {
            c.Waits = c.Contenders[source].Node;
            c.Contenders.RemoveAll(static x => x.Kind == DragKind.Source);
            holds = true;
        }

        c.Alone = !clicks && !holds && c.Contenders.Count == 1 && c.Contenders[0].Kind == DragKind.Pan;
        if (holds)
        {
            c.Hold = _dispatcher.After(s_holdTime, c.Held ??= Held);
        }
    }

    /// <summary>Whether a scroll view's content is larger than it, and which way if only one.</summary>
    bool Room(int id, out Orientation? along)
    {
        ref readonly var st = ref _store.Tree.StyleOf(id);
        Point least = Clamp(id, new Point(-1e9f, -1e9f)), most = Clamp(id, new Point(1e9f, 1e9f));
        bool x = st.OverflowX == Overflow.Scroll && most.X - least.X > 0.5f, y = st.OverflowY == Overflow.Scroll && most.Y - least.Y > 0.5f;
        along = x == y ? null : x ? Orientation.Horizontal : Orientation.Vertical;
        return x || y;
    }

    /// <summary>The pointer moved with the button down: give the drag to whoever wants it, or on to whoever has it.</summary>
    bool DragMoved(in MouseMoveEvent m)
    {
        if (_contest is not { } c || _downButton != MouseButton.Left)
        {
            return false;
        }

        if (c.Owner.Kind == DragKind.None)
        {
            var by = m.Position - c.Start;
            if (c.Hold.IsActive && MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y)) > HoldSlop)
            {
                c.Hold.Cancel();
            }

            return c.Contenders.Count > 0 && Decide(c, m, by);
        }

        c.Sample(Now, m.Position);
        return Follow(c, m);
    }

    bool Follow(DragContest c, in MouseMoveEvent m)
    {
        var (node, kind, _, pan) = c.Owner;
        switch (kind)
        {
            case DragKind.Pan:
                if (node.IsAlive && !_store.IsDisabled(node.Id))
                {
                    _handlerNode = node;
                    pan!(PanOf(c, node.Id, m.Position, m.Modifiers, PanPhase.Changed));
                }

                return true;
            case DragKind.Scroll:
                if (node.IsAlive)
                {
                    DragScrollTo(c, node.Id, m.Position);
                }

                return true;
            case DragKind.Source:
                return DndMoved(m.Position);
            default:
                return false;
        }
    }

    /// <summary>
    /// Offer the drag to whoever wants one going this way, until one takes it. With each move while none does, all are
    /// asked again: the pointer may have turned.
    /// </summary>
    bool Decide(DragContest c, in MouseMoveEvent m, Point by)
    {
        ulong asked = 0;
        int press = c.Press;
        while (Winner(c, by, asked) is var i and >= 0)
        {
            var w = c.Contenders[i];
            asked |= 1ul << i;
            if (w.Kind != DragKind.Scroll && _store.IsDisabled(w.Node.Id))
            {
                continue;
            }

            if (BitOperations.IsPow2(asked))
            {
                c.Sample(Now, m.Position);
            }

            if (w.Kind == DragKind.Pan)
            {
                _handlerNode = w.Node;
                bool took = w.Pan!(PanOf(c, w.Node.Id, m.Position, m.Modifiers, PanPhase.Began));
                if (c.Press != press)
                {
                    if (took && w.Node.IsAlive)
                    {
                        w.Pan(PanOf(c, w.Node.Id, m.Position, m.Modifiers, PanPhase.Canceled));
                    }

                    return true;
                }

                if (!took)
                {
                    continue;
                }

                Claim(c, w, m.Position, m.Modifiers);
                return true;
            }

            c.ScrollStart = w.Kind == DragKind.Scroll ? _store.ScrollOf(w.Node.Id) : default;
            Claim(c, w, m.Position, m.Modifiers);
            if (c.Press != press)
            {
                return true;
            }

            if (w.Kind == DragKind.Source)
            {
                StartDnd(w.Node, c.Start);
            }

            Follow(c, m);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The contender the drag should go to, or -1 while that can't be said: the innermost that goes the way the pointer
    /// mostly does, as the node itself is turned, passing over a view already scrolled to its end that way unless no other
    /// goes it. One that goes only the other way has it once the pointer has gone far enough that way.
    /// </summary>
    int Winner(DragContest c, Point by, ulong asked)
    {
        if (MathF.Abs(by.X) + MathF.Abs(by.Y) < (c.Alone ? float.Epsilon : DragSlop))
        {
            return -1;
        }

        int still = -1, other = -1;
        for (int i = 0; i < Math.Min(c.Contenders.Count, 64); i++)
        {
            if ((asked >> i & 1) != 0)
            {
                continue;
            }

            var w = c.Contenders[i];
            if (!w.Node.IsAlive)
            {
                continue;
            }

            var own = Moved(w.Node.Id, c.Start, c.Start + by);
            float x = MathF.Abs(own.X), y = MathF.Abs(own.Y);
            var mostly = x >= y ? Orientation.Horizontal : Orientation.Vertical;
            if (w.Along is { } along && along != mostly)
            {
                if (other < 0 && MathF.Min(x, y) >= DragSlop)
                {
                    other = i;
                }

                continue;
            }

            if (w.Kind != DragKind.Scroll || CanScroll(w.Node.Id, own, mostly))
            {
                return i;
            }

            if (still < 0)
            {
                still = i;
            }
        }

        return still >= 0 ? still : other;
    }

    bool CanScroll(int id, Point by, Orientation along)
    {
        var at = _store.ScrollOf(id);
        var moved = Clamp(id, at - by) - Clamp(id, at);
        return MathF.Abs(along == Orientation.Horizontal ? moved.X : moved.Y) > 0.01f;
    }

    /// <summary>
    /// The drag is one node's now. It keeps its press, unless it scrolls, which a press on it was never for; the other
    /// nodes the press went through are told theirs ended.
    /// </summary>
    void Claim(DragContest c, Contender owner, Point at, Modifiers modifiers)
    {
        c.Contenders.Clear();
        c.Hold.Cancel();
        c.Owner = owner;
        _downClicks = 0;
        LosePress(owner.Kind == DragKind.Scroll ? default : owner.Node, at, modifiers);
    }

    /// <summary>Tell the nodes a press went through, innermost first, that it ended without the button coming up, but for <paramref name="keep"/>.</summary>
    void LosePress(Node keep, Point at, Modifiers modifiers, List<Exception>? errors = null)
    {
        if (_capture.IsAlive && _capture != keep)
        {
            ReleaseTextDrag(_capture.Id);
        }

        _capture = keep;
        for (int i = _pressed.Count - 1; i >= 0; i--)
        {
            var n = At(_pressed, i);
            if (n != keep)
            {
                _pressed.RemoveAt(i);
                if (n.IsAlive)
                {
                    _store.SetState(n.Id, NodeStates.Active, false);
                }
            }
        }

        bool kept = false;
        var up = new MouseUpEvent(at, _downButton, modifiers, _contest!.Pointer) { IsCanceled = true };
        while (_downPath.Count > 0)
        {
            var n = At(_downPath, _downPath.Count - 1);
            _downPath.RemoveAt(_downPath.Count - 1);
            if (n == keep)
            {
                kept = true;
            }
            else
            {
                PressEnded(n, up, ref errors);
            }
        }

        if (kept)
        {
            _downPath.Add((keep.Id, keep.Gen));
        }

        UpdateCursor();
        Rethrow(errors);
    }

    /// <summary>
    /// A press can't go on: the window lost focus, or another button went down. What it had become ends, and every node it
    /// went through is told.
    /// </summary>
    void AbandonPress(Point at, Modifiers modifiers)
    {
        if (_downButton == NoButton || _contest is not { } c)
        {
            return;
        }

        var (node, kind, _, pan) = c.Owner;
        c.Clear();
        CancelDrag();
        _downClicks = 0;
        List<Exception>? errors = null;
        if (kind == DragKind.Pan && node.IsAlive)
        {
            _handlerNode = node;
            try { pan!(PanOf(c, node.Id, at, modifiers, PanPhase.Canceled)); }
            catch (Exception error)
            {
                if (!Routed(error))
                {
                    errors = [error];
                }
            }
        }

        try { LosePress(default, at, modifiers, errors); }
        finally { _downButton = NoButton; }
    }

    /// <summary>The button came up: end what its press had become. A view let go while moving coasts.</summary>
    bool DragReleased(in Contender owner, in MouseUpEvent u)
    {
        var node = owner.Node;
        switch (owner.Kind)
        {
            case DragKind.Pan:
                if (node.IsAlive)
                {
                    _handlerNode = node;
                    owner.Pan!(PanOf(_contest!, node.Id, u.Position, u.Modifiers, _store.IsDisabled(node.Id) ? PanPhase.Canceled : PanPhase.Ended));
                }

                _hoverStale = true;
                return true;
            case DragKind.Scroll:
                if (node.IsAlive)
                {
                    Coast(node, VelocityOver(_contest!, _store.PlaceOf(node.Id)));
                }

                _hoverStale = true;
                return true;
            case DragKind.Source:
                return DndReleased(u);
            default:
                return false;
        }
    }

    /// <summary>What a pan hears of the pointer. The node's place is a walk to the root, so one answers all three questions.</summary>
    PanEvent PanOf(DragContest c, int id, Point at, Modifiers modifiers, PanPhase phase)
    {
        var place = _store.PlaceOf(id);
        return new(at, phase, modifiers, c.Pointer)
        {
            LocalPosition = place.ToLocal(at),
            Moved = Moved(place, c.Start, at),
            Velocity = VelocityOver(c, place),
        };
    }

    /// <summary>How fast the pointer has moved over a node in the last 80 ms, in the node's own pixels a second.</summary>
    Point VelocityOver(DragContest c, in DrawnPlace node)
    {
        if (c.SampleCount < 2)
        {
            return default;
        }

        long since = Now - Ticks(0.08);
        int first = c.SampleCount - 1;
        while (first > 0 && c.Samples[first - 1].T >= since)
        {
            first--;
        }

        var (t0, p0) = c.Samples[first];
        var (t1, p1) = c.Samples[c.SampleCount - 1];
        double seconds = (t1 - t0) / (double)Stopwatch.Frequency;
        if (seconds <= 0.004)
        {
            return default;
        }

        var moved = Moved(node, p0, p1);
        return new Point((float)(moved.X / seconds), (float)(moved.Y / seconds));
    }

    /// <summary>How far the pointer moved over a node, before the transforms around it: a view at half size scrolls twice as far to keep up.</summary>
    Point Moved(int id, Point from, Point to) => _store.HasTransforms ? Moved(_store.PlaceOf(id), from, to) : to - from;

    static Point Moved(in DrawnPlace node, Point from, Point to) =>
        node.Transformed ? node.Untransformed(to) - node.Untransformed(from) : to - from;

    /// <summary>A view that a drag scrolls counts its offsets from a place <paramref name="by"/> further down.</summary>
    void ShiftDrags(int id, float by)
    {
        if (_contest is { Owner.Kind: DragKind.Scroll } c && c.Owner.Node.IsAlive && c.Owner.Node.Id == id)
        {
            c.ScrollStart = new Point(c.ScrollStart.X, c.ScrollStart.Y - by);
        }
    }

    void DragScrollTo(DragContest c, int id, Point at)
    {
        var by = Moved(id, c.Start, at);
        ref readonly var st = ref _store.Tree.StyleOf(id);
        SetScroll(id, Clamp(id, new Point(
            st.OverflowX == Overflow.Scroll ? c.ScrollStart.X - by.X : c.ScrollStart.X,
            st.OverflowY == Overflow.Scroll ? c.ScrollStart.Y - by.Y : c.ScrollStart.Y)));
    }

    void Coast(Node view, Point speed)
    {
        ref readonly var st = ref _store.Tree.StyleOf(view.Id);
        var v = new Point(st.OverflowX == Overflow.Scroll ? -speed.X : 0, st.OverflowY == Overflow.Scroll ? -speed.Y : 0);
        if (MathF.Abs(v.X) + MathF.Abs(v.Y) > 60)
        {
            _motion.Fling(view, v);
        }
    }

    /// <summary>
    /// The button has been down half a second without moving: the innermost node that takes a long press has the press, or
    /// what a finger would pick up is picked up.
    /// </summary>
    void Held()
    {
        if (_disposed || _contest is not { } c || _downButton != MouseButton.Left || c.Owner.Kind != DragKind.None)
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        try { Hold(c); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }
        }
    }

    void Hold(DragContest c)
    {
        int press = c.Press;
        for (int i = _downPath.Count - 1; i >= 0 && c.Press == press; i--)
        {
            var n = At(_downPath, i);
            if (!n.IsAlive || _store.IsDisabled(n.Id))
            {
                continue;
            }

            if (_store.LongPressHandler(n.Id) is { } hold)
            {
                _handlerNode = n;
                bool took = hold(new LongPressEvent(_mouse, c.Pointer) { LocalPosition = LocalAt(n.Id, _mouse) });
                if (c.Press != press)
                {
                    return;
                }

                if (took)
                {
                    Claim(c, new(n, DragKind.Held), _mouse, Modifiers.None);
                    return;
                }
            }

            if (n == c.Waits)
            {
                Claim(c, new(n, DragKind.Source), _mouse, Modifiers.None);
                if (c.Press == press)
                {
                    StartDnd(n, c.Start);
                    DndMoved(_mouse);
                }

                return;
            }
        }
    }
}
