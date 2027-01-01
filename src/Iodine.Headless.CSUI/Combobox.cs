using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What a <see cref="Combobox{TKey}"/> and an <see cref="Autocomplete{TKey}"/> share: a text field that narrows a list
/// of options below it as the user types. The options come from data, by key, and can lie in a
/// <see cref="Iodine.CSUI.VirtualList{T}"/> over <see cref="Filtered"/>.
/// </summary>
/// <remarks>
/// <para>Focus stays in the field, caret and all, while the arrow keys move a highlight through the options (a screen
/// reader reads the highlighted option as the field's active descendant), past disabled ones; Enter or a press chooses
/// one, and Escape, a press outside or focus leaving close the list.</para>
/// <para>A keystroke matches each option's text in the collection against the query (<see cref="TextFilter"/>: case,
/// accents, spaces and punctuation ignored) into <see cref="Filtered"/>, a list kept from one query to the next. Rows
/// made for every option hide while theirs doesn't match; a virtual list over <see cref="Filtered"/> makes rows for the
/// matches alone.</para>
/// <para>The field is usually outside the list, its group (<see cref="InputGroup"/>) or itself the list's anchor. Built
/// inside the popover instead, under a <see cref="Trigger"/> that opens it, it takes focus as the list opens and gives
/// it back to the trigger as it closes, and the trigger is the combo box.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
public abstract class ComboboxBase<TKey>
    where TKey : notnull
{
    private protected static readonly EqualityComparer<TKey> Eq = EqualityComparer<TKey>.Default;

    private protected const int PendNone = 0, PendChosenFirst = 1, PendChosenLast = 2, PendFirst = 3, PendRevealChosen = 4, PendRevealHighlighted = 5;

    private protected readonly Popup _store;
    private protected readonly SelectableList<TKey> _list;
    private protected readonly FilteredCollection<TKey> _filtered;
    private protected readonly Signal<string> _text;
    private protected readonly Signal<bool> _typed = Signal(false);
    private protected readonly Signal<string?> _frozen = Signal<string?>(null);
    readonly Signal<int> _itemsVersion = Signal(0);
    readonly Signal<Node> _listShown = Signal<Node>(default);
    readonly Signal<int> _pending = Signal(PendNone);
    readonly LateStart _start;
    private protected LateStart? _more;
    Memo<string> _query;
    TextFilter? _matcher;
    private protected Node _input, _trigger, _group, _listNode, _popup, _label, _chips, _clear;
    private protected bool _inside;
    bool _building, _hovering, _tapped;
    Point _lastMove;
    string? _accepted;
    Func<Length>? _tallest;

    private protected ComboboxBase(IKeyedCollection<TKey> items, SelectionModel<TKey> selection, Signal<string> text)
    {
        Items = items;
        Selection = selection;
        _text = text;
        _store = new Popup(Signal(false))
        {
            Instants = PopupInstants.Press,
            Settled = Settled,
            OnChange = (bool open, ref ChangeDetails d) => OpenChanging(open, ref d),
            Completed = done => OnOpenChangeComplete?.Invoke(done),
            ModalLayer = Layer,
            Reach = () => Anchor,
            DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Flip, AlignCollision.Shift, FallbackAxisSide.None),
        };
        _start = new LateStart(() =>
        {
            _query = Memo(Query);
            Effect(ApplyPending);
        });
        _filtered = new FilteredCollection<TKey>(items, () => QueryMemo.Value) { Match = MatchKey };
        _list = new SelectableList<TKey>(_filtered, selection)
        {
            UsesVirtualFocus = true,
            TypeToSelect = false,
            SelectOnFocus = false,
            EscapeClears = false,
            HighlightOnHover = false,
            OnChoose = Choose,
        };
    }

    Memo<string> QueryMemo
    {
        get
        {
            EnsureStarted();
            return _query;
        }
    }

    private protected void EnsureStarted()
    {
        _start.Ensure();
        _more?.Ensure();
    }

    /// <summary>Gets the options.</summary>
    /// <value>The options, by key.</value>
    public IKeyedCollection<TKey> Items { get; }

    /// <summary>Gets the options that match what is typed, in order: every option while nothing is.</summary>
    /// <value>The matches. A <see cref="Iodine.CSUI.VirtualList{T}"/> shows them with <c>() =&gt; box.Filtered.Keys</c>.</value>
    public FilteredCollection<TKey> Filtered => _filtered;

    /// <summary>Gets the keys chosen: none for an autocomplete, whose text is its value.</summary>
    /// <value>The selection.</value>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets or initializes the handler asked before the field's text changes, with why (typing, clearing, a choice filling it).</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks><see cref="ChangeDetails.Cancel"/> keeps the text as it is.</remarks>
    public ChangeHandler<string>? OnInputChange { get; init; }

    /// <summary>Gets or initializes the handler asked before the list opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks><see cref="ChangeDetails.Cancel"/> keeps the list as it is.</remarks>
    public ChangeHandler<bool>? OnOpenChange { get; init; }

    /// <summary>Gets or initializes the handler told once the list has finished opening or closing, its transitions run.</summary>
    /// <value>The handler, given whether the list opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnOpenChangeComplete { get; init; }

    /// <summary>Gets or initializes the handler told as the highlight moves, with what moved it.</summary>
    /// <value>
    /// The handler, given what moved it (<see langword="null"/> for typing, a filter or code), or <see langword="null"/>
    /// for none. <see cref="TryGetHighlighted"/> names the option.
    /// </value>
    public Action<PointerKind?>? OnHighlightChange { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the control takes no input: no opening, no typing, nothing chosen.</summary>
    /// <value>A function returning <see langword="true"/> while it is disabled, or <see langword="null"/> if it never is.</value>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the value is fixed.</summary>
    /// <value>A function returning <see langword="true"/> while the value is fixed, or <see langword="null"/> if it never is.</value>
    /// <remarks>While read-only, the list opens and can be browsed, but typing and choosing change nothing.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether a value is required.</summary>
    /// <value>A function returning <see langword="true"/> while a value is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology and held as <see cref="NodeStates.Required"/>.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes a value indicating whether typing narrows the list.</summary>
    /// <value><see langword="true"/> if typing narrows the list; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>Off, every option shows, for a list the app narrows itself (an async search giving only the matches).</remarks>
    public bool Filters { get; init; } = true;

    /// <summary>
    /// Gets or initializes the function that says whether an option shows for a query, in place of matching the option's
    /// text with <see cref="TextFilter.Contains"/>.
    /// </summary>
    /// <value>
    /// A function given the option's key and the query (trimmed, never empty), or <see langword="null"/> to match the
    /// option's text.
    /// </value>
    /// <remarks>Use it to match fields of the item the text doesn't show.</remarks>
    public Func<TKey, string, bool>? Filter { get; init; }

    /// <summary>Gets or initializes how many options show at most, the first that match in the options' order.</summary>
    /// <value>The most options that show, 0 for none; or -1, the default, for no limit.</value>
    /// <remarks>
    /// It holds while nothing is typed too, so a long list shows its first options; matching stops once it has as many.
    /// An option chosen beyond it isn't highlighted as the list opens. It is <see cref="Filtered"/>'s
    /// <see cref="FilteredCollection{TKey}.Limit"/>.
    /// </remarks>
    public int Limit
    {
        get => _filtered.Limit;
        init => _filtered.Limit = value;
    }

    /// <summary>Gets or initializes the culture whose rules the default filter lower cases by.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture.</value>
    public System.Globalization.CultureInfo? Culture { get; init; }

    /// <summary>Gets or initializes a value indicating whether typing highlights the first match, so Enter chooses it.</summary>
    /// <value><see langword="true"/> if typing highlights the first match; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool AutoHighlight { get; init; }

    /// <summary>Gets or initializes a value indicating whether the pointer moving onto an option highlights it.</summary>
    /// <value><see langword="true"/> if the pointer highlights options; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>
    /// Gets or initializes a value indicating whether the arrow keys come round past the ends, through no highlight (focus
    /// in the field, as the user sees it) to the other end.
    /// </summary>
    /// <value>
    /// <see langword="true"/> if the arrow keys come round; otherwise, <see langword="false"/>, and they stop at the ends.
    /// The default is <see langword="true"/>.
    /// </value>
    public bool Loop { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether pressing the field opens the list.</summary>
    /// <value><see langword="true"/> if pressing the field opens the list; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>Typing and the arrow keys always open it.</remarks>
    public virtual bool OpenOnInputClick { get; init; } = true;

    /// <summary>
    /// Gets or initializes a value indicating whether the open list keeps the pointer from the rest of the window (its
    /// field and trigger still in reach), so a press elsewhere only closes it.
    /// </summary>
    /// <value><see langword="true"/> if the open list holds the pointer; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool Modal { get; init; }

    /// <summary>Gets or initializes the greatest height of the list's box.</summary>
    /// <value>The height, in pixels. By default there is none but the room the box has.</value>
    /// <remarks>
    /// The box is as tall as what it holds, up to this height and to the room beside the field, and then its list scrolls. In
    /// a box that holds more than the list, lay them out in a column, so that the list is what gives way. A box or a list
    /// given a greatest height by its own style keeps to that one alone.
    /// </remarks>
    public float MaxHeight { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// Gets or sets where the options lie, for bringing a highlighted option into view before its row is made: the
    /// <see cref="Iodine.CSUI.VirtualList{T}"/> they are in.
    /// </summary>
    /// <value>The layout, or <see langword="null"/> to scroll the rows as they lie.</value>
    public IListLayout? Layout
    {
        get => _list.Layout;
        set => _list.Layout = value;
    }

    /// <summary>Gets the field's text.</summary>
    /// <value>The text, read as a signal.</value>
    public string InputValue => _text.Value;

    /// <summary>Gets a value indicating whether the list is open.</summary>
    /// <value><see langword="true"/> if the list is open; otherwise, <see langword="false"/>. Read as a signal.</value>
    public bool Open => _store.Open;

    /// <summary>Gets where the list is in its opening or closing transition.</summary>
    /// <value>The transition's status, read as a signal.</value>
    public TransitionStatus TransitionStatus => _store.Status;

    /// <summary>Gets where the list was placed.</summary>
    /// <value>The placement, read as a signal.</value>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets why the list last opened or closed.</summary>
    /// <value>The reason, read as a signal.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets how many options match what is typed.</summary>
    /// <value>The number of options that show, read as a signal.</value>
    public int Matches => _filtered.Count;

    private protected bool IsDisabled
    {
        get
        {
            using (UntrackScope())
            {
                return Disabled is { } d && d();
            }
        }
    }

    private protected bool IsReadOnly
    {
        get
        {
            using (UntrackScope())
            {
                return ReadOnly is { } r && r();
            }
        }
    }

    private protected TextFilter Matcher => _matcher ??= new TextFilter(Culture);

    private protected Node Anchor => _group.IsAlive ? _group : !_inside && _input.IsAlive ? _input : _trigger;

    /// <summary>Returns the key of the option highlighted, when one is. Read in a binding, it follows the highlight.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when an option is highlighted.</returns>
    public bool TryGetHighlighted(out TKey key) => _list.TryGetFocused(out key);

    /// <summary>Returns a value indicating whether an option is highlighted. Read in a binding, it follows that key alone.</summary>
    /// <param name="key">The option's key.</param>
    /// <returns><see langword="true"/> when it is highlighted.</returns>
    public bool IsHighlighted(TKey key) => _list.IsFocused(key);

    /// <summary>
    /// Makes a node the label: its text names the field (or, with the field in the popover, the trigger) and the list, and
    /// pressing it focuses the field.
    /// </summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        EnsureStarted();
        _label = Parts.Label(node, () => _inside || !_input.IsAlive ? _trigger : _input, static _ => { });
        if (_input.IsAlive && !_inside)
        {
            _input.LabelledBy(node);
        }

        if (_trigger.IsAlive && !_input.IsAlive)
        {
            _trigger.LabelledBy(node);
        }

        if (_listNode.IsAlive)
        {
            _listNode.LabelledBy(node);
        }

        return _label;
    }

    /// <summary>
    /// Makes a node the group holding the field and its buttons (trigger, clear, chips), which the list is placed
    /// against.
    /// </summary>
    /// <param name="node">The group.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press on the group that isn't on one of its buttons focuses the field (and opens the list, as pressing the field
    /// does).
    /// </remarks>
    public Node InputGroup(Node node)
    {
        EnsureStarted();
        _group = node;
        _store.AddTrigger(node).Disabled = Disabled;
        return node.Role(Role.Group).KeepsFocus().State(NodeStates.Open, () => _store.Open).OnMouseUp(GroupUp);
    }

    /// <summary>
    /// Makes a text field the input: a combo box to assistive technology. It shows the text from now on, and typing in it
    /// narrows the list and opens it.
    /// </summary>
    /// <param name="field">A text field made without a value of its own (<c>TextField()</c>).</param>
    /// <returns>The field.</returns>
    /// <remarks>
    /// Up and Down open the list or move the highlight, Enter chooses the highlighted option, and Escape closes the list.
    /// Closed, Escape clears the text, or closes the popup or dialog the combo box is in and leaves the text as it is. Built in
    /// the popover, the field takes focus as the list opens.
    /// </remarks>
    public Node Input(Node field)
    {
        EnsureStarted();
        _input = field;
        _inside = _building;
        _list.Control(field);
        field.Role(Role.ComboBox).HasPopup(AccessPopup.ListBox).Expanded(() => _store.Open).Controls(ListShown)
            .State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        if (_label.IsAlive && !_inside)
        {
            field.LabelledBy(_label);
        }

        field.Bind(Displayed, static (n, s) => n.Text = s);
        field.FilterEdits(Ask);
        field.OnTextChange(Edited);
        field.PassKeys(Passes);
        field.OnKeyDown(InputKey);
        if (Disabled is not null)
        {
            field.Disabled(Disabled);
        }

        InputMade();
        if (_inside)
        {
            _store.TakesFocus = true;
            _store.InitialFocusTo = _ => _input;
        }
        else
        {
            _store.TakesFocus = false;
            _store.AddTrigger(field).Disabled = Disabled;
            field.OnMouseDown(InputDown).OnMouseUp(InputUp);
            if (_trigger.IsAlive)
            {
                Outside(_trigger);
            }
        }

        return field;
    }

    /// <summary>Makes a node a button that opens and closes the list as it is pressed; Down and Up open it too.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Beside a field outside the list it is no Tab stop and leaves focus in the field. With the field in the popover it
    /// is the combo box: a Tab stop whose press opens the list and moves focus to the field there.
    /// </remarks>
    public Node Trigger(Node node)
    {
        EnsureStarted();
        _trigger = node;
        _store.AddTrigger(node).Disabled = Disabled;
        node.Controls(ListShown);
        node.OnMouseDown(TriggerDown).OnClick(TriggerClick).OnKeyDown(TriggerKey);
        Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
        if (_input.IsAlive && !_inside)
        {
            Outside(node);
        }
        else
        {
            _store.TakesFocus = true;
            node.Role(Role.ComboBox).HasPopup(AccessPopup.ListBox).Expanded(() => _store.Open);
            if (_label.IsAlive)
            {
                node.LabelledBy(_label);
            }

            TriggerMade(node);
        }

        return node;
    }

    static void Outside(Node trigger) =>
        trigger.Role(Role.Button).TabStop(false).Focusable(false).KeepsFocus().AccessibilityHidden();

    /// <summary>Makes a node an icon beside the field, an arrow say, hidden from assistive technology.</summary>
    /// <param name="node">The icon.</param>
    /// <returns>The node.</returns>
    public Node Icon(Node node) => node.AccessibilityHidden().State(NodeStates.Open, () => _store.Open);

    /// <summary>
    /// Makes a node a button that clears the text (and what is chosen), shown while there is something to clear.
    /// </summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is no Tab stop and leaves focus in the field.</remarks>
    public Node Clear(Node node)
    {
        EnsureStarted();
        _clear = node;
        node.Role(Role.Button).Focusable(false).KeepsFocus().PartHidden(() => !HasSomethingToClear())
            .OnClick(ClearPressed);
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>
    /// Makes the list's one box, placed below its anchor (flipping above to stay in the window, or as
    /// <paramref name="options"/> say): what a function builds, held where the control is in the tree, taking no space
    /// there.
    /// </summary>
    /// <param name="build">The function that builds the box and what it holds.</param>
    /// <param name="options">Where it goes against its anchor, or <see langword="null"/> for below it.</param>
    /// <param name="keepMounted">Whether what it builds is built once and kept, hidden while the list is closed.</param>
    /// <returns>The node holding the box.</returns>
    /// <remarks>
    /// Place it just after the field or its group. The box holds <see cref="NodeStates.Open"/>,
    /// <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/>; a press on it leaves focus in the field.
    /// Without a <see cref="List"/> part it is the list box itself, and scrolls.
    /// </remarks>
    public Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false)
    {
        EnsureStarted();
        var host = _store.Portal(() =>
        {
            _building = true;
            try { return MakePopover(build(), options); }
            finally { _building = false; }
        }, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        return host;
    }

    Node MakePopover(Node node, PositionerOptions? options)
    {
        _popup = node;
        bool own = !_listNode.IsAlive;
        if (own)
        {
            ListBox(node);
        }

        else
        {
            KeepInRoom(node);
        }

        if (!_inside)
        {
            node.KeepsFocus();
        }

        return _store.Popover(node, own ? Role.ListBox : _inside ? Role.Dialog : Role.Unknown, options);
    }

    /// <summary>
    /// Makes a node the list box holding the options, the part that scrolls: a list box to assistive technology, named by
    /// the label.
    /// </summary>
    /// <param name="node">The list box.</param>
    /// <returns>The node.</returns>
    /// <remarks>A press on it leaves focus in the field. For a <see cref="Iodine.CSUI.VirtualList{T}"/>, give it the
    /// list's node, and the list to <see cref="Layout"/>.</remarks>
    public Node List(Node node) => ListBox(node);

    Node ListShown() => _store.Open ? _listShown.Value : default;

    void KeepInRoom(Node node)
    {
        if (node.Style.MaxHeight == Length.Auto)
        {
            node.MaxH(_tallest ??= () => Parts.Tallest(_store, Anchor, MaxHeight));
        }
    }

    Node ListBox(Node node)
    {
        EnsureStarted();
        _listNode = node;
        _listShown.Value = node;
        _list.Root(node);
        if (node.Style.OverflowY != Overflow.Scroll)
        {
            node.OverflowYScroll();
        }

        KeepInRoom(node);
        node.Focusable(false).KeepsFocus();
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        if (ReadOnly is not null)
        {
            node.State(NodeStates.ReadOnly, ReadOnly);
        }

        _itemsVersion.Set(_itemsVersion.Peek() + 1);
        return node;
    }

    private protected virtual void InputMade() { }

    private protected virtual void TriggerMade(Node trigger) { }

    /// <summary>Makes a node an arrow pointing at the anchor.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Makes a node the option with a key, shown while it matches what is typed.</summary>
    /// <param name="node">The option.</param>
    /// <param name="key">The option's key.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds <see cref="NodeStates.Highlighted"/> while highlighted, (a combo box's) <see cref="NodeStates.Selected"/>
    /// while chosen, and <see cref="NodeStates.Disabled"/> while the collection says it is disabled. A press on it leaves
    /// focus in the field.
    /// </remarks>
    public Node Item(Node node, TKey key)
    {
        EnsureStarted();
        _list.Row(node, key);
        node.PartHidden(() => !_filtered.Matches(key));
        _itemsVersion.Set(_itemsVersion.Peek() + 1);
        return node;
    }

    /// <summary>Makes a node the option a virtual list's row shows, one match and then another.</summary>
    /// <typeparam name="T">The type of the virtual list's items.</typeparam>
    /// <param name="node">The option.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    /// <remarks>Make the virtual list over <see cref="Filtered"/>, which holds the matches alone.</remarks>
    public Node Item<T>(Node node, VirtualRow<T> row, Func<T, TKey> key)
    {
        _list.Row(node, row, key);
        _itemsVersion.Set(_itemsVersion.Peek() + 1);
        return node;
    }

    /// <summary>Makes a node hold a mark while an option is chosen.</summary>
    /// <param name="into">The node the mark goes into, hidden from assistive technology, which hears the option's state.</param>
    /// <param name="key">The option's key, read as a signal.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether the mark is built once and kept, only its states changing.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The mark holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> as it goes, until
    /// its transitions finish.
    /// </remarks>
    public Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build, bool keepMounted = false)
    {
        Func<bool> on = () => Selection.IsSelected(key());
        return Parts.Indicator(into.AccessibilityHidden(), on, build, keepMounted, () => on() ? NodeStates.Checked : 0, null);
    }

    /// <summary>Makes a node a group of options, named by <paramref name="label"/> when given.</summary>
    /// <param name="node">The group, holding its options.</param>
    /// <param name="label">The group's heading, or <see langword="default"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>The group hides while none of its options match.</remarks>
    public Node Group(Node node, Node label = default)
    {
        node.Role(Role.Group).PartHidden(() => !AnyShownIn(node));
        if (label.IsAlive)
        {
            node.LabelledBy(label);
        }

        return node;
    }

    /// <summary>Makes a node a group's heading: it names the group, and isn't read again on its own.</summary>
    /// <param name="node">The heading.</param>
    /// <returns>The node.</returns>
    public Node GroupLabel(Node node) => node.AccessibilityHidden();

    /// <summary>Makes a node a line between options.</summary>
    /// <param name="node">The line.</param>
    /// <returns>The node.</returns>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(Iodine.CSUI.Orientation.Horizontal);

    /// <summary>
    /// Makes a node what shows while no option matches what is typed ("No results"): a status that a screen reader reads
    /// as it appears.
    /// </summary>
    /// <param name="node">The node, hidden while some option matches.</param>
    /// <returns>The node.</returns>
    public Node Empty(Node node) => node.Role(Role.Status).Live().PartHidden(() => _filtered.Count > 0);

    /// <summary>Makes a node a status a screen reader reads as its text changes.</summary>
    /// <param name="node">The status, its text bound to <see cref="Matches"/> ("3 results") or to a loading state.</param>
    /// <returns>The node.</returns>
    public Node Status(Node node) => node.Role(Role.Status).Live();

    /// <summary>Opens the list from code.</summary>
    public void Show()
    {
        var d = new ChangeDetails(ChangeReason.ImperativeAction, trigger: Anchor);
        _store.Request(true, ref d);
    }

    /// <summary>Closes the list from code.</summary>
    public void Hide() => _store.Hide();

    private protected virtual bool StopsBetweenEnds => !AutoHighlight;

    private protected virtual bool KeepsHighlight => false;

    private protected string TextOf(TKey key)
    {
        int i = Items.IndexOf(key);
        return (i >= 0 ? Items.TextAt(i) : null) ?? key.ToString() ?? "";
    }

    bool MatchKey(TKey key, string query)
    {
        if (Filter is { } filter)
        {
            return filter(key, query);
        }

        int i = Items.IndexOf(key);
        return i >= 0 && Items.TextAt(i) is { } text && Matcher.Contains(text, query);
    }

    void Choose(TKey key, ChangeDetails d)
    {
        if (IsDisabled)
        {
            return;
        }

        int i = Items.IndexOf(key);
        if (i < 0 || Items.IsDisabled(i))
        {
            return;
        }

        Activate(key, d);
    }

    private protected abstract void Activate(TKey key, ChangeDetails d);

    string Query()
    {
        if (!FiltersNow)
        {
            return "";
        }

        var raw = _frozen.Value ?? Narrows();
        var q = raw.AsSpan().Trim();
        if (q.IsEmpty || Bypassed(raw))
        {
            return "";
        }

        return q.Length == raw.Length ? raw : q.ToString();
    }

    private protected virtual bool FiltersNow => Filters;

    /// <summary>The text that narrows the list: the field's, without what was added to complete it.</summary>
    private protected virtual string Narrows() => _text.Value;

    private protected string QueryNow => QueryMemo.Value;

    private protected virtual bool Bypassed(string raw) => false;

    bool AnyShownIn(Node group)
    {
        _ = _itemsVersion.Value;
        var f = _filtered;
        for (int i = 0, n = f.Count; i < n; i++)
        {
            var row = _list.RowOf(f.KeyAt(i));
            if (row.IsAlive && group.Contains(row))
            {
                return true;
            }
        }

        return false;
    }

    private protected virtual string Displayed() => _text.Value;

    bool Ask(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (IsReadOnly || IsDisabled)
        {
            return false;
        }

        if (OnInputChange is null)
        {
            return true;
        }

        var next = string.Concat(text[..start], insert, text[end..]);
        var d = new ChangeDetails(next.Length == 0 ? ChangeReason.InputClear : ChangeReason.InputChange,
            source == EditSource.Assistive ? null : PointerKind.Keyboard);
        OnInputChange(next, ref d);
        if (d.IsCanceled)
        {
            return false;
        }

        _accepted = next;
        return true;
    }

    void Edited(ReadOnlySpan<char> text)
    {
        var accepted = _accepted;
        _accepted = null;
        Typed(Completed(text) ?? (accepted is not null && text.SequenceEqual(accepted) ? accepted : text.ToString()));
    }

    /// <summary>The option's own string, when the edit completed what was typed with it, or <see langword="null"/>.</summary>
    private protected virtual string? Completed(ReadOnlySpan<char> text) => null;

    /// <summary>Whether typing has put an option's text in the field already, so that there is nothing left to choose.</summary>
    private protected virtual bool Holds(TKey key) => false;

    /// <summary>Which option typing highlights, or -1 for none.</summary>
    private protected virtual int HighlightOnTyping(bool blank) => AutoHighlightNow && !blank ? Edge(last: false) : -1;

    private protected virtual void Typed(string text)
    {
        _frozen.Value = null;
        _text.Value = text;
        bool blank = text.AsSpan().Trim().IsEmpty;
        if (_listNode.IsAlive && _listNode.ScrollOffset != default)
        {
            _listNode.ScrollOffset = default;
        }

        bool opens = !_store.IsOpenNow;
        if (!blank && opens && !IsReadOnly && !IsDisabled)
        {
            OpenList(ChangeReason.InputChange, PointerKind.Keyboard);
            if (AutoHighlightNow && !_listNode.IsAlive)
            {
                Pend(PendFirst);
            }
        }
        else if (blank && _store.IsOpenNow && !OpenOnInputClick && !_inside)
        {
            CloseList(ChangeReason.InputClear, PointerKind.Keyboard);
        }

        if (!blank)
        {
            _typed.Value = true;
        }

        if (!_store.IsOpenNow)
        {
            return;
        }

        int lit = HighlightOnTyping(blank);
        if (lit >= 0)
        {
            HighlightIndex(lit, null, reveal: true);
            if (opens && !AutoHighlightNow)
            {
                Pend(PendRevealHighlighted);
            }
        }
        else if (!HighlightsAlways)
        {
            ClearHighlight(null);
        }
    }

    private protected virtual bool AutoHighlightNow => AutoHighlight;

    private protected virtual bool HighlightsAlways => false;

    /// <summary>Set the field's text as the component does (a choice filling it, a clear), asking <see cref="OnInputChange"/> first.</summary>
    private protected bool SetText(string text, ChangeReason reason, PointerKind? by = null)
    {
        if (string.Equals(_text.Peek(), text, StringComparison.Ordinal))
        {
            return true;
        }

        if (OnInputChange is { } ask)
        {
            var d = new ChangeDetails(reason, by);
            ask(text, ref d);
            if (d.IsCanceled)
            {
                return false;
            }
        }

        _text.Value = text;
        return true;
    }

    private protected virtual bool HasSomethingToClear() => _text.Value.Length > 0;

    void ClearPressed(ClickEvent click)
    {
        if (IsDisabled || IsReadOnly)
        {
            return;
        }

        if (!SetText("", ChangeReason.ClearPress, click.Pointer))
        {
            return;
        }

        ClearChoice(ChangeReason.ClearPress, click.Pointer);
        ClearHighlight(click.Pointer);
        if (_input.IsAlive && _input.CanFocus)
        {
            _input.Focus();
        }
    }

    private protected virtual void ClearChoice(ChangeReason reason, PointerKind? by) { }

    bool Passes(in KeyDownEvent key, int anchor, int caret, int length) =>
        (key.Key is Key.Up or Key.Down && key.Modifiers == Modifiers.None) || ChipPasses(in key, anchor, caret, length);

    private protected virtual bool ChipPasses(in KeyDownEvent key, int anchor, int caret, int length) => false;

    bool InputKey(KeyDownEvent k)
    {
        if (IsDisabled)
        {
            return false;
        }

        if (ChipKey(in k))
        {
            return true;
        }

        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        switch (k.Key)
        {
            case Key.Down or Key.Up:
                if (!_store.IsOpenNow)
                {
                    if (OpenList(ChangeReason.ListNavigation, PointerKind.Keyboard))
                    {
                        Pend(ArrowOpening(k.Key == Key.Up));
                    }

                    return true;
                }

                if (!_store.Mounted)
                {
                    return true;
                }

                Move(k.Key == Key.Down);
                return true;
            case Key.Enter:
                if (!_store.IsOpenNow)
                {
                    return false;
                }

                if (_list.FocusedIndex < 0 || !_list.TryGetFocused(out var key) || Holds(key))
                {
                    CloseList(ChangeReason.None, PointerKind.Keyboard);
                    return false;
                }

                if (IsReadOnly)
                {
                    return true;
                }

                if (!k.IsRepeat)
                {
                    Choose(key, new ChangeDetails(ChangeReason.ItemPress, PointerKind.Keyboard, trigger: _list.RowOf(key)));
                }

                return true;
            case Key.Escape:
                if (_store.Mounted || _input.EscapeClosesAround())
                {
                    return false;
                }

                return EscapeClosed(in k);
        }

        return false;
    }

    void Move(bool down)
    {
        var c = _filtered;
        if (c.Count == 0)
        {
            return;
        }

        int current = _list.FocusedIndex;
        int next;
        if (current < 0)
        {
            next = Edge(last: !down);
        }
        else
        {
            next = Step(current, down ? 1 : -1);
            if (next < 0)
            {
                if (!Loop)
                {
                    return;
                }

                if (StopsBetweenEnds)
                {
                    ClearHighlight(PointerKind.Keyboard);
                    return;
                }

                next = Edge(last: !down);
            }
        }

        HighlightIndex(next, PointerKind.Keyboard, reveal: true);
    }

    int Step(int from, int by)
    {
        var c = _filtered;
        for (int i = from + by; i >= 0 && i < c.Count; i += by)
        {
            if (!c.IsDisabled(i))
            {
                return i;
            }
        }

        return -1;
    }

    private protected int Edge(bool last)
    {
        var c = _filtered;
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

    private protected void HighlightIndex(int index, PointerKind? by, bool reveal)
    {
        if (index < 0)
        {
            return;
        }

        var key = _filtered.KeyAt(index);
        if (_list.TryGetFocused(out var now) && Eq.Equals(now, key))
        {
            if (reveal)
            {
                _list.SetCurrent(key);
            }

            return;
        }

        _list.SetCurrent(key, reveal);
        HighlightMoved(by);
    }

    private protected void ClearHighlight(PointerKind? by)
    {
        if (!_list.TryGetFocused(out _))
        {
            return;
        }

        _list.ClearFocus();
        HighlightMoved(by);
    }

    private protected virtual bool ChipKey(in KeyDownEvent k) => false;

    private protected virtual int ArrowOpening(bool up) => up ? PendChosenLast : PendChosenFirst;

    private protected virtual bool EscapeClosed(in KeyDownEvent k)
    {
        if (_text.Peek().Length == 0 || IsReadOnly)
        {
            return false;
        }

        return SetText("", ChangeReason.EscapeKey, PointerKind.Keyboard);
    }

    void InputDown(MouseDownEvent d)
    {
        if (!Pointers.Taps(d.Pointer))
        {
            InputPressed(d.Button, d.Pointer, d.Modifiers);
        }
    }

    /// <summary>A finger opens the list as it lifts: until then it may be scrolling what is around the field.</summary>
    void InputUp(MouseUpEvent u)
    {
        if (Pointers.Taps(u.Pointer) && !u.IsCanceled && _input.WindowBounds().Box.Contains(u.Position))
        {
            InputPressed(u.Button, u.Pointer, u.Modifiers);
        }
    }

    void InputPressed(MouseButton button, PointerKind by, Modifiers modifiers)
    {
        if (button != MouseButton.Left || !OpenOnInputClick || IsDisabled || _store.IsOpenNow)
        {
            return;
        }

        if (OpenList(ChangeReason.InputPress, by, modifiers))
        {
            Pend(PendRevealChosen);
        }
    }

    void GroupUp(MouseUpEvent u) => _tapped = Pointers.Taps(u.Pointer) && !u.IsCanceled;

    void TriggerDown(MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || Pointers.Taps(d.Pointer) || IsDisabled)
        {
            return;
        }

        Toggle(d.Pointer, d.Modifiers);
    }

    void TriggerClick(ClickEvent click)
    {
        if (!Pointers.Clicks(click.Pointer) && !IsDisabled)
        {
            Toggle(click.Pointer, click.Modifiers);
        }
    }

    void Toggle(PointerKind by, Modifiers m)
    {
        if (_store.IsOpenNow)
        {
            CloseList(ChangeReason.TriggerPress, by, _trigger);
            return;
        }

        if (OpenList(ChangeReason.TriggerPress, by, m))
        {
            Pend(by == PointerKind.Keyboard ? ArrowOpening(false) : PendRevealChosen);
        }

        if (!_inside && _input.IsAlive && _input.CanFocus && !_input.FocusedInWindow().IsAlive)
        {
            _input.Focus();
        }
    }

    bool TriggerKey(KeyDownEvent k)
    {
        if (IsDisabled || k.Modifiers != Modifiers.None || k.Key is not (Key.Down or Key.Up))
        {
            return false;
        }

        if (!_store.IsOpenNow && OpenList(ChangeReason.ListNavigation, PointerKind.Keyboard))
        {
            Pend(ArrowOpening(k.Key == Key.Up));
        }

        if (!_inside && _input.IsAlive && _input.CanFocus)
        {
            _input.Focus();
        }

        return true;
    }

    void Pointer(WindowPointerEvent e)
    {
        if (e.Phase == PointerPhase.Move)
        {
            Hover(in e);
            return;
        }

        bool tapped = _tapped;
        _tapped = false;
        if (Pointers.Taps(e.Pointer) ? !tapped : e.Phase != PointerPhase.Down)
        {
            return;
        }

        if (e.Button != MouseButton.Left || !_group.IsAlive || !_group.Contains(e.Target))
        {
            return;
        }

        if (IsDisabled || OnPart(e.Target))
        {
            return;
        }

        if (_input.IsAlive && !_inside && _input.CanFocus)
        {
            _input.Focus();
        }

        if (OpenOnInputClick && !_store.IsOpenNow && OpenList(ChangeReason.InputPress, e.Pointer, e.Modifiers))
        {
            Pend(PendRevealChosen);
        }
    }

    void Hover(in WindowPointerEvent e)
    {
        if (!HighlightOnHover || !Pointers.Hovers(e.Pointer) || !_store.IsOpenNow || e.Position == _lastMove)
        {
            return;
        }

        _lastMove = e.Position;
        bool inList = _listNode.IsAlive && e.Target.IsAlive && _listNode.Contains(e.Target);
        if (inList)
        {
            _hovering = true;
            if (_list.TryGetKey(e.Target, out var key) && !(_list.TryGetFocused(out var now) && Eq.Equals(now, key)))
            {
                int i = _filtered.IndexOf(key);
                if (i >= 0 && !_filtered.IsDisabled(i))
                {
                    _list.SetCurrent(key, reveal: false);
                    HighlightMoved(PointerKind.Mouse);
                }
            }

            return;
        }

        if (_hovering)
        {
            _hovering = false;
            if (!KeepsHighlight)
            {
                ClearHighlight(PointerKind.Mouse);
            }
        }
    }

    bool OnPart(Node target) =>
        (_input.IsAlive && _input.Contains(target)) || (_trigger.IsAlive && _trigger.Contains(target))
        || (_clear.IsAlive && _clear.Contains(target)) || (_chips.IsAlive && _chips.Contains(target) && target != _chips);

    void FocusMoved(Node to)
    {
        if (!to.IsAlive || !_store.IsOpenNow || _inside)
        {
            return;
        }

        if (_chips.IsAlive && _chips.Contains(to))
        {
            CloseList(ChangeReason.FocusOut, null);
            return;
        }

        if ((_input.IsAlive && _input.Contains(to)) || (_group.IsAlive && _group.Contains(to))
            || (_trigger.IsAlive && _trigger.Contains(to)) || (_popup.IsAlive && _popup.Contains(to)))
        {
            return;
        }

        CloseList(ChangeReason.FocusOut, null);
    }

    private protected bool OpenList(ChangeReason reason, PointerKind? by, Modifiers m = Modifiers.None)
    {
        if (_store.IsOpenNow)
        {
            return true;
        }

        if (IsDisabled)
        {
            return false;
        }

        _frozen.Value = null;
        var d = new ChangeDetails(reason, by, m, Anchor);
        _store.Request(true, ref d);
        return _store.IsOpenNow;
    }

    private protected void CloseList(ChangeReason reason, PointerKind? by, Node trigger = default)
    {
        if (!_store.IsOpenNow)
        {
            return;
        }

        var d = new ChangeDetails(reason, by, trigger: trigger);
        _store.Request(false, ref d);
    }

    void OpenChanging(bool open, ref ChangeDetails d)
    {
        OnOpenChange?.Invoke(open, ref d);
        if (d.IsCanceled)
        {
            return;
        }

        if (open)
        {
            _typed.Value = false;
        }
        else
        {
            Closing(d.Reason);
        }
    }

    /// <summary>The list is about to close, its highlight still there.</summary>
    private protected virtual void Closing(ChangeReason reason) { }

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        _frozen.Value = null;
        _typed.Value = false;
        _hovering = false;
        _pending.Set(PendNone);
        ClearHighlight(null);
        Closed();
    }

    private protected virtual void Closed() { }

    ModalMode Layer() => Modal ? ModalMode.BlockPointer : ModalMode.None;

    private protected void Pend(int kind) => _pending.Value = kind;

    void ApplyPending()
    {
        int kind = _pending.Value;
        _ = _itemsVersion.Value;
        if (kind == PendNone || !_store.Mounted)
        {
            return;
        }

        if (_list.Layout is not null && _listNode.IsAlive && _listNode.BoundsIn(_listNode) is { Width: <= 0, Height: <= 0 })
        {
            return;
        }

        using (UntrackScope())
        {
            if (!_listNode.IsAlive)
            {
                return;
            }

            _pending.Set(PendNone);
            int chosen = kind is PendFirst ? -1 : ChosenIndex();
            if (kind is PendRevealChosen or PendRevealHighlighted)
            {
                int shown = kind == PendRevealChosen ? chosen : _list.FocusedIndex;
                if (shown >= 0)
                {
                    Reveal(shown);
                }

                return;
            }

            HighlightIndex(chosen >= 0 ? chosen : Edge(kind == PendChosenLast), kind == PendFirst ? null : PointerKind.Keyboard, reveal: true);
        }
    }

    void Reveal(int index)
    {
        if (_list.Layout is { } layout)
        {
            layout.ScrollToIndex(index);
        }
        else if (_list.RowOf(_filtered.KeyAt(index)) is { IsAlive: true } row)
        {
            row.ScrollIntoView();
        }
    }

    private protected virtual int ChosenIndex() => -1;

    void HighlightMoved(PointerKind? by)
    {
        HighlightChanged(by);
        OnHighlightChange?.Invoke(by);
    }

    private protected virtual void HighlightChanged(PointerKind? by) { }
}

/// <summary>
/// A text field with a list of options it narrows as the user types, remembering the option chosen: a country among two
/// hundred, a person to assign.
/// <code>
/// var fruits = new ListCollection&lt;Fruit, int&gt;(() =&gt; all.Value, f =&gt; f.Id, f =&gt; f.Name);
/// var fruit = new Combobox&lt;int&gt;(fruits);
/// Div().Children(
///     fruit.InputGroup(Div().Children(fruit.Input(TextField()), fruit.Trigger(Div().Child(Text("▾"))))),
///     fruit.Popover(() =&gt; Div().Children(
///         fruit.Empty(Div().Child(Text("No fruit found"))),
///         fruit.List(Div().For(() =&gt; fruits.Items, f =&gt; fruit.Item(Div().Child(Text(f.Name)), f.Id))))));
/// </code>
/// </summary>
/// <remarks>
/// <para>The field shows the chosen option's text; typing narrows the list (the text is a query until something is
/// chosen, and goes back to the chosen option's text once the list closes), Enter or a press chooses, and emptying the
/// field chooses nothing. Escape on the closed field clears it, outside a popup or dialog that Escape closes.</para>
/// <para>Several values are chosen with a <see cref="SelectionModel{TKey}"/> of <see cref="SelectionMode.Multiple"/>:
/// choosing an option turns it on or off and the list stays open; the field clears once the list closes. Show what is
/// chosen as <see cref="Chip"/>s in <see cref="Chips"/>: Backspace in the empty field takes the last off, Left at the
/// start of the field moves to the chips. The selection's <see cref="SelectionModel{TKey}.OnChange"/> can refuse a
/// choice.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
public sealed class Combobox<TKey> : ComboboxBase<TKey>
    where TKey : notnull
{
    readonly List<Node> _chipOrder = new();
    readonly bool _rtl;
    bool _valueText;

    /// <summary>Initializes a new instance of the <see cref="Combobox{TKey}"/> class.</summary>
    /// <param name="items">The options: their keys, their text (what typing matches and the field shows once chosen)
    /// and which are disabled.</param>
    /// <param name="selection">The keys chosen, or <see langword="null"/> for a single choice of its own.</param>
    public Combobox(IKeyedCollection<TKey> items, SelectionModel<TKey>? selection = null)
        : base(items, selection ?? new SelectionModel<TKey>(SelectionMode.Single), Signal(""))
    {
        _rtl = ReadingDirection.Value == TextDirection.RightToLeft;
        if (!Multiple)
        {
            _more = new LateStart(() => Effect(SyncText));
        }
    }

    /// <summary>Gets a value indicating whether the combo box chooses several values.</summary>
    /// <value><see langword="true"/> if it chooses several values; otherwise, <see langword="false"/>.</value>
    public bool Multiple => Selection.Mode == SelectionMode.Multiple;

    bool HasValueNow
    {
        get
        {
            using (UntrackScope())
            {
                return !Selection.IsEmpty;
            }
        }
    }

    /// <summary>
    /// Makes a node show what is chosen (several, joined by commas), for a trigger that is the combo box, with the field
    /// in the popover.
    /// </summary>
    /// <param name="into">The node the text goes into.</param>
    /// <param name="placeholder">The text shown while nothing is chosen, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Filled"/> while something is chosen.</remarks>
    public Node ValueText(Node into, string? placeholder = null)
    {
        EnsureStarted();
        into.State(NodeStates.Filled, () => !Selection.IsEmpty);
        _valueText = true;
        if (_trigger.IsAlive)
        {
            TriggerShowsValue(_trigger);
        }

        return into.Child(Text(() => Shown(placeholder)));
    }

    private protected override void TriggerMade(Node trigger)
    {
        if (_valueText)
        {
            TriggerShowsValue(trigger);
        }
    }

    void TriggerShowsValue(Node trigger) => trigger.AccessValue(() => Shown(null));

    string Shown(string? placeholder)
    {
        int count = Selection.Count;
        if (count == 0)
        {
            return placeholder ?? "";
        }

        if (count == 1)
        {
            return TextOf(Selection.Keys.KeyAt(0));
        }

        var parts = new string[count];
        for (int i = 0; i < count; i++)
        {
            parts[i] = TextOf(Selection.Keys.KeyAt(i));
        }

        return string.Join(", ", parts);
    }

    /// <summary>Makes a node the row of chips showing the values chosen (several values): a toolbar while it holds any.</summary>
    /// <param name="node">The row.</param>
    /// <returns>The node.</returns>
    /// <remarks>Build a <see cref="Chip"/> in it for each key, with <c>For(() =&gt; combo.Selection.ToImmutableArray(), …)</c>.</remarks>
    public Node Chips(Node node)
    {
        EnsureStarted();
        _chips = node;
        return node.Role(Role.Toolbar);
    }

    /// <summary>Makes a node the chip of a key chosen.</summary>
    /// <param name="node">The chip.</param>
    /// <param name="key">The key it shows.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A chip is no Tab stop: it is reached from the field with Left (at its start) and moved between with Left and Right.
    /// Backspace or Delete takes its key off and focuses the chip before it (or the field).
    /// </remarks>
    public Node Chip(Node node, TKey key)
    {
        EnsureStarted();
        _chipOrder.Add(node);
        OnCleanup(() => _chipOrder.Remove(node));
        node.Focusable().TabStop(false).OnKeyDown(k => ChipKeyDown(node, key, in k));
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>Makes a node the button taking a key's chip off.</summary>
    /// <param name="node">The button.</param>
    /// <param name="key">The key it takes off.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is no Tab stop; pressing it focuses the field.</remarks>
    public Node ChipRemove(Node node, TKey key)
    {
        node.Role(Role.Button).Focusable(false).KeepsFocus().OnClick(click =>
        {
            if (IsDisabled || IsReadOnly)
            {
                return;
            }

            Remove(key, ChangeReason.ChipRemovePress, click.Pointer);
            if (_input.IsAlive && _input.CanFocus)
            {
                _input.Focus();
            }
        });
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    private protected override void Activate(TKey key, ChangeDetails d)
    {
        if (IsReadOnly)
        {
            return;
        }

        if (Multiple)
        {
            Selection.Toggle(key, ref d);
            if (d.IsCanceled)
            {
                return;
            }

            bool filtering = _text.Peek().AsSpan().Trim().Length > 0;
            if (filtering && _inside)
            {
                SetText("", ChangeReason.InputClear, d.Pointer);
            }
            else if (filtering)
            {
                CloseList(ChangeReason.ItemPress, d.Pointer, d.Trigger);
            }

            return;
        }

        if (_typed.Peek())
        {
            _frozen.Value = _text.Peek();
        }

        Selection.Replace(key, ref d);
        if (d.IsCanceled)
        {
            _frozen.Value = null;
            return;
        }

        if (!_inside)
        {
            SetText(TextOf(key), ChangeReason.ItemPress, d.Pointer);
        }

        CloseList(ChangeReason.ItemPress, d.Pointer, d.Trigger);
    }

    void Remove(TKey key, ChangeReason reason, PointerKind? by)
    {
        bool on;
        using (UntrackScope())
        {
            on = Selection.IsSelected(key);
        }

        if (!on)
        {
            return;
        }

        var d = new ChangeDetails(reason, by);
        if (!Selection.Toggle(key, ref d))
        {
            return;
        }

        if (_list.TryGetFocused(out var h) && Eq.Equals(h, key))
        {
            ClearHighlight(by);
        }
    }

    private protected override void ClearChoice(ChangeReason reason, PointerKind? by)
    {
        if (!HasValueNow)
        {
            return;
        }

        var d = new ChangeDetails(reason, by);
        Selection.Clear(ref d);
    }

    private protected override bool HasSomethingToClear() => _text.Value.Length > 0 || !Selection.IsEmpty;

    private protected override bool EscapeClosed(in KeyDownEvent k)
    {
        if ((_text.Peek().Length == 0 && !HasValueNow) || IsReadOnly)
        {
            return false;
        }

        if (!SetText("", ChangeReason.EscapeKey, PointerKind.Keyboard))
        {
            return false;
        }

        ClearChoice(ChangeReason.EscapeKey, PointerKind.Keyboard);
        return true;
    }

    string ChosenText()
    {
        return Selection.TryGetFirst(out var key) ? TextOf(key) : "";
    }

    void SyncText()
    {
        var label = ChosenText();
        using (UntrackScope())
        {
            if (_inside || !_input.IsAlive || _store.IsOpenNow)
            {
                return;
            }

            if (!string.Equals(label, _text.Peek(), StringComparison.Ordinal))
            {
                SetText(label, ChangeReason.None);
            }
        }
    }

    private protected override void InputMade()
    {
        if (Multiple || _inside)
        {
            return;
        }

        string label;
        using (UntrackScope())
        {
            label = ChosenText();
        }

        if (label.Length > 0 && _text.Peek().Length == 0)
        {
            _text.Value = label;
        }
    }

    private protected override void Typed(string text)
    {
        base.Typed(text);
        if (!Multiple && !_inside && text.Length == 0 && HasValueNow)
        {
            ClearChoice(ChangeReason.InputClear, PointerKind.Keyboard);
        }
    }

    private protected override bool Bypassed(string raw)
    {
        if (Multiple || _typed.Value)
        {
            return false;
        }

        if (!Selection.TryGetFirst(out var key))
        {
            return false;
        }

        var label = TextOf(key);
        var q = raw.AsSpan().Trim();
        return Matcher.Contains(label, q) && Matcher.Contains(q, label);
    }

    private protected override void Closed()
    {
        if (Multiple || _inside)
        {
            if (_text.Peek().Length > 0)
            {
                SetText("", ChangeReason.InputClear);
            }

            return;
        }

        string label;
        using (UntrackScope())
        {
            label = ChosenText();
        }

        SetText(label, label.Length == 0 ? ChangeReason.InputClear : ChangeReason.None);
    }

    private protected override int ChosenIndex()
    {
        if (!HasValueNow)
        {
            return -1;
        }

        using (UntrackScope())
        {
            var f = _filtered;
            if (!Multiple)
            {
                return Selection.TryGetFirst(out var key) ? f.IndexOf(key) : -1;
            }

            for (int i = 0, n = f.Count; i < n; i++)
            {
                if (Selection.IsSelected(f.KeyAt(i)))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    private protected override bool ChipPasses(in KeyDownEvent key, int anchor, int caret, int length)
    {
        if (!Multiple || key.Modifiers != Modifiers.None || IsDisabled)
        {
            return false;
        }

        if (key.Key == Key.Backspace)
        {
            return length == 0 && HasValueNow;
        }

        return key.Key == (_rtl ? Key.Right : Key.Left) && anchor == 0 && caret == 0 && LastChip().IsAlive;
    }

    private protected override bool ChipKey(in KeyDownEvent k)
    {
        if (!Multiple || k.Modifiers != Modifiers.None)
        {
            return false;
        }

        if (k.Key == Key.Backspace && _text.Peek().Length == 0 && HasValueNow)
        {
            if (!IsReadOnly)
            {
                TKey last;
                using (UntrackScope())
                {
                    last = Selection.Keys.KeyAt(Selection.Count - 1);
                }

                Remove(last, ChangeReason.None, PointerKind.Keyboard);
            }

            return true;
        }

        if (k.Key == (_rtl ? Key.Right : Key.Left) && LastChip() is { IsAlive: true } chip && _input.FocusedInWindow() == _input)
        {
            chip.Focus();
            return true;
        }

        return false;
    }

    Node LastChip()
    {
        for (int i = _chipOrder.Count - 1; i >= 0; i--)
        {
            if (_chipOrder[i].IsAlive)
            {
                return _chipOrder[i];
            }
        }

        return default;
    }

    bool ChipKeyDown(Node chip, TKey key, in KeyDownEvent k)
    {
        if (IsDisabled || k.Modifiers != Modifiers.None)
        {
            return false;
        }

        int at = _chipOrder.IndexOf(chip);
        Key back = _rtl ? Key.Right : Key.Left, on = _rtl ? Key.Left : Key.Right;
        if (k.Key == back)
        {
            (at > 0 ? _chipOrder[at - 1] : _input).Focus();
            return true;
        }

        if (k.Key == on)
        {
            (at >= 0 && at < _chipOrder.Count - 1 ? _chipOrder[at + 1] : _input).Focus();
            return true;
        }

        if (k.Key is Key.Backspace or Key.Delete)
        {
            if (IsReadOnly)
            {
                return true;
            }

            var next = at > 0 ? _chipOrder[at - 1] : _input;
            Remove(key, ChangeReason.None, PointerKind.Keyboard);
            if (next.IsAlive && next != chip)
            {
                next.Focus();
            }
            else if (_input.IsAlive)
            {
                _input.Focus();
            }

            return true;
        }

        return false;
    }
}
