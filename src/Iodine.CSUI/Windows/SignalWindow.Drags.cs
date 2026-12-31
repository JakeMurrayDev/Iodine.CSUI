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

        /// <summary>A text area scrolled by a finger, which it holds the text of itself.</summary>
        Text,
        Held,
    }

    readonly record struct Contender(Node Node, DragKind Kind, Orientation? Along = null, Func<PanEvent, bool>? Pan = null)
    {
        /// <summary>The stack whose swipe back it is, which waits until a finger has gone plainly sideways; null for any other drag.</summary>
        public ScreenStack? Stack { get; init; }

        /// <summary>Whether the finger landed at the stack's edge, where the swipe goes before anything else.</summary>
        public bool AtEdge { get; init; }
    }

    /// <summary>
    /// Who a drag belongs to. A press notes every node it went through that could take a drag: one that pans, one that can be
    /// picked up, a view that scrolls by dragging, as every one does for a finger. Once the pointer has gone far enough to say which way it is going, the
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

        /// <summary>Where the pointer last put the view it scrolls, and whether the app has put that somewhere else since.</summary>
        public Point PutAt;
        public bool Taken;

        /// <summary>Where the pointer was before its last move, while the drag is nobody's: a swipe back counts from there, so the screen doesn't jump.</summary>
        public Point Last;

        /// <summary>Whether one node alone wants the drag and nothing wants the press itself, so the first move begins it.</summary>
        public bool Alone;

        /// <summary>Whether it set out another way than back, so it can't become a swipe back any more, however it goes on.</summary>
        public bool Astray;
        public TimerHandle Hold;

        /// <summary>Which press this is. A handler can end the press it hears about, by opening a dialog that takes the window's focus.</summary>
        public int Press;

        public void Clear()
        {
            Press++;
            Contenders.Clear();
            Owner = default;
            Waits = default;
            Alone = Astray = Taken = false;
            Hold.Cancel();
            Hold = default;
        }

        /// <summary>Whether the drag scrolls something, which follows every finger on it.</summary>
        public bool Scrolls => Owner.Kind is DragKind.Scroll or DragKind.Text;

        /// <summary>Count the drag from a place <paramref name="by"/> further on, as if it had been there all along.</summary>
        public void Shift(Point by)
        {
            Start += by;
            for (int i = 0; i < SampleCount; i++)
            {
                Samples[i].P += by;
            }
        }

        public void Sample(long now, Point p)
        {
            if (SampleCount > 0)
            {
                now = Math.Max(now, Samples[SampleCount - 1].T);
            }

            if (SampleCount == Samples.Length)
            {
                Array.Copy(Samples, 1, Samples, 0, Samples.Length - 1);
                SampleCount--;
            }

            Samples[SampleCount++] = (now, p);
        }
    }

    /// <summary>When the event being handled happened: what the platform says, or else now.</summary>
    long EventTime => InputTime.Now is var t and not 0 ? t : Now;

    /// <summary>
    /// Note what could take the drag a press may become, innermost first, and start counting a long press. A finger that
    /// only stopped a view, or is left from a pinch, presses nothing (<paramref name="presses"/>): it can pan and scroll,
    /// but not hold or pick up. A trackpad's fingers scroll and no more (<paramref name="pans"/>).
    /// </summary>
    void Contend(PointerPress p, bool presses = true, bool pans = true)
    {
        var c = p.Contest;
        c.Clear();
        (c.Start, c.Last, c.SampleCount) = (p.At, p.At, 0);
        if (p.Button != MouseButton.Left)
        {
            return;
        }

        c.Sample(EventTime, p.At);
        bool touch = p.Touches, drags = true, clicks = false, holds = false, atEdge = false;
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
                holds |= _store.LongPressHandler(n.Id) != null || touch && HoldsText(n.Id);
            }

            if (!drags)
            {
                continue;
            }

            if (enabled)
            {
                for (var pan = _store.PanHandlerOf(n.Id); pan != null; pan = pan.Earlier)
                {
                    if (pan.Stack != null)
                    {
                        atEdge |= ContendBack(p, n, pan, onScreen: pans);
                    }
                    else if (pans)
                    {
                        c.Contenders.Add(new(n, DragKind.Pan, pan.Along, pan.Handler));
                    }
                }

                if ((flags & UiFlags.Draggable) != 0 && presses && !SystemDrags(n.Id))
                {
                    c.Contenders.Add(new(n, DragKind.Source));
                }

                if (touch && (flags & UiFlags.Editor) != 0 && _store.EditorScrollRoom(n.Id) > 0.5f)
                {
                    c.Contenders.Add(new(n, DragKind.Text, Orientation.Vertical));
                }

                drags = touch || (flags & (UiFlags.Editor | UiFlags.Selectable)) == 0;
            }

            if ((touch || (flags & UiFlags.Effects) != 0 && _store.EffectsOf(n.Id).DragScroll) && LayoutTree.IsScrollContainer(_store.Tree.StyleOf(n.Id)))
            {
                _motion.Stop(n.Id);
                if (Room(n.Id, touch, out var along))
                {
                    c.Contenders.Add(new(n, DragKind.Scroll, along));
                }
            }
        }

        if (touch && c.Contenders.FindIndex(static x => x.Kind == DragKind.Source) is var source and >= 0
            && c.Contenders.FindIndex(static x => x.Kind == DragKind.Scroll) >= 0)
        {
            c.Waits = c.Contenders[source].Node;
            c.Contenders.RemoveAll(static x => x.Kind == DragKind.Source);
            holds = true;
        }

        holds &= presses;
        c.Alone = !atEdge && Only(c) is { } only && (!pans || !clicks && !holds && only.Kind == DragKind.Pan);
        if (holds)
        {
            c.Hold = _dispatcher.After(s_holdTime, p.Held);
            Haptics.Expect(p.Pointer, Haptic.MediumImpact);
        }
    }

    /// <summary>Whether a scroll view's content is larger than it, or a finger may pull it all the same, and which way if only one.</summary>
    bool Room(int id, bool touch, out Orientation? along)
    {
        ref readonly var st = ref _store.Tree.StyleOf(id);
        Point least = Clamp(id, new Point(-1e9f, -1e9f)), most = Clamp(id, new Point(1e9f, 1e9f));
        bool pulls = touch && (_store.Ui[id].Flags & UiFlags.Effects) != 0 && _store.EffectsOf(id).Stretches && PlatformConventions.Current.ElasticScroll;
        bool x = st.OverflowX == Overflow.Scroll && (pulls || most.X - least.X > 0.5f), y = st.OverflowY == Overflow.Scroll && (pulls || most.Y - least.Y > 0.5f);
        along = x == y ? null : x ? Orientation.Horizontal : Orientation.Vertical;
        return x || y;
    }

    /// <summary>The pointer moved with the button down: give the drag to whoever wants it, or on to whoever has it.</summary>
    bool DragMoved(PointerPress p, in MouseMoveEvent m)
    {
        if (p.Button != MouseButton.Left)
        {
            return false;
        }

        if (p.Joined is { } lead)
        {
            if (lead.Contest.Scrolls)
            {
                lead.Contest.Sample(EventTime, Middle(lead));
                Follow(lead, m);
            }

            return true;
        }

        var c = p.Contest;
        if (c.Owner.Kind == DragKind.None)
        {
            var by = m.Position - c.Start;
            if (c.Hold.IsActive && MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y)) > HoldSlop)
            {
                c.Hold.Cancel();
            }

            int press = c.Press;
            bool decided = c.Contenders.Count > 0 && Decide(p, m, by);
            if (!decided && c.Press == press)
            {
                Undecided(c, m.Position);
            }

            return decided;
        }

        c.Sample(EventTime, Middle(p));
        return Follow(p, m);
    }

    bool Follow(PointerPress p, in MouseMoveEvent m)
    {
        var (node, kind, _, pan) = p.Contest.Owner;
        switch (kind)
        {
            case DragKind.Pan:
                if (node.IsAlive && !_store.IsDisabled(node.Id))
                {
                    _handlerNode = node;
                    pan!(PanOf(p, node.Id, m.Position, m.Modifiers, PanPhase.Changed));
                }

                return true;
            case DragKind.Scroll:
                if (node.IsAlive)
                {
                    DragScrollTo(p, node, Middle(p));
                }

                return true;
            case DragKind.Text:
                if (node.IsAlive)
                {
                    _store.EditorScrollTo(node.Id, p.Contest.ScrollStart.Y - Moved(node.Id, p.Contest.Start, Middle(p)).Y);
                }

                return true;
            case DragKind.Source:
                return Carries(node) && DndMoved(p, m.Position);
            default:
                return false;
        }
    }

    /// <summary>
    /// Offer the drag to whoever wants one going this way, until one takes it. With each move while none does, all are
    /// asked again: the pointer may have turned. What another pointer drags already isn't offered: a finger joins the drag
    /// of another on the same node or one around it.
    /// </summary>
    bool Decide(PointerPress p, in MouseMoveEvent m, Point by)
    {
        var c = p.Contest;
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

            if (Taken(p, w, out var lead))
            {
                if (lead == null)
                {
                    continue;
                }

                LosePress(p, default, m.Position, m.Modifiers);
                if (c.Press == press && p.IsDown && lead.Contest.Owner.Kind != DragKind.None)
                {
                    Join(p, lead);
                }

                return true;
            }

            if (BitOperations.IsPow2(asked))
            {
                c.Sample(EventTime, m.Position);
            }

            if (w.Kind == DragKind.Pan)
            {
                _handlerNode = w.Node;
                var start = c.Start;
                if (w.Stack != null)
                {
                    c.Start = c.Last;
                }

                bool took = w.Pan!(PanOf(p, w.Node.Id, m.Position, m.Modifiers, PanPhase.Began));
                if (c.Press != press)
                {
                    if (took && w.Node.IsAlive)
                    {
                        w.Pan(PanOf(p, w.Node.Id, m.Position, m.Modifiers, PanPhase.Canceled));
                    }

                    return true;
                }

                if (!took)
                {
                    c.Start = start;
                    continue;
                }

                Claim(p, w, m.Position, m.Modifiers);
                return true;
            }

            c.PutAt = c.Start;
            c.ScrollStart = w.Kind switch
            {
                DragKind.Scroll => _store.ScrollOf(w.Node.Id) + TakeStretch(w.Node.Id, p),
                DragKind.Text => new Point(0, _store.EditorRef(w.Node.Id).ScrollY),
                _ => default,
            };
            Claim(p, w, m.Position, m.Modifiers);
            if (c.Press != press)
            {
                return true;
            }

            if (w.Kind == DragKind.Source)
            {
                StartDnd(w.Node, c.Start);
            }

            Follow(p, m);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether another pointer has the drag <paramref name="w"/> stands for: one thing is carried at a time, and a node
    /// follows one drag. Where both are fingers, <paramref name="lead"/> is the one whose drag this joins.
    /// </summary>
    bool Taken(PointerPress p, in Contender w, out PointerPress? lead)
    {
        lead = null;
        if (w.Kind == DragKind.Source && _dndActive)
        {
            return true;
        }

        foreach (var q in Presses)
        {
            if (q == null || q == p || q.Contest.Owner is not { Kind: DragKind.Pan or DragKind.Source or DragKind.Scroll or DragKind.Text, Node.IsAlive: true } owner)
            {
                continue;
            }

            bool fingers = p.Joins(q);
            if (owner.Node == w.Node || fingers && _store.Within(w.Node.Id, owner.Node.Id))
            {
                lead = fingers ? q : null;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The contender the drag should go to, or -1 while that can't be said: the innermost that goes the way the pointer
    /// mostly does, as the node itself is turned, passing over a view already scrolled to its end that way unless no other
    /// goes it. One that goes only the other way has it once the pointer has gone far enough that way. A stack's swipe back
    /// needs a longer way than any of them (<see cref="WantsBack"/>), and until it is decided those around the stack, and those
    /// that go the other way or have nowhere to scroll, wait for it.
    /// </summary>
    int Winner(DragContest c, Point by, ulong asked)
    {
        if (MathF.Abs(by.X) + MathF.Abs(by.Y) < (c.Alone ? float.Epsilon : DragSlop))
        {
            return -1;
        }

        int still = -1, other = -1;
        bool waits = false;
        float turn = DragSlop;
        int count = Math.Min(c.Contenders.Count, 64);
        if (_store.HasStacks)
        {
            for (int i = 0; i < count; i++)
            {
                if ((asked >> i & 1) == 0 && c.Contenders[i] is { Stack: not null, Node.IsAlive: true } back && WantsBack(c, back, by) == BackWish.Perhaps)
                {
                    turn = ListTurn;
                }
            }
        }

        for (int i = 0; i < count; i++)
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

            if (w.Stack != null)
            {
                var wish = WantsBack(c, w, by);
                if (wish == BackWish.Yes && !waits)
                {
                    return i;
                }

                waits |= wish == BackWish.Perhaps;
                continue;
            }

            var own = Moved(w.Node.Id, c.Start, c.Start + by);
            float x = MathF.Abs(own.X), y = MathF.Abs(own.Y);
            var mostly = x >= y ? Orientation.Horizontal : Orientation.Vertical;
            if (w.Along is { } along && along != mostly)
            {
                if (other < 0 && MathF.Min(x, y) >= turn)
                {
                    other = i;
                }

                continue;
            }

            if (waits)
            {
                continue;
            }

            if (w.Kind is not (DragKind.Scroll or DragKind.Text) || CanScroll(w, own, mostly))
            {
                return i;
            }

            if (still < 0)
            {
                still = i;
            }
        }

        return waits ? other : still >= 0 ? still : other;
    }

    bool CanScroll(in Contender w, Point by, Orientation along)
    {
        int id = w.Node.Id;
        if (w.Kind == DragKind.Text)
        {
            float y = _store.EditorRef(id).ScrollY;
            return MathF.Abs(Math.Clamp(y - by.Y, 0, _store.EditorScrollRoom(id)) - y) > 0.01f;
        }

        var at = _store.ScrollOf(id);
        var moved = Clamp(id, at - by) - Clamp(id, at);
        return MathF.Abs(along == Orientation.Horizontal ? moved.X : moved.Y) > 0.01f;
    }

    /// <summary>
    /// The drag is one node's now. It keeps its press, unless it scrolls, which a press on it was never for; the other
    /// nodes the press went through are told theirs ended.
    /// </summary>
    void Claim(PointerPress p, Contender owner, Point at, Modifiers modifiers)
    {
        var c = p.Contest;
        c.Contenders.Clear();
        c.Hold.Cancel();
        c.Owner = owner;
        p.Clicks = 0;
        LosePress(p, c.Scrolls ? default : owner.Node, at, modifiers);
    }

    /// <summary>Tell the nodes a press went through, innermost first, that it ended without the button coming up, but for <paramref name="keep"/>.</summary>
    void LosePress(PointerPress p, Node keep, Point at, Modifiers modifiers, List<Exception>? errors = null)
    {
        if (p.Capture.IsAlive && p.Capture != keep && !p.Touches)
        {
            ReleaseTextDrag(p.Capture.Id);
        }

        p.Capture = keep;
        for (int i = p.Active.Count - 1; i >= 0; i--)
        {
            var node = p.Active[i];
            if (At(p.Active, i) != keep)
            {
                p.Active.RemoveAt(i);
                Unpress(node);
            }
        }

        bool kept = false;
        var up = new MouseUpEvent(at, p.Button, modifiers, p.Pointer) { IsCanceled = true, PointerId = p.Id };
        while (p.Path.Count > 0)
        {
            var n = At(p.Path, p.Path.Count - 1);
            p.Path.RemoveAt(p.Path.Count - 1);
            if (n == keep)
            {
                kept = true;
            }
            else
            {
                PressEnded(p, n, up, ref errors);
            }
        }

        if (kept)
        {
            p.Path.Add((keep.Id, keep.Gen));
        }

        UpdateCursor();
        Rethrow(errors);
    }

    /// <summary>
    /// A press can't go on: the window lost focus, another button of its pointer went down, or the platform took the touch
    /// back. What it had become ends, and every node it went through is told.
    /// </summary>
    void AbandonPress(PointerPress p, Point at, Modifiers modifiers)
    {
        if (!p.IsDown)
        {
            return;
        }

        List<Exception>? errors = null;
        try { LeavePinch(p, at, modifiers, resumes: false); }
        catch (Exception error) { Keep(error, ref errors); }

        try { EndPress(p, at, modifiers, errors); }
        finally { p.Button = NoButton; }
    }

    /// <summary>
    /// End what a press had become, telling every node it went through, and leave its pointer pressing nothing. A view it
    /// scrolled with other fingers goes on with them.
    /// </summary>
    void EndPress(PointerPress p, Point at, Modifiers modifiers, List<Exception>? errors = null)
    {
        LeaveDrag(p);
        var (node, kind, _, pan) = p.Contest.Owner;
        p.Contest.Clear();
        if (kind == DragKind.Source && _dndSource == node)
        {
            CancelDrag();
        }

        p.Clicks = 0;
        LetStretchesGo(p, default);
        if (kind == DragKind.Pan && node.IsAlive)
        {
            _handlerNode = node;
            try { pan!(PanOf(p, node.Id, at, modifiers, PanPhase.Canceled)); }
            catch (Exception error) { Keep(error, ref errors); }
        }

        LosePress(p, default, at, modifiers, errors);
    }

    /// <summary>An error thrown as a press ends goes to the boundary around the node, or is kept until everybody has heard.</summary>
    void Keep(Exception error, ref List<Exception>? errors)
    {
        if (!Routed(error))
        {
            (errors ??= new()).Add(error);
        }
    }

    /// <summary>The button came up: end what its press had become. A view let go while moving coasts.</summary>
    bool DragReleased(PointerPress p, in Contender owner, in MouseUpEvent u)
    {
        var node = owner.Node;
        switch (owner.Kind)
        {
            case DragKind.Pan:
                if (node.IsAlive)
                {
                    _handlerNode = node;
                    owner.Pan!(PanOf(p, node.Id, u.Position, u.Modifiers, _store.IsDisabled(node.Id) ? PanPhase.Canceled : PanPhase.Ended));
                }

                _hoverStale = true;
                return true;
            case DragKind.Scroll:
                if (node.IsAlive)
                {
                    Coast(p, node, VelocityOver(p.Contest, _store.PlaceOf(node.Id)));
                }

                _hoverStale = true;
                return true;
            case DragKind.Text:
                return true;
            case DragKind.Source:
                return Carries(node) && DndReleased(u);
            default:
                return false;
        }
    }

    /// <summary>What a pan hears of the pointer. The node's place is a walk to the root, so one answers all three questions.</summary>
    PanEvent PanOf(PointerPress p, int id, Point at, Modifiers modifiers, PanPhase phase)
    {
        var place = _store.PlaceOf(id);
        return new(at, phase, modifiers, p.Pointer)
        {
            LocalPosition = place.ToLocal(at),
            Moved = Moved(place, p.Contest.Start, at),
            Velocity = VelocityOver(p.Contest, place),
            PointerId = p.Id,
            Pen = phase == PanPhase.Canceled ? null : p.Pen,
        };
    }

    /// <summary>How fast the pointer has moved over a node in the last 80 ms, in the node's own pixels a second.</summary>
    Point VelocityOver(DragContest c, in DrawnPlace node)
    {
        if (c.SampleCount < 2)
        {
            return default;
        }

        long since = Math.Max(EventTime, c.Samples[c.SampleCount - 1].T) - Ticks(0.08);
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
        foreach (var p in Presses)
        {
            ShiftDrag(p, id, by);
        }

        ShiftDrag(_gestures?.Trackpad, id, by);
    }

    static void ShiftDrag(PointerPress? p, int id, float by)
    {
        if (p is { Contest: { Owner: { Kind: DragKind.Scroll, Node.IsAlive: true } } c } && c.Owner.Node.Id == id)
        {
            c.ScrollStart = new Point(c.ScrollStart.X, c.ScrollStart.Y - by);
        }
    }

    /// <summary>The app puts a view somewhere. A drag that scrolls it goes on from there, and doesn't throw it back.</summary>
    void TakeFromFinger(int id)
    {
        foreach (var p in Presses)
        {
            Take(p, id);
        }

        Take(_gestures?.Trackpad, id);

        static void Take(PointerPress? p, int id)
        {
            if (p is { Contest: { Owner: { Kind: DragKind.Scroll, Node.IsAlive: true } } c } && c.Owner.Node.Id == id)
            {
                c.Taken = true;
            }
        }
    }

    /// <summary>Scroll a view to where its drag has it. A finger that pulls one past its end stretches it, where the platform's views do.</summary>
    void DragScrollTo(PointerPress p, Node view, Point at)
    {
        var c = p.Contest;
        int id = view.Id;
        if (c.Taken)
        {
            _motion.Stop(id);
            c.ScrollStart = _store.ScrollOf(id) + Moved(id, c.Start, c.PutAt);
            c.Taken = false;
        }

        c.PutAt = at;
        var by = Moved(id, c.Start, at);
        ref readonly var st = ref _store.Tree.StyleOf(id);
        var to = new Point(
            st.OverflowX == Overflow.Scroll ? c.ScrollStart.X - by.X : c.ScrollStart.X,
            st.OverflowY == Overflow.Scroll ? c.ScrollStart.Y - by.Y : c.ScrollStart.Y);
        var within = Clamp(id, to);
        SetScroll(id, within);
        if (p.Touches)
        {
            var along = c.Owner.Along;
            PullStretch(view, p, new Point(
                along == Orientation.Vertical ? 0 : to.X - within.X,
                along == Orientation.Horizontal ? 0 : to.Y - within.Y));
        }
    }

    /// <summary>A view let go goes on at the speed it was dragged at, unless it is stretched, and springs back.</summary>
    void Coast(PointerPress p, Node view, Point speed)
    {
        ref readonly var st = ref _store.Tree.StyleOf(view.Id);
        var v = new Point(st.OverflowX == Overflow.Scroll ? -speed.X : 0, st.OverflowY == Overflow.Scroll ? -speed.Y : 0);
        if (p.Touches)
        {
            v = LetStretchesGo(p, v);
        }

        if (MathF.Abs(v.X) + MathF.Abs(v.Y) > 60)
        {
            _motion.Fling(view, v, p.Pointer);
        }
    }

    /// <summary>
    /// The button has been down half a second without moving: the innermost node that takes a long press has the press, or
    /// what a finger would pick up is picked up.
    /// </summary>
    void Held(PointerPress p)
    {
        if (_disposed || p.Button != MouseButton.Left || p.Contest.Owner.Kind != DragKind.None)
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        try { Hold(p); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }
        }
    }

    void Hold(PointerPress p)
    {
        var c = p.Contest;
        int press = c.Press;
        for (int i = p.Path.Count - 1; i >= 0 && c.Press == press; i--)
        {
            var n = At(p.Path, i);
            if (!n.IsAlive || _store.IsDisabled(n.Id))
            {
                continue;
            }

            if (_store.LongPressHandler(n.Id) is { } hold)
            {
                _handlerNode = n;
                int played = Haptics.t_played;
                bool took = hold(new LongPressEvent(p.At, p.Pointer) { LocalPosition = LocalAt(n.Id, p.At), PointerId = p.Id });
                if (took && played == Haptics.t_played)
                {
                    Haptics.Answer(p.Pointer, Haptic.MediumImpact);
                }

                if (c.Press != press)
                {
                    return;
                }

                if (took)
                {
                    Claim(p, new(n, DragKind.Held), p.At, Modifiers.None);
                    return;
                }
            }

            if (p.Touches && HoldText(p, n) || SystemHolds(n.Id))
            {
                return;
            }

            if (n == c.Waits && !_dndActive)
            {
                Claim(p, new(n, DragKind.Source), p.At, Modifiers.None);
                if (c.Press == press)
                {
                    Haptics.Answer(p.Pointer, Haptic.MediumImpact);
                    StartDnd(n, c.Start);
                    DndMoved(p, p.At);
                }

                return;
            }
        }
    }
}
