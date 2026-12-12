using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A list of actions opened from a button: an app's "More" menu, a row's actions. Pressing the trigger opens it; the
/// pointer held down from the trigger and let go over an item chooses that item in one gesture. The arrow keys move the
/// highlight through its items (the highlighted item holds focus), Home and End go to the ends, typing jumps to an item
/// by its text, Enter and Space choose. Choosing an item closes the menu and every menu it was opened from, unless the
/// item says not to; Escape closes one level, a press outside closes them all.
/// <para>Opened by a press it holds the window (<see cref="Modal"/>): the pointer reaches nothing but it and its
/// trigger, so the views behind don't scroll, and a press elsewhere only closes it. Focus isn't trapped: Tab leaves it,
/// and closes it. Opened by hover (<c>openOnHover</c>) it holds nothing and leaves focus where it is.</para>
/// <para>A submenu is a menu made with <see cref="Parent"/>: its trigger is an item of the parent, opening it on hover
/// (after 100 ms), the arrow toward its side, Enter or Space; the other arrow, or Escape, closes it again.</para>
/// <code>
/// var menu = new Menu();
/// Div().Children(
///     menu.Trigger(Div().Child(Text("Edit"))),
///     menu.Portal(() => menu.Positioner(Div(), new() { SideOffset = 4 }).Child(
///         menu.Popup(Div().P(4).Children(
///             menu.Item(Div().Child(Text("Cut")), _ => Cut()),
///             menu.Item(Div().Child(Text("Copy")), _ => Copy()),
///             menu.Separator(Div().H(1)),
///             menu.CheckboxItem(Div().Child(Text("Word wrap")), wrap))))));
/// </code>
/// </summary>
public partial class Menu
{
    static readonly TimeSpan ArmAfter = TimeSpan.FromMilliseconds(200), LongPress = TimeSpan.FromMilliseconds(500),
        ReleaseWindow = TimeSpan.FromMilliseconds(500);
    const float LongPressSlop = 10, ReleaseSlop = 1;   // px

    // An item of a menu: what it does when chosen, and the submenu it opens if it is a submenu's trigger.
    internal sealed class Entry(Menu menu, Node node)
    {
        public readonly Menu Menu = menu;
        public readonly Node Node = node;
        public Func<bool>? Disabled;
        public bool CloseOnClick;
        public string? Label, Text;
        public bool Stale, Shown = true;   // Stale: its text is checked again next read; Shown: it matched the filter
        public int At = -1;                // the filter query it was last matched against
        public Action<ClickEvent>? OnClick;
        public Action<ChangeDetails>? Choose;   // a checkbox or radio item: its value changes
        public Menu? Opens;

        // Its click: a method, so it costs only its delegate.
        public void Clicked(ClickEvent click) => Menu.Activate(this, in click);

        public bool IsDisabledNow
        {
            get
            {
                using (UntrackScope())
                {
                    return Disabled is { } d && d();
                }
            }
        }

        // Hidden while the filter's query doesn't match it.
        public bool Hide() => !Menu.Shows(this);
    }

    readonly Popup _store;
    readonly Composite _list;
    readonly Typeahead _typeahead;
    readonly Signal<Node> _highlight = Signal<Node>(default);
    readonly Dictionary<Node, Entry> _items = new();
    readonly Dictionary<Node, Entry>? _tree;   // a root menu: the items of every menu opened from it
    readonly List<Menu> _submenus = new();
    readonly Ticker _armTimer, _lateTimer, _pressTimer, _graceTimer;
    readonly bool _context;
    Menu? _parent;
    Menubar? _bar;
    Node _popup, _trigger, _region;
    Func<bool>? _regionDisabled;
    Orientation _orientation = Iodine.CSUI.Orientation.Vertical;
    List<Node>? _order;          // the items in tree order, as typeahead last gathered them
    bool _openLast;              // a keyboard opening highlights the last item (ArrowUp), not the first
    bool _dragging, _dragStart, _armed, _clickCloses;
    Point _lastMove;
    Node _pointerItem;           // the item the pointer was last over

    // A context menu: where it was opened, whether the press that opened it is still held, and a long press under way.
    Point _at, _pressAt;
    bool _releaseArmed, _late, _pressing;
    [ThreadStatic] static bool s_contextTaken;   // an inner context area took this press: the outer ones leave it

    /// <summary>A menu that keeps its own state, starting open or not.</summary>
    public Menu(bool open = false) : this(Signal(open)) { }

    /// <summary>A menu whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Menu(Signal<bool> open) : this(open, context: false) { }

    private protected Menu(Signal<bool> open, bool context)
    {
        _context = context;
        _store = new Popup(open)
        {
            HoverDelay = TimeSpan.FromMilliseconds(100),
            TakesFocus = true,
            PatientClick = true,
            FocusReturn = PopupFocusReturn.UnlessClosedByPointer,
            FocusBackToPrevious = true,
            Instants = PopupInstants.Menu,
            InitialFocusTo = InitialFocus,
            ModalLayer = Layer,
            Reach = Reach,
            Settled = Settled,
            OnChange = Changing,
            DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Flip, AlignCollision.Shift, FallbackAxisSide.None),
        };
        if (context)
        {
            _store.AnchorsToPoint = true;
            _store.DefaultAlign = Alignment.Start;
            _store.DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Shift, AlignCollision.Shift, FallbackAxisSide.None);
        }
        _tree = new Dictionary<Node, Entry>();
        _list = new Composite { HomeAndEnd = true, Moved = Moving };
        _list.Orientation = Iodine.CSUI.Orientation.Vertical;
        _typeahead = new Typeahead(Count, LabelAt)
        {
            ResetAfter = TimeSpan.FromMilliseconds(500),
            Available = i => _order is { } o && i < o.Count && _items.TryGetValue(o[i], out var e) && !e.IsDisabledNow,
            Current = () => _order?.IndexOf(_highlight.Peek()) ?? -1,
            Matched = Match,
        };
        _armTimer = Ticker(() => _armed = true);
        _lateTimer = Ticker(() => _late = true);
        _pressTimer = Ticker(LongPressed);
        _graceTimer = Ticker(() => _store.IgnoreOutsidePress = false);
    }

    // ------------------------------------------------------------------ options

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Whether the arrow keys go from the last item to the first and back. On by default.</summary>
    public bool Loop { get => _list.Loop; init => _list.Loop = value; }

    /// <summary>Whether the pointer moving over an item highlights it. On by default.</summary>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>
    /// Whether it holds the window while pressed open: the pointer reaches nothing but it and its trigger (the views
    /// behind don't scroll), and a press elsewhere only closes it. On by default; a submenu, and a menu opened by hover,
    /// never do. A menubar's menus follow the bar's.
    /// </summary>
    public bool Modal { get; init; } = true;

    /// <summary>How its items are laid out: vertical (Up and Down move; the default) or horizontal.</summary>
    public Orientation Orientation
    {
        get => _orientation;
        init
        {
            _orientation = value;
            _list.Orientation = value;
        }
    }

    /// <summary>Which way the layout reads; read from <see cref="UI.ReadingDirection"/> where the menu is made.</summary>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>Whether the whole menu is disabled: its trigger and items take no presses. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>A submenu: Escape closes the menu it was opened from too, not only this one.</summary>
    public bool CloseParentOnEscape { get; init; }

    /// <summary>Where focus goes as it closes, given how (null: from code); by default back to the trigger.</summary>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>
    /// Make it a submenu of <paramref name="value"/>: its <see cref="Trigger"/> becomes an item of that menu, and it opens
    /// beside it, at its start. Choosing one of its items closes both.
    /// </summary>
    public Menu? Parent
    {
        get => _parent;
        init
        {
            if (value is null)
            {
                return;
            }

            if (_context)
            {
                throw new InvalidOperationException("A context menu has no parent menu.");
            }

            _parent = value;
            value._submenus.Add(this);
            _store.HoverRest = false;
            _store.DefaultSide = Side.InlineEnd;
            _store.DefaultAlign = Alignment.Start;
            _store.DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Flip, AlignCollision.Shift, FallbackAxisSide.End);
            _store.ModalLayer = null;
        }
    }

    /// <summary>
    /// Make it a menu of <paramref name="value"/>: its trigger is an item of the bar, and the bar moves between its menus.
    /// </summary>
    public Menubar? Bar
    {
        get => _bar;
        init
        {
            if (value is null)
            {
                return;
            }

            _bar = value;
            _store.PatientClick = false;   // a press on the bar's trigger toggles it, however it opened
            _store.Instants = PopupInstants.MenuInBar;
            _store.HoverCloses = false;
            _store.DefaultAlign = Alignment.Start;
            _store.DefaultSide = value.Orientation == Iodine.CSUI.Orientation.Vertical ? Side.InlineEnd : Side.Bottom;
        }
    }

    // ------------------------------------------------------------------ state

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>Why it opened or closed without its transition, if it did. Read as a signal.</summary>
    public PopupInstant Instant => _store.Instant;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Where it was placed: the side and alignment it took, the room it has, its arrow. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>The highlighted item: the one the arrow keys or the pointer came to last; default for none. Read as a signal.</summary>
    public Node Highlighted => _highlight.Value;

    /// <summary>Whether it is a submenu.</summary>
    public bool Nested => _parent is not null;

    internal bool IsOpenNow => _store.IsOpenNow;
    internal Node TriggerNode => _trigger;
    Menu Root => _parent?.Root ?? this;

    bool IsDisabled
    {
        get
        {
            using (UntrackScope())
            {
                return Disabled is { } d && d() || _parent is { IsDisabled: true } || _bar is { IsDisabled: true };
            }
        }
    }

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// Make <paramref name="node"/> a trigger: a button that opens the menu as it is pressed (the pointer can then be held
    /// and let go over an item to choose it), and closes it on a second press. Down opens it on its first item and Up on
    /// its last; Enter and Space on its first. With <paramref name="openOnHover"/> the pointer resting on it for
    /// <paramref name="delay"/> (100 ms) opens it too, without taking focus, and leaving closes it after
    /// <paramref name="closeDelay"/>; a press within 500 ms keeps it open. For a submenu it is an item of the parent
    /// menu that opens on hover unless told not to; for a <see cref="ContextMenu"/> it is the area it opens over.
    /// </summary>
    public Node Trigger(Node node, bool? openOnHover = null, TimeSpan? delay = null, TimeSpan? closeDelay = null,
        Func<bool>? disabled = null)
    {
        if (_context)
        {
            return Area(node, disabled);
        }

        if (_parent is not null)
        {
            return SubmenuTrigger(node, openOnHover ?? true, delay, closeDelay, disabled);
        }

        var t = _store.AddTrigger(node);
        t.OpensOnHover = _bar is null && (openOnHover ?? false);
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        var off = Off(disabled);
        t.Disabled = off;
        if (!_trigger.IsAlive)
        {
            _trigger = node;
        }

        node.Role(_bar is null ? Role.Button : Role.MenuItem).HasPopup(AccessPopup.Menu).Expanded(() => _store.OpenOn(t));
        node.OnMouseDown(d => TriggerDown(t, in d));
        node.OnClick(e => TriggerClick(t, in e));
        node.OnKeyDown(k => TriggerKey(t, k));
        node.OnTextInput(text => _nav is null && _store.OpenOnNow(t) && _typeahead.Text(in text));
        _bar?.Add(this, node, off);
        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: _bar is not null);
    }

    /// <summary>
    /// Where the menu lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while it
    /// is open or closing. Place it just after the trigger (a submenu's in its parent's popup, beside its trigger), so Tab
    /// goes on from the menu to what follows the trigger. <paramref name="keepMounted"/> builds it once and hides it while
    /// closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        // Disabled while open, by its own option, its parent's or its bar's, it closes (the popup follows it from here).
        _store.Disabled = Off(null);
        var host = _store.Portal(build, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        if (_parent is { } parent)
        {
            Effect(() =>
            {
                // A submenu closes with the menu it was opened from, for the same reason.
                if (parent._store.Open)
                {
                    return;
                }

                using (UntrackScope())
                {
                    if (!_store.IsOpenNow)
                    {
                        return;
                    }

                    var reason = parent._store.ReasonNow;
                    _store.Request(false, new ChangeDetails(reason == ChangeReason.None ? ChangeReason.SiblingOpen : reason));
                }
            });
        }

        return host;
    }

    /// <summary>
    /// Make <paramref name="node"/> the box placed beside the trigger: below it, centred (a submenu: beside its item, at
    /// its start; a context menu: at the pointer, its corner just above and right of it) unless
    /// <paramref name="options"/> say otherwise. It flips to the other side, and slides along its side, to stay in the window.
    /// </summary>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        if (options is null && _context)
        {
            options = new PositionerOptions { SideOffset = -5, AlignOffset = 2 };
        }

        return _store.Positioner(node, options);
    }

    /// <summary>
    /// Make <paramref name="node"/> the menu's surface: a menu to assistive technology, named by its trigger, holding
    /// Open, Instant, Starting and Ending. It holds focus while nothing is highlighted; the arrow keys then go to the first
    /// item or the last.
    /// </summary>
    public Node Popup(Node node)
    {
        _popup = node;
        // Key handlers run newest first: the menu's own keys, then the arrows its items move by, then an arrow pressed on
        // something in the menu that isn't an item, which enters the list at its first item (or its last, going back).
        // Made once for the menu, not at each open.
        if (_nav is { } nav)
        {
            nav.Root(node);
            nav.Loop = _list.Loop;
        }
        else
        {
            node.OnKeyDown(_arrowIn ??= ArrowIn);
            _list.Root(node);
        }
        node.OnKeyDown(_popupKey ??= PopupKey);
        node.OnKeyUp(_spaceUp ??= SpaceUp);
        node.OnTextInput(_typed ??= Typed);
        if (_orientation == Iodine.CSUI.Orientation.Horizontal)
        {
            node.AccessOrientation(Iodine.CSUI.Orientation.Horizontal);
        }

        if (_trigger.IsAlive)
        {
            node.LabelledBy(_trigger);
        }

        return _store.Surface(node, Role.Menu);
    }

    /// <summary>Make <paramref name="node"/> an arrow pointing at the trigger (see <see cref="Tooltip.Arrow"/>).</summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>
    /// Make <paramref name="node"/> a backdrop: it covers the window under the menu while it shows, a press on it being a
    /// press outside. The pointer passes through it while the menu was opened by hover.
    /// </summary>
    public Node Backdrop(Node node) => _store.Backdrop(node, _context ? null : () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>
    /// Make <paramref name="node"/> an item: choosing it (a click, Enter, Space, or the pointer let go over it after a
    /// press on the trigger) calls <paramref name="onClick"/> and closes the menu, and every menu it was opened from,
    /// unless <paramref name="closeOnClick"/> is off. A disabled item can still be highlighted, and does nothing.
    /// <paramref name="label"/> is what typing matches, when its text isn't.
    /// </summary>
    public Node Item(Node node, Action<ClickEvent>? onClick = null, Func<bool>? disabled = null, bool closeOnClick = true,
        string? label = null)
    {
        var e = AddItem(node, Role.MenuItem, disabled, closeOnClick, label);
        e.OnClick = onClick;
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> an item that goes somewhere (<paramref name="navigate"/>): it stays open by default,
    /// as the app moves on, and is never disabled with the menu.
    /// </summary>
    public Node LinkItem(Node node, Action<ClickEvent> navigate, bool closeOnClick = false, string? label = null)
    {
        var e = AddItem(node, Role.MenuItem, null, closeOnClick, label, link: true);
        e.OnClick = navigate;
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> an item that is checked or not, as <paramref name="isChecked"/> says: choosing it
    /// asks <paramref name="onChange"/> (which can cancel) and turns it over. It stays open by default.
    /// </summary>
    public Node CheckboxItem(Node node, Signal<bool> isChecked, ChangeHandler<bool>? onChange = null, Func<bool>? disabled = null,
        bool closeOnClick = false, string? label = null)
    {
        var e = AddItem(node, Role.MenuItemCheckBox, disabled, closeOnClick, label);
        node.Checked(() => isChecked.Value);
        e.Choose = d =>
        {
            bool next;
            using (UntrackScope())
            {
                next = !isChecked.Value;
            }

            onChange?.Invoke(next, ref d);
            if (!d.IsCanceled)
            {
                isChecked.Value = next;
            }
        };
        return node;
    }

    /// <summary>
    /// Radio items of which one is chosen, as <paramref name="value"/> says: give its <see cref="MenuRadioGroup{T}.Root"/>
    /// the node holding them and make each with <see cref="MenuRadioGroup{T}.Item"/>.
    /// </summary>
    public MenuRadioGroup<T> RadioGroup<T>(Signal<T> value, ChangeHandler<T>? onChange = null, Func<bool>? disabled = null) =>
        new(this, value, onChange, disabled);

    /// <summary>
    /// Make <paramref name="into"/> hold a checkbox or radio item's mark, built by <paramref name="build"/> while
    /// <paramref name="shown"/> (the item checked), with <see cref="NodeStates.Starting"/> as it comes and
    /// <see cref="NodeStates.Ending"/> as it goes; hidden from assistive technology, which hears the item's state.
    /// </summary>
    public Node Indicator(Node into, Func<bool> shown, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into.AccessibilityHidden(), shown, build, keepMounted, () => shown() ? NodeStates.Checked : 0, null);

    /// <summary>Make <paramref name="node"/> a group of items, named by <paramref name="label"/> when given.</summary>
    public Node Group(Node node, Node label = default)
    {
        HidesWhenEmpty(node.Role(Role.Group));
        if (label.IsAlive)
        {
            node.LabelledBy(label);
        }

        return node;
    }

    /// <summary>Make <paramref name="node"/> a group's heading: it names the group, and isn't read again on its own.</summary>
    public Node GroupLabel(Node node) => node.AccessibilityHidden();

    /// <summary>Make <paramref name="node"/> a line between items.</summary>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(
        _orientation == Iodine.CSUI.Orientation.Vertical ? Iodine.CSUI.Orientation.Horizontal : Iodine.CSUI.Orientation.Vertical);

    /// <summary>Open it from code, on <paramref name="trigger"/> (one of its triggers): it takes focus as when pressed.</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();

    // ------------------------------------------------------------------ items

    internal Entry AddItem(Node node, Role role, Func<bool>? disabled, bool closeOnClick, string? label, bool link = false)
    {
        // Space, and the highlight's state, are the popup's to handle (PopupKey, Highlight), and the entries of removed
        // items are dropped as the menu settles closed (Settled): an item costs its entry and its click, and a disabled
        // binding only when something can disable it.
        var e = new Entry(this, node) { Disabled = link ? null : Off(disabled), CloseOnClick = closeOnClick, Label = label };
        _items[node] = e;
        Root._tree![node] = e;
        if (_nav is { } nav)
        {
            // Filterable: focus stays in the field, and the item shows while it matches.
            nav.Item(node);
            node.Role(role).OnClick(e.Clicked).Focusable(false).KeepsFocus().Hidden(e.Hide);
            if (e.Disabled is not null)
            {
                node.Disabled(e.Disabled);
            }

            _itemsVersion!.Set(_itemsVersion.Peek() + 1);
            return e;
        }
        _list.Item(node, e.Disabled, focusableWhenDisabled: true);
        node.Role(role).OnClick(e.Clicked);
        Parts.Button(node, e.Disabled, focusableWhenDisabled: true, inGroup: false);
        return e;
    }

    // An item was clicked, pressed with Enter or Space, or let go over after a press on the trigger.
    void Activate(Entry e, in ClickEvent click)
    {
        if (e.IsDisabledNow)
        {
            return;
        }

        if (e.Opens is { } submenu)
        {
            submenu.SubmenuPress(in click);
            return;
        }
        e.OnClick?.Invoke(click);
        e.Choose?.Invoke(ChangeDetails.From(click, ChangeReason.ItemPress, e.Node));
        if (e.CloseOnClick && e.Node.IsAlive)
        {
            var d = ChangeDetails.From(click, ChangeReason.ItemPress, e.Node);
            Root._store.Request(false, ref d);   // its submenus close with it
        }
    }

    // The arrow keys, typing or the pointer are moving the highlight to target: a submenu open on another item gives way.
    void Moving(Node target)
    {
        foreach (var sub in _submenus)
        {
            if (sub.IsOpenNow && sub._trigger != target)
            {
                sub._store.Request(false, new ChangeDetails(ChangeReason.SiblingOpen));
            }
        }
    }

    // Focus moved somewhere in the window: the highlight follows it onto an item, and lets go when it leaves the menu.
    void FocusMoved(Node to)
    {
        if (_items.ContainsKey(to))
        {
            Highlight(to);
            return;
        }
        if (to.IsAlive && _popup.IsAlive && to != _popup && _popup.Contains(to))
        {
            return;   // in a submenu, say
        }

        if (_highlight.Peek().IsAlive)
        {
            Highlight(default);
        }
    }

    // The highlight moves: its signal, and the Highlighted state of the item it leaves and the one it comes to.
    void Highlight(Node to, PointerKind? by = null, bool reveal = false)
    {
        if (_nav is { } nav)
        {
            nav.Highlight(to, by, reveal);
            return;
        }
        var from = _highlight.Peek();
        if (from == to)
        {
            return;
        }

        if (from.IsAlive)
        {
            from.State(NodeStates.Highlighted, false);
        }

        if (to.IsAlive)
        {
            to.State(NodeStates.Highlighted, true);
        }

        _highlight.Value = to;
    }

    // ------------------------------------------------------------------ typeahead

    int Count()
    {
        _order = _list.Ordered();
        return _order.Count;
    }

    string? LabelAt(int i)
    {
        if (_order is not { } o || i >= o.Count || !_items.TryGetValue(o[i], out var e))
        {
            return null;
        }

        return TextNow(e);
    }

    void Match(int i)
    {
        if (_order is not { } o || i >= o.Count)
        {
            return;
        }

        var target = o[i];
        Moving(target);
        target.Focus();
        target.ScrollIntoView();
    }

    // ------------------------------------------------------------------ opening and closing

    void Changing(bool open, ref ChangeDetails d)
    {
        OnChange?.Invoke(open, ref d);
        if (d.IsCanceled)
        {
            return;
        }

        if (_nav is not null)
        {
            if (open)
            {
                _frozenQuery!.Value = null;
            }
            else
            {
                QueryClosing();
            }
        }
        if (!open || _parent is not { } parent)
        {
            return;
        }
        // One submenu of a menu is open at a time.
        foreach (var sibling in parent._submenus)
        {
            if (sibling != this && sibling.IsOpenNow)
            {
                sibling._store.Request(false, new ChangeDetails(ChangeReason.SiblingOpen));
            }
        }
    }

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        _armTimer.Stop();
        _armed = _dragging = _openLast = false;
        _typeahead.Reset();
        Highlight(default);
        // Typing reads the labels afresh next time, and the items removed since the last close go (a dictionary may
        // lose entries as it is walked). A menu built on open removes its items after this: they go at the next close.
        var tree = Root._tree!;
        if (_nav is not null)
        {
            _frozenQuery!.Value = null;
        }

        foreach (var (node, e) in _items)
        {
            e.Stale = true;
            if (node.IsAlive)
            {
                continue;
            }

            _items.Remove(node);
            tree.Remove(node);
        }
    }

    // Where focus goes as it opens: the first item (or the last, for Up) from the keyboard; the popup itself from the
    // pointer, nothing highlighted; and for a submenu the pointer opened, nowhere: it stays on the submenu's item.
    Node InitialFocus(PointerKind? method)
    {
        // A menubar's menu opened as focus moved along the bar leaves focus there, on its trigger.
        if (_store.ReasonNow == ChangeReason.TriggerFocus)
        {
            return default;
        }

        if (_nav is { } nav)
        {
            // Filterable: the field, highlighting the first item (the last, for Up) from the keyboard if the menu
            // highlights as the user types. A touch leaves focus on the trigger, keeping the keyboard down.
            bool last = _openLast;
            _openLast = false;
            if (method is PointerKind.Touch or PointerKind.Pen)
            {
                return default;
            }

            if (method == PointerKind.Keyboard && (_filter!.AutoHighlight || _filter.AlwaysHighlight))
            {
                Highlight(nav.Edge(last), PointerKind.Keyboard, reveal: true);
            }

            return _input.IsAlive ? _input : _popup;
        }
        if (method == PointerKind.Keyboard)
        {
            var item = _list.Edge(_openLast);
            _openLast = false;
            return item.IsAlive ? item : _popup;
        }
        return _parent is null ? _popup : default;
    }

    ModalMode Layer()
    {
        if (_context)
        {
            return ModalMode.Modal;
        }

        if (_bar is { } bar)
        {
            return bar.Modal ? ModalMode.BlockPointer : ModalMode.None;
        }

        if (!Modal || _store.Reason == ChangeReason.TriggerHover)
        {
            return ModalMode.None;
        }

        return ModalMode.BlockPointer;
    }

    Node Reach() => _context ? default : _bar is { } bar ? bar.RootNode : _store.ActiveTrigger;

    internal bool CloseFor(ChangeReason reason)
    {
        if (!_store.IsOpenNow)
        {
            return true;
        }

        return _store.Request(false, new ChangeDetails(reason));
    }

    internal void OpenFor(ChangeReason reason, PointerKind pointer, bool last = false)
    {
        _openLast = last;
        _store.Request(true, new ChangeDetails(reason, pointer, trigger: _trigger));
    }

    // ------------------------------------------------------------------ the trigger

    // A press on the trigger opens it as the button goes down, or closes it: the click that follows is let be.
    void TriggerDown(PopupTrigger t, in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || d.Pointer == PointerKind.Touch)
        {
            return;
        }
        // A menubar's open menu closes on the click instead, so a press on its trigger can't close it on the way to an item.
        _clickCloses = _bar is not null && _store.OpenOnNow(t);
        if (_clickCloses)
        {
            return;
        }

        bool wasOpen = _store.IsOpenNow;
        Press(t, new ChangeDetails(ChangeReason.TriggerPress, d.Pointer, d.Modifiers, t.Node));
        if (wasOpen || !_store.OpenOnNow(t))
        {
            return;
        }
        // Held down, the pointer can go to an item and choose it by letting go, once it has been held long enough not
        // to be a click.
        _dragging = _dragStart = true;
        _armed = false;
        _armTimer.Start(ArmAfter);
    }

    void TriggerClick(PopupTrigger t, in ClickEvent e)
    {
        if (e.Pointer is PointerKind.Mouse or PointerKind.Pen)
        {
            // The press did it as it went down, but for a menubar's open menu, which closes now.
            if (!_clickCloses)
            {
                return;
            }

            _clickCloses = false;
            if (_store.OpenOnNow(t))
            {
                _store.Request(false, ChangeDetails.From(e, ChangeReason.TriggerPress, t.Node));
            }

            return;
        }
        _openLast = false;
        Press(t, ChangeDetails.From(e, ChangeReason.TriggerPress, t.Node));
    }

    void Press(PopupTrigger t, ChangeDetails d)
    {
        if (t.IsDisabled)
        {
            return;
        }

        _store.StopTimers();
        if (_store.OpenOnNow(t))
        {
            if (_bar is null && _store.Sticky)
            {
                _store.Request(true, ref d, again: true);   // a hover just opened it: keep it
            }
            else
            {
                _store.Request(false, ref d);
            }

            return;
        }
        if (_bar is { } bar && !bar.Switching(this))
        {
            return;
        }

        _store.Request(true, ref d);
    }

    bool TriggerKey(PopupTrigger t, KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        var (first, last) = OpenKeys();
        if (!_store.OpenOnNow(t))
        {
            if (k.Key != first && k.Key != last)
            {
                return false;
            }

            if (t.IsDisabled)
            {
                return true;
            }

            if (_bar is { } bar && !bar.Switching(this))
            {
                return true;
            }

            _openLast = k.Key == last;
            _store.StopTimers();
            _store.Request(true, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard, k.Modifiers, t.Node));
            return true;
        }
        // Open, with focus still on the trigger (opened by hover): the arrows go into the list (a filterable menu's field).
        if (_nav is { } nav && _bar is null && (k.Key == Key.Down || k.Key == Key.Up))
        {
            if (_input.IsAlive && _input.CanFocus)
            {
                _input.Focus();
            }

            nav.Move(k.Key == Key.Down);
            return true;
        }
        if (k.Key == first && _bar is not null)
        {
            return _list.Move(default, forward: true);
        }

        if (_bar is null && (_list.IsForward(k.Key) || _list.IsBackward(k.Key)))
        {
            _list.Move(_highlight.Peek(), _list.IsForward(k.Key));
            return true;
        }
        return false;
    }

    // The keys that open it from its trigger on the first item and on the last: Down and Up, or for a vertical
    // menubar's menu the arrow toward the side it opens on.
    (Key First, Key Last) OpenKeys()
    {
        if (_bar is { Orientation: Iodine.CSUI.Orientation.Vertical })
        {
            return (_list.Direction == TextDirection.RightToLeft ? Key.Left : Key.Right, Key.Unknown);
        }

        return (Key.Down, Key.Up);
    }

    // ------------------------------------------------------------------ submenus

    Node SubmenuTrigger(Node node, bool openOnHover, TimeSpan? delay, TimeSpan? closeDelay, Func<bool>? disabled)
    {
        var parent = _parent!;
        var t = _store.AddTrigger(node);
        t.OpensOnHover = openOnHover;
        t.Delay = delay;
        t.CloseDelay = closeDelay;
        var off = Off(disabled);
        t.Disabled = off;
        _trigger = node;
        var e = parent.AddItem(node, Role.MenuItem, off, closeOnClick: false, label: null);
        e.Opens = this;
        // Its item takes no focus in a filterable menu: closing gives focus back to the menu's field.
        if (parent._nav is not null && _store.FinalFocusTo is null)
        {
            _store.FinalFocusTo = _ => parent._input;
        }

        node.HasPopup(AccessPopup.Menu).Expanded(() => _store.OpenOn(t));
        if (!openOnHover)
        {
            node.OnMouseDown(d =>
            {
                if (d.Button == MouseButton.Left && d.Pointer != PointerKind.Touch)
                {
                    Toggle(new ChangeDetails(ChangeReason.TriggerPress, d.Pointer, d.Modifiers, node));
                }
            });
        }

        node.OnKeyDown(k =>
        {
            if (k.Modifiers != Modifiers.None || k.Key != parent.SubmenuOpenKey())
            {
                return false;
            }

            if (t.IsDisabled)
            {
                return true;
            }

            if (_store.OpenOnNow(t))
            {
                _list.Move(default, forward: true);   // open already: into it, at its first item
            }
            else
            {
                _openLast = false;
                _store.StopTimers();
                _store.Request(true, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard, trigger: node));
            }
            return true;
        });
        return node;
    }

    // The submenu's item was clicked or pressed with Enter or Space: a mouse that opens it by hovering does nothing more;
    // a tap or a key opens or closes it, and a key on one that hover opened goes into it.
    void SubmenuPress(in ClickEvent click)
    {
        // A mouse or pen opens it by hovering, or (told not to) with its press as it went down.
        if (click.Pointer is PointerKind.Mouse or PointerKind.Pen)
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.TriggerPress, _trigger);
        if (_store.IsOpenNow && _store.Sticky)
        {
            _store.Request(true, ref d, again: true);   // the first press after a hover opened it keeps it open
            return;
        }
        Toggle(d);
    }

    void Toggle(ChangeDetails d)
    {
        if (IsDisabled)
        {
            return;
        }

        _store.StopTimers();
        _openLast = false;
        _store.Request(!_store.IsOpenNow, ref d);
    }

    // The key that opens a submenu from its item: the arrow toward the side it opens on.
    Key SubmenuOpenKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Down
        : _list.Direction == TextDirection.RightToLeft ? Key.Left : Key.Right;

    // The key that closes a submenu of this menu, back to its item.
    Key SubmenuCloseKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Up
        : _list.Direction == TextDirection.RightToLeft ? Key.Right : Key.Left;

    // ------------------------------------------------------------------ keys in the popup

    Func<KeyDownEvent, bool>? _arrowIn, _popupKey;
    Func<KeyUpEvent, bool>? _spaceUp;
    Func<TextInputEvent, bool>? _typed;

    bool ArrowIn(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        bool forward = _list.IsForward(k.Key);
        if (!forward && !_list.IsBackward(k.Key))
        {
            return false;
        }

        if (!_items.ContainsKey(_popup.FocusedInWindow()))
        {
            _list.Move(default, forward);
        }

        return true;
    }

    // Space chose the item as it went down: its coming up is taken too, so the window doesn't click it again.
    bool SpaceUp(KeyUpEvent k) => k.Key == Key.Space && k.Modifiers == Modifiers.None && _items.ContainsKey(_popup.FocusedInWindow());

    bool Typed(TextInputEvent text) => _nav is null && _typeahead.Text(in text);

    bool PopupKey(KeyDownEvent k)
    {
        if (k.Key == Key.Space && k.Modifiers == Modifiers.None)
        {
            // Space is part of a word being typed, or chooses the highlighted item as it goes down.
            if (_typeahead.IsTyping)
            {
                return _typeahead.Key(in k);
            }

            var focused = _popup.FocusedInWindow();
            if (!_items.ContainsKey(focused))
            {
                return false;
            }

            if (!k.IsRepeat)
            {
                focused.Click();
            }

            return true;
        }
        if (k.Key == Key.Tab && k.Modifiers == Modifiers.Shift && !_context)
        {
            // Back out of the menu: it closes, focus on its trigger.
            var trigger = _store.ActiveTriggerNow;
            _store.Request(false, new ChangeDetails(ChangeReason.FocusOut, PointerKind.Keyboard, k.Modifiers));
            if (trigger.IsAlive)
            {
                trigger.Focus();
            }

            return true;
        }
        if (k.Key == Key.Tab && k.Modifiers == Modifiers.Shift)
        {
            // A context menu traps Tab, but Shift+Tab leaves it, focus back where it was.
            var before = _store.FocusBefore;
            _store.Request(false, new ChangeDetails(ChangeReason.FocusOut, PointerKind.Keyboard, k.Modifiers));
            if (before.IsAlive)
            {
                before.Focus();
            }

            return true;
        }
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        if (_parent is { } parent && k.Key == parent.SubmenuCloseKey())
        {
            _store.Request(false, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard));   // focus goes back to its item
            return true;
        }
        // In a menubar's menu, or a submenu of one, the bar's arrows its items don't use move to the next menu.
        if (_bar is { } bar && _parent is null && !_list.IsForward(k.Key) && !_list.IsBackward(k.Key) && bar.IsMainKey(k.Key, out bool forward))
        {
            return bar.Relay(this, forward);
        }

        if (k.Key == Key.Escape && _parent is not null && CloseParentOnEscape && _store.IsOpenNow)
        {
            _store.Request(false, ChangeDetails.From(k, ChangeReason.EscapeKey));
            _parent._store.Request(false, ChangeDetails.From(k, ChangeReason.EscapeKey));
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the pointer, anywhere in the window

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down:
                s_contextTaken = false;
                if (_dragStart)
                {
                    _dragStart = false;   // the press that opened it: the drag goes on
                }
                else
                {
                    _dragging = false;
                }

                break;
            case PointerPhase.Move:
                if (_pressing && (MathF.Abs(e.Position.X - _pressAt.X) > LongPressSlop || MathF.Abs(e.Position.Y - _pressAt.Y) > LongPressSlop))
                {
                    CancelLongPress();
                }

                Hover(in e);
                if (_bar is { } bar && _parent is null)
                {
                    bar.PointerMoved(this, in e);
                }

                break;
            case PointerPhase.Up:
                s_contextTaken = false;
                CancelLongPress();
                // The press that opened a context menu is over: a press now is outside, unless a long press opened it.
                if (_context && !_graceTimer.IsRunning)
                {
                    _store.IgnoreOutsidePress = false;
                }

                if (_parent is null)
                {
                    Release(in e);
                }

                break;
        }
    }

    // The pointer moving over an item highlights it (it takes focus); moving off the items onto the popup lets the
    // highlight go, unless a submenu is open. A move that isn't one (the view moved under a still pointer) does nothing.
    void Hover(in WindowPointerEvent e)
    {
        if (!HighlightOnHover || e.Pointer == PointerKind.Touch || !_store.IsOpenNow || !_popup.IsAlive)
        {
            return;
        }

        if (e.Position == _lastMove)
        {
            return;
        }

        _lastMove = e.Position;
        foreach (var sub in _submenus)
        {
            if (sub._store.InCorridor)
            {
                return;   // on its way to a submenu: the items it crosses stay as they are
            }
        }

        var item = ItemAround(e.Target);
        if (item is not null)
        {
            _pointerItem = item.Node;
            if (_highlight.Peek() != item.Node)
            {
                Moving(item.Node);
                if (_nav is not null)
                {
                    Highlight(item.Node, e.Pointer);
                }
                else
                {
                    item.Node.Focus();
                }
            }
            return;
        }
        if (!_pointerItem.IsAlive)
        {
            return;
        }

        _pointerItem = default;
        foreach (var sub in _submenus)
        {
            if (sub.IsOpenNow)
            {
                return;
            }
        }

        if (!_highlight.Peek().IsAlive)
        {
            return;
        }

        if (_nav is null)
        {
            _popup.Focus();
        }
        else if (!_filter!.AlwaysHighlight)
        {
            Highlight(default, e.Pointer);
        }
    }

    Entry? ItemAround(Node target)
    {
        for (var n = target; n.IsAlive && n != _popup; n = n.Parent)
        {
            if (_items.TryGetValue(n, out var e))
            {
                return e;
            }
        }

        return null;
    }

    bool InTree(Node target)
    {
        var positioner = Root._store.PositionerNode;
        return target.IsAlive && positioner.IsAlive && positioner.Contains(target);
    }

    // A button let go (the root menu hears it for all its submenus): after a press on the trigger held long enough,
    // over an item it chooses that item, and outside the menus and the trigger it closes them.
    void Release(in WindowPointerEvent e)
    {
        if (_context)
        {
            ContextRelease(in e);
            return;
        }
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _armTimer.Stop();
        if (!_armed || e.Button != MouseButton.Left || !_store.IsOpenNow)
        {
            return;
        }

        _armed = false;
        if (TreeItemAround(e.Target) is { } item)
        {
            if (item.Opens is null && !item.IsDisabledNow)
            {
                item.Menu.Activate(item, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer));
            }

            return;
        }
        if (InTree(e.Target))
        {
            return;
        }

        var trigger = _store.ActiveTriggerNow;
        if (trigger.IsAlive && trigger.WindowBounds().Box.Contains(e.Position))
        {
            return;
        }

        _store.Request(false, new ChangeDetails(ChangeReason.CancelOpen, e.Pointer, e.Modifiers));
    }

    Entry? TreeItemAround(Node target)
    {
        var tree = Root._tree!;
        for (var n = target; n.IsAlive; n = n.Parent)
        {
            if (tree.TryGetValue(n, out var e))
            {
                return e;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ context menus

    // The area a context menu opens over: the secondary button (as it goes down, or on Windows as it comes up), the
    // keyboard's menu key or Shift+F10, or a finger held still for half a second.
    Node Area(Node node, Func<bool>? disabled)
    {
        _region = node;
        _regionDisabled = disabled;
        node.State(NodeStates.Open, () => _store.Open);
        node.OnMouseDown(d =>
        {
            if (s_contextTaken)
            {
                return;
            }

            if (d.Button == MouseButton.Right && !ContextMenu.OpensOnRelease)
            {
                s_contextTaken = ContextOpen(d.Position, d.Pointer, d.Modifiers, press: true);
            }
            else if (d.Button == MouseButton.Left && d.Pointer == PointerKind.Touch && !AreaDisabled)
            {
                s_contextTaken = true;
                _pressing = true;
                _pressAt = d.Position;
                _pressTimer.Start(LongPress);
            }
        });
        node.OnMouseUp(u =>
        {
            if (s_contextTaken || u.Button != MouseButton.Right || !ContextMenu.OpensOnRelease)
            {
                return;
            }

            s_contextTaken = ContextOpen(u.Position, u.Pointer, u.Modifiers, press: false);
        });
        node.OnKeyDown(k =>
        {
            if (!(k.Key == Key.Menu && k.Modifiers == Modifiers.None || k.Key == Key.F10 && k.Modifiers == Modifiers.Shift))
            {
                return false;
            }
            // From the keyboard it opens just under what holds focus (the pointer's offsets taken back).
            var focused = node.FocusedInWindow();
            var box = (focused.IsAlive && node.Contains(focused) ? focused : node).WindowBounds().Box;
            var at = new Point(box.X - 2, box.Y + box.Height + 5);
            _openLast = false;
            return ContextOpen(at, PointerKind.Keyboard, k.Modifiers, press: false);
        });
        return node;
    }

    bool AreaDisabled => IsDisabled || _regionDisabled is { } d && UntrackedCall(d);

    static bool UntrackedCall(Func<bool> f)
    {
        using (UntrackScope())
        {
            return f();
        }
    }

    /// <summary>A context menu: open it from code at <paramref name="at"/>, in window coordinates.</summary>
    public void ShowAt(Point at)
    {
        if (!_context)
        {
            throw new InvalidOperationException("Only a context menu opens at a point.");
        }

        ContextOpen(at, PointerKind.Keyboard, Modifiers.None, press: false, reason: ChangeReason.ImperativeAction);
    }

    bool ContextOpen(Point at, PointerKind pointer, Modifiers modifiers, bool press, Bounds? box = null,
        ChangeReason reason = ChangeReason.TriggerPress)
    {
        if (AreaDisabled)
        {
            return false;
        }

        _store.AnchorAt(box ?? new Bounds(at.X, at.Y, 0, 0));
        _at = at;
        _releaseArmed = press;
        _late = false;
        _lateTimer.Start(ReleaseWindow);
        // The press opening it goes on to the window's handlers next, where it would be a press outside.
        _store.IgnoreOutsidePress = press;
        _graceTimer.Stop();
        // Asked again while open: it moves to the new point.
        var d = new ChangeDetails(reason, pointer, modifiers);
        return _store.Request(true, ref d, again: true);
    }

    void LongPressed()
    {
        if (!_pressing)
        {
            return;
        }

        _pressing = false;
        if (!ContextOpen(_pressAt, PointerKind.Touch, Modifiers.None, press: false, box: new Bounds(_pressAt.X, _pressAt.Y, 10, 10)))
        {
            return;
        }
        // The finger lifting, or a stray touch just after, isn't a press outside.
        _store.IgnoreOutsidePress = true;
        _graceTimer.Start(ReleaseWindow);
    }

    void CancelLongPress()
    {
        if (!_pressing)
        {
            return;
        }

        _pressing = false;
        _pressTimer.Stop();
    }

    // The button that opened it comes up: over an item (once it has moved off the point it opened at) it chooses the
    // item; held half a second or more and let go outside, it closes. Any other release just ends that.
    void ContextRelease(in WindowPointerEvent e)
    {
        if (!_releaseArmed)
        {
            return;
        }

        _releaseArmed = false;
        if (e.Button != MouseButton.Right || !_store.IsOpenNow)
        {
            return;
        }

        if (TreeItemAround(e.Target) is { } item)
        {
            bool moved = MathF.Abs(e.Position.X - _at.X) > ReleaseSlop || MathF.Abs(e.Position.Y - _at.Y) > ReleaseSlop;
            if (moved && item.Opens is null && !item.IsDisabledNow)
            {
                item.Menu.Activate(item, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer));
            }

            return;
        }
        if (_late && !InTree(e.Target))
        {
            _store.Request(false, new ChangeDetails(ChangeReason.CancelOpen, e.Pointer, e.Modifiers));
        }
    }

    // ------------------------------------------------------------------ helpers

    // Disabled with the menu (and its parent, and its bar), or on its own; null when nothing can disable it, so it binds
    // nothing. The options that disable the menu are set as it is made, before its parts.
    Func<bool>? Off(Func<bool>? own)
    {
        if (!CanBeDisabled)
        {
            return own;
        }

        if (own is null)
        {
            return _off ??= () => IsDisabledTracked;
        }

        return () => IsDisabledTracked || own();
    }

    Func<bool>? _off;

    bool CanBeDisabled => Disabled is not null || _parent is { CanBeDisabled: true } || _bar is { Disabled: not null };

    bool IsDisabledTracked => Disabled is { } d && d() || _parent is { IsDisabledTracked: true } || _bar is { IsDisabledTracked: true };
}

/// <summary>
/// A context menu: the menu that opens where the secondary button is pressed over an area (on Windows, where it comes
/// up), where a finger rests half a second, or under focus at the keyboard's menu key or Shift+F10. It has every part of
/// a <see cref="Menu"/>; its <see cref="Menu.Trigger"/> is the area, which has no role of its own, so give the same
/// actions a visible control too. It holds the window while open (Tab keeps to it, assistive technology finds only it,
/// the pointer reaches nothing else) and gives focus back to what held it.
/// </summary>
public sealed class ContextMenu : Menu
{
    /// <summary>A context menu that keeps its own state, starting open or not.</summary>
    public ContextMenu(bool open = false) : base(Signal(open), context: true) { }

    /// <summary>A context menu whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public ContextMenu(Signal<bool> open) : base(open, context: true) { }

    /// <summary>
    /// Whether context menus open as the secondary button comes up (Windows) rather than as it goes down (macOS and
    /// Linux). Opened as it goes down, letting it go over an item chooses that item.
    /// </summary>
    public static bool OpensOnRelease { get; set; } = OperatingSystem.IsWindows();
}

/// <summary>Radio items of a menu, of which one is chosen (see <see cref="Menu.RadioGroup{T}"/>).</summary>
public sealed class MenuRadioGroup<T>
{
    readonly Menu _menu;
    readonly ChangeHandler<T>? _onChange;
    readonly Func<bool>? _disabled;
    readonly Selector<ValueKey<T>> _chosen;

    internal MenuRadioGroup(Menu menu, Signal<T> value, ChangeHandler<T>? onChange, Func<bool>? disabled)
    {
        _menu = menu;
        Value = value;
        _onChange = onChange;
        _disabled = disabled;
        _chosen = new Selector<ValueKey<T>>(() => new ValueKey<T>(Value.Value));
    }

    /// <summary>The chosen item's value.</summary>
    public Signal<T> Value { get; }

    /// <summary>Make <paramref name="node"/> the group holding the items. In a filterable menu it hides while none of them match.</summary>
    public Node Root(Node node) => _menu.HidesWhenEmpty(node.Role(Role.Group));

    /// <summary>Whether the item for <paramref name="value"/> is the chosen one. Read as a signal.</summary>
    public bool IsChosen(T value) => _chosen.IsSelected(new ValueKey<T>(value));

    /// <summary>
    /// Make <paramref name="node"/> the item for <paramref name="value"/>: choosing it asks the group's change handler
    /// (even when it is chosen already; it can cancel) and makes it the group's value. It stays open by default.
    /// </summary>
    public Node Item(Node node, T value, Func<bool>? disabled = null, bool closeOnClick = false, string? label = null)
    {
        Func<bool>? off = _disabled is null ? disabled : disabled is null ? _disabled : () => _disabled() || disabled();
        var e = _menu.AddItem(node, Role.MenuItemRadio, off, closeOnClick, label);
        node.Checked(() => _chosen.IsSelected(new ValueKey<T>(value)));
        e.Choose = d =>
        {
            _onChange?.Invoke(value, ref d);
            if (!d.IsCanceled)
            {
                Value.Value = value;
            }
        };
        return node;
    }
}
