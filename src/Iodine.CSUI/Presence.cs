using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Where a part that opens and closes is in its enter or exit.</summary>
public enum TransitionStatus : byte
{
    /// <summary>Settled: open and still, or closed.</summary>
    None,
    /// <summary>The first frame it shows after opening: its <see cref="NodeStates.Starting"/> styles are what it animates from.</summary>
    Starting,
    /// <summary>From closing until it is gone: its <see cref="NodeStates.Ending"/> styles are what it animates to.</summary>
    Ending,
    /// <summary>Open and settled, for parts that say so (<see cref="Presence.IdleState"/>).</summary>
    Idle,
}

/// <summary>
/// Keeps a part that opens and closes (a popup, a panel) in the tree while it animates out, and gives it the states
/// its styles animate with. Build the part while <see cref="Mounted"/> is true and hand its node to <see cref="Part"/>:
/// <code>
/// var presence = new Presence(() => open.Value);
/// box.Show(() => presence.Mounted, () => presence.Part(Div().Transition(StyleProps.Opacity, 150)
///     .Opacity(() => presence.Status is TransitionStatus.None ? 1 : 0)));
/// </code>
/// <para>Opening mounts the part with <see cref="NodeStates.Starting"/> for one drawn frame, then takes it off, so its
/// style transitions run from the starting values. Closing gives it <see cref="NodeStates.Ending"/> at once and
/// unmounts it when its transitions have finished, a frame later when it has none. Reopening while it animates out
/// keeps it and turns the animation back. A part that is open when made shows open, with no enter animation, unless
/// <see cref="AnimateInitialOpen"/>. Nothing here knows about time: styles say how long things take.</para>
/// </summary>
public sealed class Presence
{
    readonly Func<bool> _open;
    readonly Signal<bool> _mounted;
    readonly Signal<TransitionStatus> _status;
    readonly FrameCallback _frame;
    Node _node;
    bool _clearing, _ending, _closing, _opening, _started;
    long _armedAt;

    /// <summary>Follow <paramref name="open"/>, read as a signal: the part opens when it turns true and closes when it turns false.</summary>
    public Presence(Func<bool> open)
    {
        _open = open;
        _mounted = Signal(false);
        _status = Signal(TransitionStatus.None);
        _frame = EveryFrame(_ => Tick());
        _frame.Pause();
        Effect(Follow);
    }

    /// <summary>Report <see cref="TransitionStatus.Idle"/> when open and settled, and pass through Starting when reopened as it closes. Off by default.</summary>
    public bool IdleState { get; init; }

    /// <summary>Hold the open styles for one frame after closing, then apply Ending, so the open size can be measured. Off by default.</summary>
    public bool DeferEnding { get; init; }

    /// <summary>Play the enter animation for a part that is open when made. Off by default.</summary>
    public bool AnimateInitialOpen { get; init; }

    /// <summary>Called once an open or a close has finished animating, with whether it opened.</summary>
    public Action<bool>? Completed { get; init; }

    /// <summary>Whether the part should be in the tree: from opening until its exit animation has finished. Read as a signal.</summary>
    public bool Mounted => _mounted.Value;

    /// <summary>Where the part is in its enter or exit. Read as a signal.</summary>
    public TransitionStatus Status => _status.Value;

    /// <summary>
    /// Give <paramref name="node"/> the part's states, <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/>,
    /// and wait for its transitions before unmounting it.
    /// </summary>
    public Node Part(Node node)
    {
        _node = node;
        node.State(NodeStates.Starting, () => _status.Value == TransitionStatus.Starting);
        node.State(NodeStates.Ending, () => _status.Value == TransitionStatus.Ending);
        OnCleanup(() => { if (_node == node) { _node = default; } });
        return node;
    }

    // The status machine. Runs when open changes; its writes are not read back, so they don't run it again.
    void Follow()
    {
        bool open = _open();
        using (UntrackScope())
        {
            Change(open);
        }
    }

    void Change(bool open)
    {
        var status = _status.Peek();
        if (!_started)
        {
            _started = true;
            if (open && !AnimateInitialOpen)
            {
                _mounted.Set(true);
                if (IdleState)
                {
                    _status.Set(TransitionStatus.Idle);
                }

                _opening = true;
                Arm();
                return;
            }
        }
        if (open)
        {
            _ending = _closing = false;
            if (!_mounted.Peek())
            {
                _mounted.Set(true);
                _status.Set(TransitionStatus.Starting);
            }
            else if (IdleState && status != TransitionStatus.Idle)
            {
                _status.Set(TransitionStatus.Starting);
            }
            // Starting (or an Ending a reopen cut short) comes off a frame later: to None, or Idle for parts that say so.
            var now = _status.Peek();
            _clearing = IdleState ? now != TransitionStatus.Idle : now != TransitionStatus.None;
            _opening = true;
        }
        else
        {
            _clearing = _opening = false;
            if (!_mounted.Peek())
            {
                return;
            }

            if (status != TransitionStatus.Ending)
            {
                if (DeferEnding)
                {
                    _ending = true;
                }
                else
                {
                    _status.Set(TransitionStatus.Ending);
                }
            }
            _closing = true;
        }
        Arm();
    }

    void Arm()
    {
        _armedAt = FramesRun;
        if (!_frame.IsRunning)
        {
            _frame.Resume();
        }
    }

    // Once a frame has run since the change, which drew it if it showed: take off Starting (or apply a deferred
    // Ending), then wait for the node's transitions, checking a frame later so the ones the change started have begun.
    void Tick()
    {
        if (FramesRun <= _armedAt)
        {
            return;
        }

        if (_clearing)
        {
            _clearing = false;
            _status.Set(IdleState ? TransitionStatus.Idle : TransitionStatus.None);
            _armedAt = FramesRun;
            return;
        }
        if (_ending)
        {
            _ending = false;
            _status.Set(TransitionStatus.Ending);
            _armedAt = FramesRun;
            return;
        }
        if (_node.IsAlive && _node.IsTransitioning())
        {
            return;
        }

        if (_closing)
        {
            _closing = false;
            _mounted.Set(false);
            _status.Set(TransitionStatus.None);
            _frame.Pause();
            Completed?.Invoke(false);
            return;
        }
        _frame.Pause();
        if (_opening)
        {
            _opening = false;
            Completed?.Invoke(true);
        }
    }
}
