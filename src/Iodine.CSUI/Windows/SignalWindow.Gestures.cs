using System.Diagnostics;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>What pinches and stretched views need, made with the window's first: a window with none keeps only this reference.</summary>
    sealed class GestureState
    {
        /// <summary>The node hearing the pinch under way, or 0.</summary>
        public int PinchId, PinchGen;

        public readonly List<Stretch> Stretches = [];

        public StretchMotion? Motion;

        /// <summary>Whether momentum has bounced a view at its end: the rest of that momentum is spent, as AppKit stops it there.</summary>
        public bool MomentumSpent;

        /// <summary>The fingers on a trackpad that scroll as one on the screen does, kept from their first scroll, or null.</summary>
        public PointerPress? Trackpad;

        /// <summary>The node whose handler took the trackpad's last scroll.</summary>
        public Node WheelTaker;

        /// <summary>The two fingers that pinch, or that may be about to, or null.</summary>
        public PointerPress? One, Other;

        /// <summary>Whether a node has taken the fingers' pinch.</summary>
        public bool Pinching;

        /// <summary>Where each finger was when both were down.</summary>
        public Point OneFrom, OtherFrom;

        /// <summary>How far apart the fingers were as the pinch was last told.</summary>
        public float Spread;

        public void ForgetFingers()
        {
            if (Pinching)
            {
                PinchId = 0;
            }

            (One, Other, Pinching) = (null, null, false);
        }
    }

    GestureState? _gestures;

    GestureState Gestures => _gestures ??= new();

    /// <summary>
    /// A pinch: as it begins, the innermost node under the pointer whose pinch handler takes it, then the nodes around
    /// it; that node hears the rest of it, wherever the pointer goes, unless it is gone or disabled. A window has one pinch
    /// at a time: while two fingers on the screen pinch, a trackpad's is not heard.
    /// </summary>
    bool OnPinch(in PinchEvent e) => _gestures is not { Pinching: true } && TellPinch(e);

    bool TellPinch(in PinchEvent e)
    {
        if (e.Phase == PinchPhase.Began)
        {
            if (_gestures != null)
            {
                _gestures.PinchId = 0;
            }

            HitTest(e.Position, _path);
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive || _store.PinchHandler(n.Id) is not { } pinch || _store.IsDisabled(n.Id))
                {
                    continue;
                }

                _handlerNode = n;
                if (pinch(e with { LocalPosition = LocalAt(n.Id, e.Position) }))
                {
                    (Gestures.PinchId, Gestures.PinchGen) = (n.Id, n.Gen);
                    return true;
                }
            }

            return false;
        }

        if (_gestures is not { PinchId: not 0 } g)
        {
            return false;
        }

        var held = new Node(_store, g.PinchId, g.PinchGen);
        if (e.Phase == PinchPhase.Ended)
        {
            g.PinchId = 0;
        }

        if (!held.IsAlive || _store.IsDisabled(held.Id) || _store.PinchHandler(held.Id) is not { } handler)
        {
            return false;
        }

        _handlerNode = held;
        return handler(e with { LocalPosition = LocalAt(held.Id, e.Position) });
    }

    /// <summary>
    /// How much further apart or closer two fingers go before they pinch. One moving alone has to go twice as far: the
    /// fingers' moves come one after the other, so two that drag together look like one leaving the other behind at first.
    /// </summary>
    const float PinchSlop = 8;

    /// <summary>
    /// A finger landed. With another down on the same node that hears pinches, the two may be about to pinch: until it
    /// is known, neither begins a drag or holds. A pen beside a finger draws, and doesn't pinch.
    /// </summary>
    void PinchLanded(PointerPress p)
    {
        if (!p.IsDown || p.Pointer != PointerKind.Touch || _gestures is { } busy && (busy.One != null || busy.PinchId != 0))
        {
            return;
        }

        foreach (var q in Presses)
        {
            if (q is { IsDown: true, Pointer: PointerKind.Touch, Contest.Owner.Kind: not (DragKind.Source or DragKind.Held) } && q != p && PinchedBy(p, q, 0) != 0)
            {
                var g = Gestures;
                (g.One, g.Other, g.OneFrom, g.OtherFrom, g.Pinching) = (q, p, q.At, p.At, false);
                q.Contest.Hold.Cancel();
                p.Contest.Hold.Cancel();
                return;
            }
        }
    }

    /// <summary>The innermost node both fingers are on that hears pinches, beyond <paramref name="after"/> if that isn't 0; or 0.</summary>
    int PinchedBy(PointerPress a, PointerPress b, int after)
    {
        if (!a.Target.IsAlive)
        {
            return 0;
        }

        bool passed = after == 0;
        for (int id = a.Target.Id; id != 0; id = id == _root.Id ? 0 : _store.Tree.Parent(id))
        {
            if (passed && _store.PinchHandler(id) != null && !_store.IsDisabled(id) && IsOn(b, id))
            {
                return id;
            }

            passed |= id == after;
        }

        return 0;
    }

    /// <summary>Whether a finger came down inside a node. The row it landed on may be gone since, scrolled away: then what it scrolls says.</summary>
    bool IsOn(PointerPress p, int id)
    {
        var on = p.Target.IsAlive ? p.Target : (p.Joined ?? p).Contest.Owner.Node;
        return on.IsAlive && _store.Within(on.Id, id);
    }

    static float Apart(Point a, Point b) => MathF.Max(1, MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)));

    static Point Between(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    /// <summary>
    /// One of two fingers that may pinch, or do, moved. Whichever comes first decides: the distance between them changing
    /// is a pinch, their middle moving leaves them to drag. <paramref name="waits"/> while neither has. Returns whether
    /// the move was the pinch's.
    /// </summary>
    bool PinchMoved(PointerPress p, in MouseMoveEvent m, out bool waits)
    {
        waits = false;
        if (_gestures is not { One: { } one, Other: { } other } g || p != one && p != other)
        {
            return false;
        }

        Point middle = Between(one.At, other.At), from = Between(g.OneFrom, g.OtherFrom);
        float apart = Apart(one.At, other.At);
        if (g.Pinching)
        {
            float scale = apart / g.Spread;
            g.Spread = apart;
            TellPinch(new PinchEvent(middle, scale, PinchPhase.Changed, m.Modifiers));
            return true;
        }

        float spread = MathF.Abs(apart - Apart(g.OneFrom, g.OtherFrom)), travel = MathF.Sqrt(Squared(middle - from));
        bool both = Squared(one.At - g.OneFrom) > 1 && Squared(other.At - g.OtherFrom) > 1;
        if (spread > travel && spread > (both ? PinchSlop : 2 * PinchSlop))
        {
            if (BeginPinch(g, one, other, middle, m.Modifiers))
            {
                return true;
            }

            g.ForgetFingers();
        }
        else if (travel >= spread && travel > DragSlop)
        {
            g.ForgetFingers();
        }
        else
        {
            waits = p.Joined == null && p.Contest.Owner.Kind == DragKind.None;
        }

        return false;
    }

    static float Squared(Point p) => p.X * p.X + p.Y * p.Y;

    /// <summary>Offer the pinch to the nodes both fingers are on, innermost first. The one that takes it has the fingers: whatever they were doing ends.</summary>
    bool BeginPinch(GestureState g, PointerPress one, PointerPress other, Point middle, Modifiers modifiers)
    {
        for (int id = PinchedBy(other, one, 0); id != 0;)
        {
            var n = _store.NodeOf(id);
            _handlerNode = n;
            bool took = _store.PinchHandler(id)!(new PinchEvent(middle, 1, PinchPhase.Began, modifiers) { LocalPosition = LocalAt(id, middle) });
            if (took)
            {
                (g.PinchId, g.PinchGen, g.Pinching, g.Spread) = (n.Id, n.Gen, true, Apart(one.At, other.At));
                if (g.One != one)
                {
                    EndPinch(g, middle, modifiers);
                    return true;
                }

                List<Exception>? errors = null;
                try { EndPress(one, one.At, modifiers); }
                catch (Exception error) { Keep(error, ref errors); }

                EndPress(other, other.At, modifiers, errors);
                return true;
            }

            if (!n.IsAlive || g.One != one)
            {
                return false;
            }

            id = PinchedBy(other, one, id);
        }

        return false;
    }

    void EndPinch(GestureState g, Point at, Modifiers modifiers)
    {
        (g.One, g.Other, g.Pinching) = (null, null, false);
        TellPinch(new PinchEvent(at, 1, PinchPhase.Ended, modifiers));
    }

    /// <summary>
    /// A finger lifted, or its press ended. If it was pinching the pinch is over, and with <paramref name="resumes"/> the
    /// finger left can pan and scroll from where it is.
    /// </summary>
    void LeavePinch(PointerPress p, Point at, Modifiers modifiers, bool resumes)
    {
        if (_gestures is not { One: { } one, Other: { } other } g || p != one && p != other)
        {
            return;
        }

        if (!g.Pinching)
        {
            g.ForgetFingers();
            return;
        }

        var left = p == one ? other : one;
        EndPinch(g, Between(at, left.At), modifiers);
        if (!resumes || !left.IsDown)
        {
            return;
        }

        HitTest(left.At, _path);
        left.Target = PathTarget();
        if (!JoinDrag(left))
        {
            Contend(left, presses: false);
        }
    }

    /// <summary>
    /// A view a trackpad or a finger scrolled past its end, stretched: how far past it the fingers went
    /// (<see cref="Excess"/>) and how far it shows, less each pixel the further it goes. Once nothing pulls it, it springs
    /// back.
    /// </summary>
    struct Stretch
    {
        /// <summary>The finger on the screen that holds it, or null: a trackpad says only when it scrolls.</summary>
        public PointerPress? Holder;
        public int Id, Gen;
        public Point Excess, Shown, From, Velocity;
        public long Last, Start;
        public bool Springing;
    }

    /// <summary>The fraction of the view's size that resists the pull, as AppKit's rubber band has it.</summary>
    const float Rubber = 0.55f;

    /// <summary>How long with no scroll before a stretched view springs back: a finger lifted with no momentum sends nothing.</summary>
    const double StretchQuietSeconds = 0.08;

    /// <summary>How fast a stretched view springs back: a critically damped spring of this angular frequency, per second.</summary>
    const float SpringBack = 20;

    static float Rubbered(float excess, float size) =>
        size <= 0 ? 0 : MathF.CopySign((1 - 1 / (MathF.Abs(excess) * Rubber / size + 1)) * size, excess);

    /// <summary>How fast a stretched view shows moving as the pull on it goes on at a speed.</summary>
    static float RubberedSpeed(float speed, float excess, float size)
    {
        float give = size <= 0 ? 0 : MathF.Abs(excess) * Rubber / size + 1;
        return give == 0 ? 0 : speed * Rubber / (give * give);
    }

    static float Unrubbered(float shown, float size) =>
        size <= 0 || MathF.Abs(shown) >= size ? 0 : MathF.CopySign(size * (1 / (1 - MathF.Abs(shown) / size) - 1) / Rubber, shown);

    /// <summary>Whether a finger holds a view stretched, for checks: none does once all have lifted.</summary>
    internal bool HoldsStretched => _gestures is { } g && g.Stretches.Exists(static s => s.Holder != null);

    int StretchIndex(int id)
    {
        var stretches = Gestures.Stretches;
        for (int i = 0; i < stretches.Count; i++)
        {
            if (stretches[i].Id == id && _store.Tree.IsLive(id, stretches[i].Gen))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary><see cref="StretchOf"/>, for a binding that reads it.</summary>
    internal Point StretchShown(int id) => _gestures is { Stretches.Count: > 0 } ? StretchOf(id) : default;

    /// <summary>What pulls a view past its end now: a finger, or a trackpad, which holds nothing. Null while it springs back.</summary>
    internal PointerKind? StretchPulledBy(int id) =>
        _gestures is { Stretches.Count: > 0 } g && StretchIndex(id) is var i and >= 0 && g.Stretches[i] is { Springing: false } s ? s.Holder?.Pointer ?? PointerKind.Mouse : null;

    /// <summary>A view shows further past its end than before, or less far: draw it so, and tell who reads it.</summary>
    void Restretched(int id)
    {
        _repaint = true;
        _store.ScrollStretched(id);
    }

    /// <summary>What a view holds is about to begin <paramref name="by"/> further down. See <see cref="Node.KeepShown"/>.</summary>
    internal void KeepShown(Node view, float by)
    {
        int id = view.Id;
        int i = _gestures is null ? -1 : StretchIndex(id);
        var s = i < 0 ? default : Gestures.Stretches[i];
        float height = _store.Tree.Box(id).Height, offset = view.ScrollOffset.Y, shown = offset + s.Shown.Y + by;
        float end = s.Shown.Y > 0 ? MathF.Max(0, view.ContentSize.Height + by - height) : float.MaxValue;
        float to = Math.Clamp(shown, 0, end), left = PlatformConventions.Current.ElasticScroll ? shown - to : 0, pull = Unrubbered(left, height);
        view.ScrollOffset = new Point(view.ScrollOffset.X, to);
        _motionField?.Shift(id, offset - to);
        ShiftDrags(id, offset + s.Excess.Y - to - pull);
        if (left == 0 && i < 0)
        {
            return;
        }

        bool pulled = i >= 0 && !s.Springing;
        i = StretchFor(view);
        s = Gestures.Stretches[i];
        s.Shown = new Point(s.Shown.X, left);
        s.Excess = new Point(s.Excess.X, pull);
        Gestures.Stretches[i] = s;
        if (!pulled)
        {
            SpringStretch(i, s.Springing ? s.Velocity : default);
        }

        Restretched(id);
    }

    /// <summary>How far a view shows stretched past its end, to move what it holds by as it paints.</summary>
    Point StretchOf(int id)
    {
        int i = StretchIndex(id);
        return i < 0 ? default : Gestures.Stretches[i].Shown;
    }

    /// <summary>
    /// A trackpad's scroll over a stretched view: the fingers pull it further or let it back, and once they have let it
    /// back past its end the rest scrolls it; momentum, which AppKit stops at an end, springs it back.
    /// </summary>
    bool ScrollStretched(in ScrollWheelEvent e)
    {
        var stretches = Gestures.Stretches;
        for (int i = 0; i < stretches.Count; i++)
        {
            var s = stretches[i];
            if (s.Holder != null || !_store.Tree.IsLive(s.Id, s.Gen))
            {
                continue;
            }

            if (e.Phase == ScrollPhase.Momentum)
            {
                if (!s.Springing)
                {
                    SpringStretch(i, default);
                }

                Gestures.MomentumSpent = true;
                return true;
            }

            ref readonly var box = ref _store.Tree.Box(s.Id);
            if (s.Springing)
            {
                s.Excess = new Point(Unrubbered(s.Shown.X, box.Width), Unrubbered(s.Shown.Y, box.Height));
                s.Springing = false;
            }

            var pulled = new Point(s.Excess.X - e.Delta.X, s.Excess.Y - e.Delta.Y);
            var left = new Point(
                s.Excess.X != 0 && MathF.Sign(pulled.X) != MathF.Sign(s.Excess.X) ? pulled.X : 0,
                s.Excess.Y != 0 && MathF.Sign(pulled.Y) != MathF.Sign(s.Excess.Y) ? pulled.Y : 0);
            s.Excess = new Point(s.Excess.X == 0 || left.X != 0 ? 0 : pulled.X, s.Excess.Y == 0 || left.Y != 0 ? 0 : pulled.Y);
            s.Shown = new Point(Rubbered(s.Excess.X, box.Width), Rubbered(s.Excess.Y, box.Height));
            s.Last = Now;
            if (s.Excess == default)
            {
                stretches.RemoveAt(i);
                Restretched(s.Id);
                if (left != default)
                {
                    SetScroll(s.Id, Clamp(s.Id, _store.ScrollOf(s.Id) + left));
                }

                return true;
            }

            stretches[i] = s;
            Restretched(s.Id);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Stretch a view by how far past its end a trackpad's fingers would have taken it. Momentum reaching the end
    /// bounces it instead: out at the momentum's speed and back, its peak at most an eighth of the view.
    /// </summary>
    void StretchBy(Node n, Point excess, bool momentum)
    {
        if (momentum)
        {
            Gestures.MomentumSpent = true;
            Bounce(n, excess * 60);
            return;
        }

        int i = StretchFor(n);
        ref readonly var box = ref _store.Tree.Box(n.Id);
        var stretches = Gestures.Stretches;
        var s = stretches[i];
        s.Excess += excess;
        s.Shown = new Point(Rubbered(s.Excess.X, box.Width), Rubbered(s.Excess.Y, box.Height));
        s.Last = Now;
        stretches[i] = s;
        Restretched(n.Id);
        (Gestures.Motion ??= new StretchMotion(this)).Run();
    }

    /// <summary>The index of a view's stretch, made at rest if it has none.</summary>
    int StretchFor(Node n)
    {
        _store.ScrollRef(n.Id);
        _repaint = true;
        int i = StretchIndex(n.Id);
        if (i < 0)
        {
            Gestures.Stretches.Add(new Stretch { Id = n.Id, Gen = n.Gen });
            i = Gestures.Stretches.Count - 1;
        }

        return i;
    }

    /// <summary>
    /// A view reached its end at a speed, in px a second: it goes on past it and comes back, its peak at most an eighth of
    /// the view.
    /// </summary>
    void Bounce(Node n, Point velocity) => SpringStretch(StretchFor(n), AtMostAnEighth(n.Id, velocity));

    Point AtMostAnEighth(int id, Point velocity)
    {
        ref readonly var box = ref _store.Tree.Box(id);
        float most = SpringBack * MathF.E / 8;
        return new Point(
            Math.Clamp(velocity.X, -box.Width * most, box.Width * most),
            Math.Clamp(velocity.Y, -box.Height * most, box.Height * most));
    }

    /// <summary>A finger has a view this far past its end: stretch it as much, or not at all.</summary>
    void PullStretch(Node view, PointerPress p, Point excess)
    {
        if (!PlatformConventions.Current.ElasticScroll)
        {
            return;
        }

        if (excess == default)
        {
            if (_gestures is { Stretches.Count: > 0 } g && StretchIndex(view.Id) is var held and >= 0)
            {
                g.Stretches.RemoveAt(held);
                Restretched(view.Id);
            }

            return;
        }

        int i = StretchFor(view);
        ref readonly var box = ref _store.Tree.Box(view.Id);
        var s = Gestures.Stretches[i];
        (s.Holder, s.Springing, s.Excess) = (p, false, excess);
        s.Shown = new Point(Rubbered(excess.X, box.Width), Rubbered(excess.Y, box.Height));
        Gestures.Stretches[i] = s;
        Restretched(view.Id);
    }

    /// <summary>A finger came down on a view that is springing back: it holds it as it is. Returns whether it was.</summary>
    bool HoldStretch(int id, PointerPress p)
    {
        if (_gestures is not { Stretches.Count: > 0 } g || StretchIndex(id) is not (var i and >= 0) || g.Stretches[i].Holder != null)
        {
            return false;
        }

        ref readonly var box = ref _store.Tree.Box(id);
        var s = g.Stretches[i];
        (s.Holder, s.Springing) = (p, false);
        s.Excess = new Point(Unrubbered(s.Shown.X, box.Width), Unrubbered(s.Shown.Y, box.Height));
        g.Stretches[i] = s;
        Restretched(id);
        return true;
    }

    /// <summary>
    /// A finger begins to scroll a view: it has hold of its stretch now, whichever finger caught it. Returns how far past its
    /// end the view is, to drag it on from there.
    /// </summary>
    Point TakeStretch(int id, PointerPress p)
    {
        if (!p.Touches || _gestures is not { Stretches.Count: > 0 } g || StretchIndex(id) is not (var i and >= 0))
        {
            return default;
        }

        if (!HoldStretch(id, p))
        {
            var s = g.Stretches[i];
            s.Holder = p;
            g.Stretches[i] = s;
        }

        return g.Stretches[i].Excess;
    }

    void HandOverStretches(PointerPress from, PointerPress to)
    {
        if (_gestures is not { } g)
        {
            return;
        }

        for (int i = 0; i < g.Stretches.Count; i++)
        {
            if (g.Stretches[i] is var s && s.Holder == from)
            {
                s.Holder = to;
                g.Stretches[i] = s;
            }
        }
    }

    /// <summary>
    /// A finger lets go of the views it holds stretched, which spring back, going on outward first if that is how it was
    /// moving. Returns the speed that is left to coast at: none along the way a view was stretched.
    /// </summary>
    Point LetStretchesGo(PointerPress p, Point speed)
    {
        if (_gestures is not { } g)
        {
            return speed;
        }

        var left = speed;
        for (int i = g.Stretches.Count - 1; i >= 0; i--)
        {
            var s = g.Stretches[i];
            if (s.Holder != p)
            {
                continue;
            }

            if (!_store.Tree.IsLive(s.Id, s.Gen))
            {
                g.Stretches.RemoveAt(i);
                continue;
            }

            s.Holder = null;
            g.Stretches[i] = s;
            ref readonly var box = ref _store.Tree.Box(s.Id);
            SpringStretch(i, AtMostAnEighth(s.Id, new Point(
                s.Excess.X * speed.X > 0 ? RubberedSpeed(speed.X, s.Excess.X, box.Width) : 0,
                s.Excess.Y * speed.Y > 0 ? RubberedSpeed(speed.Y, s.Excess.Y, box.Height) : 0)));
            left = new Point(s.Excess.X != 0 ? 0 : left.X, s.Excess.Y != 0 ? 0 : left.Y);
        }

        return left;
    }

    /// <summary>Let a stretched view spring back from where it shows, moving at <paramref name="velocity"/> px a second.</summary>
    void SpringStretch(int i, Point velocity)
    {
        var stretches = Gestures.Stretches;
        var s = stretches[i];
        s.Springing = true;
        s.From = s.Shown;
        s.Velocity = velocity;
        s.Start = Now;
        stretches[i] = s;
        (Gestures.Motion ??= new StretchMotion(this)).Run();
    }

    /// <summary>Springs stretched views back once nothing pulls them. Ticked by the animator at the start of each frame.</summary>
    sealed class StretchMotion(SignalWindow window) : IAnimation
    {
        public int Slot { get; set; } = -1;

        public void Run()
        {
            if (Slot < 0)
            {
                Animator.Current.Start(this);
            }
        }

        public bool Tick(long now)
        {
            var list = window.Gestures.Stretches;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var s = list[i];
                if (!window._store.Tree.IsLive(s.Id, s.Gen))
                {
                    list.RemoveAt(i);
                    continue;
                }

                if (s.Holder != null)
                {
                    continue;
                }

                if (!s.Springing)
                {
                    if (now - s.Last >= Ticks(StretchQuietSeconds))
                    {
                        window.SpringStretch(i, default);
                    }

                    continue;
                }

                float t = (now - s.Start) / (float)Stopwatch.Frequency;
                float decay = MathF.Exp(-SpringBack * t);
                s.Shown = new Point(
                    (s.From.X * (1 + SpringBack * t) + s.Velocity.X * t) * decay,
                    (s.From.Y * (1 + SpringBack * t) + s.Velocity.Y * t) * decay);
                if (t * SpringBack > 1 && MathF.Abs(s.Shown.X) < 0.25f && MathF.Abs(s.Shown.Y) < 0.25f)
                {
                    list.RemoveAt(i);
                }
                else
                {
                    list[i] = s;
                }

                window.Restretched(s.Id);
            }

            return list.Count > 0;
        }
    }
}
