using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A list of actions opened from a button: an app's "More" menu, a row's actions.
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
/// <remarks>
/// <para>Pressing the trigger opens the menu; the pointer held down from the trigger and let go over an item chooses
/// that item in one gesture. The arrow keys move the highlight through its items (the highlighted item holds focus),
/// Home and End go to the ends, typing jumps to an item by its text, and Enter and Space choose. Choosing an item closes
/// the menu and every menu it was opened from, unless the item says not to; Escape closes one level, and a press
/// outside closes them all.</para>
/// <para>Opened by a press it holds the window (<see cref="Modal"/>): the pointer reaches nothing but the menu and its
/// trigger, so the views behind don't scroll, and a press elsewhere only closes it. Focus isn't trapped: Tab leaves the
/// menu, and closes it. Opened by hover (<c>openOnHover</c>) it holds nothing and leaves focus where it is.</para>
/// <para>A submenu is a menu made with <see cref="Parent"/>: its trigger is an item of the parent, opening it on hover
/// (after 100 ms), the arrow toward its side, Enter or Space; the other arrow, or Escape, closes it again.</para>
/// </remarks>
public partial class Menu
{
    static readonly TimeSpan ArmAfter = TimeSpan.FromMilliseconds(200), LongPress = TimeSpan.FromMilliseconds(500),
        ReleaseWindow = TimeSpan.FromMilliseconds(500);
    const float LongPressSlop = 10, ReleaseSlop = 1;

    internal sealed class Entry(Menu menu, Node node)
    {
        public readonly Menu Menu = menu;
        public readonly Node Node = node;
        public Func<bool>? Disabled;
        public bool CloseOnClick;
        public string? Label, Text;
        public bool Stale, Shown = true;
        public int At = -1;
        public Action<ClickEvent>? OnClick;
        public Action<ChangeDetails>? Choose;
        public Menu? Opens;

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

        public bool Hide() => !Menu.Shows(this);
    }

    readonly Popup _store;
    readonly Composite _list;
    readonly Typeahead _typeahead;
    readonly Signal<Node> _highlight = Signal<Node>(default);
    readonly Dictionary<Node, Entry> _items = new();
    readonly Dictionary<Node, Entry>? _tree;
    readonly List<Menu> _submenus = new();
    readonly Ticker _armTimer, _lateTimer, _pressTimer, _graceTimer;
    readonly bool _context;
    Menu? _parent;
    Menubar? _bar;
    Node _popup, _trigger, _region;
    Func<bool>? _regionDisabled;
    Orientation _orientation = Iodine.CSUI.Orientation.Vertical;
    List<Node>? _order;
    bool _openLast;
    bool _dragging, _dragStart, _armed, _clickCloses;
    Point _lastMove;
    Node _pointerItem;

    Point _at, _pressAt;
    bool _releaseArmed, _late, _pressing;
    [ThreadStatic] static bool s_contextTaken;

    /// <summary>Initializes a new instance of the <see cref="Menu"/> class.</summary>
    /// <param name="open">Whether the menu starts open.</param>
    /// <remarks>The menu keeps its own state.</remarks>
    public Menu(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Menu"/> class.</summary>
    /// <param name="open">The signal holding whether the menu is open: the menu reads and sets it.</param>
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

    /// <summary>Gets or initializes the handler asked before the menu opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the menu as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler called once the menu has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the menu opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes a value indicating whether the arrow keys go from the last item to the first and back.</summary>
    /// <value><see langword="true"/> if they go round; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Loop { get => _list.Loop; init => _list.Loop = value; }

    /// <summary>Gets or initializes a value indicating whether the pointer moving over an item highlights it.</summary>
    /// <value><see langword="true"/> if it highlights the item; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the menu holds the window while pressed open.</summary>
    /// <value><see langword="true"/> if it holds the window; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>
    /// While it holds the window, the pointer reaches nothing but the menu and its trigger (the views behind don't
    /// scroll), and a press elsewhere only closes it. A submenu, and a menu opened by hover, never hold it. A menubar's
    /// menus follow the bar's <see cref="Menubar.Modal"/>.
    /// </remarks>
    public bool Modal { get; init; } = true;

    /// <summary>Gets or initializes how the menu's items are laid out.</summary>
    /// <value>
    /// The orientation: vertical, where Up and Down move, or horizontal. The default is
    /// <see cref="Iodine.CSUI.Orientation.Vertical"/>.
    /// </value>
    public Orientation Orientation
    {
        get => _orientation;
        init
        {
            _orientation = value;
            _list.Orientation = value;
        }
    }

    /// <summary>Gets or initializes which way the layout reads, for the arrow keys.</summary>
    /// <value>The reading direction. The default is <see cref="UI.ReadingDirection"/> where the menu is made.</value>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the whole menu is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the menu is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled menu's triggers and items take no presses, and a menu disabled while open closes.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether Escape in this submenu closes the menu it was opened from too, not
    /// only this one.
    /// </summary>
    /// <value><see langword="true"/> if Escape closes both; otherwise, <see langword="false"/>.</value>
    public bool CloseParentOnEscape { get; init; }

    /// <summary>Gets or initializes the function that says where focus goes as the menu closes.</summary>
    /// <value>
    /// A function given what closed the menu (<see langword="null"/> when code did) and returning the node to focus, or
    /// <see langword="null"/> to give focus back to the trigger.
    /// </value>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Gets or initializes the menu this one is a submenu of.</summary>
    /// <value>The parent menu, or <see langword="null"/> for a menu of its own.</value>
    /// <remarks>
    /// A submenu's <see cref="Trigger"/> becomes an item of the parent, and the submenu opens beside it, at its start.
    /// Choosing one of its items closes both, and it closes with the parent, for the same reason.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The menu is a <see cref="ContextMenu"/>, which has no parent menu.</exception>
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
                throw new InvalidOperationException("Iodine: A context menu has no parent menu.");
            }

            _parent = value;
            value._submenus.Add(this);
            _store.HoverRest = false;
            _store.HoverDelay = PlatformConventions.Current.SubmenuDelay;
            _store.DefaultSide = Side.InlineEnd;
            _store.DefaultAlign = Alignment.Start;
            _store.DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Flip, AlignCollision.Shift, FallbackAxisSide.End);
            _store.ModalLayer = null;
        }
    }

    /// <summary>Gets or initializes the menubar this menu is a menu of.</summary>
    /// <value>The menubar, or <see langword="null"/> for none.</value>
    /// <remarks>A menubar's menu has its trigger as an item of the bar, and the bar moves between its menus.</remarks>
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
            _store.PatientClick = false;
            _store.Instants = PopupInstants.MenuInBar;
            _store.HoverCloses = false;
            _store.DefaultAlign = Alignment.Start;
            _store.DefaultSide = value.Orientation == Iodine.CSUI.Orientation.Vertical ? Side.InlineEnd : Side.Bottom;
        }
    }

    /// <summary>Gets a value indicating whether the menu is open.</summary>
    /// <value><see langword="true"/> if it is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the menu is open on, or was last open on while it closes.</summary>
    /// <value>The trigger.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing.</summary>
    /// <value>The popup's transition status.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets why the menu opened or closed without its transition, if it did.</summary>
    /// <value>The reason, or <see cref="PopupInstant.None"/> when its transitions played.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public PopupInstant Instant => _store.Instant;

    /// <summary>Gets what last opened or closed the menu.</summary>
    /// <value>The reason for the last change.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets where the menu was placed: the side and alignment it took, the room it has, and its arrow.</summary>
    /// <value>The placement.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets the highlighted item: the one the arrow keys or the pointer came to last.</summary>
    /// <value>The item, or the default node when none is highlighted.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public Node Highlighted => _highlight.Value;

    /// <summary>Gets a value indicating whether the menu is a submenu.</summary>
    /// <value><see langword="true"/> if it has a <see cref="Parent"/>; otherwise, <see langword="false"/>.</value>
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

    /// <summary>
    /// Makes a node a trigger: a button that opens the menu as it is pressed, and closes it on a second press.
    /// </summary>
    /// <param name="node">The trigger.</param>
    /// <param name="openOnHover">
    /// Whether the pointer resting on it opens the menu too, or <see langword="null"/> for the default: on for a
    /// submenu's trigger, off otherwise. A menubar's triggers don't open on hover.
    /// </param>
    /// <param name="delay">
    /// How long the pointer rests on it before the menu opens, or <see langword="null"/> for the menu's delay (100 ms).
    /// </param>
    /// <param name="closeDelay">
    /// How long after the pointer leaves the menu closes, when hover opened it, or <see langword="null"/> for at once.
    /// </param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether this trigger is disabled, or <see langword="null"/> if it is
    /// disabled only with the menu.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>Once the trigger is pressed, the pointer can be held and let go over an item to choose it. Down opens the
    /// menu on its first item and Up on its last; Enter and Space on its first. Opened by hover, the menu doesn't take
    /// focus, and a press within 500 ms keeps it open.</para>
    /// <para>For a submenu the trigger is an item of the parent menu that opens on hover unless told not to; for a
    /// <see cref="ContextMenu"/> it is the area the menu opens over.</para>
    /// </remarks>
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
    /// Makes the node where the menu lives in the tree: a node taking no space that holds what
    /// <paramref name="build"/> makes while the menu is open or closing.
    /// </summary>
    /// <param name="build">The function that builds the menu's positioner and what it holds.</param>
    /// <param name="keepMounted">Whether to build it once and hide it while closed, rather than build it each time it opens.</param>
    /// <returns>The portal's node.</returns>
    /// <remarks>
    /// Place it just after the trigger (a submenu's in its parent's popup, beside its trigger), so Tab goes on from the
    /// menu to what follows the trigger.
    /// </remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        _store.Disabled = Off(null);
        var host = _store.Portal(build, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        if (_parent is { } parent)
        {
            Effect(() =>
            {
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

    /// <summary>Makes a node the box placed beside the trigger.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">How to place it, or <see langword="null"/> for the menu's defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// By default it goes below the trigger, centered; a submenu's beside its item, at its start; and a context menu's at
    /// the pointer, its corner just above and right of it. It flips to the other side, and slides along its side, to stay
    /// in the window.
    /// </remarks>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        if (options is null && _context)
        {
            options = new PositionerOptions { SideOffset = -5, AlignOffset = 2 };
        }

        return _store.Positioner(node, options);
    }

    /// <summary>Makes a node the menu's surface: a menu to assistive technology, named by its trigger.</summary>
    /// <param name="node">The surface.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds <see cref="NodeStates.Open"/>, <see cref="NodeStates.Instant"/>, <see cref="NodeStates.Starting"/> and
    /// <see cref="NodeStates.Ending"/>. It holds focus while nothing is highlighted; the arrow keys then go to the first
    /// item or the last.
    /// </remarks>
    public Node Popup(Node node)
    {
        _popup = node;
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

    /// <summary>Makes a node an arrow pointing at the trigger.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is placed as a tooltip's is; see <see cref="Tooltip.Arrow"/>.</remarks>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Makes a node a backdrop that covers the window under the menu while it shows.</summary>
    /// <param name="node">The backdrop.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press on it is a press outside. The pointer passes through it while the menu was opened by hover.
    /// </remarks>
    public Node Backdrop(Node node) => _store.Backdrop(node, _context ? null : () => _store.Reason == ChangeReason.TriggerHover);

    /// <summary>Makes a node an item that does something when chosen.</summary>
    /// <param name="node">The item.</param>
    /// <param name="onClick">What choosing it does, or <see langword="null"/> for nothing.</param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether the item is disabled, or <see langword="null"/> if it is disabled
    /// only with the menu.
    /// </param>
    /// <param name="closeOnClick">Whether choosing it closes the menu, and every menu it was opened from.</param>
    /// <param name="label">
    /// The text typing matches, when the item's own text isn't it, or <see langword="null"/> to match its text.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A click, Enter, Space, or the pointer let go over it after a press on the trigger chooses it. A disabled item can
    /// still be highlighted, and does nothing.
    /// </remarks>
    public Node Item(Node node, Action<ClickEvent>? onClick = null, Func<bool>? disabled = null, bool closeOnClick = true,
        string? label = null)
    {
        var e = AddItem(node, Role.MenuItem, disabled, closeOnClick, label);
        e.OnClick = onClick;
        return node;
    }

    /// <summary>Makes a node an item that goes somewhere.</summary>
    /// <param name="node">The item.</param>
    /// <param name="navigate">What choosing it does: going where it leads.</param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open, as the app moves on.</param>
    /// <param name="label">
    /// The text typing matches, when the item's own text isn't it, or <see langword="null"/> to match its text.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>It is never disabled with the menu.</remarks>
    public Node LinkItem(Node node, Action<ClickEvent> navigate, bool closeOnClick = false, string? label = null)
    {
        var e = AddItem(node, Role.MenuItem, null, closeOnClick, label, link: true);
        e.OnClick = navigate;
        return node;
    }

    /// <summary>Makes a node an item that is checked or not; choosing it turns it over.</summary>
    /// <param name="node">The item.</param>
    /// <param name="isChecked">The signal holding whether the item is checked: the item reads and sets it.</param>
    /// <param name="onChange">
    /// The handler asked before the item changes, with the value it would take, or <see langword="null"/> for none.
    /// Canceling the details keeps it as it is.
    /// </param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether the item is disabled, or <see langword="null"/> if it is disabled
    /// only with the menu.
    /// </param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open.</param>
    /// <param name="label">
    /// The text typing matches, when the item's own text isn't it, or <see langword="null"/> to match its text.
    /// </param>
    /// <returns>The node.</returns>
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

    /// <summary>Makes a group of radio items, of which one is chosen.</summary>
    /// <typeparam name="T">The type of the items' values.</typeparam>
    /// <param name="value">The signal holding the chosen item's value: the group reads and sets it.</param>
    /// <param name="onChange">
    /// The handler asked before the value changes, with the value it would take, or <see langword="null"/> for none.
    /// Canceling the details keeps it as it is.
    /// </param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether every item of the group is disabled, or <see langword="null"/> if
    /// they are disabled only on their own or with the menu.
    /// </param>
    /// <returns>
    /// The group. Give its <see cref="MenuRadioGroup{T}.Root"/> the node holding the items, and make each with
    /// <see cref="MenuRadioGroup{T}.Item"/>.
    /// </returns>
    public MenuRadioGroup<T> RadioGroup<T>(Signal<T> value, ChangeHandler<T>? onChange = null, Func<bool>? disabled = null) =>
        new(this, value, onChange, disabled);

    /// <summary>Makes a node hold a checkbox or radio item's mark, built while the item is checked.</summary>
    /// <param name="into">The node that holds the mark.</param>
    /// <param name="shown">A function, read as a signal, that says whether the mark shows: whether the item is checked.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether to build the mark once and keep it, so that only its states change.</param>
    /// <returns>The node <paramref name="into"/>.</returns>
    /// <remarks>
    /// The mark holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> as it goes. It is
    /// hidden from assistive technology, which hears the item's state.
    /// </remarks>
    public Node Indicator(Node into, Func<bool> shown, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into.AccessibilityHidden(), shown, build, keepMounted, () => shown() ? NodeStates.Checked : 0, null);

    /// <summary>Makes a node a group of items.</summary>
    /// <param name="node">The group.</param>
    /// <param name="label">The node that names the group, often its <see cref="GroupLabel"/>, or the default node for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>In a filterable menu it hides while none of its items match.</remarks>
    public Node Group(Node node, Node label = default)
    {
        HidesWhenEmpty(node.Role(Role.Group));
        if (label.IsAlive)
        {
            node.LabelledBy(label);
        }

        return node;
    }

    /// <summary>Makes a node a group's heading.</summary>
    /// <param name="node">The heading.</param>
    /// <returns>The node.</returns>
    /// <remarks>Give it to <see cref="Group"/> as the label: it names the group, and isn't read again on its own.</remarks>
    public Node GroupLabel(Node node) => node.AccessibilityHidden();

    /// <summary>Makes a node a line between items.</summary>
    /// <param name="node">The line.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is a separator to assistive technology, running across the menu's orientation.</remarks>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(
        _orientation == Iodine.CSUI.Orientation.Vertical ? Iodine.CSUI.Orientation.Horizontal : Iodine.CSUI.Orientation.Vertical);

    /// <summary>Opens the menu from code.</summary>
    /// <param name="trigger">The trigger to open it on, one of its own, or the default node for none.</param>
    /// <remarks>The menu takes focus as when pressed.</remarks>
    /// <exception cref="ArgumentException"><paramref name="trigger"/> isn't one of the menu's triggers.</exception>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the menu from code.</summary>
    public void Hide() => _store.Hide();

    internal Entry AddItem(Node node, Role role, Func<bool>? disabled, bool closeOnClick, string? label, bool link = false)
    {
        var e = new Entry(this, node) { Disabled = link ? null : Off(disabled), CloseOnClick = closeOnClick, Label = label };
        _items[node] = e;
        Root._tree![node] = e;
        if (_nav is { } nav)
        {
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
            Root._store.Request(false, ref d);
        }
    }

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

    void FocusMoved(Node to)
    {
        if (_items.ContainsKey(to))
        {
            Highlight(to);
            return;
        }
        if (to.IsAlive && _popup.IsAlive && to != _popup && _popup.Contains(to))
        {
            return;
        }

        if (_highlight.Peek().IsAlive)
        {
            Highlight(default);
        }
    }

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

    Node InitialFocus(PointerKind? method)
    {
        if (_store.ReasonNow == ChangeReason.TriggerFocus)
        {
            return default;
        }

        if (_nav is { } nav)
        {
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

    void TriggerDown(PopupTrigger t, in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || d.Pointer == PointerKind.Touch)
        {
            return;
        }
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
        _dragging = _dragStart = true;
        _armed = false;
        _armTimer.Start(ArmAfter);
    }

    void TriggerClick(PopupTrigger t, in ClickEvent e)
    {
        if (e.Pointer is PointerKind.Mouse or PointerKind.Pen)
        {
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
                _store.Request(true, ref d, again: true);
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

    (Key First, Key Last) OpenKeys()
    {
        if (_bar is { Orientation: Iodine.CSUI.Orientation.Vertical })
        {
            return (_list.Direction == TextDirection.RightToLeft ? Key.Left : Key.Right, Key.Unknown);
        }

        return (Key.Down, Key.Up);
    }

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
                _list.Move(default, forward: true);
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

    void SubmenuPress(in ClickEvent click)
    {
        if (click.Pointer is PointerKind.Mouse or PointerKind.Pen)
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.TriggerPress, _trigger);
        if (_store.IsOpenNow && _store.Sticky)
        {
            _store.Request(true, ref d, again: true);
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

    Key SubmenuOpenKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Down
        : _list.Direction == TextDirection.RightToLeft ? Key.Left : Key.Right;

    Key SubmenuCloseKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Up
        : _list.Direction == TextDirection.RightToLeft ? Key.Right : Key.Left;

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

    bool SpaceUp(KeyUpEvent k) => k.Key == Key.Space && k.Modifiers == Modifiers.None && _items.ContainsKey(_popup.FocusedInWindow());

    bool Typed(TextInputEvent text) => _nav is null && _typeahead.Text(in text);

    bool PopupKey(KeyDownEvent k)
    {
        if (k.Key == Key.Space && k.Modifiers == Modifiers.None)
        {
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
            _store.Request(false, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard));
            return true;
        }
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

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down:
                s_contextTaken = false;
                if (_dragStart)
                {
                    _dragStart = false;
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
                return;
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

            if (d.Button == MouseButton.Right && !PlatformConventions.Current.ContextMenuOnRelease)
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
            if (s_contextTaken || u.Button != MouseButton.Right || !PlatformConventions.Current.ContextMenuOnRelease)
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

    /// <summary>Opens a context menu from code at a point.</summary>
    /// <param name="at">The point, in window coordinates.</param>
    /// <exception cref="InvalidOperationException">The menu isn't a <see cref="ContextMenu"/>.</exception>
    public void ShowAt(Point at)
    {
        if (!_context)
        {
            throw new InvalidOperationException("Iodine: Only a context menu opens at a point.");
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
        _store.IgnoreOutsidePress = press;
        _graceTimer.Stop();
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
/// A context menu: the menu that opens where the secondary button is pressed over an area, where a finger rests half a
/// second, or under focus at the keyboard's menu key or Shift+F10.
/// </summary>
/// <remarks>
/// <para>On Windows it opens where the secondary button comes up, as Windows' own context menus do.</para>
/// <para>It has every part of a <see cref="Menu"/>; its <see cref="Menu.Trigger"/> is the area, which has no role of its
/// own, so give the same actions a visible control too. It holds the window while open (Tab keeps to it, assistive
/// technology finds only it, the pointer reaches nothing else) and gives focus back to what held it.</para>
/// </remarks>
public sealed class ContextMenu : Menu
{
    /// <summary>Initializes a new instance of the <see cref="ContextMenu"/> class.</summary>
    /// <param name="open">Whether the menu starts open.</param>
    /// <remarks>The menu keeps its own state.</remarks>
    public ContextMenu(bool open = false) : base(Signal(open), context: true) { }

    /// <summary>Initializes a new instance of the <see cref="ContextMenu"/> class.</summary>
    /// <param name="open">The signal holding whether the menu is open: the menu reads and sets it.</param>
    public ContextMenu(Signal<bool> open) : base(open, context: true) { }
}

/// <summary>The radio items of a menu, of which one is chosen.</summary>
/// <typeparam name="T">The type of the items' values.</typeparam>
/// <remarks>Made by <see cref="Menu.RadioGroup{T}"/>.</remarks>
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

    /// <summary>Gets the signal holding the chosen item's value.</summary>
    /// <value>The signal: the group reads and sets it.</value>
    public Signal<T> Value { get; }

    /// <summary>Makes a node the group holding the items.</summary>
    /// <param name="node">The group.</param>
    /// <returns>The node.</returns>
    /// <remarks>In a filterable menu it hides while none of its items match.</remarks>
    public Node Root(Node node) => _menu.HidesWhenEmpty(node.Role(Role.Group));

    /// <summary>Tells whether the item for a value is the chosen one.</summary>
    /// <param name="value">The item's value.</param>
    /// <returns><see langword="true"/> if it is the chosen one; otherwise, <see langword="false"/>.</returns>
    /// <remarks>It reads as a signal: a binding that calls it runs again when that item is chosen or stops being.</remarks>
    public bool IsChosen(T value) => _chosen.IsSelected(new ValueKey<T>(value));

    /// <summary>Makes a node the item for a value.</summary>
    /// <param name="node">The item.</param>
    /// <param name="value">The value choosing it gives the group.</param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether the item is disabled, or <see langword="null"/> if it is disabled
    /// only with its group or the menu.
    /// </param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open.</param>
    /// <param name="label">
    /// The text typing matches, when the item's own text isn't it, or <see langword="null"/> to match its text.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Choosing it asks the group's change handler, even when it is chosen already (the handler can cancel), and makes
    /// its value the group's.
    /// </remarks>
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
