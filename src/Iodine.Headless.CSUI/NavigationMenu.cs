using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A site's or an app's main navigation: a row of triggers and links, each trigger opening a panel of links in one popup
/// the triggers share.
/// <code>
/// var nav = new NavigationMenu();
/// var products = nav.Item(() => Div().P(12).Children(
///     nav.Link(Div().Child(Text("Phones")), _ => Go("/phones")),
///     nav.Link(Div().Child(Text("Laptops")), _ => Go("/laptops"))));
/// nav.Root(Div().Children(
///     nav.List(Div().FlexRow().Children(
///         products.Root(Div().Child(products.Trigger(Div().Child(Text("Products"))))),
///         nav.Item().Root(Div().Child(nav.Link(Div().Child(Text("Blog")), _ => Go("/blog")))))),
///     nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 8 }).Child(
///         nav.Popup(Div().Child(nav.Viewport(Div())))))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Resting the pointer on a trigger for 50 ms, clicking it, or Down on it opens its panel; once the popup shows,
/// moving to another trigger moves it there at once, and the popup changes size from one panel to the next. Opening
/// never moves focus: Tab goes from the trigger it is open on into the panel, and from the panel's end on to what
/// follows that trigger. It closes on Escape, a click outside, focus leaving the menu, the pointer leaving a menu it
/// opened, or a link that says so.</para>
/// <para>A menu made with <see cref="Parent"/> is nested in a panel of that one. With a <see cref="Portal"/> of its own
/// it opens its popup beside its trigger, closing on its own as the top menu does and with its parent; without one, its
/// <see cref="Viewport"/> sits in the parent's panel and shows its panels there, opened by the pointer or a click and
/// kept while the parent closes, the parent closing for it.</para>
/// </remarks>
public sealed class NavigationMenu
{
    readonly Popup _store;
    readonly Signal<bool> _open = Signal(false);
    readonly Signal<NavigationMenuItem?> _value;
    readonly Signal<ActivationDirection> _direction = Signal(ActivationDirection.None);
    readonly Composite _list;
    readonly List<NavigationMenuItem> _items = new();
    Node _root, _host, _positioner, _popup, _viewport;
    NavigationMenuItem? _building;
    bool _syncing;
    NavigationMenu? _parent;
    ChangeReason _changing;
    bool _portaled;

    /// <summary>Initializes a new instance of the <see cref="NavigationMenu"/> class.</summary>
    /// <remarks>The menu keeps its own value, and is closed until a trigger opens it.</remarks>
    public NavigationMenu() : this(Signal<NavigationMenuItem?>(null)) { }

    /// <summary>Initializes a new instance of the <see cref="NavigationMenu"/> class.</summary>
    /// <param name="value">
    /// The signal holding the open item, or <see langword="null"/> while closed: the menu reads and sets it.
    /// </param>
    public NavigationMenu(Signal<NavigationMenuItem?> value)
    {
        _value = value;
        _store = new Popup(_open)
        {
            HoverDelay = TimeSpan.FromMilliseconds(50),
            HoverCloseDelay = TimeSpan.FromMilliseconds(50),
            OpensAtOnceWhileShown = true,
            CrossedTriggersWait = true,
            TakesFocus = true,
            FocusOutAlwaysCloses = true,
            FocusReturn = PopupFocusReturn.UnlessClosedByPointer,
            ClosesOnClickOutside = true,
            PatientClick = true,
            OnChange = Changing,
            InitialFocusTo = static _ => default,
            Inside = IsInside,
            Settled = Settled,
            DefaultCollisionAvoidance = new CollisionAvoidance(FallbackAxisSide: FallbackAxisSide.None),
        };
        _resizing = Ticker(static () => { });
        _list = new Composite { OneTabStop = false, Loop = false };
        _list.Orientation = Iodine.CSUI.Orientation.Horizontal;
        _start = new LateStart(() =>
        {
            _sizeFrame = EveryFrame(_ => SizeTick());
            _sizeFrame.Pause();
            Effect(FollowValue);
        });
    }

    readonly LateStart _start;

    /// <summary>
    /// Gets or initializes the handler asked before the menu opens, moves to another item or closes, with the item it
    /// would show and why.
    /// </summary>
    /// <value>
    /// The handler, given the item (<see langword="null"/> for closed), or <see langword="null"/> for none.
    /// </value>
    /// <remarks>Canceling the details keeps the menu as it is. It isn't asked when the app sets the value itself.</remarks>
    public ChangeHandler<NavigationMenuItem?>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler called once the menu has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the menu opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes how long the pointer rests on a trigger before the menu opens.</summary>
    /// <value>The delay. The default is 50 ms.</value>
    /// <remarks>Once the popup shows, it moves to another trigger at once.</remarks>
    public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Gets or initializes how long after the pointer leaves a menu it opened the menu closes.</summary>
    /// <value>The delay. The default is 50 ms.</value>
    public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Gets or initializes which way the triggers run.</summary>
    /// <value>The orientation. The default is <see cref="Iodine.CSUI.Orientation.Horizontal"/>.</value>
    /// <remarks>
    /// Across, the arrow keys along the list move between the triggers and Down opens a trigger's panel; down, Down
    /// moves and Right (Left, right to left) opens.
    /// </remarks>
    public Orientation Orientation { get => _list.Orientation!.Value; init => _list.Orientation = value; }

    /// <summary>Gets or initializes which way the layout reads, for the arrow keys.</summary>
    /// <value>The reading direction. The default is <see cref="UI.ReadingDirection"/> where the menu is made.</value>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>Gets or initializes the menu this one is nested in, in one of its panels.</summary>
    /// <value>The parent menu, or <see langword="null"/> for a menu of its own.</value>
    /// <remarks>
    /// A nested menu's root is a plain container rather than a landmark, its triggers open on the pointer, a click,
    /// Enter or Space (no arrow key), and the arrows along its list go on past its ends. Its popup, if it has a portal,
    /// is placed with the room to flip to the other end, and closes as the parent closes or moves, for the same reason;
    /// one without a portal keeps its value. A link that closes it closes the parent too.
    /// </remarks>
    public NavigationMenu? Parent
    {
        get => _parent;
        init
        {
            if (value is null)
            {
                return;
            }

            _parent = value;
            _store.DefaultCollisionAvoidance = new CollisionAvoidance(FallbackAxisSide: FallbackAxisSide.End);
            Effect(ParentMoved);
        }
    }

    /// <summary>Gets a value indicating whether the menu is nested in another menu's panel.</summary>
    /// <value><see langword="true"/> if it has a <see cref="Parent"/>; otherwise, <see langword="false"/>.</value>
    public bool Nested => _parent is not null;

    /// <summary>Gets the open item.</summary>
    /// <value>The item whose panel shows, or <see langword="null"/> while the menu is closed.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public NavigationMenuItem? Value => _value.Value;

    /// <summary>Gets a value indicating whether the menu is open.</summary>
    /// <value><see langword="true"/> if it is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public bool Open => _store.Open;

    /// <summary>Gets where the popup is in opening or closing.</summary>
    /// <value>The popup's transition status.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets why the menu opened, moved or closed without its transition, if it did.</summary>
    /// <value>The reason, or <see cref="PopupInstant.None"/> when its transitions played.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public PopupInstant Instant => _store.Instant;

    /// <summary>Gets what last opened, moved or closed the menu.</summary>
    /// <value>The reason for the last change.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets the trigger the menu is open on, or was last open on while it closes.</summary>
    /// <value>The trigger.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets which way the open item's trigger lies from the one before it, for panels that slide in from that side.</summary>
    /// <value>
    /// <c>Left</c> or <c>Right</c> along a row, <c>Up</c> or <c>Down</c> along a column, or <c>None</c> when the menu
    /// opened from closed.
    /// </value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public ActivationDirection ActivationDirection => _direction.Value;

    /// <summary>
    /// Gets where the popup was placed: the side and alignment it took, the room it has, and its arrow and transform
    /// origin.
    /// </summary>
    /// <value>The placement.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets the open trigger's box in the window, as the popup was last placed against it.</summary>
    /// <value>The box, in window coordinates.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public Bounds AnchorBounds => _store.AnchorBox;

    /// <summary>Makes a node the menu's root, which holds everything else.</summary>
    /// <param name="node">The root.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds <see cref="NodeStates.Open"/> while the menu is open. It is a navigation landmark to assistive
    /// technology, or, nested, a plain container holding <see cref="NodeStates.Nested"/>.
    /// </remarks>
    public Node Root(Node node)
    {
        _start.Ensure();
        _root = node;
        node.State(NodeStates.Open, () => _store.Open);
        return _parent is null ? node.Role(Role.Navigation) : node.State(NodeStates.Nested);
    }

    /// <summary>Makes a node the list of items: a list to assistive technology.</summary>
    /// <param name="node">The list.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The arrow keys along it move between its triggers and links, disabled ones included, stopping at the ends (going
    /// on, nested); each is a Tab stop of its own. The arrows along it are the list's, even past its ends: they don't
    /// scroll what holds it.
    /// </remarks>
    public Node List(Node node)
    {
        _start.Ensure();
        node.Role(Role.List);
        if (_parent is null)
        {
            node.OnKeyDown(StopAtEnds);
        }

        return _list.Root(node);
    }

    bool StopAtEnds(KeyDownEvent k)
    {
        if (k.Modifiers != 0 || !(_list.IsForward(k.Key) || _list.IsBackward(k.Key)))
        {
            return false;
        }

        return _list.Has(_root.IsAlive ? _root.FocusedInWindow() : default);
    }

    /// <summary>Makes an item of the list: a trigger and the panel it opens, or a link.</summary>
    /// <param name="content">
    /// The function that builds the item's panel, or <see langword="null"/> for an item that holds a link.
    /// </param>
    /// <param name="keepMounted">
    /// Whether to build the panel once and hide it while it doesn't show, rather than build it each time it shows.
    /// </param>
    /// <returns>The item. Give its <see cref="NavigationMenuItem.Root"/> a node in the list.</returns>
    /// <remarks>
    /// With <paramref name="content"/>, the item's <see cref="NavigationMenuItem.Trigger"/> opens a panel that builds
    /// into the <see cref="Viewport"/> while it shows.
    /// </remarks>
    public NavigationMenuItem Item(Func<Node>? content = null, bool keepMounted = false)
    {
        var item = new NavigationMenuItem(this, content, keepMounted);
        _items.Add(item);
        if (content is not null && _viewport.IsAlive)
        {
            AddPanel(_viewport, item);
        }

        return item;
    }

    /// <summary>Makes a node a link: a link to assistive technology that Enter follows.</summary>
    /// <param name="node">The link.</param>
    /// <param name="onClick">What following it does: going there, or <see langword="null"/> for nothing.</param>
    /// <param name="active">
    /// A function, read as a signal, that says whether the link is to the page the app is on (the current page, to
    /// assistive technology), or <see langword="null"/> if it never is.
    /// </param>
    /// <param name="closeOnClick">Whether following it closes the menu, and every menu it is nested in.</param>
    /// <returns>The node.</returns>
    /// <remarks>In a panel, the arrow keys move between its links, every way, round from the last to the first.</remarks>
    public Node Link(Node node, Action<ClickEvent>? onClick = null, Func<bool>? active = null, bool closeOnClick = false)
    {
        node.Role(Role.Link);
        if (active is not null)
        {
            node.Current(active);
        }

        if (closeOnClick)
        {
            node.OnClick(e =>
            {
                onClick?.Invoke(e);
                for (var m = this; m is not null; m = m._parent)
                {
                    m.Close(ChangeDetails.From(e, ChangeReason.LinkPress));
                }
            });
        }
        else if (onClick is not null)
        {
            node.OnClick(onClick);
        }
        else
        {
            node.Focusable();
        }

        (_building?.Group ?? _list).Item(node);
        return node;
    }

    /// <summary>
    /// Makes the node where the popup lives in the tree: a node taking no space that holds what
    /// <paramref name="build"/> makes while the menu is open or closing.
    /// </summary>
    /// <param name="build">The function that builds the popup's positioner and what it holds.</param>
    /// <param name="keepMounted">Whether to build it once and hide it while closed, rather than build it each time it opens.</param>
    /// <returns>The portal's node.</returns>
    /// <remarks>
    /// Place it in the <see cref="Root"/>, after the list. Tab reaches it right after the trigger it is open on, wherever
    /// it sits.
    /// </remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        _start.Ensure();
        _portaled = true;
        var host = _store.Portal(build, keepMounted);
        _host = host;
        host.Bind(() => _store.ActiveTrigger, static (h, t) => h.TabOrderAfter(t));
        return host;
    }

    /// <summary>Makes a node the box placed against the open trigger, kept in the window and drawn above everything.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">How to place it, or <see langword="null"/> for below the trigger, centered.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds <see cref="NodeStates.Open"/> and <see cref="NodeStates.Instant"/>, and lets the pointer through while
    /// closing. While the popup changes size it is the size the popup is going to, so it is placed where the popup ends
    /// up; the popup keeps to its edge nearest the trigger as it grows.
    /// </remarks>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        _positioner = node;
        _store.Positioner(node, options);
        node.FlexCol();
        node.Bind(() => _store.Placement.PhysicalSide, static (n, side) =>
        {
            ref var s = ref n.StyleRef;
            s.JustifyContent = side == Side.Top ? Justify.End : Justify.Start;
            s.AlignItems = side == Side.Left ? Align.End : Align.Start;
        });
        node.Bind(() => _positionerSize.Value, static (n, size) => Size(n, size, true, true));
        return node;
    }

    /// <summary>Makes a node the popup's surface: a navigation landmark, focusable but not a Tab stop.</summary>
    /// <param name="node">The surface.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>It holds <see cref="NodeStates.Open"/>, <see cref="NodeStates.Instant"/>, <see cref="NodeStates.Starting"/>
    /// and <see cref="NodeStates.Ending"/>.</para>
    /// <para>Moving from one panel to another it is held at the size it had and then given the next panel's, for a
    /// transition on its width and height to move between them; it goes back to its content's size once that has run.
    /// A panel whose content changes size while it shows moves it the same way, except within 100 milliseconds of the
    /// window changing size, when it follows at once. A width or height of its own is left alone. It doesn't shrink in
    /// its positioner: held bigger, it overflows it.</para>
    /// </remarks>
    public Node Popup(Node node)
    {
        _start.Ensure();
        _popup = node;
        bool width = node.Style.Width.Kind == LengthKind.Auto, height = node.Style.Height.Kind == LengthKind.Auto;
        _store.Surface(node, Role.Navigation);
        node.StyleRef.FlexShrink = 0;
        node.Bind(() => _popupSize.Value, (n, size) => Size(n, size, width, height));
        node.Bind(() => node.BoundsIn(node), (_, box) => Laid(box));
        OnCleanup(() => { if (_popup == node) { _popup = default; } });
        return node;
    }

    /// <summary>
    /// Makes a node the box the panels show in: inside the popup, or, for a menu without a portal, in place.
    /// </summary>
    /// <param name="node">The viewport.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// In place it hears the pointer for the menu, and Tab reaches it right after the trigger it is open on; the pointer
    /// crossing other triggers on its way there doesn't move the menu. The menu then has no closing of its own on Escape,
    /// a click outside, focus leaving or the pointer leaving.
    /// </remarks>
    public Node Viewport(Node node)
    {
        _start.Ensure();
        _viewport = node;
        if (!_portaled)
        {
            _store.HoverCloses = false;
            _store.IgnoreOutsidePress = true;
            _store.CorridorTarget = node;
            node.OnWindowPointer(_store.Pointer);
            node.Bind(() => _store.ActiveTrigger, static (v, t) => v.TabOrderAfter(t));
        }
        foreach (var item in _items)
        {
            if (item.Build is not null)
            {
                AddPanel(node, item);
            }
        }

        OnCleanup(() => { if (_viewport == node) { _viewport = default; } });
        return node;
    }

    /// <summary>Makes a node an arrow pointing at the open trigger.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is placed as a tooltip's is; see <see cref="Tooltip.Arrow"/>.</remarks>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Makes a node a backdrop that covers the window under the popup while it shows.</summary>
    /// <param name="node">The backdrop.</param>
    /// <returns>The node.</returns>
    /// <remarks>A click on it is a click outside. It lets the pointer through while the pointer opened the menu.</remarks>
    public Node Backdrop(Node node) => _store.Backdrop(node, () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>Opens the menu from code on an item, or closes it, as the app's own action.</summary>
    /// <param name="item">The item to open it on, or <see langword="null"/> to close it.</param>
    /// <remarks>An item whose trigger isn't made yet does nothing.</remarks>
    public void Show(NavigationMenuItem? item)
    {
        if (item is null)
        {
            Close(new ChangeDetails(ChangeReason.ImperativeAction));
        }
        else if (item.TriggerNode.IsAlive)
        {
            _store.Request(true, new ChangeDetails(ChangeReason.ImperativeAction, trigger: item.TriggerNode));
        }
    }

    /// <summary>Closes the menu from code, as the app's own action.</summary>
    public void Close() => Close(new ChangeDetails(ChangeReason.ImperativeAction));

    void Close(ChangeDetails d) => _store.Request(false, ref d);

    internal NavigationMenuItem? ActiveItem => _value.Value;

    internal bool IsOpenOn(NavigationMenuItem item) => _store.Open && _value.Value == item;

    internal Node Trigger(NavigationMenuItem item, Node node, Func<bool>? disabled)
    {
        _start.Ensure();
        var t = _store.AddTrigger(node);
        t.OpensOnHover = true;
        t.Disabled = disabled;
        t.Delay = Delay;
        t.CloseDelay = CloseDelay;
        item.Entry = t;
        item.TriggerNode = node;
        node.Role(Role.Button).Expanded(() => _store.OpenOn(t)).Controls(() => IsOpenOn(item) ? item.PanelNode.Value : default);
        node.OnClick(e => _store.Press(t, in e));
        node.OnKeyDown(k => TriggerKey(t, k));
        (_building?.Group ?? _list).Item(node, disabled, focusableWhenDisabled: true);
        Parts.Button(node, disabled, focusableWhenDisabled: true, inGroup: true);
        using (UntrackScope())
        {
            if (_value.Peek() == item && !_store.OpenOnNow(t))
            {
                FollowValue();
            }
        }

        return node;
    }

    bool TriggerKey(PopupTrigger t, KeyDownEvent k)
    {
        if (k.Modifiers != 0 || _parent is not null)
        {
            return false;
        }

        bool across = Orientation != Iodine.CSUI.Orientation.Vertical;
        bool open = across ? k.Key == Key.Down : k.Key == (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right);
        if (!open)
        {
            return false;
        }

        if (t.IsDisabled)
        {
            return true;
        }

        if (!_store.OpenOnNow(t))
        {
            var d = ChangeDetails.From(k, ChangeReason.ListNavigation, t.Node);
            _store.Request(true, ref d);
        }
        return true;
    }

    NavigationMenuItem? ItemOf(Node trigger)
    {
        if (!trigger.IsAlive)
        {
            return null;
        }

        foreach (var item in _items)
        {
            if (item.TriggerNode == trigger)
            {
                return item;
            }
        }

        return null;
    }

    void AddPanel(Node viewport, NavigationMenuItem item)
    {
        var presence = item.Presence;
        Node Make()
        {
            var was = _building;
            _building = item;
            item.Group = new Composite { OneTabStop = false, Loop = true };
            Node node;
            try { node = item.Build!(); }
            finally { _building = was; }
            item.Group.Root(node);
            item.PanelNode.Value = node;
            node.State(NodeStates.Open, () => IsOpenOn(item));
            node.Bind(() => presence.Status == TransitionStatus.Ending && !IsOpenOn(item), static (n, leaving) =>
            {
                ref var s = ref n.StyleRef;
                s.Position = leaving ? Position.Absolute : Position.Relative;
                s.Inset.Top = leaving ? 0 : float.NaN;
                n.Start(leaving ? 0 : float.NaN);
                n.Inert(leaving);
            });
            return presence.Part(node);
        }
        if (item.KeepMounted)
        {
            viewport.Child(Make().PartHidden(() => !presence.Mounted));
        }
        else
        {
            viewport.Show(() => presence.Mounted, Make);
        }
    }

    bool IsInside(Node to) => _root.IsAlive && _root.Contains(to) || _host.IsAlive && _host.Contains(to);

    void Changing(bool open, ref ChangeDetails d)
    {
        var item = open ? ItemOf(d.Trigger) : null;
        if (_syncing)
        {
            return;
        }

        using (UntrackScope())
        {
            if (item == _value.Peek() && open == _store.IsOpenNow)
            {
                return;
            }

            OnChange?.Invoke(item, ref d);
            if (d.IsCanceled)
            {
                return;
            }

            Prepare(item, d.Reason);
            _syncing = true;
            try { _value.Value = item; }
            finally { _syncing = false; }
        }
    }

    void FollowValue()
    {
        var item = _value.Value;
        using (UntrackScope())
        {
            if (_syncing)
            {
                return;
            }

            bool open = _store.IsOpenNow;
            if (open ? item == ItemOf(_store.ActiveTriggerNow) : item is null)
            {
                return;
            }

            if (item is not null && !item.TriggerNode.IsAlive)
            {
                return;
            }

            Prepare(item, ChangeReason.None);
            _syncing = true;
            try
            {
                var d = new ChangeDetails(ChangeReason.None, trigger: item?.TriggerNode ?? default);
                _store.Request(item is not null, ref d);
            }
            finally { _syncing = false; }
        }
    }

    void ParentMoved()
    {
        _ = _parent!._value.Value;
        using (UntrackScope())
        {
            if (_portaled && _store.IsOpenNow)
            {
                Close(new ChangeDetails(_parent._changing));
            }
        }
    }

    void Prepare(NavigationMenuItem? to, ChangeReason reason)
    {
        _changing = reason;
        var from = _store.IsOpenNow ? ItemOf(_store.ActiveTriggerNow) : null;
        if (to is null)
        {
            _direction.Value = ActivationDirection.None;
            Freeze();
            return;
        }
        _direction.Value = from is null ? ActivationDirection.None : DirectionBetween(from, to);
        if (_store.Mounted && from != to)
        {
            StartMeasuring();
        }
    }

    ActivationDirection DirectionBetween(NavigationMenuItem from, NavigationMenuItem to)
    {
        var a = from.TriggerNode;
        var b = to.TriggerNode;
        var now = _direction.Peek();
        if (!a.IsAlive || !b.IsAlive || !_root.IsAlive)
        {
            return now;
        }

        var pa = _root.ToLocal(a.ToWindow(Point.Zero));
        var pb = _root.ToLocal(b.ToWindow(Point.Zero));
        if (Orientation == Iodine.CSUI.Orientation.Vertical)
        {
            return pb.Y < pa.Y ? ActivationDirection.Up : pb.Y > pa.Y ? ActivationDirection.Down : now;
        }

        return pb.X < pa.X ? ActivationDirection.Left : pb.X > pa.X ? ActivationDirection.Right : now;
    }

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        Release();
        _remembered = default;
    }

    enum Sizing : byte { Free, Measuring, Held, Moving }

    static readonly Size AutoSize = new(float.NaN, float.NaN);
    readonly Signal<Size> _popupSize = Signal(AutoSize), _positionerSize = Signal(AutoSize);
    FrameCallback _sizeFrame = null!;
    readonly Ticker _resizing;
    Sizing _sizing;
    Size _current, _measured, _held, _remembered, _window;
    long _sizedAt;

    static void Size(Node n, Size size, bool width, bool height)
    {
        ref var s = ref n.StyleRef;
        if (width)
        {
            s.Width = float.IsNaN(size.Width) ? Length.Auto : Length.Px(size.Width);
        }

        if (height)
        {
            s.Height = float.IsNaN(size.Height) ? Length.Auto : Length.Px(size.Height);
        }
    }

    void StartMeasuring()
    {
        if (!_popup.IsAlive)
        {
            return;
        }

        var box = _popup.Layout;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        _current = new Size(box.Width, box.Height);
        _sizing = Sizing.Measuring;
        _sizedAt = FramesRun;
        using (BatchScope())
        {
            _popupSize.Value = AutoSize;
            _positionerSize.Value = AutoSize;
        }
        _sizeFrame.Resume();
    }

    void Laid(Bounds box)
    {
        var size = new Size(box.Width, box.Height);
        var window = _popup.IsAlive ? _popup.WindowBounds().Window : default;
        if (window != _window)
        {
            if (_window.Width > 0)
            {
                _resizing.Start(TimeSpan.FromMilliseconds(100));
            }

            _window = window;
        }

        if (_sizing == Sizing.Free && size.Width > 0 && size.Height > 0 && _remembered.Width > 0 && !_resizing.IsRunning
            && (MathF.Abs(size.Width - _remembered.Width) > 0.5f || MathF.Abs(size.Height - _remembered.Height) > 0.5f) && ShowingStill())
        {
            Follow(size);
            return;
        }

        if (_sizing == Sizing.Measuring && FramesRun == _sizedAt)
        {
            _measured = new Size(size.Width > 0 ? size.Width : _remembered.Width, size.Height > 0 ? size.Height : _remembered.Height);
            var p = _positioner.IsAlive ? _positioner.Layout : default;
            _held = p.Width > 0 && p.Height > 0 ? new Size(p.Width, p.Height) : _measured;
            _sizing = Sizing.Held;
            using (BatchScope())
            {
                _popupSize.Value = _current;
                _positionerSize.Value = _held;
            }
            return;
        }
        if (size.Width > 0 && size.Height > 0)
        {
            _remembered = size;
        }
    }

    bool ShowingStill()
    {
        using (UntrackScope())
        {
            return _store.IsOpenNow && _store.Status == TransitionStatus.None;
        }
    }

    void Follow(Size size)
    {
        _current = _remembered;
        _measured = size;
        var p = _positioner.IsAlive ? _positioner.Layout : default;
        _held = p.Width > 0 && p.Height > 0 ? new Size(p.Width, p.Height) : size;
        _remembered = size;
        _sizing = Sizing.Held;
        _sizedAt = FramesRun;
        using (BatchScope())
        {
            _popupSize.Value = _current;
            _positionerSize.Value = _held;
        }

        _sizeFrame.Resume();
    }

    void SizeTick()
    {
        if (FramesRun <= _sizedAt)
        {
            return;
        }

        switch (_sizing)
        {
            case Sizing.Held:
                _sizing = Sizing.Moving;
                _sizedAt = FramesRun;
                _popupSize.Value = _measured;
                return;
            case Sizing.Moving when _popup.IsAlive && _popup.IsTransitioning():
                return;
            default:
                Release();
                return;
        }
    }

    void Release()
    {
        _sizing = Sizing.Free;
        _sizeFrame.Pause();
        using (BatchScope())
        {
            _popupSize.Value = AutoSize;
            _positionerSize.Value = AutoSize;
        }
    }

    void Freeze()
    {
        _sizing = Sizing.Free;
        _sizeFrame.Pause();
        if (!_popup.IsAlive)
        {
            return;
        }

        var box = _popup.Layout;
        var p = _positioner.IsAlive ? _positioner.Layout : default;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        using (BatchScope())
        {
            _popupSize.Value = new Size(box.Width, box.Height);
            if (p.Width > 0 && p.Height > 0)
            {
                _positionerSize.Value = new Size(p.Width, p.Height);
            }
        }
    }
}

/// <summary>
/// An item of a <see cref="NavigationMenu"/>'s list: a trigger and the panel it opens, or a link.
/// </summary>
/// <remarks>Made by <see cref="NavigationMenu.Item"/>. It is also the menu's value while its panel shows.</remarks>
public sealed class NavigationMenuItem
{
    internal readonly NavigationMenu Menu;
    internal readonly Func<Node>? Build;
    internal readonly bool KeepMounted;
    internal readonly Presence Presence;
    internal PopupTrigger? Entry;
    internal Node TriggerNode;
    internal readonly Signal<Node> PanelNode = Signal<Node>(default);
    internal Composite? Group;

    internal NavigationMenuItem(NavigationMenu menu, Func<Node>? build, bool keepMounted)
    {
        Menu = menu;
        Build = build;
        KeepMounted = keepMounted;
        Presence = new Presence(() => menu.IsOpenOn(this));
    }

    /// <summary>Gets a value indicating whether the item's panel is the one the menu shows.</summary>
    /// <value><see langword="true"/> if its panel shows; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public bool IsActive => Menu.IsOpenOn(this);

    /// <summary>Gets where the item's panel is in showing or leaving.</summary>
    /// <value>The panel's transition status.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public TransitionStatus Status => Presence.Status;

    /// <summary>Makes a node the item: an item of the list to assistive technology, holding its trigger or link.</summary>
    /// <param name="node">The item.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => node.Role(Role.ListItem);

    /// <summary>Makes a node the item's trigger: a button, expanded while its panel shows.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether the trigger is disabled, or <see langword="null"/> if it never is.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds <see cref="NodeStates.Open"/> while its panel shows. Resting the pointer on it (50 ms; at once while the
    /// popup shows), a click, Enter, Space or Down (not nested) open its panel; a click on it while its panel shows closes
    /// it, unless the pointer opened it less than 500 ms before. A disabled trigger keeps focus and opens nothing.
    /// </remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null) => Menu.Trigger(this, node, disabled);

    /// <summary>Makes a node the trigger's icon, such as a chevron.</summary>
    /// <param name="node">The icon.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is hidden from assistive technology, and holds <see cref="NodeStates.Open"/> while its panel shows.</remarks>
    public Node Icon(Node node) =>
        node.AccessibilityHidden().State(NodeStates.Open, () => Menu.IsOpenOn(this) ? NodeStates.Open : NodeStates.None);
}
