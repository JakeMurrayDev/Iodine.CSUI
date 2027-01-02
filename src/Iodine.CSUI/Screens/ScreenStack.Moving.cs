using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

public abstract partial class ScreenStack
{
    /// <summary>The nodes a stack shows: the screen in front, and while it moves the one behind with what shades it.</summary>
    sealed class Shown : Segment;

    readonly Shown _shown = new();
    UiStore _store = null!;
    Owner _owner;
    Node _host, _shade;
    Screen _top = null!;
    ScreenMotion _motion = ScreenMotion.None;
    Size _size;
    bool _hosted, _mirrored;

    /// <summary>Whether the node that shows the stack has gone. What an app does as a screen comes or goes can have closed the window.</summary>
    internal bool IsClosed { get; private set; }
    float? _release;

    private protected void Start(Screen top) => (_top, _front.Value) = (top, top);

    /// <summary>Makes a node show the stack.</summary>
    /// <param name="node">The node, which needs a size of its own, as from <c>SizeFull()</c>. What lies outside it isn't drawn.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">Another node shows the stack.</exception>
    /// <remarks>
    /// The screens fill the node, up to the window's edges if it does, so the pages keep clear of a phone's notch and bars
    /// themselves (<see cref="NodeExtensions.SafeArea"/>), and what they scroll goes on beneath them.
    /// </remarks>
    public Node Host(Node node)
    {
        if (_hosted)
        {
            throw new InvalidOperationException("Iodine: another node shows this stack of screens. A path can have several stacks, each its own screens.");
        }

        _hosted = true;
        (_store, _host, _owner) = (node.Store, node, Graph.Current.RunningOwner());
        _mirrored = ReadingDirection.Value == TextDirection.RightToLeft;
        node.OverflowHidden();
        _shade = Div().Absolute().Top(0).Left(0).Right(0).Bottom(0).PointerPassThrough();
        _store.AddSegment(node, _shown);
        _store.SetBackSwipe(node, this, Swiped);
        _store.AddStack(this);
        Reactive.OnCleanupInTurn(this, static s => ((ScreenStack)s).Close());
        Follow();
        Reactive.Bind(this, () => _cover.Value, static (stack, cover) => Reactive.Untrack((stack, cover), static s => s.stack.Moved(s.cover)));
        Reactive.Bind(this, () => _host.BoundsIn(_host), static (stack, box) => Reactive.Untrack((stack, box), static s => s.stack.Resized(new(s.box.Width, s.box.Height))));
        return node;
    }

    internal Node HostNode => _host;

    internal bool CanGoBackNow
    {
        get
        {
            using (UntrackScope())
            {
                return CanGoBack;
            }
        }
    }

    /// <summary>The key that goes back here: where reading starts at the right, an arrow is the one that points there.</summary>
    internal Key KeyBack(Key key) => !_mirrored ? key : key switch { Key.Left => Key.Right, Key.Right => Key.Left, _ => key };

    private protected abstract void Follow();

    /// <summary>The screen under the path's last, or null at the root.</summary>
    private protected abstract Screen? Beneath { get; }

    /// <summary>Calls <paramref name="action"/> for each of the path's screens, the last first.</summary>
    private protected abstract void ForEach(Action<Screen> action);

    private protected abstract bool Holds(Screen screen);

    /// <summary>
    /// The path's last screen is <paramref name="top"/> now, after <paramref name="last"/>, and <paramref name="gone"/> have left it.
    /// Going back to the screen a push came from, or that a finger uncovered, turns the motion round where it is. Anything else
    /// that comes in the middle of a motion ends it at once, as UIKit does. A screen that can't be built leaves the stack as it
    /// is, with what the person sees still there, and is tried again when the path next leads to it. A cleanup that throws in a
    /// screen that goes stops neither the others nor what comes next.
    /// </summary>
    private protected void Go(Screen last, Screen top, bool back, List<Screen> gone)
    {
        _top = top;
        float? release = _release;
        _release = null;
        ForEach(static screen => screen.HasFailed = false);
        var thrown = default(Thrown);
        try { Go(last, top, back, release, ref thrown); }
        catch (Exception error) { thrown.Add(error); }
        for (int i = gone.Count - 1; i >= 0; i--)
        {
            if (IsClosed || gone[i] != _front.Peek() && gone[i] != _behind.Peek())
            {
                Free(gone[i], ref thrown);
            }
        }

        thrown.Throw();
    }

    void Go(Screen last, Screen top, bool back, float? release, ref Thrown thrown)
    {
        if (_shown.Nodes.Count == 0)
        {
            Settle(top, ref thrown);
            return;
        }

        if (!top.IsBuilt)
        {
            try
            {
                Build(top);
            }
            catch when (!IsClosed)
            {
                GiveUp(0);
                throw;
            }

            if (IsClosed)
            {
                return;
            }
        }

        if (!last.IsBuilt)
        {
            last = Target;
        }

        if (last != top)
        {
            if (back && _behind.Peek() == top && _front.Peek() == last)
            {
                _swiping.Value = false;
                Turn(back: true);
            }
            else
            {
                Settle(last, ref thrown);
                if (IsClosed)
                {
                    return;
                }

                Begin(front: back ? last : top, behind: back ? top : last, back, MotionNow);
            }

            Run(release, ref thrown);
        }
        else if (release is not null)
        {
            GiveUp(0);
        }
        else if (_swiping.Peek() && _behind.Peek() is { } beneath && beneath != Beneath)
        {
            Settle(top, ref thrown);
        }
    }

    ScreenMotion MotionNow
    {
        get
        {
            var motion = Motion ?? ScreenMotion.Default;
            return Preferences.ReduceMotion && !motion.IsCalm ? ScreenMotion.Fade : motion;
        }
    }

    void Build(Screen screen) =>
        Graph.Current.RunAs(_owner, static s => s.screen.Build(s.store), (screen, store: _store));

    /// <summary>Put both screens in the tree, one over the other, with the front one covering all of the other or none of it.</summary>
    void Begin(Screen front, Screen behind, bool back, ScreenMotion motion)
    {
        _motion = motion;
        using (BatchScope())
        {
            (_front.Value, _behind.Value, _goesBack.Value) = (front, behind, back);
            _cover.Set(back ? 1 : 0);
        }

        if (IsClosed)
        {
            return;
        }

        Dress(front, motion);
        Travels(front.Node, motion.Front);
        Travels(behind.Node, motion.Behind);
        _shown.Nodes.Clear();
        _shown.Nodes.Add((behind.Node.Id, behind.Node.Gen));
        if (!motion.Shade.IsTransparent)
        {
            _shade.Bg(motion.Shade);
            _shown.Nodes.Add((_shade.Id, _shade.Gen));
        }

        _shown.Nodes.Add((front.Node.Id, front.Node.Gen));
        _store.RebuildChildren(_host.Id);
        Turned(leaving: back ? front : behind, arriving: back ? behind : front);
        if (IsClosed)
        {
            return;
        }

        ref readonly var box = ref _store.Tree.Box(_host.Id);
        _size = new Size(box.Width, box.Height);
        Place(back ? 1 : 0);
    }

    /// <summary>
    /// A screen that moves has a layer of its own from the first frame it is drawn in, so the next only move it. While the
    /// stack moves, what pops up over a screen is under the one in front of it, and one that leaves keeps presses from what
    /// it is over.
    /// </summary>
    void Travels(Node node, ScreenPoser? pose)
    {
        ref var effects = ref _store.EffectsRef(node.Id);
        (effects.Live, effects.Travels) = (pose != null, true);
    }

    /// <summary>The front screen's shadow and corners, which it has only while it moves.</summary>
    void Dress(Screen front, ScreenMotion? motion)
    {
        ref var style = ref front.Node.StyleRef;
        (style.Shadow, style.CornerRadii) = (motion?.Shadow, motion is null ? default : motion.Corner is { } corner ? Corners.All(corner) : WindowCorners());
        _store.InvalidatePaint(front.Node.Id);
    }

    /// <summary>The window's own corners, for those of the stack that are in them.</summary>
    Corners WindowCorners()
    {
        var place = _store.PlaceOf(_host.Id);
        float radius = _store.InsetsAround(_host.Id).CornerRadius;
        if (radius <= 0)
        {
            return default;
        }

        var at = place.Drawn;
        bool left = at.X < 1, top = at.Y < 1, right = at.Right > place.Window.Width - 1, bottom = at.Bottom > place.Window.Height - 1;
        return new Corners(top && left ? radius : 0, top && right ? radius : 0, bottom && right ? radius : 0, bottom && left ? radius : 0);
    }

    /// <summary>The motion goes the other way from where it is.</summary>
    void Turn(bool back)
    {
        if (_goesBack.Peek() == back)
        {
            return;
        }

        _goesBack.Value = back;
        var (front, behind) = (_front.Peek(), _behind.Peek()!);
        Turned(leaving: back ? front : behind, arriving: back ? behind : front);
    }

    void Turned(Screen leaving, Screen arriving)
    {
        (leaving.State, arriving.State) = (ScreenState.Leaving, ScreenState.Arriving);
        if (IsClosed)
        {
            return;
        }

        _store.SetInert(leaving.Node, on: true, withPopups: true);
        arriving.Node.Inert(false);
        MoveFocus(leaving, arriving);
    }

    /// <summary>
    /// Focus goes with the person: what had it on the screen that leaves is remembered, and what had it on the one that arrives
    /// has it again, or the screen itself, which Tab and a screen reader go on from. Focus outside the stack stays there, but for
    /// a back button that has nothing left to go back to, as does focus that the arriving screen has asked for. So the on-screen keyboard goes away as a screen starts to leave, and is back
    /// as one with a field in use starts to come back, as UIKit has it.
    /// </summary>
    void MoveFocus(Screen leaving, Screen arriving)
    {
        var focused = _store.FocusedIn(_host.Id);
        bool goes = focused.IsAlive && _store.Within(focused.Id, leaving.Node.Id);
        leaving.Focused = goes ? focused : default;
        if (focused.IsAlive ? !goes && (CanGoBackNow || !_backs.Contains(focused)) : !IsSeen)
        {
            return;
        }

        if (_store.PendingFocus is { IsAlive: true } asked && _store.Within(asked.Id, arriving.Node.Id))
        {
            return;
        }

        var before = arriving.Focused;
        _store.RequestFocus(before.IsAlive && _store.Within(before.Id, arriving.Node.Id) && _store.CanFocus(before.Id) ? before : arriving.Node);
    }

    /// <summary>Whether the stack is in a window and not in what is hidden, as a tab that isn't chosen is: there nothing moves, and focus stays away.</summary>
    bool IsSeen => _store.InWindow(_host.Id) && _store.IsShown(_host.Id);

    /// <summary>The screen on its way out, to ask about in an event.</summary>
    internal Screen? LeavingNow => _behind.Peek() is { } behind ? _goesBack.Peek() ? _front.Peek() : behind : null;

    /// <summary>
    /// Have the screens go where they are going by themselves, with <paramref name="release"/> the speed a finger let go at. A
    /// finger can have left them there already, and then nothing moves to say that they have arrived.
    /// </summary>
    void Run(float? release)
    {
        var thrown = default(Thrown);
        Run(release, ref thrown);
        thrown.Throw();
    }

    void Run(float? release, ref Thrown thrown)
    {
        if (IsClosed)
        {
            return;
        }

        float to = _goesBack.Peek() ? 0 : 1;
        if (_size.Width <= 0 || _motion.IsInstant || !IsSeen)
        {
            Settle(Target, ref thrown);
        }
        else if (release is { } speed)
        {
            _cover.SpringOn(to, speed, _motion.Release);
        }
        else if (_motion.Duration is { } time)
        {
            _cover.AnimateTo(to, time, _motion.Easing);
        }
        else
        {
            _cover.SpringTo(to, _motion.Spring);
        }

        if (!IsClosed && !_cover.IsAnimating)
        {
            Settle(Target, ref thrown);
        }
    }

    Screen Target => _behind.Peek() is { } behind && _goesBack.Peek() ? behind : _front.Peek();

    /// <summary>A frame of a motion, or a move of the finger: put the screens where they are now, and be done once they are there.</summary>
    void Moved(float cover)
    {
        if (_behind.Peek() is null)
        {
            return;
        }

        if (!_swiping.Peek() && (!_cover.IsAnimating || (_goesBack.Peek() ? cover <= 0 : cover >= 1)))
        {
            Settle(Target);
            return;
        }

        Place(Math.Clamp(cover, 0, 1));
    }

    /// <summary>The stack has another size: the screens keep their place in it, though a finger holds them still.</summary>
    void Resized(Size size)
    {
        if (_behind.Peek() != null && size != _size)
        {
            Place(Math.Clamp(_cover.Peek(), 0, 1));
        }
    }

    void Place(float cover)
    {
        ref readonly var box = ref _store.Tree.Box(_host.Id);
        _size = new Size(box.Width, box.Height);
        var front = _motion.Front?.Invoke(cover, _size) ?? ScreenPose.Rest;
        if (_mirrored)
        {
            front = Mirrored(front);
        }

        Pose(_front.Peek().Node, front);
        if (_motion.Behind?.Invoke(cover, _size) is { } behind)
        {
            Pose(_behind.Peek()!.Node, _mirrored ? Mirrored(behind) : behind);
        }

        _store.ShowOpacity(_shade.Id, cover, keepLayer: true);
    }

    void Pose(Node node, in ScreenPose pose)
    {
        _store.ShowTransform(node.Id, pose.Transform);
        if (pose.Opacity != 1 || !System.Runtime.CompilerServices.Unsafe.IsNullRef(ref _store.EffectsOf(node.Id)) && _store.EffectsOf(node.Id).KeepLayer)
        {
            _store.ShowOpacity(node.Id, pose.Opacity, keepLayer: true);
        }
    }

    static ScreenPose Mirrored(in ScreenPose pose)
    {
        var m = pose.Transform.Matrix;
        (m.M12, m.M21, m.M31) = (-m.M12, -m.M21, -m.M31);
        return pose with { Transform = pose.Transform with { Matrix = m, OriginX = 1 - pose.Transform.OriginX } };
    }

    void Settle(Screen screen)
    {
        var thrown = default(Thrown);
        Settle(screen, ref thrown);
        thrown.Throw();
    }

    /// <summary>One screen alone, still: the other leaves the tree, and is let go of if it left the path. What its cleanups throw is added to <paramref name="thrown"/>.</summary>
    void Settle(Screen screen, ref Thrown thrown)
    {
        var (front, behind) = (_front.Peek(), _behind.Peek());
        if (behind is null && screen == front && _shown.Nodes.Count == 1)
        {
            return;
        }

        if (!screen.IsBuilt)
        {
            Build(screen);
            if (IsClosed)
            {
                return;
            }
        }

        if (behind != null && screen != Target)
        {
            Turn(back: screen == behind);
        }

        var other = behind is null ? front == screen ? null : front : screen == front ? behind : front;
        if (other is { IsBuilt: true })
        {
            _store.Leaving(other.Node.Id);
        }

        if (IsClosed)
        {
            return;
        }

        using (BatchScope())
        {
            (_front.Value, _behind.Value, _goesBack.Value, _swiping.Value) = (screen, null, false, false);
            _cover.Set(1);
            screen.State = ScreenState.Shown;
            if (other != null)
            {
                other.State = ScreenState.Covered;
            }
        }

        if (IsClosed)
        {
            return;
        }

        foreach (var shown in (ReadOnlySpan<Screen?>)[screen, other])
        {
            if (shown is { IsBuilt: true })
            {
                Still(shown.Node);
                Dress(shown, null);
            }
        }

        screen.Node.Inert(false);
        _shown.Nodes.Clear();
        _shown.Nodes.Add((screen.Node.Id, screen.Node.Gen));
        _store.RebuildChildren(_host.Id);
        if (other != null && !Holds(other))
        {
            Free(other, ref thrown);
        }
    }

    /// <summary>A screen at rest has no layer: what is out of sight on it isn't drawn.</summary>
    void Still(Node node)
    {
        ref var effects = ref _store.EffectsOf(node.Id);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref effects))
        {
            return;
        }

        (effects.Transform, effects.Opacity, effects.Live, effects.KeepLayer, effects.Travels) = (null, 1, false, false, false);
        _store.TransformMoved(node.Id, ref effects);
        effects.Arrived = true;
        _store.InvalidatePaint(node.Id);
    }

    void Free(Screen screen, ref Thrown thrown)
    {
        if (!screen.IsBuilt && screen.Owner.IsDisposed)
        {
            return;
        }

        screen.State = ScreenState.Covered;
        if (screen.Node.IsAlive && !IsClosed)
        {
            _store.Removing(screen.Node.Id);
        }

        _store.Discard(screen.Owner, screen.Node, ref thrown);
        (screen.Node, screen.Focused) = (default, default);
    }

    void Close()
    {
        IsClosed = true;
        _cover.Stop();
        _store.RemoveStack(this);
        var thrown = default(Thrown);
        if (_front.Peek() is var front && !Holds(front))
        {
            Drop(front);
        }

        if (_behind.Peek() is { } behind && !Holds(behind))
        {
            Drop(behind);
        }

        ForEach(Drop);
        _store.FreeUnplaced(_shade);
        thrown.Throw();

        void Drop(Screen screen) => _store.Discard(screen.Owner, screen.Node, ref thrown);
    }
}
