using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What every menu has, whatever its items' keys: its trigger, its popover, its submenus, its place in a menubar.
/// Make a <see cref="Menu{TKey}"/>, or a <see cref="ContextMenu{TKey}"/>.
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
public abstract class Menu
{
    static readonly TimeSpan ArmAfter = TimeSpan.FromMilliseconds(200),
        ReleaseWindow = TimeSpan.FromMilliseconds(500);
    const float ReleaseSlop = 1;

    private protected readonly Popup _store;
    private protected readonly Signal<Node> _menuNode = Signal<Node>(default);
    private protected readonly bool _context;
    readonly List<Menu> _submenus = new();
    readonly Ticker _armTimer, _lateTimer, _graceTimer;
    readonly HeldFinger _finger;
    PopupTrigger? _fingerOn;
    Menu? _parent;
    Menubar? _bar;
    Node _trigger, _region;
    Func<bool>? _regionDisabled;
    Orientation _orientation = Iodine.CSUI.Orientation.Vertical;
    bool _openLast;
    bool _dragging, _dragStart, _armed, _clickCloses;

    Point _at;
    bool _releaseArmed, _late;
    [ThreadStatic] static bool s_contextTaken;

    private protected Menu(Signal<bool> open, bool context)
    {
        _context = context;
        Direction = ReadingDirection.Value;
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
        _armTimer = Ticker(() => _armed = true);
        _lateTimer = Ticker(() => _late = true);
        _graceTimer = Ticker(() => _store.IgnoreOutsidePress = false);
        _finger = new HeldFinger(OpenHeld);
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
    public bool Loop { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the pointer moving over an item highlights it.</summary>
    /// <value><see langword="true"/> if it highlights the item; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the menu holds the window while pressed open.</summary>
    /// <value><see langword="true"/> if it holds the window; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>
    /// While it holds the window, the pointer reaches nothing but the menu and its trigger (the views behind don't
    /// scroll), and a press elsewhere only closes it. A submenu, and a menu opened by hover, never hold it; one opened by
    /// touch holds it only while it is about as wide as the window (<see cref="Popup.SpansWindow"/>), so a narrow menu
    /// leaves the page to scroll under the finger. A menubar's menus follow the bar's <see cref="Menubar.Modal"/>.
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
        init => _orientation = value;
    }

    /// <summary>Gets or initializes which way the layout reads, for the arrow keys.</summary>
    /// <value>The reading direction. The default is <see cref="UI.ReadingDirection"/> where the menu is made.</value>
    public TextDirection Direction { get; init; }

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
    /// A submenu's <see cref="Trigger"/> is an item of the parent, made with the parent's <c>Item</c>, and the submenu
    /// opens beside it, at its start. Choosing one of its items closes both, and it closes with the parent, for the same
    /// reason.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The menu is a <see cref="ContextMenu{TKey}"/>, which has no parent menu.</exception>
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

    /// <summary>Gets a value indicating whether the menu is a submenu.</summary>
    /// <value><see langword="true"/> if it has a <see cref="Parent"/>; otherwise, <see langword="false"/>.</value>
    public bool Nested => _parent is not null;

    internal bool IsOpenNow => _store.IsOpenNow;
    internal Node TriggerNode => _trigger;
    private protected Popup RootPopup => Root._store;

    /// <summary>What the menu is about, where it isn't what has focus: a context menu's area, or what had focus before the bar the menu is in.</summary>
    private protected Node About => Root is { _bar: { } bar } ? bar.FocusBefore : Root._region;

    private protected Node ActsFrom => RootPopup.ActionSource(About);

    /// <summary>Forgets the submenus whose items have gone: those of a menu over <see cref="NativeMenuItems"/> are made with its items, each time it opens.</summary>
    private protected void ForgetSubmenus()
    {
        for (int i = _submenus.Count - 1; i >= 0; i--)
        {
            if (!_submenus[i]._trigger.IsAlive)
            {
                _submenus.RemoveAt(i);
            }
        }
    }

    private protected Menu Root => _parent?.Root ?? this;

    private protected bool IsDisabled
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
    /// <para>Once the trigger is pressed, the pointer can be held and let go over an item to choose it. A finger opens the menu
    /// as it lifts, or by resting on the trigger where <see cref="PlatformConventions.MenuHoldDelay"/> says so, and can then
    /// slide to an item as the mouse does. Down opens the
    /// menu on its first item and Up on its last; Enter and Space on its first. Opened by hover, the menu doesn't take
    /// focus, and a press within 500 ms keeps it open.</para>
    /// <para>For a submenu the trigger is an item of the parent menu, made with the parent's <c>Item</c> first, that opens
    /// on hover unless told not to; for a <see cref="ContextMenu{TKey}"/> it is the area the menu opens over.</para>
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

        node.Role(_bar is null ? Role.Button : Role.MenuItem).HasPopup(AccessPopup.Menu).Expanded(() => _store.OpenOn(t))
            .Controls(() => _store.OpenOn(t) ? _menuNode.Value : default);
        node.OnMouseDown(d => TriggerDown(t, in d)).OnPan(_ => _dragging || _finger.Holds);
        node.OnClick(e => TriggerClick(t, in e));
        _finger.Keep(node);
        node.OnKeyDown(k => TriggerKey(t, k));
        node.OnTextInput(text => _store.OpenOnNow(t) && TypeFromTrigger(in text), keyboard: false);
        _bar?.Add(this, node, off);
        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: _bar is not null);
    }

    /// <summary>
    /// Makes the menu's popover: a node taking no space where the menu lives in the tree, holding the surface
    /// <paramref name="build"/> makes, placed beside the trigger while the menu is open or closing.
    /// </summary>
    /// <param name="build">
    /// The function that builds the surface: the menu itself, or a surface holding the menu's <c>List</c> (and a filter's
    /// field).
    /// </param>
    /// <param name="options">
    /// How to place the surface, or <see langword="null"/> for the menu's defaults: below the trigger, centered; a
    /// submenu's beside its item, at its start; a context menu's at the pointer, its corner just above and right of it.
    /// </param>
    /// <param name="keepMounted">Whether to build it once and hide it while closed, rather than build it each time it opens.</param>
    /// <returns>The popover's node.</returns>
    /// <remarks>
    /// <para>The surface is a menu to assistive technology, named by its trigger, and holds
    /// <see cref="NodeStates.Open"/>, <see cref="NodeStates.Instant"/>, <see cref="NodeStates.Starting"/> and
    /// <see cref="NodeStates.Ending"/>. It holds focus while nothing is highlighted; the arrow keys then go to the first
    /// item or the last. It flips to the other side, and slides along its side, to stay in the window.</para>
    /// <para>Place it just after the trigger (a submenu's in its parent's surface, beside its trigger), so Tab goes on
    /// from the menu to what follows the trigger.</para>
    /// </remarks>
    public Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false)
    {
        _store.Disabled = Off(null);
        if (options is null && _context)
        {
            options = new PositionerOptions { SideOffset = -5, AlignOffset = 2 };
        }

        FollowItems();
        var host = _store.Portal(() =>
        {
            BeginBuild();
            return MakeSurface(build(), options);
        }, keepMounted);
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

    /// <summary>Makes a node an arrow pointing at the trigger.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is placed as a tooltip's is; see <see cref="Tooltip.Arrow"/>.</remarks>
    public Node Arrow(Node node) => _store.Arrow(node);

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

    /// <summary>Makes a node a group's heading.</summary>
    /// <param name="node">The heading.</param>
    /// <returns>The node.</returns>
    /// <remarks>Give it to the menu's <c>Group</c> as the label: it names the group, and isn't read again on its own.</remarks>
    public Node GroupLabel(Node node) => node.AccessibilityHidden();

    /// <summary>Makes a node a line between items.</summary>
    /// <param name="node">The line.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is a separator to assistive technology, running across the menu's orientation.</remarks>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(
        _orientation == Iodine.CSUI.Orientation.Vertical ? Iodine.CSUI.Orientation.Horizontal : Iodine.CSUI.Orientation.Vertical);

    /// <summary>Returns the binding an item shows for the action it dispatches, from the keymap of the window the menu is in.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The binding, or <see langword="null"/> if no keys dispatch the action.</returns>
    /// <remarks>It is for an item's row as it is built, which is in no window yet: see <see cref="NodeExtensions.BindingFor"/>, which reads it.</remarks>
    public KeyBinding? BindingFor(object action) => ActsFrom is { IsAlive: true } from ? from.BindingFor(action) : Keymap.Default.BindingFor(action);

    /// <summary>Opens the menu from code, beside any node.</summary>
    /// <param name="trigger">The node to open it on: one of its triggers, or any other; the default node for none.</param>
    /// <remarks>The menu takes focus as when pressed.</remarks>
    /// <exception cref="ArgumentException"><paramref name="trigger"/> has been freed.</exception>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the menu from code.</summary>
    public void Hide() => _store.Hide();

    private protected abstract void BeginBuild();

    private protected abstract Node MakeSurface(Node node, PositionerOptions? options);

    private protected abstract void FocusMoved(Node to);

    private protected abstract void Hover(in WindowPointerEvent e, bool slides);

    private protected abstract Node InitialFocusOf(PointerKind? method, bool last);

    private protected abstract bool TypeFromTrigger(in TextInputEvent text);

    private protected abstract bool MoveFromTrigger(KeyDownEvent k);

    private protected abstract bool FocusEdge(bool last);

    private protected abstract bool ItemRelease(Node target, in ClickEvent click, bool choose);

    private protected abstract void Cleared();

    private protected virtual void Opening(bool open) { }

    private protected virtual bool MakesItems() => true;

    /// <summary>Makes the items of a menu opened by its signal, which is asked nothing first. Only a menu whose items are made follows it.</summary>
    private protected virtual void FollowItems() { }

    private protected virtual bool Filtered => false;

    private protected virtual Node FilterField => default;

    internal abstract void AttachSubmenu(Node trigger, Menu submenu);

    private protected void CloseSubmenusBut(Menu? keep)
    {
        foreach (var sub in _submenus)
        {
            if (sub.IsOpenNow && sub != keep)
            {
                sub._store.Request(false, new ChangeDetails(ChangeReason.SiblingOpen));
            }
        }
    }

    private protected bool AnySubmenuOpen()
    {
        foreach (var sub in _submenus)
        {
            if (sub.IsOpenNow)
            {
                return true;
            }
        }

        return false;
    }

    private protected bool SubmenuInCorridor()
    {
        foreach (var sub in _submenus)
        {
            if (sub._store.InCorridor)
            {
                return true;
            }
        }

        return false;
    }

    private protected void CloseAll(ref ChangeDetails d) => Root._store.Request(false, ref d);

    private protected bool IsForward(Key key) => _orientation == Iodine.CSUI.Orientation.Vertical ? key == Key.Down
        : key == (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right);

    private protected bool IsBackward(Key key) => _orientation == Iodine.CSUI.Orientation.Vertical ? key == Key.Up
        : key == (Direction == TextDirection.RightToLeft ? Key.Right : Key.Left);

    private protected bool ReleaseOn(Node target, in ClickEvent click, bool choose)
    {
        if (ItemRelease(target, in click, choose))
        {
            return true;
        }

        foreach (var sub in _submenus)
        {
            if (sub.ReleaseOn(target, in click, choose))
            {
                return true;
            }
        }

        return false;
    }

    void Changing(bool open, ref ChangeDetails d)
    {
        OnChange?.Invoke(open, ref d);
        if (open && !d.IsCanceled && (_context || !_store.IsOpenNow) && !MakesItems())
        {
            d.Cancel();
        }

        if (d.IsCanceled)
        {
            return;
        }

        Opening(open);
        if (!open || _parent is not { } parent)
        {
            return;
        }

        parent._store.HoldOpen();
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
        _finger.LetGo();
        Cleared();
    }

    Node InitialFocus(PointerKind? method)
    {
        if (_store.ReasonNow == ChangeReason.TriggerFocus)
        {
            return default;
        }

        bool last = _openLast;
        _openLast = false;
        return InitialFocusOf(method, last);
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

        if (!Modal || _store.Reason == ChangeReason.TriggerHover || Pointers.Taps(_store.OpenMethod) && !_store.SpansWindow)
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
        _finger.Lands(d.PointerId);
        if (d.Button == MouseButton.Left && Pointers.Taps(d.Pointer) && _bar is null && !_store.IsOpenNow && !t.IsDisabled)
        {
            _fingerOn = t;
            _finger.Press(t.Node, in d);
        }

        if (d.Button != MouseButton.Left || Pointers.Taps(d.Pointer))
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

    void OpenHeld(PointerKind pointer)
    {
        if (_fingerOn is { } t && !_store.IsOpenNow)
        {
            _openLast = false;
            Press(t, new ChangeDetails(ChangeReason.TriggerPress, pointer, trigger: t.Node));
        }
    }

    void TriggerClick(PopupTrigger t, in ClickEvent e)
    {
        if (_finger.Takes(in e))
        {
            return;
        }

        if (Pointers.Clicks(e.Pointer))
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
        if (_bar is null)
        {
            return MoveFromTrigger(k);
        }

        return k.Key == first && FocusEdge(last: false);
    }

    (Key First, Key Last) OpenKeys()
    {
        if (_bar is { Orientation: Iodine.CSUI.Orientation.Vertical })
        {
            return (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right, Key.Unknown);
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
        parent.AttachSubmenu(node, this);
        if (parent.Filtered && _store.FinalFocusTo is null)
        {
            _store.FinalFocusTo = _ => parent.FilterField;
        }

        node.HasPopup(AccessPopup.Menu).Expanded(() => _store.OpenOn(t)).Controls(() => _store.OpenOn(t) ? _menuNode.Value : default);
        if (!openOnHover)
        {
            node.OnMouseDown(d =>
            {
                if (d.Button == MouseButton.Left && !Pointers.Taps(d.Pointer))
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
                FocusEdge(last: false);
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

    internal void SubmenuPress(in ChangeDetails pressed)
    {
        if (Pointers.Clicks(pressed.Pointer))
        {
            return;
        }

        var d = new ChangeDetails(ChangeReason.TriggerPress, pressed.Pointer, pressed.Modifiers, _trigger);
        if (_store.IsOpenNow && _store.Sticky)
        {
            _store.Request(true, ref d, again: true);
            return;
        }
        Toggle(d);
    }

    internal void OpenFromFilter(Node trigger)
    {
        if (IsDisabled)
        {
            return;
        }

        _openLast = false;
        _store.StopTimers();
        if (_store.IsOpenNow)
        {
            FocusEdge(last: false);
        }
        else
        {
            _store.Request(true, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard, trigger: trigger));
        }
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

    private protected Key SubmenuOpenKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Down
        : Direction == TextDirection.RightToLeft ? Key.Left : Key.Right;

    Key SubmenuCloseKey() => _orientation == Iodine.CSUI.Orientation.Horizontal ? Key.Up
        : Direction == TextDirection.RightToLeft ? Key.Right : Key.Left;

    private protected bool PopupKey(KeyDownEvent k)
    {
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
        if (_bar is { } bar && _parent is null && !IsForward(k.Key) && !IsBackward(k.Key) && bar.IsMainKey(k.Key, out bool forward))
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
                if (InOwn(e.Target))
                {
                    _store.HoldOpen();
                }

                if (_dragStart)
                {
                    _dragStart = false;
                }
                else if (e.PointerId == 0)
                {
                    _dragging = false;
                }

                break;
            case PointerPhase.Move:
                if (_parent is not null && InOwn(e.Target))
                {
                    _store.HoldOpen();
                }

                Hover(in e, slides: Root._finger.Slides(in e));
                if (_bar is { } bar && _parent is null)
                {
                    bar.PointerMoved(this, in e);
                }

                break;
            case PointerPhase.Up:
                s_contextTaken = false;
                if (_context && !_graceTimer.IsRunning)
                {
                    _store.IgnoreOutsidePress = false;
                }

                if (_parent is null && _finger.Holds)
                {
                    if (_finger.Lifts(in e))
                    {
                        Root.ReleaseOn(e.Target, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer), choose: true);
                    }
                }
                else if (_parent is null)
                {
                    _finger.Lifts(in e);
                    if (e.PointerId == 0)
                    {
                        Release(in e);
                    }
                }

                break;
        }
    }

    internal bool Holds(Node node) => InTree(node);

    bool InOwn(Node target)
    {
        var positioner = _store.PositionerNode;
        return target.IsAlive && positioner.IsAlive && positioner.Contains(target);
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
        if (!_armed || e.Button != MouseButton.Left || e.IsCanceled || !_store.IsOpenNow)
        {
            return;
        }

        _armed = false;
        if (Root.ReleaseOn(e.Target, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer), choose: true))
        {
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

            if (d.Button == MouseButton.Right && !PlatformConventions.Current.ContextMenuOnRelease && !node.OpensNativeMenu(d.Position, d.Pointer))
            {
                s_contextTaken = ContextOpen(d.Position, d.Pointer, d.Modifiers, press: true);
            }
        });
        node.OnLongPress(LongPressed);
        node.OnMouseUp(u =>
        {
            if (s_contextTaken || u.IsCanceled || u.Button != MouseButton.Right || !PlatformConventions.Current.ContextMenuOnRelease
                || node.OpensNativeMenu(u.Position, u.Pointer))
            {
                return;
            }

            s_contextTaken = ContextOpen(u.Position, u.Pointer, u.Modifiers, press: false);
        });
        node.OnKeyDown(k =>
        {
            if (!(k.Key == Key.Menu && k.Modifiers == Modifiers.None || k.Key == Key.F10 && k.Modifiers == Modifiers.Shift)
                || node.OpensNativeMenu(default, PointerKind.Keyboard))
            {
                return false;
            }

            var focused = node.FocusedInWindow();
            var box = (focused.IsAlive && node.Contains(focused) ? focused : node).WindowBounds().Box;
            return ContextOpenByKey(new Point(box.X, box.Y + box.Height), k.Modifiers);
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
    /// <exception cref="InvalidOperationException">The menu isn't a <see cref="ContextMenu{TKey}"/>.</exception>
    public void ShowAt(Point at)
    {
        if (!_context)
        {
            throw new InvalidOperationException("Iodine: Only a context menu opens at a point.");
        }

        ContextOpen(at, PointerKind.Keyboard, Modifiers.None, press: false, reason: ChangeReason.ImperativeAction);
    }

    /// <summary>Opens a context menu at a point for what is being handled: the press or the release of a button, or a key.</summary>
    /// <remarks>
    /// It is for a menu that something other than its <see cref="Trigger"/> opens, and behaves as that one's: a button that is still held chooses the item
    /// it is let go over, and a key puts the menu's corner at <paramref name="at"/> and highlights the first item. Where
    /// <see cref="PlatformConventions.ContextMenuOnRelease"/> is set, call it as the button comes up.
    /// </remarks>
    /// <param name="at">The point, in window coordinates.</param>
    /// <param name="by">What asked for it.</param>
    /// <exception cref="InvalidOperationException">The menu isn't a <see cref="ContextMenu{TKey}"/>.</exception>
    public void ShowAt(Point at, PointerKind by)
    {
        if (!_context)
        {
            throw new InvalidOperationException("Iodine: Only a context menu opens at a point.");
        }

        if (by == PointerKind.Keyboard)
        {
            ContextOpenByKey(at, Modifiers.None);
        }
        else
        {
            ContextOpen(at, by, Modifiers.None, press: Pointers.Clicks(by) && !PlatformConventions.Current.ContextMenuOnRelease);
        }
    }

    /// <summary>Opens the menu with its corner at a point, where the one the pointer opens lies a little over it.</summary>
    bool ContextOpenByKey(Point at, Modifiers modifiers)
    {
        _openLast = false;
        return ContextOpen(new Point(at.X - 2, at.Y + 5), PointerKind.Keyboard, modifiers, press: false);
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

    bool LongPressed(LongPressEvent e)
    {
        if (!Pointers.Taps(e.Pointer) || AreaDisabled)
        {
            return false;
        }

        if (ContextOpen(e.Position, e.Pointer, Modifiers.None, press: false, box: new Bounds(e.Position.X, e.Position.Y, 10, 10)))
        {
            Haptics.Answer(e.Pointer, Haptic.MediumImpact);
            _store.IgnoreOutsidePress = true;
            _graceTimer.Start(ReleaseWindow);
            _finger.Opened(e.PointerId, e.Position);
        }

        return true;
    }

    void ContextRelease(in WindowPointerEvent e)
    {
        if (!_releaseArmed)
        {
            return;
        }

        _releaseArmed = false;
        if (e.Button != MouseButton.Right || e.IsCanceled || !_store.IsOpenNow)
        {
            return;
        }

        bool moved = MathF.Abs(e.Position.X - _at.X) > ReleaseSlop || MathF.Abs(e.Position.Y - _at.Y) > ReleaseSlop;
        if (ReleaseOn(e.Target, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer), moved))
        {
            return;
        }
        if (_late && !InTree(e.Target))
        {
            _store.Request(false, new ChangeDetails(ChangeReason.CancelOpen, e.Pointer, e.Modifiers));
        }
    }

    private protected Func<bool>? Off(Func<bool>? own)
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
/// What every menu whose items come from data has, whatever opens it: its items by key, its popover and list, its
/// filter. Make a <see cref="Menu{TKey}"/>, or a <see cref="ContextMenu{TKey}"/>.
/// </summary>
/// <typeparam name="TKey">The type of the items' keys.</typeparam>
public abstract partial class MenuBase<TKey> : Menu
    where TKey : notnull
{
    static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;
    Dictionary<TKey, ItemInfo>? _infos;
    readonly Dictionary<TKey, Menu> _opens = new();
    readonly LateStart? _makesList;
    SelectableList<TKey>? _list;
    Func<KeyDownEvent, bool>? _popupKey;
    Func<KeyUpEvent, bool>? _spaceUp;
    IListLayout? _layout;
    Node _surface, _listNode, _pointerItem;
    Point _lastMove;
    bool _listBuilt, _itemsMade, _hasActions;
    TKey _lastKey = default!;
    Node _lastItem;

    private protected MenuBase(IKeyedCollection<TKey> items, Signal<bool> open, bool context) : base(open, context)
    {
        Items = items;
        if (!Reactive.CurrentOwner.IsDisposed)
        {
            _makesList = new LateStart(() => _list = MakeList());
        }
    }

    /// <summary>Gets the items.</summary>
    /// <value>The collection the menu shows.</value>
    public IKeyedCollection<TKey> Items { get; }

    /// <summary>Gets or initializes what choosing an item does: an item made with <see cref="Item(Node, TKey, bool)"/> or
    /// <see cref="LinkItem"/>.</summary>
    /// <value>The handler, given the item's key and what chose it, or <see langword="null"/> for none.</value>
    public Action<TKey, ChangeDetails>? OnAction { get; init; }

    /// <summary>
    /// Gets or sets where the items lie, for Page Up and Page Down and for bringing an item into view before its row is
    /// made: a <see cref="Iodine.CSUI.VirtualList{T}"/>.
    /// </summary>
    /// <value>The layout, or <see langword="null"/> to measure rows as they lie.</value>
    public IListLayout? Layout
    {
        get => _layout;
        set
        {
            _layout = value;
            if (_list is { } list)
            {
                list.Layout = value;
            }
        }
    }

    /// <summary>Gets the items that show: those matching the filter's query, or every item without a filter.</summary>
    /// <value>The items, read as a signal.</value>
    /// <remarks>Make a <see cref="Iodine.CSUI.VirtualList{T}"/> of a filterable menu over these.</remarks>
    public IKeyedCollection<TKey> Shown => Nav.Collection is var shown && shown is Listed ? Items : shown;

    /// <summary>The list of what shows, made at its first use with the owner the menu was made in, or with none.</summary>
    private protected SelectableList<TKey> Nav
    {
        get
        {
            if (_list is null)
            {
                _makesList?.Ensure();
            }

            return _list ??= Reactive.RunWithOwner(default, MakeList);
        }
    }

    /// <summary>Returns a value indicating whether an item is highlighted: the one the arrow keys or the pointer came to last.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when it is highlighted.</returns>
    /// <remarks>It reads as a signal: a binding that calls it runs again when that item is highlighted or stops being.</remarks>
    public bool IsHighlighted(TKey key) => Nav.IsFocused(key);

    /// <summary>
    /// Returns a value indicating whether an item is disabled: the collection says it is, or its action (<see cref="ActionItem{TAction}"/>)
    /// finds no handler.
    /// </summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> if the item is disabled; otherwise, <see langword="false"/>, as for a key the collection doesn't have.</returns>
    /// <remarks>
    /// It reads as a signal. The item's node holds <see cref="NodeStates.Disabled"/> then; this is for what an item's part draws itself, such
    /// as the color of its keys.
    /// </remarks>
    public bool IsItemDisabled(TKey key) => Items.IndexOf(key) is var i and >= 0 && IsOff(i, key);

    bool IsOff(int index, TKey key) => Items.IsDisabled(index)
        || _infos is { } infos && infos.TryGetValue(key, out var info) && info is ActionInfo action && action.IsOff(this);

    /// <summary>Returns the key of the highlighted item, when one is.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns><see langword="true"/> when an item is highlighted.</returns>
    /// <remarks>It reads as a signal: a binding that calls it runs again when the highlight moves.</remarks>
    public bool TryGetHighlighted(out TKey key) => Nav.TryGetFocused(out key);

    /// <summary>Makes a node the list holding the items, the part that scrolls.</summary>
    /// <param name="node">The list.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is a menu to assistive technology, named by the trigger. The part is optional: without it, the popover's surface
    /// is the list. A filterable menu's field goes in the surface beside it.
    /// </remarks>
    public Node List(Node node)
    {
        _listBuilt = true;
        return ListRoot(node);
    }

    /// <summary>Makes a node the item with a key, that does something when chosen: <see cref="OnAction"/>.</summary>
    /// <param name="node">The item.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="closeOnClick">Whether choosing it closes the menu, and every menu it was opened from.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>A click, Enter, Space, or the pointer let go over it after a press on the trigger chooses it. It holds
    /// <see cref="NodeStates.Highlighted"/> while highlighted and <see cref="NodeStates.Disabled"/> while the collection
    /// says it is disabled; a disabled item can't be highlighted or chosen, and a press on it leaves focus where it
    /// was.</para>
    /// <para>It is a submenu's trigger too: give it to the submenu's <see cref="Menu.Trigger"/>.</para>
    /// <para>Of a menu over <see cref="NativeMenuItems"/>, it does what its item does instead of calling <see cref="OnAction"/>, and is a
    /// checkbox item if its item is one that is checked or not.</para>
    /// </remarks>
    public Node Item(Node node, TKey key, bool closeOnClick = true)
    {
        if (!closeOnClick)
        {
            Note(key, new ItemInfo { CloseOnClick = false });
        }
        else
        {
            _infos?.Remove(key);
        }

        MakeItem(node, key);
        if (Items is NativeMenuItems native && Items.IndexOf(key) is var at and >= 0 && native.IsCheckable(at))
        {
            Checkable(node, key, native);
        }

        return node;
    }

    /// <summary>Keeps what choosing an item does. It comes before the item is made, which reads whether its action has a handler.</summary>
    void Note(TKey key, ItemInfo info) => (_infos ??= new())[key] = info;

    void Checkable(Node node, TKey key, NativeMenuItems native) =>
        node.Role(Role.MenuItemCheckBox).Checked(() => Items.IndexOf(key) is var now and >= 0 && native.IsChecked(now));

    /// <summary>
    /// Makes a node the item with a key that dispatches an action when chosen, as the action's keys do, and is disabled while the
    /// action would find no handler.
    /// </summary>
    /// <typeparam name="TAction">The type of the action, by which its handler is found.</typeparam>
    /// <param name="node">The item.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="action">The action.</param>
    /// <param name="closeOnClick">Whether choosing it closes the menu, and every menu it was opened from.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>The action goes from what the menu is about: from a context menu's area, or what has focus if that is in it; from what had focus
    /// before the bar, for a menu of one; otherwise from what had focus as the menu opened, which is its button once that is pressed. <see cref="OnAction"/> isn't called. What the handler's own condition reads
    /// (<see cref="NodeExtensions.OnAction{T}(Node, Action{T}, Func{bool})"/>) is read as a signal while the menu is open, and the item
    /// stays as it was while the menu closes.</para>
    /// <para>Show the keys with <see cref="Menu.BindingFor"/>, so that they are written once, in the keymap. An item its collection says is
    /// disabled stays so, whatever the action.</para>
    /// </remarks>
    public Node ActionItem<TAction>(Node node, TKey key, TAction action, bool closeOnClick = true)
        where TAction : class
    {
        _hasActions = true;
        Note(key, new ActionInfo<TAction>(action) { CloseOnClick = closeOnClick });
        MakeItem(node, key);
        return node;
    }

    /// <summary>Makes a node the item a virtual list's row shows, one item and then another.</summary>
    /// <typeparam name="T">The type of the virtual list's items.</typeparam>
    /// <param name="node">The item.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    /// <remarks>Choosing it calls <see cref="OnAction"/> and closes the menu.</remarks>
    public Node Item<T>(Node node, VirtualRow<T> row, Func<T, TKey> key)
    {
        Nav.Row(node, row, key);
        ItemMade();
        return node;
    }

    /// <summary>Makes a node the item with a key that goes somewhere: <see cref="OnAction"/> takes the app there.</summary>
    /// <param name="node">The item.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open, as the app moves on.</param>
    /// <returns>The node.</returns>
    public Node LinkItem(Node node, TKey key, bool closeOnClick = false) => Item(node, key, closeOnClick);

    /// <summary>Makes a node the item with a key that is checked or not; choosing it turns it over.</summary>
    /// <param name="node">The item.</param>
    /// <param name="key">The item's key.</param>
    /// <param name="isChecked">The signal holding whether the item is checked: the item reads and sets it.</param>
    /// <param name="onChange">
    /// The handler asked before the item changes, with the value it would take, or <see langword="null"/> for none.
    /// Canceling the details keeps it as it is.
    /// </param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open.</param>
    /// <returns>The node.</returns>
    public Node CheckboxItem(Node node, TKey key, Signal<bool> isChecked, ChangeHandler<bool>? onChange = null,
        bool closeOnClick = false)
    {
        Note(key, new ItemInfo
        {
            CloseOnClick = closeOnClick,
            Choose = d =>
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
            },
        });
        MakeItem(node, key);
        return node.Role(Role.MenuItemCheckBox).Checked(() => isChecked.Value);
    }

    /// <summary>Makes a group of radio items, of which one is chosen.</summary>
    /// <typeparam name="T">The type of the items' values.</typeparam>
    /// <param name="value">The signal holding the chosen item's value: the group reads and sets it.</param>
    /// <param name="onChange">
    /// The handler asked before the value changes, with the value it would take, or <see langword="null"/> for none.
    /// Canceling the details keeps it as it is.
    /// </param>
    /// <returns>
    /// The group. Give its <see cref="MenuRadioGroup{TKey, T}.Root"/> the node holding the items, and make each with
    /// <see cref="MenuRadioGroup{TKey, T}.Item"/>.
    /// </returns>
    public MenuRadioGroup<TKey, T> RadioGroup<T>(Signal<T> value, ChangeHandler<T>? onChange = null) => new(this, value, onChange);

    /// <summary>Makes a node a group of items.</summary>
    /// <param name="node">The group.</param>
    /// <param name="label">The node that names the group, often its <see cref="Menu.GroupLabel"/>, or the default node for none.</param>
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

    internal void AddRadio(Node node, TKey key, Action<ChangeDetails> choose, bool closeOnClick)
    {
        Note(key, new ItemInfo { CloseOnClick = closeOnClick, Choose = choose });
        MakeItem(node, key);
        node.Role(Role.MenuItemRadio);
    }

    internal Node HidesWhenEmpty(Node group) => Filter is null ? group : group.PartHidden(() => !AnyShownIn(group));

    void MakeItem(Node node, TKey key)
    {
        var list = Nav;
        list.Row(node, key);
        if (list.UsesVirtualFocus && _filtered is { } f)
        {
            node.PartHidden(() => !f.Matches(key));
        }

        _lastItem = node;
        _lastKey = key;
        ItemMade();
    }

    SelectableList<TKey> MakeList()
    {
        IKeyedCollection<TKey> items = new Listed(this);
        bool filtered = Filter is not null;
        if (Filter is { } f)
        {
            _filtered = new FilteredCollection<TKey>(items, FilterQuery) { Match = f.Match is null ? null : MatchKey, Culture = f.Culture };
            items = _filtered;
        }

        return new SelectableList<TKey>(items, new SelectionModel<TKey>(SelectionMode.None))
        {
            Role = Role.Menu,
            Orientation = Orientation,
            Direction = Direction,
            Loop = Loop,
            UsesVirtualFocus = filtered,
            HighlightFocused = true,
            TypeToSelect = !filtered,
            SelectOnFocus = false,
            EscapeClears = false,
            HighlightOnHover = false,
            RootHoldsFocus = true,
            OnChoose = Choose,
            Layout = _layout,
        };
    }

    Node ListRoot(Node node)
    {
        _listNode = node;
        _menuNode.Value = node;
        Nav.Root(node).TabStop(false);
        node.OnKeyUp(_spaceUp ??= SpaceUp);
        if (Orientation == Iodine.CSUI.Orientation.Horizontal)
        {
            node.AccessOrientation(Iodine.CSUI.Orientation.Horizontal);
        }

        if (TriggerNode.IsAlive)
        {
            node.LabelledBy(TriggerNode);
        }

        return node;
    }

    private protected override void BeginBuild()
    {
        _listBuilt = false;
        _infos?.Clear();
        if (!_itemsMade && IsOpenNow)
        {
            MakesItems();
        }
    }

    private protected override void FollowItems()
    {
        if (Items is not NativeMenuItems)
        {
            return;
        }

        Effect(() =>
        {
            bool open = Open;
            using var untracked = UntrackScope();
            if (!open)
            {
                _itemsMade = false;
            }
            else if (!_itemsMade && !MakesItems())
            {
                Hide();
            }
        });
    }

    private protected override bool MakesItems()
    {
        if (Items is not NativeMenuItems native)
        {
            return true;
        }

        if (!native.Make(RootPopup, About))
        {
            return false;
        }

        foreach (var key in _opens.Keys)
        {
            if (Items.IndexOf(key) < 0)
            {
                _opens.Remove(key);
            }
        }

        if (_infos is { } infos)
        {
            foreach (var key in infos.Keys)
            {
                if (Items.IndexOf(key) < 0)
                {
                    infos.Remove(key);
                }
            }
        }

        ForgetSubmenus();
        return _itemsMade = true;
    }

    private protected override Node MakeSurface(Node node, PositionerOptions? options)
    {
        _surface = node;
        bool own = !_listBuilt;
        if (own)
        {
            ListRoot(node);
        }

        node.OnKeyDown(_popupKey ??= PopupKey);
        StartFilter();
        return _store.Popover(node, own ? Role.Menu : Role.Unknown, options);
    }

    void Choose(TKey key, ChangeDetails d)
    {
        if (_opens.TryGetValue(key, out var submenu))
        {
            submenu.SubmenuPress(in d);
            return;
        }

        bool close = true;
        if (_infos is { } infos && infos.TryGetValue(key, out var info))
        {
            close = info.CloseOnClick;
            if (info is ActionInfo action)
            {
                action.Run(this);
            }
            else if (info.Choose is { } choose)
            {
                choose(d);
            }
            else
            {
                Act(key, d);
            }
        }
        else
        {
            Act(key, d);
        }

        if (close && _surface.IsAlive)
        {
            CloseAll(ref d);
        }
    }

    void Act(TKey key, ChangeDetails d)
    {
        if (Items is NativeMenuItems native)
        {
            native.Run(Items.IndexOf(key));
        }
        else
        {
            OnAction?.Invoke(key, d);
        }
    }

    bool SpaceUp(KeyUpEvent k) => k.Key == Key.Space && k.Modifiers == Modifiers.None && _list is { } list
        && list.TryGetKey(_listNode.FocusedInWindow(), out _);

    void Moving(TKey key) => CloseSubmenusBut(_opens.TryGetValue(key, out var keep) ? keep : null);

    static bool IsDisabledAt(IKeyedCollection<TKey> c, TKey key)
    {
        int i = c.IndexOf(key);
        return i < 0 || c.IsDisabled(i);
    }

    int EdgeIndex(bool last)
    {
        var c = Nav.Collection;
        int n = c.Count;
        for (int k = 0; k < n; k++)
        {
            int i = last ? n - 1 - k : k;
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return -1;
    }

    void FocusHighlightedRow()
    {
        var list = Nav;
        if (!list.TryGetFocused(out var key))
        {
            return;
        }

        var row = list.RowOf(key);
        if (row.IsAlive && !row.IsFocused)
        {
            row.Focus();
        }
    }

    private protected override bool FocusEdge(bool last)
    {
        var list = Nav;
        int i = EdgeIndex(last);
        if (i < 0)
        {
            return false;
        }

        var key = list.Collection.KeyAt(i);
        if (list.UsesVirtualFocus)
        {
            list.SetCurrent(key);
            return true;
        }

        var row = list.RowOf(key);
        if (row.IsAlive)
        {
            row.Focus();
            row.ScrollIntoView();
            return true;
        }

        if (_listNode.IsAlive)
        {
            _listNode.Focus();
        }

        list.SetCurrent(key);
        return true;
    }

    private protected override Node InitialFocusOf(PointerKind? method, bool last)
    {
        if (Filter is { } f)
        {
            if (method is PointerKind.Touch or PointerKind.Pen)
            {
                return default;
            }

            if (method == PointerKind.Keyboard && (f.AutoHighlight || f.AlwaysHighlight))
            {
                FocusEdge(last);
            }

            return _input.IsAlive ? _input : _listNode;
        }

        if (method == PointerKind.Keyboard)
        {
            return FocusEdge(last) ? default : _listNode;
        }

        return Nested ? default : _listNode;
    }

    private protected override bool TypeFromTrigger(in TextInputEvent text)
    {
        if (Filter is not null)
        {
            if (_input.IsAlive && _input.CanFocus)
            {
                _input.Focus();
            }

            return false;
        }

        if (!Nav.HandleText(in text))
        {
            return false;
        }

        FocusHighlightedRow();
        return true;
    }

    private protected override bool MoveFromTrigger(KeyDownEvent k)
    {
        if (Filter is not null)
        {
            if (k.Key is not (Key.Down or Key.Up))
            {
                return false;
            }

            if (_input.IsAlive && _input.CanFocus)
            {
                _input.Focus();
            }

            MoveVirtual(k.Key == Key.Down);
            return true;
        }

        if (!IsForward(k.Key) && !IsBackward(k.Key))
        {
            return false;
        }

        Nav.HandleKey(k);
        FocusHighlightedRow();
        return true;
    }

    private protected override void FocusMoved(Node to)
    {
        if (_list is not { } list)
        {
            return;
        }

        if (!list.UsesVirtualFocus && to.IsAlive && list.TryGetKey(to, out var key) && list.RowOf(key).Equals(to))
        {
            Moving(key);
            return;
        }

        if (to.IsAlive && _surface.IsAlive && _surface.Contains(to) && (list.UsesVirtualFocus || !to.Equals(_listNode)))
        {
            return;
        }

        list.ClearFocus();
    }

    private protected override void Hover(in WindowPointerEvent e, bool slides)
    {
        if (!HighlightOnHover || !slides && !Pointers.Hovers(e.Pointer) || !IsOpenNow || !_surface.IsAlive || _list is not { } list)
        {
            return;
        }

        if (e.Position == _lastMove)
        {
            return;
        }

        _lastMove = e.Position;
        if (SubmenuInCorridor())
        {
            return;
        }

        if (list.TryGetKey(e.Target, out var key) && !IsDisabledAt(list.Collection, key))
        {
            var row = list.RowOf(key);
            _pointerItem = row;
            bool already = list.TryGetFocused(out var now) && Eq.Equals(now, key);
            if (!already || (!list.UsesVirtualFocus && !row.IsFocused))
            {
                Moving(key);
                if (slides)
                {
                    Haptics.Answer(e.Pointer, Haptic.Selection);
                }

                if (list.UsesVirtualFocus)
                {
                    list.SetCurrent(key, reveal: false);
                }
                else
                {
                    row.Focus();
                }
            }

            return;
        }

        if (!_pointerItem.IsAlive)
        {
            return;
        }

        _pointerItem = default;
        if (AnySubmenuOpen() || !list.TryGetFocused(out _))
        {
            return;
        }

        if (!list.UsesVirtualFocus)
        {
            _listNode.Focus();
        }
        else if (Filter is not { AlwaysHighlight: true })
        {
            list.ClearFocus();
        }
    }

    private protected override bool ItemRelease(Node target, in ClickEvent click, bool choose)
    {
        if (_list is not { } list || !list.TryGetKey(target, out var key))
        {
            return false;
        }

        if (!choose || IsDisabledAt(list.Collection, key))
        {
            return true;
        }

        if (!_opens.TryGetValue(key, out var submenu))
        {
            Choose(key, ChangeDetails.From(click, ChangeReason.ItemPress, list.RowOf(key)));
        }
        else if (Pointers.Taps(click.Pointer))
        {
            submenu.SubmenuPress(ChangeDetails.From(click, ChangeReason.ItemPress, list.RowOf(key)));
        }

        return true;
    }

    private protected override void Cleared()
    {
        _pointerItem = default;
        _list?.ClearFocus();
        FilterCleared();
    }

    internal override void AttachSubmenu(Node trigger, Menu submenu)
    {
        if (_lastItem.Equals(trigger))
        {
            _opens[_lastKey] = submenu;
            return;
        }

        if (!Nav.TryGetKey(trigger, out var key))
        {
            throw new InvalidOperationException("Iodine: A submenu's trigger is an item of its parent menu: make it with the parent's Item first.");
        }

        _opens[key] = submenu;
    }

    /// <summary>The items as the list has them: one whose action finds no handler is disabled there.</summary>
    sealed class Listed(MenuBase<TKey> menu) : IKeyedCollection<TKey>
    {
        public int Count => menu.Items.Count;

        public TKey KeyAt(int index) => menu.Items.KeyAt(index);

        public int IndexOf(TKey key) => menu.Items.IndexOf(key);

        public string? TextAt(int index) => menu.Items.TextAt(index);

        public bool IsDisabled(int index) => menu._hasActions ? menu.IsOff(index, menu.Items.KeyAt(index)) : menu.Items.IsDisabled(index);
    }

    class ItemInfo
    {
        public bool CloseOnClick = true;
        public Action<ChangeDetails>? Choose;
    }

    abstract class ActionInfo : ItemInfo
    {
        bool _read, _off;

        public bool IsOff(MenuBase<TKey> menu)
        {
            if (menu.RootPopup.Open || !_read)
            {
                _off = !Can(menu.ActsFrom);
                _read = true;
            }

            return _off;
        }

        public abstract void Run(MenuBase<TKey> menu);

        protected abstract bool Can(Node from);
    }

    sealed class ActionInfo<TAction>(TAction action) : ActionInfo
        where TAction : class
    {
        public override void Run(MenuBase<TKey> menu)
        {
            if (menu.ActsFrom is { IsAlive: true } from)
            {
                from.DispatchAction(action);
            }
        }

        protected override bool Can(Node from) => from.IsAlive && from.CanDispatch<TAction>();
    }
}

/// <summary>
/// A list of actions opened from a button: an app's "More" menu, a row's actions. The items come from data, by key.
/// <code>
/// var actions = new ListCollection&lt;string, string&gt;(() =&gt; ["Cut", "Copy", "Paste"], a =&gt; a, a =&gt; a);
/// var menu = new Menu&lt;string&gt;(actions) { OnAction = (key, _) =&gt; Run(key) };
/// Div().Children(
///     menu.Trigger(Div().Child(Text("Edit"))),
///     menu.Popover(() =&gt; Div().P(4).For(() =&gt; actions.Items, a =&gt; menu.Item(Div().Child(Text(a)), a)),
///         new() { SideOffset = 4 }));
/// </code>
/// </summary>
/// <remarks>
/// <para>Pressing the trigger opens the menu; the pointer held down from the trigger and let go over an item chooses
/// that item in one gesture. The arrow keys move the highlight through its items (the highlighted item holds focus),
/// skipping disabled ones; Home and End go to the ends, typing jumps to an item by its text (the collection's), and
/// Enter and Space choose. Choosing an item closes the menu and every menu it was opened from, unless the item says not
/// to; Escape closes one level, and a press outside closes them all.</para>
/// <para>Opened by a press it holds the window (<see cref="Menu.Modal"/>): the pointer reaches nothing but the menu and
/// its trigger, so the views behind don't scroll, and a press elsewhere only closes it. Focus isn't trapped: Tab leaves
/// the menu, and closes it. Opened by hover (<c>openOnHover</c>) it holds nothing and leaves focus where it is.</para>
/// <para>A submenu is a menu made with <see cref="Menu.Parent"/>: its trigger is an item of the parent, opening it on
/// hover (after the platform's delay), the arrow toward its side, Enter or Space; the other arrow, or Escape, closes it
/// again.</para>
/// <para>The items can sit in a <see cref="Iodine.CSUI.VirtualList{T}"/>: give the list to <see cref="MenuBase{TKey}.Layout"/> and make
/// its rows with <see cref="MenuBase{TKey}.Item{T}(Node, VirtualRow{T}, Func{T, TKey})"/>.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the items' keys.</typeparam>
public sealed class Menu<TKey> : MenuBase<TKey>
    where TKey : notnull
{
    /// <summary>Initializes a new instance of the <see cref="Menu{TKey}"/> class.</summary>
    /// <param name="items">The items: their keys, their text (what typing matches) and which are disabled.</param>
    /// <param name="open">Whether the menu starts open.</param>
    /// <remarks>The menu keeps its own state.</remarks>
    public Menu(IKeyedCollection<TKey> items, bool open = false) : base(items, Signal(open), context: false) { }

    /// <summary>Initializes a new instance of the <see cref="Menu{TKey}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <param name="open">The signal holding whether the menu is open: the menu reads and sets it.</param>
    public Menu(IKeyedCollection<TKey> items, Signal<bool> open) : base(items, open, context: false) { }
}

/// <summary>
/// A context menu: the menu that opens where the secondary button is pressed over an area, where a finger rests half a
/// second, or under focus at the keyboard's menu key or Shift+F10. The items come from data, by key.
/// </summary>
/// <remarks>
/// <para>On Windows it opens where the secondary button comes up, as Windows' own context menus do.</para>
/// <para>It has every part of a <see cref="Menu{TKey}"/> (<see cref="MenuBase{TKey}"/>); its <see cref="Menu.Trigger"/> is the area, which has no role
/// of its own, so give the same actions a visible control too. It holds the window while open (Tab keeps to it,
/// assistive technology finds only it, the pointer reaches nothing else) and gives focus back to what held it.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the items' keys.</typeparam>
public sealed class ContextMenu<TKey> : MenuBase<TKey>
    where TKey : notnull
{
    /// <summary>Initializes a new instance of the <see cref="ContextMenu{TKey}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <param name="open">Whether the menu starts open.</param>
    /// <remarks>The menu keeps its own state.</remarks>
    public ContextMenu(IKeyedCollection<TKey> items, bool open = false) : base(items, Signal(open), context: true) { }

    /// <summary>Initializes a new instance of the <see cref="ContextMenu{TKey}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <param name="open">The signal holding whether the menu is open: the menu reads and sets it.</param>
    public ContextMenu(IKeyedCollection<TKey> items, Signal<bool> open) : base(items, open, context: true) { }
}

/// <summary>The radio items of a menu, of which one is chosen.</summary>
/// <typeparam name="TKey">The type of the menu's keys.</typeparam>
/// <typeparam name="T">The type of the items' values.</typeparam>
/// <remarks>Made by <see cref="MenuBase{TKey}.RadioGroup{T}"/>.</remarks>
public sealed class MenuRadioGroup<TKey, T>
    where TKey : notnull
{
    readonly MenuBase<TKey> _menu;
    readonly ChangeHandler<T>? _onChange;
    readonly Selector<ValueKey<T>> _chosen;

    internal MenuRadioGroup(MenuBase<TKey> menu, Signal<T> value, ChangeHandler<T>? onChange)
    {
        _menu = menu;
        Value = value;
        _onChange = onChange;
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

    /// <summary>Makes a node the item with a key, for a value.</summary>
    /// <param name="node">The item.</param>
    /// <param name="key">The item's key in the menu's collection.</param>
    /// <param name="value">The value choosing it gives the group.</param>
    /// <param name="closeOnClick">Whether choosing it closes the menu; by default it stays open.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Choosing it asks the group's change handler, even when it is chosen already (the handler can cancel), and makes
    /// its value the group's.
    /// </remarks>
    public Node Item(Node node, TKey key, T value, bool closeOnClick = false)
    {
        _menu.AddRadio(node, key, d =>
        {
            _onChange?.Invoke(value, ref d);
            if (!d.IsCanceled)
            {
                Value.Value = value;
            }
        }, closeOnClick);
        node.Checked(() => _chosen.IsSelected(new ValueKey<T>(value)));
        return node;
    }
}
