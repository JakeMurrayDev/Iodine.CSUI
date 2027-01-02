using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Two panes with a divider between them that sizes one of them, by a drag or by the keys; the other takes the room left.
/// <code>
/// var folders = new Splitter(220) { Min = 140, Max = 400, MinRest = 300 };
/// folders.Root(Div().SizeFull()).Children(
///     folders.Pane(Folders()),
///     folders.Handle(Div().W(1).Label("Folders' width")),
///     folders.Rest(Messages()));
/// </code>
/// </summary>
/// <remarks>
/// <para>The divider is a Tab stop. The arrows along its way move it by <see cref="Step"/>, Home gives the pane the least
/// it may have and End the most, and a double click goes back to <see cref="Usual"/>. To assistive technology it is a
/// splitter whose value is the pane's size.</para>
/// <para>The size is a signal, so an app can keep it between runs, and dragging allocates nothing. The pane shows it within
/// its limits, whatever the signal holds. In a window too small for both, the rest gives way down to <see cref="MinRest"/>
/// and then the pane down to <see cref="Min"/>; the signal keeps the size asked for, which comes back with the room.</para>
/// <para>Panes side by side follow the reading direction: read from right to left, the first is on the right.</para>
/// </remarks>
public sealed class Splitter
{
    readonly Signal<float> _size;
    readonly Signal<int> _panes = new(0);
    readonly Signal<bool> _dragging = Signal(false);
    readonly TextDirection _direction = ReadingDirection.Value;
    readonly float _first;
    readonly float? _usual;
    Node _pane, _rest, _handle;
    float _from;
    bool _moved;

    /// <summary>Initializes a new instance of the <see cref="Splitter"/> class.</summary>
    /// <param name="size">The size the pane starts at, in pixels.</param>
    /// <remarks>The splitter keeps the size itself.</remarks>
    public Splitter(float size) : this(Signal(size)) { }

    /// <summary>Initializes a new instance of the <see cref="Splitter"/> class.</summary>
    /// <param name="size">The signal holding the pane's width, or its height, in pixels; the splitter reads and sets it.</param>
    public Splitter(Signal<float> size)
    {
        _size = size;
        _first = size.Peek();
    }

    /// <summary>Gets the size asked for, within the pane's limits, read as a signal.</summary>
    /// <value>The size in pixels. The pane shows less while there is too little room for it.</value>
    public float Value => Within(_size.Value);

    /// <summary>Gets a value indicating whether the divider is being dragged, read as a signal.</summary>
    /// <value><see langword="true"/> if the divider is being dragged; otherwise, <see langword="false"/>.</value>
    public bool Dragging => _dragging.Value;

    /// <summary>Gets or initializes the least size of the pane.</summary>
    /// <value>The size in pixels. The default is 0.</value>
    public float Min { get; init; }

    /// <summary>Gets or initializes the greatest size of the pane.</summary>
    /// <value>The size in pixels. The default is <see cref="float.PositiveInfinity"/>: the pane grows until the rest has <see cref="MinRest"/>.</value>
    public float Max { get; init; } = float.PositiveInfinity;

    /// <summary>Gets or initializes the least size of the other pane.</summary>
    /// <value>The size in pixels, which neither the divider nor a shrinking window takes from it. The default is 0.</value>
    public float MinRest { get; init; }

    /// <summary>Gets or initializes the size a double click on the divider goes back to.</summary>
    /// <value>The size in pixels. The default is the size when the splitter was made.</value>
    public float Usual { get => _usual ?? _first; init => _usual = value; }

    /// <summary>Gets or initializes how far an arrow key, or assistive technology, moves the divider.</summary>
    /// <value>The distance in pixels. The default is 10.</value>
    public float Step { get; init; } = 10;

    /// <summary>Gets or initializes how far past each of its sides the divider takes the pointer, so that a thin one is easy to take.</summary>
    /// <value>The distance in pixels. The default is 3.</value>
    public float Grip { get; init; } = 3;

    /// <summary>Gets or initializes which way the panes follow each other: side by side, or one over the other.</summary>
    /// <value>The orientation. The default is <see cref="Orientation.Horizontal"/>, side by side.</value>
    public Orientation Orientation { get; init; } = Orientation.Horizontal;

    /// <summary>Gets or initializes a value indicating whether the pane sized comes after the divider, not before it.</summary>
    /// <value><see langword="true"/> if it is the second of the two; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool SizesSecond { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the divider is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the divider is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled divider takes no focus, keys or drags.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before the size changes, with the size it would be and why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>The details say whether a drag, a key or a double click made the change. Canceling them keeps the size.</remarks>
    public ChangeHandler<float>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler told of the size a drag ended on, and of each other change.</summary>
    /// <value>The handler, or <see langword="null"/> for none. It is the place to store the size.</value>
    public CommitHandler<float>? OnCommit { get; init; }

    bool Across => Orientation == Orientation.Horizontal;

    /// <summary>1 if the pane grows as the divider goes right or down, -1 if it shrinks.</summary>
    int Onward => (SizesSecond ? -1 : 1) * (Across && _direction == TextDirection.RightToLeft ? -1 : 1);

    /// <summary>Makes a node the one that holds both panes, which it lays out along the splitter's way.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>Give it its size yourself, and its children in the order they are shown.</remarks>
    public Node Root(Node node) => Across ? node.FlexRow() : node.FlexCol();

    /// <summary>Makes a node the pane the divider sizes.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>Its width, or its height, is bound to <see cref="Value"/>; one bound after that takes its place.</remarks>
    public Node Pane(Node node)
    {
        _pane = node;
        _panes.Value++;
        return Across
            ? node.W(() => Length.Px(Value)).FlexShrink(1).MinW(Min)
            : node.H(() => Length.Px(Value)).FlexShrink(1).MinH(Min);
    }

    /// <summary>Makes a node the pane that takes the room left.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Rest(Node node)
    {
        _rest = node;
        _panes.Value++;
        return Across ? node.Flex1().MinW(MinRest) : node.Flex1().MinH(MinRest);
    }

    /// <summary>Makes a node the divider, which goes between the panes.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Give it its thickness, and a <c>Label</c> that says what it sizes. It takes the pointer <see cref="Grip"/> past its
    /// sides, over the panes, and holds <see cref="NodeStates.Dragging"/> while it is dragged.
    /// </remarks>
    public Node Handle(Node node)
    {
        _handle = node;
        node.FlexNone().OverSiblings().HitOutset(Across ? Grip : 0, Across ? 0 : Grip).Focusable()
            .Role(Role.Separator).AccessOrientation(Across ? Orientation.Vertical : Orientation.Horizontal)
            .Range(Told).Controls(() => _panes.Value > 0 ? _pane : default)
            .OnAccessAction(AccessAction.Increment, _ => Move(From() + Step, ChangeReason.IncrementPress))
            .OnAccessAction(AccessAction.Decrement, _ => Move(From() - Step, ChangeReason.DecrementPress))
            .OnAccessAction(AccessAction.SetValue, text =>
            {
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float size))
                {
                    Move(size, ChangeReason.InputChange);
                }
            })
            .OnMouseDown(e =>
            {
                if (e.Button == MouseButton.Left && e.ClickCount == 2)
                {
                    Move(Usual, ChangeReason.TriggerPress, e.Pointer, e.Modifiers);
                }
            })
            .OnPan(Pan, Orientation)
            .OnKeyDown(Key)
            .State(NodeStates.Dragging, () => _dragging.Value);
        if (Disabled is not { } disabled)
        {
            return node.Cursor(Across ? CursorStyle.ResizeEW : CursorStyle.ResizeNS);
        }

        return node.Disabled(disabled).Bind(disabled, (n, off) => n.Cursor(off ? CursorStyle.Auto : Across ? CursorStyle.ResizeEW : CursorStyle.ResizeNS));
    }

    bool Pan(PanEvent e)
    {
        switch (e.Phase)
        {
            case PanPhase.Began:
                _from = From();
                _moved = false;
                _dragging.Set(true);
                break;
            case PanPhase.Ended or PanPhase.Canceled:
                _dragging.Set(false);
                if (_moved)
                {
                    Commit(ChangeReason.Drag, e.Pointer);
                }

                return true;
        }

        _moved |= Propose(_from + (Onward * (Across ? e.Moved.X : e.Moved.Y)), ChangeReason.Drag, e.Pointer, e.Modifiers);
        return true;
    }

    bool Key(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        float? to = (k.Key, Across) switch
        {
            (Iodine.CSUI.Key.Right, true) or (Iodine.CSUI.Key.Down, false) => From() + (Onward * Step),
            (Iodine.CSUI.Key.Left, true) or (Iodine.CSUI.Key.Up, false) => From() - (Onward * Step),
            (Iodine.CSUI.Key.Home, _) => Min,
            (Iodine.CSUI.Key.End, _) => float.PositiveInfinity,
            _ => null,
        };
        if (to is not { } size)
        {
            return false;
        }

        Move(size, ChangeReason.Keyboard);
        return true;
    }

    void Move(float size, ChangeReason reason, PointerKind? pointer = null, Modifiers modifiers = Modifiers.None)
    {
        if (Propose(size, reason, pointer, modifiers))
        {
            Commit(reason, pointer);
        }
    }

    /// <summary>Ask for a size, held within the limits and the room there is. True if it changed.</summary>
    bool Propose(float size, ChangeReason reason, PointerKind? pointer, Modifiers modifiers)
    {
        size = Math.Max(Min, Math.Min(size, Most()));
        if (!float.IsFinite(size) || size == _size.Peek())
        {
            return false;
        }

        if (OnChange is { } handler)
        {
            var details = new ChangeDetails(reason, pointer, modifiers, _handle);
            handler(size, ref details);
            if (details.IsCanceled)
            {
                return false;
            }
        }

        _size.Set(size);
        return true;
    }

    void Commit(ChangeReason reason, PointerKind? pointer)
    {
        if (OnCommit is { } handler)
        {
            var details = new ChangeDetails(reason, pointer, trigger: _handle);
            handler(_size.Peek(), in details);
        }
    }

    float Within(float size) => float.IsNaN(size) ? Min : Math.Max(Min, Math.Min(size, Max));

    /// <summary>The size a change starts from: what the pane shows, or will once the changes so far are laid out.</summary>
    float From() => Math.Max(Min, Math.Min(Within(_size.Peek()), Most()));

    float Most() => _pane.IsAlive && _rest.IsAlive ? MostOf(LengthOf(_pane.Layout.Local), LengthOf(_rest.Layout.Local)) : Max;

    /// <summary>The most the pane can have of what the two share, which a move between them doesn't change.</summary>
    float MostOf(float pane, float rest) => pane + rest > 0 ? Math.Min(Max, pane + rest - MinRest) : Max;

    float LengthOf(in Bounds box) => Across ? box.Width : box.Height;

    /// <summary>What assistive technology is told: the size the pane shows, and the limits it can be moved between.</summary>
    AccessRange Told()
    {
        float asked = Value;
        _ = _panes.Value;
        if (!_pane.IsAlive || !_rest.IsAlive)
        {
            return new AccessRange(asked, Min, Math.Max(asked, float.IsFinite(Max) ? Max : asked));
        }

        float most = Math.Max(Min, MostOf(LengthOf(_pane.BoundsIn()), LengthOf(_rest.BoundsIn())));
        return float.IsFinite(most) ? new AccessRange(Math.Min(asked, most), Min, most) : new AccessRange(asked, Min, asked);
    }
}
