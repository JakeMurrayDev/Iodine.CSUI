using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Specifies where a part that opens and closes is in its enter or exit.</summary>
public enum TransitionStatus : byte
{
    /// <summary>Specifies a settled part: open and still, or closed.</summary>
    None,
    /// <summary>
    /// Specifies the first frame a part shows after opening: its <see cref="NodeStates.Starting"/> styles are what it
    /// animates from.
    /// </summary>
    Starting,
    /// <summary>
    /// Specifies a part from closing until it is gone: its <see cref="NodeStates.Ending"/> styles are what it animates
    /// to.
    /// </summary>
    Ending,
    /// <summary>Specifies a part open and settled, for parts that say so (<see cref="Presence.IdleState"/>).</summary>
    Idle,
}

/// <summary>
/// Represents what keeps a part that opens and closes, such as a popup or a panel, in the tree while it animates out,
/// and gives it the states its styles animate with.
/// </summary>
/// <remarks>
/// <para>Build the part while <see cref="Mounted"/> is true and hand its node to <see cref="Part"/>:</para>
/// <code>
/// var presence = new Presence(() => open.Value);
/// box.Show(() => presence.Mounted, () => presence.Part(Div().Transition(StyleProps.Opacity, 150)
///     .Opacity(() => presence.Status is TransitionStatus.None ? 1 : 0)));
/// </code>
/// <para>Opening mounts the part with <see cref="NodeStates.Starting"/> for one drawn frame, then takes it off, so its
/// style transitions run from the starting values. Closing gives it <see cref="NodeStates.Ending"/> at once and
/// unmounts it when its transitions have finished, a frame later when it has none (or at once, with
/// <see cref="LeavesAtOnce"/>). Reopening while it animates out
/// keeps it and turns the animation back. A part that is open when made shows open, with no enter animation, unless
/// <see cref="AnimateInitialOpen"/>. Nothing here knows about time: styles say how long things take.</para>
/// <para>Made where an owner runs, it follows from then on and goes with that owner. Made outside every owner, as a
/// popup kept in an app's own fields is, it starts following when a window first reads it and goes when that window
/// goes; a later read starts it again (see <see cref="LateStart"/>).</para>
/// </remarks>
public sealed class Presence
{
    readonly Func<bool> _open;
    readonly Signal<bool> _mounted;
    readonly Signal<TransitionStatus> _status;
    readonly LateStart _start;
    FrameCallback _frame = null!;
    Func<NodeStates>? _partStates;
    Node _node;
    int _partCount;
    bool _clearing, _ending, _closing, _opening, _started;
    long _armedAt;

    /// <summary>Initializes a new instance of the <see cref="Presence"/> class.</summary>
    /// <param name="open">Computes whether the part is open, read as a signal: the part opens when it turns
    /// <see langword="true"/> and closes when it turns <see langword="false"/>.</param>
    public Presence(Func<bool> open)
    {
        _open = open;
        _mounted = Signal(false);
        _status = Signal(TransitionStatus.None);
        _start = new LateStart(Start);
    }

    void Start()
    {
        _frame = EveryFrame(_ => Tick());
        _frame.Pause();
        Effect(Follow);
    }

    void Follows() => _start.Ensure();

    /// <summary>
    /// Gets or initializes a value indicating whether the status is <see cref="TransitionStatus.Idle"/> when open and
    /// settled, and passes through Starting when reopened as it closes.
    /// </summary>
    /// <value><see langword="true"/> to report <see cref="TransitionStatus.Idle"/>; otherwise, <see langword="false"/>,
    /// the default.</value>
    public bool IdleState { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the open styles hold for one frame after closing before Ending
    /// applies, so that the open size can be measured.
    /// </summary>
    /// <value><see langword="true"/> to defer Ending a frame; otherwise, <see langword="false"/>, the default.</value>
    public bool DeferEnding { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether a part that is open when made plays its enter animation.
    /// </summary>
    /// <value><see langword="true"/> to animate it in; otherwise, <see langword="false"/>, the default.</value>
    public bool AnimateInitialOpen { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether a part with no transition of its own is unmounted as it closes, in the
    /// frame that shows what takes its place, rather than in the one after.
    /// </summary>
    /// <value><see langword="true"/> to unmount it at once; otherwise, <see langword="false"/>, the default. A part with
    /// transitions always waits for them, and so does one that <see cref="Moves"/> or that defers its ending.</value>
    public bool LeavesAtOnce { get; init; }

    /// <summary>Gets or initializes the function that says whether the part still moves by other means than its transitions, such as a spring.</summary>
    /// <value>The function, asked at each frame, or <see langword="null"/>, the default. While it is <see langword="true"/> the part's opening or closing goes on.</value>
    public Func<bool>? Moves { get; init; }

    /// <summary>Gets or initializes the handler called once an open or a close has finished animating.</summary>
    /// <value>The handler, given whether the part opened, or <see langword="null"/>.</value>
    public Action<bool>? Completed { get; init; }

    /// <summary>
    /// Gets a value indicating whether the part should be in the tree: from opening until its exit animation has
    /// finished.
    /// </summary>
    /// <value><see langword="true"/> while the part should be mounted; otherwise, <see langword="false"/>. Reading it
    /// inside a computation subscribes the computation.</value>
    public bool Mounted
    {
        get
        {
            Follows();
            return _mounted.Value;
        }
    }

    /// <summary>Gets where the part is in its enter or exit.</summary>
    /// <value>The status. Reading it inside a computation subscribes the computation.</value>
    public TransitionStatus Status
    {
        get
        {
            Follows();
            return _status.Value;
        }
    }

    /// <summary>
    /// Gives <paramref name="node"/> the part's states, <see cref="NodeStates.Starting"/> and
    /// <see cref="NodeStates.Ending"/>, and waits for its transitions before unmounting it.
    /// </summary>
    /// <param name="node">The part's node.</param>
    /// <returns>The node.</returns>
    public Node Part(Node node)
    {
        Follows();
        _node = node;
        _partCount++;
        node.State(NodeStates.Starting | NodeStates.Ending, _partStates ??= PartStates);
        Reactive.OnCleanup(this, static s =>
        {
            var p = (Presence)s;
            if (--p._partCount == 0)
            {
                p._node = default;
            }
        });
        return node;
    }

    NodeStates PartStates() => _status.Value switch
    {
        TransitionStatus.Starting => NodeStates.Starting,
        TransitionStatus.Ending => NodeStates.Ending,
        _ => NodeStates.None,
    };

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

            if (LeavesAtOnce && !DeferEnding && Moves is null && !(_node.IsAlive && _node.HasTransitions))
            {
                Leave();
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

    void Leave()
    {
        _closing = _ending = false;
        _mounted.Set(false);
        _status.Set(TransitionStatus.None);
        _frame.Pause();
        Completed?.Invoke(false);
    }

    void Arm()
    {
        _armedAt = FramesRun;
        if (!_frame.IsRunning)
        {
            _frame.Resume();
        }
    }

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
        if (_node.IsAlive && _node.IsTransitioning() || Moves is { } moves && moves())
        {
            return;
        }

        if (_closing)
        {
            Leave();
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
