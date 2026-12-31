namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// A trackpad's fingers scroll where the platform says when they are laid down and lifted and adds no momentum, as iOS
    /// does. They have a drag of their own that only scroll views want, and a stack of screens to go back, so a view follows
    /// them, stretches, coasts and springs back as it does under a finger on the screen, and is theirs until they lift. A node that takes the wheel is
    /// asked before the view it is in, or is, and after a view inside it.
    /// </summary>
    bool TrackpadScrolled(in ScrollWheelEvent e)
    {
        var g = Gestures;
        var p = g.Trackpad ??= new PointerPress(this, byte.MaxValue) { Pointer = PointerKind.Touch };
        if (e.Phase == ScrollPhase.Ended)
        {
            return TrackpadLifted(g, p, e);
        }

        HitTestPastBars(e.Position, _path);
        bool caught = false;
        if (e.Phase == ScrollPhase.Began)
        {
            LeaveTrackpad(e.Modifiers);
            (p.Button, p.At, p.Target) = (MouseButton.Left, e.Position, PathTarget());
            for (int i = 0; i < _path.Count; i++)
            {
                caught |= At(_path, i) is { IsAlive: true } n && (_motionField?.StopFling(n.Id) ?? false);
            }

            Contend(p, presses: false, pans: false);
        }

        if (!p.IsDown || e.Delta == default)
        {
            return caught;
        }

        var c = p.Contest;
        var view = c.Owner.Kind == DragKind.None && c.Contenders.Count > 0 ? c.Contenders[0].Node : c.Owner.Node;
        g.WheelTaker = WheelTaken(e, view, outside: false);
        if (g.WheelTaker.IsAlive)
        {
            return true;
        }

        p.At += e.Delta;
        if (DragMoved(p, new MouseMoveEvent(p.At, e.Modifiers, p.Pointer) { PointerId = p.Id }))
        {
            return true;
        }

        g.WheelTaker = view.IsAlive ? WheelTaken(e, view, outside: true) : default;
        return g.WheelTaker.IsAlive;
    }

    /// <summary>The fingers lift: the view they scrolled coasts, or the node whose handler took their scrolls hears of it.</summary>
    bool TrackpadLifted(GestureState g, PointerPress p, in ScrollWheelEvent e)
    {
        var (view, taker) = (p.Contest.Owner, g.WheelTaker);
        if (taker.IsAlive && _store.WheelHandler(taker.Id) is { } wheel && !_store.IsDisabled(taker.Id))
        {
            LeaveTrackpad(e.Modifiers);
            _handlerNode = taker;
            return wheel(e with { LocalPosition = LocalAt(taker.Id, e.Position) });
        }

        if (view is { Kind: DragKind.Scroll, Node.IsAlive: true })
        {
            p.Contest.Sample(EventTime, p.At);
            Coast(p, view.Node, e.Velocity != default ? Moved(view.Node.Id, default, e.Velocity) : VelocityOver(p.Contest, _store.PlaceOf(view.Node.Id)));
            _hoverStale = true;
        }

        TrackpadWentBack(p, e);
        LeaveTrackpad(e.Modifiers);
        return view.Kind != DragKind.None;
    }

    /// <summary>The trackpad's fingers have nothing to scroll any more: what they hold stretched springs back.</summary>
    void LeaveTrackpad(Modifiers modifiers)
    {
        if (_gestures is not { Trackpad: { IsDown: true } p } g)
        {
            return;
        }

        g.WheelTaker = default;
        EndPress(p, p.At, modifiers);
        p.Button = NoButton;
    }

    /// <summary>
    /// The innermost node on the hit path whose handler takes a scroll, or none: of those as far out as a view, or of those
    /// around it with <paramref name="outside"/>.
    /// </summary>
    Node WheelTaken(in ScrollWheelEvent e, Node view, bool outside)
    {
        int at = view.IsAlive ? _path.IndexOf((view.Id, view.Gen)) : 0;
        for (int i = outside ? at - 1 : _path.Count - 1, last = outside ? 0 : Math.Max(at, 0); i >= last; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && _store.WheelHandler(n.Id) is { } wheel && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                if (wheel(e with { LocalPosition = LocalAt(n.Id, e.Position) }))
                {
                    return n;
                }
            }
        }

        return default;
    }
}
