namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// A stack of screens wants a finger's swipe back. One that lands at its edge is the stack's before it is anything's the
    /// finger is on, so a page that is all sliders can still be left. A trackpad's fingers have no edge to come from, and the
    /// mouse no swipe. Returns whether the finger is at the edge.
    /// </summary>
    bool ContendBack(PointerPress p, Node stack, UiStore.PanHandler pan, bool onScreen)
    {
        if (!p.Touches)
        {
            return false;
        }

        bool edge = onScreen && pan.AtEdge!(LocalAt(stack.Id, p.At));
        p.Contest.Contenders.Insert(edge ? 0 : p.Contest.Contenders.Count, new(stack, DragKind.Pan, pan.Along, pan.Handler) { GoesBack = true });
        return edge;
    }

    /// <summary>The one node that wants the drag, leaving out the stacks around it: they wait for it to go some way, and needn't keep the node from following at once.</summary>
    static Contender? Only(DragContest c)
    {
        Contender? only = null;
        foreach (var contender in c.Contenders)
        {
            if (contender.GoesBack)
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
        if (owner is not { GoesBack: true, Node.IsAlive: true })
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
            if (At(_path, i) is { IsAlive: true } node && _store.StackOf(node.Id) is { CanGoBackNow: true } stack && !_store.IsDisabled(node.Id))
            {
                var details = new ChangeDetails(ChangeReason.ClosePress, d.Pointer, d.Modifiers);
                stack.GoBack(ref details);
                return true;
            }
        }

        return false;
    }
}
