namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// How far a finger goes back before the screen follows it, anywhere and from the edge; how far another way before it can't
    /// go back any more, up or down and forward; and how far up or down a list has to be dragged by a finger that goes mostly
    /// sideways to have it first. UIKit's, measured on iOS 27 (docs/design/screens.md).
    /// </summary>
    const float BackSlop = 30, EdgeSlop = 15, UprightSlop = 10, ForwardSlop = 15, ListTurn = 15;

    enum BackWish : byte
    {
        No,
        Perhaps,
        Yes,
    }

    /// <summary>
    /// A stack of screens wants a finger's swipe back. One that lands at its edge is the stack's before it is anything's the
    /// finger is on, so a page that is all sliders can still be left; of two there, the inner one's. A trackpad's fingers have
    /// no edge to come from, and the mouse no swipe. A pen has none either, as in UIKit: it draws, and a stroke may start at
    /// the edge. Returns whether the finger is at the edge.
    /// </summary>
    bool ContendBack(PointerPress p, Node stack, UiStore.PanHandler pan, bool onScreen)
    {
        var screens = pan.Stack!;
        if (p.Pointer != PointerKind.Touch || screens.Swipe == BackSwipe.None || !PointsAt(stack))
        {
            return false;
        }

        var contenders = p.Contest.Contenders;
        int at = contenders.Count;
        bool edge = onScreen && screens.AtEdge(LocalAt(stack.Id, p.At));
        if (edge)
        {
            at = 0;
            while (at < contenders.Count && contenders[at].Stack != null)
            {
                at++;
            }
        }
        else if (onScreen && screens.Swipe == BackSwipe.Edge)
        {
            return false;
        }

        contenders.Insert(at, new(stack, DragKind.Pan, pan.Along, pan.Handler) { Stack = screens, AtEdge = edge });
        return edge;
    }

    /// <summary>Whether a finger on a node lands at the edge of a stack around it that it could go back in.</summary>
    bool IsBackEdge(int id, Point at)
    {
        for (; _store.HasStacks && id != 0; id = _store.Tree.Parent(id))
        {
            if (_store.StackOf(id) is { CanSwipeNow: true } stack && stack.AtEdge(LocalAt(id, at)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a finger that has gone <paramref name="by"/> means to go back. Until it has gone far enough to say so, a tap that
    /// strays still presses, and what is on the page has every drag it would have at the root.
    /// </summary>
    BackWish WantsBack(DragContest c, in Contender w, Point by)
    {
        var own = Moved(w.Node.Id, c.Start, c.Start + by);
        float back = w.Stack!.Along(own.X), up = MathF.Abs(own.Y);
        c.Astray |= up >= UprightSlop && up >= MathF.Abs(back) || back <= -ForwardSlop;
        return c.Astray || back <= up || !w.Stack.CanSwipeNow ? BackWish.No
            : back >= (w.AtEdge ? EdgeSlop : BackSlop) ? BackWish.Yes
            : BackWish.Perhaps;
    }

    /// <summary>A pointer moved and nobody has its drag yet: note where, for a swipe back to count from and to know its speed by.</summary>
    void Undecided(DragContest c, Point at)
    {
        if (_store.HasStacks)
        {
            c.Last = at;
            c.Sample(EventTime, at);
        }
    }

    /// <summary>Whether the pointer is on a stack itself, and not on a menu or a dialog that a page of it opened over it, or shut out by one.</summary>
    bool PointsAt(Node stack)
    {
        for (int id = PathTarget() is { IsAlive: true } on ? on.Id : 0; id != 0 && id != stack.Id; id = _store.Tree.Parent(id))
        {
            if ((_store.Ui[id].Flags & UiFlags.Effects) != 0 && _store.EffectsOf(id).Overlay)
            {
                return false;
            }
        }

        return _store.InReach(stack.Id, DialogScope());
    }

    /// <summary>The one node that wants the drag, leaving out the stacks around it: they wait for it to go some way, and needn't keep the node from following at once.</summary>
    static Contender? Only(DragContest c)
    {
        Contender? only = null;
        foreach (var contender in c.Contenders)
        {
            if (contender.Stack != null)
            {
                continue;
            }

            if (only != null)
            {
                return null;
            }

            only = contender;
        }

        return only;
    }

    /// <summary>The trackpad's fingers lift from a swipe back: it ends as a finger's does.</summary>
    void TrackpadWentBack(PointerPress p, in ScrollWheelEvent e)
    {
        var owner = p.Contest.Owner;
        if (owner is not { Stack: not null, Node.IsAlive: true })
        {
            return;
        }

        p.Contest.Sample(EventTime, p.At);
        p.Contest.Clear();
        _handlerNode = owner.Node;
        var lifted = PanOf(p, owner.Node.Id, p.At, e.Modifiers, PanPhase.Ended);
        owner.Pan!(e.Velocity == default ? lifted : lifted with { Velocity = Moved(owner.Node.Id, default, e.Velocity) });
    }

    /// <summary>The platform's way back by key, for a key nothing else wanted: every dialog, menu and control has been asked.</summary>
    bool GoesBackByKey(in KeyDownEvent k)
    {
        if (!_store.HasStacks)
        {
            return false;
        }

        var habits = PlatformConventions.Current;
        bool escape = habits.EscapeGoesBack && k is { Key: Key.Escape, Modifiers: Modifiers.None };
        if (!escape && k.Modifiers != habits.BackModifier || _store.StackToGoBack(Focused, DialogScope()) is not { } stack)
        {
            return false;
        }

        if (!escape && k.Key != stack.KeyBack(habits.BackKey))
        {
            return false;
        }

        if (!k.IsRepeat)
        {
            var details = ChangeDetails.From(k, escape ? ChangeReason.EscapeKey : ChangeReason.Keyboard);
            stack.GoBack(ref details);
        }

        return true;
    }

    /// <summary>A mouse's back button goes back in the innermost stack under the pointer that can.</summary>
    bool GoesBackByButton(in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Back || !_store.HasStacks)
        {
            return false;
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            if (At(_path, i) is { IsAlive: true } node && _store.StackOf(node.Id) is { CanGoBackNow: true } stack && PointsAt(node))
            {
                var details = new ChangeDetails(ChangeReason.ClosePress, d.Pointer, d.Modifiers);
                stack.GoBack(ref details);
                return true;
            }
        }

        return false;
    }
}
