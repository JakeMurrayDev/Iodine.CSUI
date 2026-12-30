namespace Iodine.CSUI;

public abstract partial class ScreenStack
{
    /// <summary>
    /// How near the edge a finger lands for its swipe to go before what is there, how far it goes for a swipe to count, and how
    /// much faster than the finger UIKit's screens leave it.
    /// </summary>
    const float EdgeZone = 20, LeastSwipe = 15, SpeedGain = 5.2f;

    float _swipedFrom;

    /// <summary>Whether a finger that lands here swipes from the edge where reading starts.</summary>
    bool AtEdge(Point at)
    {
        ref readonly var box = ref _store.Tree.Box(_host.Id);
        return Swipe != BackSwipe.None && (_mirrored ? box.Width - at.X : at.X) < EdgeZone;
    }

    float Along(float x) => _mirrored ? -x : x;

    bool Swiped(PanEvent e)
    {
        float width = _store.Tree.Box(_host.Id).Width, along = Along(e.Moved.X);
        switch (e.Phase)
        {
            case PanPhase.Began:
                return width > 0 && along > 0 && BeginSwipe(e, along / width);
            case PanPhase.Changed:
                Swiping(along / width);
                break;
            case PanPhase.Ended:
                Swiping(along / width);
                Released(e, along, Along(e.Velocity.X) / width);
                break;
            default:
                GiveUp(0);
                break;
        }

        return true;
    }

    bool BeginSwipe(in PanEvent e, float moved)
    {
        if (Swipe == BackSwipe.None || !CanGoBackNow || Swipe == BackSwipe.Edge && e.PointerId != byte.MaxValue && !AtEdge(e.LocalPosition - e.Moved))
        {
            return false;
        }

        var motion = SwipeMotion ?? (Motion is { IsCalm: false } own ? own : ScreenMotion.Slide);
        bool caught = _behind.Peek() != null && !_goesBack.Peek() && _motion == motion && _front.Peek() == _top && _behind.Peek() == Beneath;
        if (!caught)
        {
            var beneath = Beneath!;
            Settle(_top);
            if (!beneath.IsBuilt)
            {
                Build(beneath);
            }

            Begin(_top, beneath, back: true, motion);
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
    /// at rest or the other way it comes back. The path is asked now, and the screen comes back if it refuses.
    /// </summary>
    void Released(in PanEvent e, float along, float speed)
    {
        if (!_swiping.Peek())
        {
            return;
        }

        if (speed > 0 && along >= LeastSwipe)
        {
            _release = -speed * SpeedGain;
            var details = new ChangeDetails(ChangeReason.Swipe, e.Pointer, e.Modifiers);
            if (GoBack(ref details))
            {
                return;
            }

            _release = null;
            speed = 0;
        }

        GiveUp(-speed * SpeedGain);
    }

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
