using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What a <see cref="Combobox{T}"/> and an <see cref="Autocomplete{T}"/> share: a text field that narrows a list of
/// options below it as the user types. Focus stays in the field, caret and all, while the arrow keys move a highlight
/// through the options (a screen reader reads the highlighted option as the field's active descendant), Enter or a
/// press chooses one, and Escape, a press outside or focus leaving close the list.
/// <para>Options that don't match what is typed are hidden, not removed: they are built once, and a keystroke matches
/// each option's text against the query (<see cref="TextFilter"/>: case, accents, spaces and punctuation ignored).</para>
/// <para>The field is usually outside the list, its group (<see cref="InputGroup"/>) or itself the list's anchor. Built
/// inside the popup instead, under a <see cref="Trigger"/> that opens it, it takes focus as the list opens and gives
/// it back to the trigger as it closes, and the trigger is the combo box.</para>
/// </summary>
public abstract class ComboboxBase<T>
{
    private protected static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    // An opening highlight waiting for the options to be built: none, the chosen option or else the first (or last),
    // the first, or no highlight but the chosen option scrolled into view.
    private protected const int PendNone = 0, PendChosenFirst = 1, PendChosenLast = 2, PendFirst = 3, PendRevealChosen = 4;

    private protected readonly Popup _store;
    private protected readonly VirtualFocus _nav;
    private protected readonly Signal<string> _text;
    private protected readonly Signal<bool> _typed = Signal(false);   // typed since the list opened
    private protected readonly Signal<string?> _frozen = Signal<string?>(null);   // the query kept while the list closes
    readonly Signal<int> _itemsVersion = Signal(0);
    readonly Signal<int> _pending = Signal(PendNone);
    readonly Memo<string> _query;
    private protected readonly Dictionary<Node, ComboboxItem<T>> _items = new();
    readonly List<ComboboxItem<T>> _list = new();   // in the order made; removed ones are marked and swept
    int _gone;
    internal int QueryVersion;
    TextFilter? _matcher;
    private protected Node _input, _trigger, _group, _listNode, _popup, _positioner, _label, _chips, _clear;
    private protected bool _inside;   // the field is in the popup: the trigger is the combo box
    bool _building, _applied;
    string? _accepted;

    private protected ComboboxBase(Signal<string> text)
    {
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
        _nav = new VirtualFocus { Moved = HighlightMoved, Shows = ShowsNode };
        _query = Memo(Query);
        Effect(ApplyPending);
    }

    // ------------------------------------------------------------------ options

    /// <summary>Asked before the field's text changes, with why (typing, clearing, a choice filling it); <see cref="ChangeDetails.Cancel"/> keeps it.</summary>
    public ChangeHandler<string>? OnInputChange { get; init; }

    /// <summary>Asked before the list opens or closes, with why; <see cref="ChangeDetails.Cancel"/> keeps it as it is.</summary>
    public ChangeHandler<bool>? OnOpenChange { get; init; }

    /// <summary>Told once the list has finished opening or closing, its transitions run.</summary>
    public Action<bool>? OnOpenChangeComplete { get; init; }

    /// <summary>Told as the highlight moves: the option (null for none) and what moved it (null: typing, a filter or code).</summary>
    public Action<ComboboxItem<T>?, PointerKind?>? OnItemHighlighted { get; init; }

    /// <summary>Whether it takes no input: no opening, no typing, nothing chosen.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether its value is fixed: the list opens and can be browsed, but typing and choosing change nothing.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether a value is required, said to assistive technology and held as <see cref="NodeStates.Required"/>.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>
    /// Whether typing narrows the list. On by default; off, every option shows, for a list the app narrows itself (an
    /// async search building only the matches).
    /// </summary>
    public bool Filters { get; init; } = true;

    /// <summary>
    /// Whether an option shows for a query (trimmed, never empty), in place of matching the option's text with
    /// <see cref="TextFilter.Contains"/>: to match fields of the value the text doesn't show.
    /// </summary>
    public Func<T, string, bool>? Filter { get; init; }

    /// <summary>The culture whose rules the default filter lower cases by; the current culture by default.</summary>
    public System.Globalization.CultureInfo? Culture { get; init; }

    /// <summary>Whether typing highlights the first match, so Enter chooses it. Off by default.</summary>
    public bool AutoHighlight { get; init; }

    /// <summary>Whether the pointer moving onto an option highlights it. On by default.</summary>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>
    /// Whether the arrow keys come round past the ends, through no highlight (focus in the field, as the user sees it)
    /// to the other end. On by default; off, they stop at the ends.
    /// </summary>
    public bool Loop { get; init; } = true;

    /// <summary>Whether pressing the field opens the list. Typing and the arrow keys always do.</summary>
    public virtual bool OpenOnInputClick { get; init; } = true;

    /// <summary>
    /// Whether the open list keeps the pointer from the rest of the window (its field and trigger still in reach), so a
    /// press elsewhere only closes it. Off by default.
    /// </summary>
    public bool Modal { get; init; }

    /// <summary>The text of a value: what the field shows once it is chosen, before its option is built. Its option's text by default.</summary>
    public Func<T, string>? ItemLabel { get; init; }

    // ------------------------------------------------------------------ state

    /// <summary>The field's text. Read as a signal.</summary>
    public string InputValue => _text.Value;

    /// <summary>Whether the list is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>Where the list is in its opening or closing transition. Read as a signal.</summary>
    public TransitionStatus TransitionStatus => _store.Status;

    /// <summary>Where the list was placed. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Why it last opened or closed. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>The option highlighted; default for none. Read as a signal.</summary>
    public Node Highlighted => _nav.Highlighted;

    /// <summary>How many options match what is typed. Read as a signal.</summary>
    public int Matches
    {
        get
        {
            _ = _itemsVersion.Value;
            int n = 0;
            foreach (var item in _list)
            {
                if (!item.Gone && Shows(item))
                {
                    n++;
                }
            }

            return n;
        }
    }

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

    // The anchor the list is placed against: the input group, else the field outside the popup, else the trigger.
    private protected Node Anchor => _group.IsAlive ? _group : !_inside && _input.IsAlive ? _input : _trigger;

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// Make <paramref name="node"/> the label: its text names the field (or, with the field in the popup, the trigger)
    /// and the list, and pressing it focuses the field.
    /// </summary>
    public Node Label(Node node)
    {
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
    /// Make <paramref name="node"/> the group holding the field and its buttons (trigger, clear, chips): the list is
    /// placed against it, and a press on it that isn't on one of its buttons focuses the field (and opens the list, as
    /// pressing the field does).
    /// </summary>
    public Node InputGroup(Node node)
    {
        _group = node;
        _store.AddTrigger(node).Disabled = Disabled;
        return node.Role(Role.Group).KeepsFocus().State(NodeStates.Open, () => _store.Open);
    }

    /// <summary>
    /// Make <paramref name="field"/>, a text field made without a value of its own (<c>TextField()</c>), the input: a
    /// combo box to assistive technology. It shows the text from now on, and typing in it narrows the list and opens it.
    /// Up and Down open the list or move the highlight, Enter chooses the highlighted option, and Escape closes the list
    /// (closed, it clears the text). Built in the popup, it takes focus as the list opens.
    /// </summary>
    public Node Input(Node field)
    {
        _input = field;
        _inside = _building;
        ApplyOptions();
        _nav.Control(field);
        field.Role(Role.ComboBox).HasPopup(AccessPopup.ListBox).Expanded(() => _store.Open)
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
            field.OnMouseDown(InputDown);
            if (_trigger.IsAlive)
            {
                Outside(_trigger);
            }
        }
        return field;
    }

    /// <summary>
    /// Make <paramref name="node"/> a button that opens and closes the list as it is pressed; Down and Up open it too.
    /// Beside a field outside the list it is no Tab stop and leaves focus in the field. With the field in the popup it is
    /// the combo box: a Tab stop whose press opens the list and moves focus to the field there.
    /// </summary>
    public Node Trigger(Node node)
    {
        _trigger = node;
        _store.AddTrigger(node).Disabled = Disabled;
        node.OnMouseDown(TriggerDown).OnClick(TriggerClick).OnKeyDown(TriggerKey);
        Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
        if (_input.IsAlive && !_inside)
        {
            Outside(node);
        }
        else
        {
            // No field yet: it comes in the popup as it opens, so the trigger is the combo box and the popup takes focus.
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

    /// <summary>Make <paramref name="node"/> an icon beside the field, an arrow say: hidden from assistive technology.</summary>
    public Node Icon(Node node) => node.AccessibilityHidden().State(NodeStates.Open, () => _store.Open);

    /// <summary>
    /// Make <paramref name="node"/> a button that clears the text (and what is chosen), shown while there is something to
    /// clear. It is no Tab stop and leaves focus in the field.
    /// </summary>
    public Node Clear(Node node)
    {
        _clear = node;
        node.Role(Role.Button).Focusable(false).KeepsFocus().Hidden(() => !HasSomethingToClear())
            .OnClick(ClearPressed);
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>
    /// Where the list lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while the
    /// list shows (or once and kept, with <paramref name="keepMounted"/>). Place it just after the field or its group.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = _store.Portal(() =>
        {
            _building = true;
            try { return build(); }
            finally { _building = false; }
        }, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        return host;
    }

    /// <summary>Make <paramref name="node"/> the box the list is placed by: below its anchor, flipping above to stay in the window (or as <paramref name="options"/> say).</summary>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        _positioner = node;
        return _store.Positioner(node, options);
    }

    /// <summary>
    /// Make <paramref name="node"/> the list's surface, holding <see cref="NodeStates.Open"/>, Starting and Ending. A press
    /// on it leaves focus in the field. Without a <see cref="List"/> part it is the list box itself, and scrolls.
    /// </summary>
    public Node Popup(Node node)
    {
        _popup = node;
        ApplyOptions();
        bool own = !_listNode.IsAlive;
        if (own)
        {
            ListBox(node);
        }

        if (!_inside)
        {
            node.KeepsFocus();
        }

        return _store.Surface(node, own ? Role.ListBox : _inside ? Role.Dialog : Role.Unknown);
    }

    /// <summary>
    /// Make <paramref name="node"/> the list box holding the options, the part that scrolls: a list box to assistive
    /// technology, named by the label. A press on it leaves focus in the field.
    /// </summary>
    public Node List(Node node)
    {
        ApplyOptions();
        return ListBox(node.Role(Role.ListBox));
    }

    Node ListBox(Node node)
    {
        _listNode = node;
        _nav.Root(node);
        if (node.Style.OverflowY != Overflow.Scroll)
        {
            node.OverflowYScroll();
        }

        node.Focusable(false).KeepsFocus();
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        if (ReadOnly is not null)
        {
            node.State(NodeStates.ReadOnly, ReadOnly);
        }

        ListMade(node);
        return node;
    }

    private protected virtual void ListMade(Node node) { }

    private protected virtual void InputMade() { }

    private protected virtual void TriggerMade(Node trigger) { }

    /// <summary>Make <paramref name="node"/> an arrow pointing at the anchor.</summary>
    public Node Arrow(Node node) => _store.Arrow(node);

    /// <summary>Make <paramref name="node"/> a backdrop under the list, over the window.</summary>
    public Node Backdrop(Node node) => _store.Backdrop(node);

    /// <summary>
    /// An option holding <paramref name="value"/>: give its <see cref="ComboboxItem{T}.Root"/> a node. It shows while its
    /// text (or <paramref name="label"/>, when given) matches what is typed. A disabled option can be highlighted, and
    /// chooses nothing.
    /// </summary>
    public ComboboxItem<T> Item(T value, Func<bool>? disabled = null, string? label = null) => new(this, value, disabled, label);

    /// <summary>
    /// Make <paramref name="node"/> a group of options, named by <paramref name="label"/> when given. It hides while none
    /// of its options match.
    /// </summary>
    public Node Group(Node node, Node label = default)
    {
        node.Role(Role.Group).Hidden(() => !AnyShownIn(node));
        if (label.IsAlive)
        {
            node.LabelledBy(label);
        }

        return node;
    }

    /// <summary>Make <paramref name="node"/> a group's heading: it names the group, and isn't read again on its own.</summary>
    public Node GroupLabel(Node node) => node.AccessibilityHidden();

    /// <summary>Make <paramref name="node"/> a line between options.</summary>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(Iodine.CSUI.Orientation.Horizontal);

    /// <summary>
    /// Make <paramref name="node"/> what shows while no option matches what is typed ("No results"): a status that a
    /// screen reader reads as it appears. Hidden otherwise.
    /// </summary>
    public Node Empty(Node node) => node.Role(Role.Status).Live().Hidden(AnyShown);

    /// <summary>
    /// Make <paramref name="node"/> a status a screen reader reads as its text changes: bind its text to
    /// <see cref="Matches"/> ("3 results") or to a loading state.
    /// </summary>
    public Node Status(Node node) => node.Role(Role.Status).Live();

    /// <summary>Open the list from code.</summary>
    public void Show()
    {
        var d = new ChangeDetails(ChangeReason.ImperativeAction, trigger: Anchor);
        _store.Request(true, ref d);
    }

    /// <summary>Close the list from code.</summary>
    public void Hide() => _store.Hide();

    // ------------------------------------------------------------------ options of the list

    void ApplyOptions()
    {
        if (_applied)
        {
            return;
        }

        _applied = true;
        _nav.Loop = Loop;
        _nav.StopsBetweenEnds = StopsBetweenEnds;
        _nav.HighlightOnHover = HighlightOnHover;
        _nav.KeepOnPointerLeave = KeepsHighlight;
    }

    private protected virtual bool StopsBetweenEnds => !AutoHighlight;

    private protected virtual bool KeepsHighlight => false;

    internal Node AddItem(ComboboxItem<T> item, Node node)
    {
        item.Node = node;
        _items[node] = item;
        _list.Add(item);
        _itemsVersion.Set(_itemsVersion.Peek() + 1);
        _nav.Item(node);
        node.Role(Role.Option).Focusable(false).Hidden(item.Hide).OnClick(item.Clicked);
        ItemMade(item, node);
        var off = Disabled is null ? item.Disabled : item.Disabled is null ? Disabled : item.Off;
        if (off is not null)
        {
            node.Disabled(off);
        }

        OnCleanup(item.Removed);
        return node;
    }

    private protected virtual void ItemMade(ComboboxItem<T> item, Node node) { }

    internal void RemoveItem(ComboboxItem<T> item)
    {
        item.Gone = true;
        if (_items.TryGetValue(item.Node, out var e) && e == item)
        {
            _items.Remove(item.Node);
        }
        // Marked rather than taken out at once, so removing every option costs a sweep, not a search each.
        if (++_gone > 16 && _gone * 2 > _list.Count)
        {
            _list.RemoveAll(static i => i.Gone);
            _gone = 0;
        }
        _itemsVersion.Set(_itemsVersion.Peek() + 1);
    }

    internal bool IsDisabledNow(ComboboxItem<T> item)
    {
        using (UntrackScope())
        {
            return (item.Disabled is { } d && d()) || (Disabled is { } r && r());
        }
    }

    internal virtual bool IsSelected(T value) => false;

    // An option was clicked, or Enter pressed on the highlighted one.
    internal abstract void Activate(ComboboxItem<T> item, in ClickEvent click);

    // ------------------------------------------------------------------ filtering

    // What filters the options: the trimmed text (or the text kept while closing), empty when it shows them all.
    string Query()
    {
        QueryVersion++;
        if (!FiltersNow)
        {
            return "";
        }

        var raw = _frozen.Value ?? _text.Value;
        var q = raw.AsSpan().Trim();
        if (q.IsEmpty || Bypassed(raw))
        {
            return "";
        }

        return q.Length == raw.Length ? raw : q.ToString();
    }

    private protected virtual bool FiltersNow => Filters;

    // For a family's own effects: the query and the options, read as signals.
    private protected string QueryNow => _query.Value;

    private protected int ItemsNow => _itemsVersion.Value;

    // The text only mirrors what is chosen: show every option.
    private protected virtual bool Bypassed(string raw) => false;

    /// <summary>Whether the option matches what is typed. Read as a signal.</summary>
    internal bool Shows(ComboboxItem<T> item)
    {
        var q = _query.Value;
        if (item.At == QueryVersion)
        {
            return item.Shown;
        }

        item.At = QueryVersion;
        return item.Shown = q.Length == 0 || (Filter is { } f ? f(item.Value, q) : Matcher.Contains(item.LabelNow, q));
    }

    bool ShowsNode(Node node)
    {
        using (UntrackScope())
        {
            return _items.TryGetValue(node, out var item) && Shows(item);
        }
    }

    bool AnyShown()
    {
        _ = _itemsVersion.Value;
        foreach (var item in _list)
        {
            if (!item.Gone && Shows(item))
            {
                return true;
            }
        }

        return false;
    }

    bool AnyShownIn(Node group)
    {
        _ = _itemsVersion.Value;
        foreach (var item in _list)
        {
            if (!item.Gone && group.Contains(item.Node) && Shows(item))
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ the field's text

    // What the field shows: the text, or (an autocomplete) the option the keyboard highlighted, completing it.
    private protected virtual string Displayed() => _text.Value;

    // Asked before an edit the user makes: refused while read-only, or when OnInputChange cancels it.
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
        Typed(accepted is not null && text.SequenceEqual(accepted) ? accepted : text.ToString());
    }

    // The user changed the text: it narrows the list, opening it, and the highlight starts again.
    private protected virtual void Typed(string text)
    {
        _frozen.Value = null;
        _text.Value = text;
        bool blank = text.AsSpan().Trim().IsEmpty;
        if (_listNode.IsAlive && _listNode.ScrollOffset != default)
        {
            _listNode.ScrollOffset = default;
        }

        if (!blank && !_store.IsOpenNow && !IsReadOnly && !IsDisabled)
        {
            OpenList(ChangeReason.InputChange, PointerKind.Keyboard);
            if (AutoHighlightNow && _items.Count == 0)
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
            _typed.Value = true;   // after opening, which starts it again
        }

        if (!_store.IsOpenNow)
        {
            return;
        }

        if (AutoHighlightNow && !blank)
        {
            _nav.Highlight(_nav.Edge(false), null, reveal: true);
        }
        else if (!HighlightsAlways)
        {
            _nav.Highlight(default);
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

    // The clear button: the text and what is chosen, the highlight, and focus back in the field.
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
        _nav.Highlight(default, click.Pointer);
        if (_input.IsAlive && _input.CanFocus)
        {
            _input.Focus();
        }
    }

    private protected virtual void ClearChoice(ChangeReason reason, PointerKind? by) { }

    // ------------------------------------------------------------------ keys

    // The keys the field leaves to its handlers: Up and Down always, and those its chips take.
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

                _nav.Move(k.Key == Key.Down);
                return true;
            case Key.Enter:
                if (!_store.IsOpenNow)
                {
                    return false;
                }

                var highlighted = _nav.Highlighted;
                if (!highlighted.IsAlive || !_items.TryGetValue(highlighted, out _))
                {
                    // Nothing highlighted: the list closes and Enter goes on, to the form say.
                    CloseList(ChangeReason.None, PointerKind.Keyboard);
                    return false;
                }
                if (IsReadOnly)
                {
                    return true;
                }

                highlighted.Click();
                return true;
            case Key.Escape:
                // Open, the popup closes it; closed, Escape clears the text (and what is chosen).
                if (_store.Mounted)
                {
                    return false;
                }

                return EscapeClosed(in k);
        }
        return false;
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

    // ------------------------------------------------------------------ the pointer

    void InputDown(MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || !OpenOnInputClick || IsDisabled || _store.IsOpenNow)
        {
            return;
        }

        if (OpenList(ChangeReason.InputPress, d.Pointer, d.Modifiers))
        {
            Pend(PendRevealChosen);
        }
    }

    void TriggerDown(MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || IsDisabled)
        {
            return;
        }

        Toggle(d.Pointer, d.Modifiers);
    }

    void TriggerClick(ClickEvent click)
    {
        // A press opens it as the button goes down; Enter and Space on a trigger that is the combo box click it.
        if (click.Pointer == PointerKind.Keyboard && !IsDisabled)
        {
            Toggle(PointerKind.Keyboard, click.Modifiers);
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

    // A press anywhere in the window, as the portal hears it: one on the group's padding focuses the field, as pressing
    // the field does.
    void Pointer(WindowPointerEvent e)
    {
        if (e.Phase != PointerPhase.Down || e.Button != MouseButton.Left || !_group.IsAlive || !_group.Contains(e.Target))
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

    bool OnPart(Node target) =>
        (_input.IsAlive && _input.Contains(target)) || (_trigger.IsAlive && _trigger.Contains(target))
        || (_clear.IsAlive && _clear.Contains(target)) || (_chips.IsAlive && _chips.Contains(target) && target != _chips);

    // Focus moved in the window: leaving the field and the list (to a chip, or anything outside) closes it.
    void FocusMoved(Node to)
    {
        if (!to.IsAlive || !_store.IsOpenNow || _inside)
        {
            return;
        }

        if (_chips.IsAlive && _chips.Contains(to)) { CloseList(ChangeReason.FocusOut, null); return; }
        if ((_input.IsAlive && _input.Contains(to)) || (_group.IsAlive && _group.Contains(to))
            || (_trigger.IsAlive && _trigger.Contains(to)) || (_positioner.IsAlive && _positioner.Contains(to)))
        {
            return;
        }

        CloseList(ChangeReason.FocusOut, null);
    }

    // ------------------------------------------------------------------ opening and closing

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
        if (open && !d.IsCanceled)
        {
            _typed.Value = false;
        }
    }

    // Once closed, its transitions run: the highlight goes, the kept query too, and the text is put right.
    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        _frozen.Value = null;
        _typed.Value = false;
        _pending.Set(PendNone);
        _nav.Highlight(default);
        foreach (var item in _list)
        {
            item.Forget();
        }

        Closed();
    }

    private protected virtual void Closed() { }

    ModalMode Layer() => Modal ? ModalMode.BlockPointer : ModalMode.None;

    private protected void Pend(int kind) => _pending.Value = kind;

    // An opening highlight, once the options it is about are built.
    void ApplyPending()
    {
        int kind = _pending.Value;
        _ = _itemsVersion.Value;
        if (kind == PendNone || !_store.Mounted)
        {
            return;
        }

        using (UntrackScope())
        {
            if (_items.Count == 0)
            {
                return;
            }

            _pending.Set(PendNone);
            var chosen = kind is PendFirst ? default : ChosenNode();
            if (kind == PendRevealChosen)
            {
                if (chosen.IsAlive)
                {
                    chosen.ScrollIntoView();
                }

                return;
            }
            var to = chosen.IsAlive ? chosen : _nav.Edge(kind == PendChosenLast);
            if (to.IsAlive)
            {
                _nav.Highlight(to, kind == PendFirst ? null : PointerKind.Keyboard, reveal: true);
            }
        }
    }

    // The chosen option that shows, first in tree order; default for none.
    private protected virtual Node ChosenNode() => default;

    void HighlightMoved(Node node, PointerKind? by)
    {
        HighlightChanged(node, by);
        if (OnItemHighlighted is { } told)
        {
            told(_items.TryGetValue(node, out var item) ? item : null, by);
        }
    }

    private protected virtual void HighlightChanged(Node node, PointerKind? by) { }

    private protected ComboboxItem<T>? ItemFor(T value)
    {
        foreach (var item in _list)
        {
            if (!item.Gone && Eq.Equals(item.Value, value))
            {
                return item;
            }
        }

        return null;
    }

    private protected string LabelOf(T value) => ItemLabel?.Invoke(value) ?? ItemFor(value)?.LabelNow ?? value?.ToString() ?? "";
}

/// <summary>
/// A text field with a list of options it narrows as the user types, remembering the option chosen: a country among two
/// hundred, a person to assign. The field shows the chosen option's text; typing narrows the list (the text is a query
/// until something is chosen, and goes back to the chosen option's text once the list closes), Enter or a press
/// chooses, and emptying the field chooses nothing. Escape on the closed field clears it.
/// <para>Several values are chosen with the constructor taking an <see cref="ImmutableArray{T}"/>: choosing an option
/// turns it on or off and the list stays open; the field clears once the list closes. Show what is chosen as
/// <see cref="Chip"/>s in <see cref="Chips"/>: Backspace in the empty field takes the last off, Left at the start of the
/// field moves to the chips.</para>
/// <code>
/// var fruit = new Combobox&lt;string?&gt;(null);
/// Div().Children(
///     fruit.InputGroup(Div().Children(fruit.Input(TextField()), fruit.Trigger(Div().Child(Text("▾"))))),
///     fruit.Portal(() => fruit.Positioner(Div()).Child(fruit.Popup(Div().Children(
///         fruit.Empty(Div().Child(Text("No fruit found"))),
///         fruit.List(Div().Children(Option("Apple"), Option("Banana"), Option("Cherry"))))))));
/// Node Option(string name) =&gt; fruit.Item(name).Root(Div().Child(Text(name)));
/// </code>
/// </summary>
public sealed class Combobox<T> : ComboboxBase<T>
{
    readonly Signal<T>? _one;
    readonly Signal<ImmutableArray<T>>? _many;
    readonly Selector<ValueKey<T>>? _oneSelected;
    readonly SetSelector<ValueKey<T>>? _manySelected;
    readonly List<Node> _chipOrder = new();
    readonly bool _rtl;

    /// <summary>A combo box of one value that keeps its own, starting at <paramref name="value"/> (none, for null).</summary>
    public Combobox(T value = default!) : this(Signal(value)) { }

    /// <summary>A combo box of one value, <paramref name="value"/>: it reads and sets that signal. Null is none chosen.</summary>
    public Combobox(Signal<T> value) : this(value, null) { }

    /// <summary>A combo box of several values, <paramref name="values"/>, in the order they were chosen.</summary>
    public Combobox(Signal<ImmutableArray<T>> values) : this(null, values) { }

    Combobox(Signal<T>? one, Signal<ImmutableArray<T>>? many) : base(Signal(""))
    {
        _one = one;
        _many = many;
        _rtl = ReadingDirection.Value == TextDirection.RightToLeft;
        if (one is not null)
        {
            _oneSelected = new Selector<ValueKey<T>>(() => new ValueKey<T>(one.Value));
        }
        else
        {
            _manySelected = new SetSelector<ValueKey<T>>(() => Keys(many!.Value));
        }

        if (one is not null)
        {
            Effect(SyncText);
        }
    }

    static ImmutableArray<ValueKey<T>> Keys(ImmutableArray<T> values)
    {
        if (values.IsDefaultOrEmpty)
        {
            return ImmutableArray<ValueKey<T>>.Empty;
        }

        var keys = new ValueKey<T>[values.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = new ValueKey<T>(values[i]);
        }

        return ImmutableArray.Create(keys);
    }

    /// <summary>Asked before an option chosen becomes the value; <see cref="ChangeDetails.Cancel"/> refuses it.</summary>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>For several values: asked with the values a choice would leave.</summary>
    public ChangeHandler<ImmutableArray<T>>? OnValuesChange { get; init; }

    /// <summary>The value chosen (one value). Read as a signal.</summary>
    public T Value => _one is { } one ? one.Value : throw new InvalidOperationException("Iodine: This combo box holds several values: read Values.");

    /// <summary>The values chosen, in the order chosen. Read as a signal.</summary>
    public ImmutableArray<T> Values => _many is { } many ? many.Value : _one is { } one && one.Value is { } v ? [v] : [];

    /// <summary>Whether it chooses several values.</summary>
    public bool Multiple => _many is not null;

    bool HasValue
    {
        get
        {
            if (_one is not { } one)
            {
                return !_many!.Value.IsDefaultOrEmpty;
            }

            if (one.Value is null)
            {
                return false;   // a branch on the box, which the JIT removes
            }

            return true;
        }
    }

    bool HasValueNow
    {
        get
        {
            using (UntrackScope())
            {
                return HasValue;
            }
        }
    }

    // ------------------------------------------------------------------ parts of its own

    /// <summary>
    /// Make <paramref name="into"/> show what is chosen (several, joined by commas), or <paramref name="placeholder"/>
    /// while nothing is: for a trigger that is the combo box, with the field in the popup. It holds
    /// <see cref="NodeStates.Filled"/> while something is chosen.
    /// </summary>
    public Node ValueText(Node into, string? placeholder = null)
    {
        into.State(NodeStates.Filled, () => HasValue);
        _valueText = true;
        if (_trigger.IsAlive)
        {
            TriggerShowsValue(_trigger);
        }

        return into.Child(Text(() => Shown(placeholder)));
    }

    bool _valueText;

    // A trigger that is the combo box says what is chosen as its value.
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
        if (_one is { } one)
        {
            var v = one.Value;
            return v is null ? placeholder ?? "" : LabelOf(v);
        }
        var vs = _many!.Value;
        if (vs.IsDefaultOrEmpty)
        {
            return placeholder ?? "";
        }

        if (vs.Length == 1)
        {
            return LabelOf(vs[0]);
        }

        var parts = new string[vs.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = LabelOf(vs[i]);
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Make <paramref name="node"/> the row of chips showing the values chosen (several values): a toolbar while it holds
    /// any. Build a <see cref="Chip"/> in it for each value, with <c>For(() =&gt; combo.Values, …)</c>.
    /// </summary>
    public Node Chips(Node node)
    {
        _chips = node;
        return node.Role(Role.Toolbar);
    }

    /// <summary>
    /// Make <paramref name="node"/> the chip of <paramref name="value"/>: no Tab stop, reached from the field with Left (at
    /// its start) and moved between with Left and Right; Backspace or Delete takes its value off and focuses the chip
    /// before it (or the field).
    /// </summary>
    public Node Chip(Node node, T value)
    {
        _chipOrder.Add(node);
        OnCleanup(() => _chipOrder.Remove(node));
        node.Focusable().TabStop(false).OnKeyDown(k => ChipKeyDown(node, value, in k));
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>Make <paramref name="node"/> the button taking <paramref name="value"/>'s chip off. No Tab stop; it focuses the field.</summary>
    public Node ChipRemove(Node node, T value)
    {
        node.Role(Role.Button).Focusable(false).KeepsFocus().OnClick(click =>
        {
            if (IsDisabled || IsReadOnly)
            {
                return;
            }

            Remove(value, ChangeReason.ChipRemovePress, click.Pointer);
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

    // ------------------------------------------------------------------ choosing

    private protected override void ListMade(Node node)
    {
        if (_many is not null)
        {
            node.Multiselectable();
        }
    }

    private protected override void ItemMade(ComboboxItem<T> item, Node node) => node.Selected(item.IsSelected);

    internal override bool IsSelected(T value) =>
        _oneSelected is { } one ? one.IsSelected(new ValueKey<T>(value)) : _manySelected!.Contains(new ValueKey<T>(value));

    bool IsSelectedNow(T value)
    {
        if (_one is { } one)
        {
            return Eq.Equals(one.Peek(), value);
        }

        foreach (var v in _many!.Peek().AsSpan())
        {
            if (Eq.Equals(v, value))
            {
                return true;
            }
        }

        return false;
    }

    internal override void Activate(ComboboxItem<T> item, in ClickEvent click)
    {
        if (IsDisabledNow(item) || IsReadOnly)
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.ItemPress, item.Node);
        if (_many is { } many)
        {
            var now = many.Peek();
            var next = IsSelectedNow(item.Value) ? Without(now, item.Value) : now.IsDefault ? [item.Value] : now.Add(item.Value);
            OnValuesChange?.Invoke(next, ref d);
            if (d.IsCanceled)
            {
                return;
            }

            many.Value = next;
            bool filtering = _text.Peek().AsSpan().Trim().Length > 0;
            // Filtering in the popup's own field: the query clears, the list stays. Outside it: the list closes.
            if (filtering && _inside)
            {
                SetText("", ChangeReason.InputClear, click.Pointer);
            }
            else if (filtering)
            {
                CloseList(ChangeReason.ItemPress, click.Pointer, item.Node);
            }

            return;
        }
        OnChange?.Invoke(item.Value, ref d);
        if (d.IsCanceled)
        {
            return;
        }
        // The list keeps the options it shows while it closes, though the text changes to the chosen one's.
        if (_typed.Peek())
        {
            _frozen.Value = _text.Peek();
        }

        _one!.Value = item.Value;
        if (!_inside)
        {
            SetText(item.LabelNow, ChangeReason.ItemPress, click.Pointer);
        }

        CloseList(ChangeReason.ItemPress, click.Pointer, item.Node);
    }

    static ImmutableArray<T> Without(ImmutableArray<T> values, T value)
    {
        var b = ImmutableArray.CreateBuilder<T>(values.Length);
        foreach (var v in values)
        {
            if (!Eq.Equals(v, value))
            {
                b.Add(v);
            }
        }

        return b.ToImmutable();
    }

    // A value taken off: by its chip's button, Backspace on the empty field, or a key on the chip.
    void Remove(T value, ChangeReason reason, PointerKind? by)
    {
        if (_many is not { } many)
        {
            return;
        }

        var next = Without(many.Peek(), value);
        var d = new ChangeDetails(reason, by);
        OnValuesChange?.Invoke(next, ref d);
        if (d.IsCanceled)
        {
            return;
        }

        if (_nav.Highlighted is { IsAlive: true } h && _items.TryGetValue(h, out var item) && Eq.Equals(item.Value, value))
        {
            _nav.Highlight(default, by);
        }

        many.Value = next;
    }

    private protected override void ClearChoice(ChangeReason reason, PointerKind? by)
    {
        if (!HasValueNow)
        {
            return;
        }

        if (_many is { } many)
        {
            ImmutableArray<T> none = [];
            var d = new ChangeDetails(reason, by);
            OnValuesChange?.Invoke(none, ref d);
            if (!d.IsCanceled)
            {
                many.Value = none;
            }

            return;
        }
        var e = new ChangeDetails(reason, by);
        OnChange?.Invoke(default!, ref e);
        if (!e.IsCanceled)
        {
            _one!.Value = default!;
        }
    }

    private protected override bool HasSomethingToClear() => _text.Value.Length > 0 || HasValue;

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

    // ------------------------------------------------------------------ the text and the choice

    // The chosen value changed from outside the field (a choice, or the app): the field shows its text.
    // Not before there is a field: the options it is made with (ItemLabel) are set after it is constructed.
    void SyncText()
    {
        var v = _one!.Value;
        using (UntrackScope())
        {
            if (_inside || !_input.IsAlive || _store.IsOpenNow)
            {
                return;
            }

            var label = v is null ? "" : LabelOf(v);
            if (!string.Equals(label, _text.Peek(), StringComparison.Ordinal))
            {
                SetText(label, ChangeReason.None);
            }
        }
    }

    // The field starts with the chosen value's text.
    private protected override void InputMade()
    {
        if (_one is not { } one || _inside)
        {
            return;
        }

        var v = one.Peek();
        if (v is not null && _text.Peek().Length == 0)
        {
            _text.Value = LabelOf(v);
        }
    }

    private protected override void Typed(string text)
    {
        base.Typed(text);
        // One value, the field outside the list: emptying it chooses nothing.
        if (_one is not null && !_inside && text.Length == 0 && HasValueNow)
        {
            ClearChoice(ChangeReason.InputClear, PointerKind.Keyboard);
        }
    }

    private protected override bool Bypassed(string raw)
    {
        if (_one is not { } one || _typed.Value)
        {
            return false;
        }

        var v = one.Value;
        if (v is null)
        {
            return false;
        }

        var label = LabelOf(v);
        var q = raw.AsSpan().Trim();
        return Matcher.Contains(label, q) && Matcher.Contains(q, label);
    }

    // Closed: one value shows its text again (what was typed is dropped); several, the query clears.
    private protected override void Closed()
    {
        if (_many is not null || _inside)
        {
            if (_text.Peek().Length > 0)
            {
                SetText("", ChangeReason.InputClear);
            }

            return;
        }
        var v = _one!.Peek();
        var label = v is null ? "" : LabelOf(v);
        SetText(label, label.Length == 0 ? ChangeReason.InputClear : ChangeReason.None);
    }

    private protected override Node ChosenNode()
    {
        if (!HasValueNow)
        {
            return default;
        }

        foreach (var n in _nav.Ordered())
        {
            if (_items.TryGetValue(n, out var item) && IsSelectedNow(item.Value))
            {
                return n;
            }
        }

        return default;
    }

    // ------------------------------------------------------------------ chips

    private protected override bool ChipPasses(in KeyDownEvent key, int anchor, int caret, int length)
    {
        if (_many is null || key.Modifiers != Modifiers.None || IsDisabled)
        {
            return false;
        }

        if (key.Key == Key.Backspace)
        {
            return length == 0 && !_many.Peek().IsDefaultOrEmpty;
        }

        bool rtl = _rtl;
        return key.Key == (rtl ? Key.Right : Key.Left) && anchor == 0 && caret == 0 && LastChip().IsAlive;
    }

    private protected override bool ChipKey(in KeyDownEvent k)
    {
        if (_many is not { } many || k.Modifiers != Modifiers.None)
        {
            return false;
        }

        if (k.Key == Key.Backspace && _text.Peek().Length == 0 && !many.Peek().IsDefaultOrEmpty)
        {
            if (!IsReadOnly)
            {
                Remove(many.Peek()[^1], ChangeReason.None, PointerKind.Keyboard);
            }

            return true;
        }
        bool rtl = _rtl;
        if (k.Key == (rtl ? Key.Right : Key.Left) && LastChip() is { IsAlive: true } last && _input.FocusedInWindow() == _input)
        {
            last.Focus();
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

    bool ChipKeyDown(Node chip, T value, in KeyDownEvent k)
    {
        if (IsDisabled || k.Modifiers != Modifiers.None)
        {
            return false;
        }

        bool rtl = _rtl;
        int at = _chipOrder.IndexOf(chip);
        Key back = rtl ? Key.Right : Key.Left, on = rtl ? Key.Left : Key.Right;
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
            Remove(value, ChangeReason.None, PointerKind.Keyboard);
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

/// <summary>An option of a <see cref="Combobox{T}"/> or an <see cref="Autocomplete{T}"/>, holding a value.</summary>
public sealed class ComboboxItem<T>
{
    readonly ComboboxBase<T> _owner;
    string? _text;
    bool _stale;
    Func<bool>? _off;
    internal readonly Func<bool>? Disabled;
    internal readonly string? Label;
    internal int At = -1;          // the query it was last matched against
    internal bool Shown = true, Gone;

    internal ComboboxItem(ComboboxBase<T> owner, T value, Func<bool>? disabled, string? label)
    {
        _owner = owner;
        Value = value;
        Disabled = disabled;
        Label = label;
    }

    /// <summary>The value it holds.</summary>
    public T Value { get; }

    /// <summary>Its node, once given to <see cref="Root"/>.</summary>
    public Node Node { get; internal set; }

    /// <summary>
    /// Make <paramref name="node"/> the option: an option to assistive technology, shown while it matches what is typed,
    /// holding <see cref="NodeStates.Highlighted"/> while highlighted and (a combo box's) <see cref="NodeStates.Selected"/>
    /// while chosen. A press on it leaves focus in the field.
    /// </summary>
    public Node Root(Node node) => _owner.AddItem(this, node);

    /// <summary>
    /// Make <paramref name="into"/> hold a mark built by <paramref name="build"/> while the option is chosen, with Starting
    /// as it comes and Ending as it goes; hidden from assistive technology, which hears the option's state.
    /// </summary>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into.AccessibilityHidden(), IsSelected, build, keepMounted, Checked, null);

    NodeStates Checked() => IsSelected() ? NodeStates.Checked : 0;

    /// <summary>Whether it is chosen (always false in an autocomplete). Read as a signal.</summary>
    public bool Selected => _owner.IsSelected(Value);

    /// <summary>Whether it is highlighted. Read as a signal.</summary>
    public bool Highlighted => _owner.Highlighted == Node && Node.IsAlive;

    /// <summary>Whether it matches what is typed. Read as a signal.</summary>
    public bool Matches => _owner.Shows(this);

    internal bool IsSelected() => _owner.IsSelected(Value);

    internal void Clicked(ClickEvent click) => _owner.Activate(this, in click);

    internal bool Hide() => !_owner.Shows(this);

    internal void Removed() => _owner.RemoveItem(this);

    // Disabled by its own option or the combo box's.
    internal Func<bool> Off => _off ??= () => _owner.IsDisabledNow(this);

    internal string LabelNow
    {
        get
        {
            if (Label is { } label)
            {
                return label;
            }

            if (_text is null || (_stale && Node.IsAlive && !Node.TextContentEquals(_text)))
            {
                _text = Node.IsAlive ? Node.TextContent() : "";
            }

            _stale = false;
            return _text;
        }
    }

    // The text is checked next time it is read: it may have changed while closed.
    internal void Forget() => _stale = true;
}
