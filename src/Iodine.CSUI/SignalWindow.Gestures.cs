using System.Diagnostics;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    int _pinchId, _pinchGen;

    /// <summary>
    /// A pinch: as it begins, the innermost node under the pointer whose pinch handler takes it, then the nodes around
    /// it; that node hears the rest of it, wherever the pointer goes, unless it is gone or disabled.
    /// </summary>
    bool OnPinch(in PinchEvent e)
    {
        if (e.Phase == PinchPhase.Began)
        {
            _pinchId = 0;
            HitTest(e.Position, _path);
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive || _store.PinchHandler(n.Id) is not { } pinch || _store.IsDisabled(n.Id))
                {
                    continue;
                }

                _handlerNode = n;
                if (pinch(e))
                {
                    (_pinchId, _pinchGen) = (n.Id, n.Gen);
                    return true;
                }
            }

            return false;
        }

        if (_pinchId == 0)
        {
            return false;
        }

        var held = new Node(_store, _pinchId, _pinchGen);
        if (e.Phase == PinchPhase.Ended)
        {
            _pinchId = 0;
        }

        if (!held.IsAlive || _store.IsDisabled(held.Id) || _store.PinchHandler(held.Id) is not { } handler)
        {
            return false;
        }

        _handlerNode = held;
        return handler(e);
    }

    /// <summary>
    /// A view a trackpad scrolled past its end, stretched: how far past it the fingers went (<see cref="Excess"/>) and
    /// how far it shows, less each pixel the further it goes. Once nothing pulls it, it springs back.
    /// </summary>
    struct Stretch
    {
        public int Id, Gen;
        public Point Excess, Shown, From, Velocity;
        public long Last, Start;
        public bool Springing;
    }

    readonly List<Stretch> _stretches = new();
    Stretches? _stretchMotion;

    /// <summary>Whether momentum has bounced a view at its end: the rest of that momentum is spent, as AppKit stops it there.</summary>
    bool _momentumSpent;

    /// <summary>The fraction of the view's size that resists the pull, as AppKit's rubber band has it.</summary>
    const float Rubber = 0.55f;

    /// <summary>How long with no scroll before a stretched view springs back: a finger lifted with no momentum sends nothing.</summary>
    const double StretchQuietSeconds = 0.08;

    /// <summary>How fast a stretched view springs back: a critically damped spring of this angular frequency, per second.</summary>
    const float SpringBack = 20;

    static float Rubbered(float excess, float size) =>
        size <= 0 ? 0 : MathF.CopySign((1 - 1 / (MathF.Abs(excess) * Rubber / size + 1)) * size, excess);

    static float Unrubbered(float shown, float size) =>
        size <= 0 || MathF.Abs(shown) >= size ? 0 : MathF.CopySign(size * (1 / (1 - MathF.Abs(shown) / size) - 1) / Rubber, shown);

    int StretchIndex(int id)
    {
        for (int i = 0; i < _stretches.Count; i++)
        {
            if (_stretches[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>How far a view shows stretched past its end, to move what it holds by as it paints.</summary>
    Point StretchOf(int id)
    {
        int i = StretchIndex(id);
        return i < 0 ? default : _stretches[i].Shown;
    }

    /// <summary>
    /// A trackpad's scroll over a stretched view: the fingers pull it further or let it back, and once they have let it
    /// back past its end the rest scrolls it; momentum, which AppKit stops at an end, springs it back.
    /// </summary>
    bool ScrollStretched(in ScrollWheelEvent e)
    {
        for (int i = 0; i < _stretches.Count; i++)
        {
            var s = _stretches[i];
            if (!_store.Tree.IsLive(s.Id, s.Gen))
            {
                continue;
            }

            if (e.Phase == ScrollPhase.Momentum)
            {
                if (!s.Springing)
                {
                    SpringStretch(i, default);
                }

                _momentumSpent = true;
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
            _repaint = true;
            if (s.Excess == default)
            {
                _stretches.RemoveAt(i);
                if (left != default)
                {
                    SetScroll(s.Id, Clamp(s.Id, _store.ScrollOf(s.Id) + left));
                }

                return true;
            }

            _stretches[i] = s;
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
        _store.ScrollRef(n.Id);
        ref readonly var box = ref _store.Tree.Box(n.Id);
        int i = StretchIndex(n.Id);
        if (i < 0)
        {
            _stretches.Add(new Stretch { Id = n.Id, Gen = n.Gen });
            i = _stretches.Count - 1;
        }

        _repaint = true;
        if (momentum)
        {
            _momentumSpent = true;
            float most = SpringBack * MathF.E / 8;
            SpringStretch(i, new Point(
                Math.Clamp(excess.X * 60, -box.Width * most, box.Width * most),
                Math.Clamp(excess.Y * 60, -box.Height * most, box.Height * most)));
            return;
        }

        var s = _stretches[i];
        s.Excess += excess;
        s.Shown = new Point(Rubbered(s.Excess.X, box.Width), Rubbered(s.Excess.Y, box.Height));
        s.Last = Now;
        _stretches[i] = s;
        (_stretchMotion ??= new Stretches(this)).Run();
    }

    /// <summary>Let a stretched view spring back from where it shows, moving at <paramref name="velocity"/> px a second.</summary>
    void SpringStretch(int i, Point velocity)
    {
        var s = _stretches[i];
        s.Springing = true;
        s.From = s.Shown;
        s.Velocity = velocity;
        s.Start = Now;
        _stretches[i] = s;
        (_stretchMotion ??= new Stretches(this)).Run();
    }

    /// <summary>Springs stretched views back once nothing pulls them. Ticked by the animator at the start of each frame.</summary>
    sealed class Stretches(SignalWindow window) : IAnimation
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
            var list = window._stretches;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var s = list[i];
                if (!window._store.Tree.IsLive(s.Id, s.Gen))
                {
                    list.RemoveAt(i);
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
                window._repaint = true;
                if (t * SpringBack > 1 && MathF.Abs(s.Shown.X) < 0.25f && MathF.Abs(s.Shown.Y) < 0.25f)
                {
                    list.RemoveAt(i);
                    continue;
                }

                list[i] = s;
            }

            return list.Count > 0;
        }
    }
}
