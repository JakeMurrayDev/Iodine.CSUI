namespace Iodine.CSUI;

public abstract partial class ScreenStack
{
    /// <summary>How near the edge a finger lands for its swipe to go before what is there, and how much faster than the finger UIKit's screens leave it.</summary>
    const float EdgeZone = 20, SpeedGain = 5.2f;

    float _swipedFrom, _swipedWidth;

    /// <summary>Whether a finger that lands here swipes from the edge where reading starts.</summary>
    internal bool AtEdge(Point at)
    {
        ref readonly var box = ref _store.Tree.Box(_host.Id);
        return Swipe != BackSwipe.None && (_mirrored ? box.Width - at.X : at.X) < EdgeZone;
    }

    /// <summary>How far a way to the right is the way back.</summary>
    internal float Along(float x) => _mirrored ? -x : x;

    /// <summary>Whether a finger can uncover the screen beneath now. One that failed to be built isn't tried again until the path changes.</summary>
    internal bool CanSwipeNow => Swipe != BackSwipe.None && CanGoBackNow && _top.IsBuilt && Beneath is { HasFailed: false };

    bool Swiped(PanEvent e)
    {
        float width = e.Phase == PanPhase.Began ? _store.Tree.Box(_host.Id).Width : _swipedWidth, along = Along(e.Moved.X);
        switch (e.Phase)
        {
            case PanPhase.Began:
                _swipedWidth = width;
                return width > 0 && along > 0 && BeginSwipe(along / width);
            case PanPhase.Changed:
                Swiping(along / width);
                break;
            case PanPhase.Ended:
                Swiping(along / width);
                Released(e, Along(e.Velocity.X) / width);
                break;
            default:
                GiveUp(0);
                break;
        }

        return true;
    }

    bool BeginSwipe(float moved)
    {
        if (!CanSwipeNow)
        {
            return false;
        }

        var motion = SwipeMotion ?? (Motion is { IsCalm: false } own ? own : ScreenMotion.Slide);
        bool caught = _behind.Peek() != null && !_goesBack.Peek() && _motion == motion && _front.Peek() == _top && _behind.Peek() == Beneath;
        if (!caught)
        {
            var beneath = Beneath!;
            Settle(_top);
            if (!IsClosed && !beneath.IsBuilt)
            {
                Build(beneath);
            }

            if (IsClosed)
            {
                return false;
            }

            Begin(_top, beneath, back: true, motion);
            if (IsClosed)
            {
                return false;
            }
        }

        _swipedFrom = Math.Clamp(_cover.Peek(), 0, 1);
        _cover.Stop();
        _swiping.Value = true;
        Turn(back: true);
        Swiping(moved);
        return true;
    }

    void Swiping(float moved)
    {
        if (_swiping.Peek())
        {
            _cover.Set(Math.Clamp(_swipedFrom - moved, 0, 1));
        }
    }

    /// <summary>
    /// The finger lifts. As in UIKit, its last speed alone decides, however far it went: toward the end the screen goes, and
    /// at rest or the other way it comes back. The path is asked now, and the screen comes back if it refuses, or if asking fails.
    /// </summary>
    void Released(in PanEvent e, float speed)
    {
        if (!_swiping.Peek())
        {
            return;
        }

        if (speed <= 0)
        {
            GiveUp(-speed * SpeedGain);
            return;
        }

        bool goes = false;
        try
        {
            _release = -speed * SpeedGain;
            var details = new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers);
            goes = GoBack(ref details);
        }
        finally
        {
            if (!goes)
            {
                _release = null;
                GiveUp(0);
            }
        }
    }

    /// <summary>The screen comes back to cover the one beneath, at <paramref name="speed"/> first: that of a finger that was bringing it back itself, and never one away.</summary>
    void GiveUp(float speed)
    {
        if (!_swiping.Peek())
        {
            return;
        }

        _swiping.Value = false;
        Turn(back: false);
        Run(speed);
    }
}
