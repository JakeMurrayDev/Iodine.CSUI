using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A site's or an app's main navigation: a row of triggers and links, each trigger opening a panel of links in one popup
/// the triggers share. Resting the pointer on a trigger for 50 ms, clicking it, or Down on it opens its panel; once the
/// popup shows, moving to another trigger moves it there at once, and the popup changes size from one panel to the next.
/// Opening never moves focus: Tab goes from the trigger it is open on into the panel, and from the panel's end on to what
/// follows that trigger. It closes on Escape, a click outside, focus leaving the menu, the pointer leaving a menu it
/// opened, or a link that says so.
/// <para>A menu made with <see cref="Parent"/> is nested in a panel of that one. With a <see cref="Portal"/> of its own
/// it opens its popup beside its trigger, closing on its own as the top menu does and with its parent; without one, its
/// <see cref="Viewport"/> sits in the parent's panel and shows its panels there, opened by the pointer or a click and
/// kept while the parent closes, the parent closing for it.</para>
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
public sealed class NavigationMenu
{
    readonly Popup _store;
    readonly Signal<bool> _open = Signal(false);
    readonly Signal<NavigationMenuItem?> _value;
    readonly Signal<ActivationDirection> _direction = Signal(ActivationDirection.None);
    readonly Composite _list;
    readonly List<NavigationMenuItem> _items = new();
    Node _root, _host, _positioner, _popup, _viewport;
    NavigationMenuItem? _building;   // whose panel is being built: links made now join its arrow-key group
    bool _syncing;                   // the value is being written from here, or the app's write is being carried out
    NavigationMenu? _parent;
    ChangeReason _changing;          // why the value is changing, for a nested popup that closes with it
    bool _portaled;                  // it has a portal of its own; without, its panels show in a viewport in place

    /// <summary>A menu that keeps its own value: closed until a trigger opens it.</summary>
    public NavigationMenu() : this(Signal<NavigationMenuItem?>(null)) { }

    /// <summary>A menu whose value is <paramref name="value"/>: the open item, or null while closed. It reads and sets that signal.</summary>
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
            InitialFocusTo = static _ => default,   // opening never moves focus
            Inside = IsInside,
            Settled = Settled,
            DefaultCollisionAvoidance = new CollisionAvoidance(FallbackAxisSide: FallbackAxisSide.None),
        };
        _list = new Composite { OneTabStop = false, Loop = false };
        _list.Orientation = Iodine.CSUI.Orientation.Horizontal;
        _sizeFrame = EveryFrame(_ => SizeTick());
        _sizeFrame.Pause();
        Effect(FollowValue);
    }

    // ------------------------------------------------------------------ options

    /// <summary>
    /// Asked before it opens, moves to another item or closes, with the item it would show (null: closed) and why.
    /// Cancel to keep it as it is. Not asked when the app sets the value itself.
    /// </summary>
    public ChangeHandler<NavigationMenuItem?>? OnChange { get; init; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>How long the pointer rests on a trigger before the menu opens: 50 ms. Once the popup shows, it moves at once.</summary>
    public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>How long after the pointer leaves a menu it opened the menu closes: 50 ms.</summary>
    public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Which way the triggers run: across (the default), the arrow keys along it moving between them and Down opening a
    /// trigger's panel; or down, Down moving and Right (Left right to left) opening.
    /// </summary>
    public Orientation Orientation { get => _list.Orientation!.Value; init => _list.Orientation = value; }

    /// <summary>The reading direction, for the arrow keys; by default <see cref="UI.ReadingDirection"/> where the menu is made.</summary>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>
    /// Make it a menu nested in a panel of <paramref name="value"/>: its root is a plain container rather than a landmark,
    /// its triggers open on the pointer, a click, Enter or Space (no arrow key), and the arrows along its list go on past
    /// its ends. Its popup, if it has a portal, is placed with the room to flip to the other end, and closes as the parent
    /// closes or moves; a link that closes it closes the parent too.
    /// </summary>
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

    /// <summary>Whether it is nested in another menu's panel.</summary>
    public bool Nested => _parent is not null;

    // ------------------------------------------------------------------ state

    /// <summary>The open item, or null while closed. Read as a signal.</summary>
    public NavigationMenuItem? Value => _value.Value;

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>Why it opened, moved or closed without its transition, if it did. Read as a signal.</summary>
    public PopupInstant Instant => _store.Instant;

    /// <summary>What last opened, moved or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>
    /// Which way the open item's trigger lies from the one before it: Left or Right along a row, Up or Down along a
    /// column, None when it opened from closed. For panels that slide in from that side. Read as a signal.
    /// </summary>
    public ActivationDirection ActivationDirection => _direction.Value;

    /// <summary>Where it was placed: the side and alignment it took, the room it has, its arrow and transform origin. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>The open trigger's box in the window, as last placed against. Read as a signal.</summary>
    public Bounds AnchorBounds => _store.AnchorBox;

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// Make <paramref name="node"/> the menu's root, holding everything else and Open while it is open: a navigation
    /// landmark to assistive technology, or, nested, a plain container holding Nested.
    /// </summary>
    public Node Root(Node node)
    {
        _root = node;
        node.State(NodeStates.Open, () => _store.Open);
        return _parent is null ? node.Role(Role.Navigation) : node.State(NodeStates.Nested);
    }

    /// <summary>
    /// Make <paramref name="node"/> the list of items: a list to assistive technology. The arrow keys along it move
    /// between its triggers and links, disabled ones included, stopping at the ends (going on, nested); each is a Tab
    /// stop of its own.
    /// </summary>
    public Node List(Node node)
    {
        node.Role(Role.List);
        if (_parent is null)
        {
            node.OnKeyDown(StopAtEnds);   // added before the group's handler, so it runs after it
        }

        return _list.Root(node);
    }

    // The arrows along the list are the list's, even past its ends: they don't scroll what holds it.
    bool StopAtEnds(KeyDownEvent k)
    {
        if (k.Modifiers != 0 || !(_list.IsForward(k.Key) || _list.IsBackward(k.Key)))
        {
            return false;
        }

        return _list.Has(_root.IsAlive ? _root.FocusedInWindow() : default);
    }

    /// <summary>
    /// An item of the list. With <paramref name="content"/>, its <see cref="NavigationMenuItem.Trigger"/> opens a panel
    /// that builds into the <see cref="Viewport"/> while it shows (or once, hidden while it doesn't, with
    /// <paramref name="keepMounted"/>); without, it holds a link.
    /// </summary>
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

    /// <summary>
    /// Make <paramref name="node"/> a link: a link to assistive technology that Enter follows, with
    /// <paramref name="onClick"/> to go there. <paramref name="active"/> marks the page the app is on (the current page,
    /// to assistive technology). <paramref name="closeOnClick"/> closes the menu as it is followed, and every menu it is
    /// nested in. In a panel, the arrow
    /// keys move between its links, every way, round from the last to the first.
    /// </summary>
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
                for (var m = this; m is not null; m = m._parent)   // this menu, then each it is nested in
                {
                    m.Close(ChangeDetails.From(e, ChangeReason.LinkPress));
                }
            });
        }
        else if (onClick is not null)
        {
            node.OnClick(onClick);   // the app's own handler, nothing wrapped round it
        }
        else
        {
            node.Focusable();
        }

        (_building?.Group ?? _list).Item(node);
        return node;
    }

    /// <summary>
    /// Where the popup lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while it
    /// is open or closing. Place it in the <see cref="Root"/>, after the list. Tab reaches it right after the trigger it is
    /// open on, wherever it sits. <paramref name="keepMounted"/> builds it once and hides it while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        _portaled = true;   // before the popup builds it: a viewport made now is the popup's
        var host = _store.Portal(build, keepMounted);
        _host = host;
        host.Bind(() => _store.ActiveTrigger, static (h, t) => h.TabOrderAfter(t));
        return host;
    }

    /// <summary>
    /// Make <paramref name="node"/> the box placed against the open trigger: below it and centred unless
    /// <paramref name="options"/> say otherwise, kept in the window, drawn above everything. It holds Open and Instant,
    /// and lets the pointer through while closing. While the popup changes size it is the size the popup is going to,
    /// so it is placed where it ends up; the popup keeps to its edge nearest the trigger as it grows.
    /// </summary>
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

    /// <summary>
    /// Make <paramref name="node"/> the popup's surface: a navigation landmark, focusable but not a Tab stop, holding
    /// Open, Instant, Starting and Ending. Moving from one panel to another it is held at the size it had and then given
    /// the next panel's, for a transition on its width and height to move between them; it goes back to its content's
    /// size once that has run. A width or height of its own is left alone.
    /// </summary>
    public Node Popup(Node node)
    {
        _popup = node;
        bool width = node.Style.Width.Kind == LengthKind.Auto, height = node.Style.Height.Kind == LengthKind.Auto;
        _store.Surface(node, Role.Navigation);
        node.StyleRef.FlexShrink = 0;   // held bigger than its positioner, it overflows it rather than shrinking
        node.Bind(() => _popupSize.Value, (n, size) => Size(n, size, width, height));
        node.Bind(() => node.BoundsIn(node), (_, box) => Laid(box));
        OnCleanup(() => { if (_popup == node) { _popup = default; } });
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> the box the panels show in: inside the popup, or, for a menu without a portal, in
    /// place. In place it hears the pointer for the menu, and Tab reaches it right after the trigger it is open on; the
    /// menu then has no closing of its own on Escape, a click outside, focus leaving or the pointer leaving.
    /// </summary>
    public Node Viewport(Node node)
    {
        _viewport = node;
        if (!_portaled)
        {
            _store.HoverCloses = false;
            _store.IgnoreOutsidePress = true;
            _store.CorridorTarget = node;   // the pointer crossing other triggers on its way here doesn't move it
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

    /// <summary>Make <paramref name="node"/> an arrow pointing at the open trigger (see <see cref="Tooltip.Arrow"/>).</summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>
    /// Make <paramref name="node"/> a backdrop: it covers the window under the popup while it shows, a click on it being a
    /// click outside. It lets the pointer through while the pointer opened the menu.
    /// </summary>
    public Node Backdrop(Node node) => _store.Backdrop(node, () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>Open it from code on <paramref name="item"/>, or close it with null, as the app's own action.</summary>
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

    /// <summary>Close it from code, as the app's own action.</summary>
    public void Close() => Close(new ChangeDetails(ChangeReason.ImperativeAction));

    void Close(ChangeDetails d) => _store.Request(false, ref d);

    // ------------------------------------------------------------------ items

    internal NavigationMenuItem? ActiveItem => _value.Value;

    internal bool IsOpenOn(NavigationMenuItem item) => _store.Open && _value.Value == item;

    internal Node Trigger(NavigationMenuItem item, Node node, Func<bool>? disabled)
    {
        var t = _store.AddTrigger(node);
        t.OpensOnHover = true;
        t.Disabled = disabled;
        t.Delay = Delay;
        t.CloseDelay = CloseDelay;
        item.Entry = t;
        item.TriggerNode = node;
        node.Role(Role.Button).Expanded(() => _store.OpenOn(t));
        node.OnClick(e => _store.Press(t, in e));
        node.OnKeyDown(k => TriggerKey(t, k));
        (_building?.Group ?? _list).Item(node, disabled, focusableWhenDisabled: true);
        Parts.Button(node, disabled, focusableWhenDisabled: true, inGroup: true);
        // Opened from code on this item before its trigger was made, or kept open on it while a parent's panel was away
        // and built again: it opens, or stays open, on this one.
        using (UntrackScope())
        {
            if (_value.Peek() == item && !_store.OpenOnNow(t))
            {
                FollowValue();
            }
        }

        return node;
    }

    // Down (across) or the arrow toward the reading direction's end (down) opens the trigger's panel; focus stays.
    bool TriggerKey(PopupTrigger t, KeyDownEvent k)
    {
        if (k.Modifiers != 0 || _parent is not null)
        {
            return false;   // a nested trigger has no arrow to open it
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

    // A panel in the viewport: built while its item shows or animates out, or once with keepMounted, hidden while it
    // doesn't show. Leaving, it lies over the next panel at the viewport's corner, out of the layout and inert (the
    // pointer, Tab and assistive technology pass it by), until its transitions have run.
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
            node.State(NodeStates.Open, () => IsOpenOn(item));
            // Leaving: ending and no longer the one shown (one shown again keeps Ending a frame, and is not leaving).
            node.Bind(() => presence.Status == TransitionStatus.Ending && !IsOpenOn(item), static (n, leaving) =>
            {
                ref var s = ref n.StyleRef;
                s.Position = leaving ? Position.Absolute : Position.Relative;
                s.Inset.Left = leaving ? 0 : float.NaN;
                s.Inset.Top = leaving ? 0 : float.NaN;
                n.Inert(leaving);
            });
            return presence.Part(node);
        }
        if (item.KeepMounted)
        {
            viewport.Child(Make().Hidden(() => !presence.Mounted));
        }
        else
        {
            viewport.Show(() => presence.Mounted, Make);
        }
    }

    // ------------------------------------------------------------------ the value

    bool IsInside(Node to) => _root.IsAlive && _root.Contains(to) || _host.IsAlive && _host.Contains(to);

    // Asked by the popup before it opens, moves or closes: the app's handler (unless nothing would change, or the app is
    // the one changing it), then the value, the direction and the size follow.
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
                return;   // a press keeping it open: nothing to tell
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

    // The app set the value: open, move or close to match, asking no one.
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
                return;   // its trigger isn't made yet: it opens then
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

    // A nested popup closes as the menu it is nested in closes or moves, for the same reason; one in place keeps its value.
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

    // Before the change: which way the new trigger lies, and the popup's size, from what shows now.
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
            StartMeasuring();   // moving, or opening again as it closes
        }
    }

    ActivationDirection DirectionBetween(NavigationMenuItem from, NavigationMenuItem to)
    {
        var a = from.TriggerNode;
        var b = to.TriggerNode;
        var now = _direction.Peek();
        if (!a.IsAlive || !b.IsAlive)
        {
            return now;
        }

        var pa = a.WindowPosition;
        var pb = b.WindowPosition;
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

    // ------------------------------------------------------------------ the popup's size between panels

    // Moving to another panel: the popup is laid out at what the new panel needs (measuring), and in the same frame held
    // at the size it showed, the positioner given the new size (held); a frame later the popup is given the new size, for
    // its transition to move to (moving); once that has run, both go back to their content's size (free). Closing holds
    // both where they are, so the panel leaving doesn't collapse them.
    enum Sizing : byte { Free, Measuring, Held, Moving }

    static readonly Size AutoSize = new(float.NaN, float.NaN);
    readonly Signal<Size> _popupSize = Signal(AutoSize), _positionerSize = Signal(AutoSize);
    readonly FrameCallback _sizeFrame;
    Sizing _sizing;
    Size _current, _measured, _held, _remembered;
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
            return;   // nothing shown to move from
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

    // After each layout that changed the popup's size.
    void Laid(Bounds box)
    {
        var size = new Size(box.Width, box.Height);
        if (_sizing == Sizing.Measuring && FramesRun == _sizedAt)
        {
            // What the new panel needs; an axis measured 0 (nothing laid out yet) keeps the size it had.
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
                Release();   // moved, or measured no change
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

    // Closing: held where they are, so the panel leaving doesn't collapse the popup under its exit.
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
/// An item of a <see cref="NavigationMenu"/>'s list, made by <see cref="NavigationMenu.Item"/>: a trigger and the panel it
/// opens, or a link. It is also the menu's value while its panel shows.
/// </summary>
public sealed class NavigationMenuItem
{
    internal readonly NavigationMenu Menu;
    internal readonly Func<Node>? Build;
    internal readonly bool KeepMounted;
    internal readonly Presence Presence;
    internal PopupTrigger? Entry;
    internal Node TriggerNode;
    internal Composite? Group;

    internal NavigationMenuItem(NavigationMenu menu, Func<Node>? build, bool keepMounted)
    {
        Menu = menu;
        Build = build;
        KeepMounted = keepMounted;
        Presence = new Presence(() => menu.IsOpenOn(this));
    }

    /// <summary>Whether its panel is the one the menu shows. Read as a signal.</summary>
    public bool IsActive => Menu.IsOpenOn(this);

    /// <summary>Where its panel is in showing or leaving. Read as a signal.</summary>
    public TransitionStatus Status => Presence.Status;

    /// <summary>Make <paramref name="node"/> the item: an item of the list to assistive technology, holding its trigger or link.</summary>
    public Node Root(Node node) => node.Role(Role.ListItem);

    /// <summary>
    /// Make <paramref name="node"/> the item's trigger: a button, expanded while its panel shows, holding Open then. Resting
    /// the pointer on it (50 ms; at once while the popup shows), a click, Enter, Space or Down (not nested) open its panel; a click on
    /// it while its panel shows closes it, unless the pointer opened it less than 500 ms before. A disabled trigger keeps
    /// focus and opens nothing.
    /// </summary>
    public Node Trigger(Node node, Func<bool>? disabled = null) => Menu.Trigger(this, node, disabled);

    /// <summary>Make <paramref name="node"/> the trigger's icon (a chevron): hidden from assistive technology, holding Open while its panel shows.</summary>
    public Node Icon(Node node) =>
        node.AccessibilityHidden().State(NodeStates.Open, () => Menu.IsOpenOn(this) ? NodeStates.Open : NodeStates.None);
}
