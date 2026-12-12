using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button showing a value chosen from a list it opens: a form's country, a toolbar's font size.
/// <code>
/// var fruit = new Select&lt;string?&gt;(null);
/// Div().Children(
///     fruit.Trigger(Div().Children(fruit.ValueText(Div(), placeholder: "Fruit"), Text("▾"))),
///     fruit.Portal(() => fruit.Positioner(Div()).Child(
///         fruit.Popup(Div().Child(fruit.List(Div().Children(
///             Option("apple", "Apple"), Option("banana", "Banana"))))))));
/// Node Option(string value, string text) =&gt; fruit.Item(value).Root(Div().Child(Text(text)));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the values the options hold.</typeparam>
/// <remarks>
/// <para>Pressing the trigger opens the list; the pointer held from the trigger and let go over an option chooses it in
/// one gesture. The arrow keys move the highlight (the highlighted option holds focus), Home and End go to the ends,
/// typing jumps to an option by its text, and Enter and Space choose. Typing on the closed trigger chooses the option it
/// matches without opening the list.</para>
/// <para>The list opens over the trigger, the chosen option's text where the trigger's value text is, as a native
/// select's does (<see cref="AlignItemWithTrigger"/>); where there isn't room, or for a touch, it opens below the trigger
/// as a popover would. Lying over the trigger, it grows as its list is scrolled, up to the window's edges, before it
/// scrolls.</para>
/// <para>Several values are chosen with the constructor taking an <see cref="ImmutableArray{T}"/>: choosing an option
/// turns it on or off, and the list stays open.</para>
/// </remarks>
public sealed class Select<T>
{
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;
    static readonly TimeSpan ChooseAfter = TimeSpan.FromMilliseconds(400), ArrowStep = TimeSpan.FromMilliseconds(40);
    const float Margin = 10, Padding = 5, Clearance = 20, MinListHeight = 100, DragToChoose = 8, ReleaseSlop = 5;

    readonly record struct Overlap(bool On, Point At, float View, float Scroll, Size Window, Point Origin,
        float ListTop, float ChromeTop, float ChromeBottom, float Content);

    readonly record struct Grown(float Shift, float Up, float Down);

    readonly Signal<T>? _one;
    readonly Signal<ImmutableArray<T>>? _many;
    readonly Selector<ValueKey<T>>? _oneSelected;
    readonly SetSelector<ValueKey<T>>? _manySelected;
    readonly Popup _store;
    readonly Composite _list;
    readonly Typeahead _typeahead;
    readonly Memo<Overlap> _aligned;
    readonly Memo<float> _content;
    readonly Signal<Grown> _grow = Signal(default(Grown));
    readonly Signal<Node> _highlight = Signal<Node>(default), _scroller = Signal<Node>(default);
    readonly Signal<int> _version = Signal(0);
    readonly Dictionary<Node, SelectItem<T>> _items = new();
    readonly Ticker _chooseTimer, _arrowTimer;
    readonly bool _rtl;
    Node _trigger, _value, _label, _popup, _positioner;
    string? _placeholder;
    List<Node>? _order;
    bool _openLast;
    bool _pressing, _pressStart;
    bool _chooseArmed, _dragArmed;
    bool _fellBack;
    bool _sized;
    bool _aimed;
    Node _alignTo;
    float _pressY, _dragged;
    Point _lastMove;
    int _arrow;
    Length _height, _maxHeight;

    /// <summary>Initializes a new instance of the <see cref="Select{T}"/> class.</summary>
    /// <param name="value">The value it starts with; <see langword="null"/> chooses none.</param>
    /// <remarks>The select chooses one value and keeps it itself.</remarks>
    public Select(T value = default!) : this(Signal(value)) { }

    /// <summary>Initializes a new instance of the <see cref="Select{T}"/> class.</summary>
    /// <param name="value">The signal holding the value, which the select reads and sets; <see langword="null"/> is none chosen.</param>
    /// <remarks>The select chooses one value.</remarks>
    public Select(Signal<T> value) : this(value, null) { }

    /// <summary>Initializes a new instance of the <see cref="Select{T}"/> class.</summary>
    /// <param name="values">The signal holding the values chosen, in the order they were chosen, which the select reads and sets.</param>
    /// <remarks>The select chooses several values: choosing an option turns it on or off, and the list stays open.</remarks>
    public Select(Signal<ImmutableArray<T>> values) : this(null, values) { }

    Select(Signal<T>? one, Signal<ImmutableArray<T>>? many)
    {
        _one = one;
        _many = many;
        if (one is not null)
        {
            _oneSelected = new Selector<ValueKey<T>>(() => new ValueKey<T>(one.Value));
        }
        else
        {
            _manySelected = new SetSelector<ValueKey<T>>(() => Keys(many!.Value));
        }

        _rtl = ReadingDirection.Value == TextDirection.RightToLeft;
        _store = new Popup(Signal(false))
        {
            TakesFocus = true,
            Instants = PopupInstants.Never,
            InitialFocusTo = InitialFocus,
            ModalLayer = Layer,
            Reach = () => _trigger,
            Settled = Settled,
            OnChange = (bool open, ref ChangeDetails d) => OnOpenChange?.Invoke(open, ref d),
            Completed = done => OnOpenChangeComplete?.Invoke(done),
            Placing = Place,
            DefaultCollisionAvoidance = new CollisionAvoidance(SideCollision.Flip, AlignCollision.Shift, FallbackAxisSide.None),
        };
        _list = new Composite { HomeAndEnd = true, Moved = Reveal };
        _list.Orientation = Iodine.CSUI.Orientation.Vertical;
        _list.Loop = false;
        _typeahead = new Typeahead(Count, LabelAt)
        {
            Available = i => _order is { } o && i < o.Count && _items.TryGetValue(o[i], out var e) && !e.IsDisabledNow,
            Current = CurrentIndex,
            Matched = Match,
        };
        _chooseTimer = Ticker(() => _chooseArmed = true);
        _arrowTimer = Ticker(ArrowTick);
        _content = Memo(() => _scroller.Value is { IsAlive: true } view ? view.ScrollState().Content.Height : 0f);
        _aligned = Memo(Measure);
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

    /// <summary>Gets or initializes the handler asked before an option chosen becomes the value.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks><see cref="ChangeDetails.Cancel"/> refuses the option.</remarks>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler asked, in a select of several values, with the values an option chosen would leave.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks><see cref="ChangeDetails.Cancel"/> keeps the values as they are.</remarks>
    public ChangeHandler<ImmutableArray<T>>? OnValuesChange { get; init; }

    /// <summary>Gets or initializes the handler asked before the list opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks><see cref="ChangeDetails.Cancel"/> keeps the list as it is.</remarks>
    public ChangeHandler<bool>? OnOpenChange { get; init; }

    /// <summary>Gets or initializes the handler told once the list has finished opening or closing, its transitions run.</summary>
    /// <value>The handler, given whether the list opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnOpenChangeComplete { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the select takes no input.</summary>
    /// <value>A function returning <see langword="true"/> while the select is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>While disabled, its trigger isn't a Tab stop and its options choose nothing.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the select's value is fixed.</summary>
    /// <value>A function returning <see langword="true"/> while the value is fixed, or <see langword="null"/> if it never is.</value>
    /// <remarks>The list still opens and can be browsed, but nothing chosen changes the value.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether a value must be chosen.</summary>
    /// <value>A function returning <see langword="true"/> while a value is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology, and held as <see cref="NodeStates.Required"/>.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes a value indicating whether the pointer moving over an option highlights it.</summary>
    /// <value><see langword="true"/> if the pointer highlights the option it moves over; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the open list keeps the pointer from the rest of the window.</summary>
    /// <value><see langword="true"/> if the open list keeps the pointer; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>The views behind the list then don't scroll, and a press elsewhere only closes it. A list over its trigger
    /// always keeps the pointer. Focus isn't trapped.</remarks>
    public bool Modal { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the list opens over the trigger, the chosen option's text where the value text is.</summary>
    /// <value><see langword="true"/> if the list opens over the trigger; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>Where the list doesn't fit over the trigger, or when a touch opens it, it opens below the trigger instead.</remarks>
    public bool AlignItemWithTrigger { get; init; } = true;

    /// <summary>Gets or initializes a function giving the text the value part shows for a value, when it isn't the text of the option with that value.</summary>
    /// <value>The function, or <see langword="null"/> for the option's text (or the value's own text before the options are built).</value>
    /// <remarks>The options aren't built until the trigger first takes focus, so until then the value part has no option text to show.</remarks>
    public Func<T, string>? ItemLabel { get; init; }

    /// <summary>Gets the value chosen, in a select of one value.</summary>
    /// <value>The value chosen; <see langword="null"/> while none is.</value>
    /// <remarks>It is read as a signal.</remarks>
    /// <exception cref="InvalidOperationException">The select holds several values; read <see cref="Values"/>.</exception>
    public T Value => _one is { } one ? one.Value : throw new InvalidOperationException("Iodine: This select holds several values: read Values.");

    /// <summary>Gets the values chosen, in the order they were chosen.</summary>
    /// <value>The values chosen; in a select of one value, the value chosen alone, or none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public ImmutableArray<T> Values => _many is { } many ? many.Value : _one is { } one && one.Value is { } v ? [v] : [];

    /// <summary>Gets a value indicating whether the select chooses several values.</summary>
    /// <value><see langword="true"/> if it chooses several values; otherwise, <see langword="false"/>.</value>
    public bool Multiple => _many is not null;

    /// <summary>Gets a value indicating whether the list is open.</summary>
    /// <value><see langword="true"/> if the list is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Open => _store.Open;

    /// <summary>Gets the option highlighted, which holds focus.</summary>
    /// <value>The highlighted option's node, or <see langword="default"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public Node Highlighted => _highlight.Value;

    /// <summary>Gets where the list is in its opening or closing transition.</summary>
    /// <value>The transition's status.</value>
    /// <remarks>It is read as a signal.</remarks>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets where the list was placed when it opened below the trigger.</summary>
    /// <value>The placement.</value>
    /// <remarks>It is read as a signal.</remarks>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Gets a value indicating whether the open list lies over the trigger, not below it.</summary>
    /// <value><see langword="true"/> if the list lies over the trigger; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Aligned => _aligned.Value.On;

    /// <summary>Gets why the list last opened or closed.</summary>
    /// <value>The reason.</value>
    /// <remarks>It is read as a signal.</remarks>
    public ChangeReason Reason => _store.Reason;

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
                return false;
            }

            return true;
        }
    }

    bool IsDisabled
    {
        get
        {
            using (UntrackScope())
            {
                return Disabled is { } d && d();
            }
        }
    }

    bool IsReadOnly
    {
        get
        {
            using (UntrackScope())
            {
                return ReadOnly is { } r && r();
            }
        }
    }

    bool AlignedNow
    {
        get
        {
            using (UntrackScope())
            {
                return _aligned.Value.On;
            }
        }
    }

    /// <summary>Makes a node the select's label: its text names the trigger and the list.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    /// <remarks>Pressing the label focuses the trigger without opening the list.</remarks>
    public Node Label(Node node)
    {
        _label = Parts.Label(node, () => _trigger, static _ => { });
        return _label;
    }

    /// <summary>
    /// Makes a node the trigger: a button, and a combo box to assistive technology whose value is the chosen option's
    /// text.
    /// </summary>
    /// <param name="node">The trigger.</param>
    /// <returns>The node.</returns>
    /// <remarks>Pressed, it opens the list as the button goes down (held, the pointer can be let go over an option to
    /// choose it), and a second press closes it. Down and Up, Enter and Space open it on the chosen option, or else on the
    /// first option (Up: the last). It holds <see cref="NodeStates.Open"/>, and <see cref="NodeStates.Filled"/> while a
    /// value is chosen.</remarks>
    public Node Trigger(Node node)
    {
        _trigger = node;
        var t = _store.AddTrigger(node);
        t.Disabled = Disabled;
        node.Role(Role.ComboBox).HasPopup(AccessPopup.ListBox).Expanded(() => _store.Open).AccessValue(Shown)
            .State(NodeStates.Filled | NodeStates.ReadOnly | NodeStates.Required, TriggerStates);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        node.OnMouseDown(TriggerDown).OnClick(TriggerClick).OnKeyDown(TriggerKey).OnTextInput(TriggerText).OnFocus(TriggerFocus);
        return Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
    }

    NodeStates TriggerStates() => (HasValue ? NodeStates.Filled : 0) | Parts.Flags(ReadOnly, Required);

    /// <summary>
    /// Makes a node show the value: the chosen option's text (several, joined by commas), or a placeholder while none is
    /// chosen.
    /// </summary>
    /// <param name="into">The node to hold the text.</param>
    /// <param name="placeholder">The text shown while no value is chosen, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Filled"/> while a value is chosen. The list opens with the chosen option's
    /// text over this text.</remarks>
    public Node ValueText(Node into, string? placeholder = null)
    {
        _value = into;
        _placeholder = placeholder;
        into.State(NodeStates.Filled, () => HasValue);
        return into.Child(Text(Shown));
    }

    /// <summary>Makes a node an icon beside the value, an arrow say, hidden from assistive technology.</summary>
    /// <param name="node">The icon.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Open"/> while the list is open.</remarks>
    public Node Icon(Node node) => node.AccessibilityHidden().State(NodeStates.Open, () => _store.Open);

    /// <summary>Makes the node where the list lives in the tree: a node taking no space that holds what a function builds.</summary>
    /// <param name="build">The function that builds the list's positioner and what it holds.</param>
    /// <param name="keepMounted">Whether to build the list at once and keep it, rather than when the trigger first takes focus.</param>
    /// <returns>The portal's node.</returns>
    /// <remarks>Place it just after the trigger. The list is built as the trigger first takes focus, so typing on the
    /// closed trigger finds the options, and kept from then on, hidden while closed.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = _store.Portal(build, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        return host;
    }

    /// <summary>Makes a node the box the list is placed by.</summary>
    /// <param name="node">The positioner.</param>
    /// <param name="options">How it is placed below the trigger, or <see langword="null"/> for the defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>It lies over the trigger while the list fits there, and else below it, centered, flipping above to stay in
    /// the window (or as <paramref name="options"/> say).</remarks>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        _positioner = node;
        return _store.Positioner(node, options);
    }

    /// <summary>
    /// Makes a node the list's surface, holding <see cref="NodeStates.Open"/>, <see cref="NodeStates.Starting"/> and
    /// <see cref="NodeStates.Ending"/>.
    /// </summary>
    /// <param name="node">The surface.</param>
    /// <returns>The node.</returns>
    /// <remarks>Without a <see cref="List"/> part it is the list box itself, and scrolls. It holds focus while no option is
    /// highlighted.</remarks>
    public Node Popup(Node node)
    {
        _popup = node;
        node.OnKeyDown(_arrowIn ??= ArrowIn);
        _list.Root(node);
        node.OnKeyDown(_popupKey ??= PopupKey);
        node.OnKeyUp(_spaceUp ??= SpaceUp);
        node.OnTextInput(_typed ??= Typed);
        bool own = !_scroller.Peek().IsAlive;
        if (own)
        {
            ListBox(node);
        }

        return _store.Surface(node, own ? Role.ListBox : Role.Unknown);
    }

    /// <summary>Makes a node the list box holding the options, the part that scrolls.</summary>
    /// <param name="node">The list box.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is a list box to assistive technology, named by the label. The part is optional: without it, the popup
    /// is the list box.</remarks>
    public Node List(Node node) => ListBox(node.Role(Role.ListBox).Focusable().TabStop(false));

    Node ListBox(Node node)
    {
        _scroller.Value = node;
        if (node.Style.OverflowY != Overflow.Scroll)
        {
            node.OverflowYScroll();
        }

        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        if (_many is not null)
        {
            node.Multiselectable();
        }

        if (ReadOnly is not null)
        {
            node.State(NodeStates.ReadOnly, ReadOnly);
        }

        node.OnWheel(Wheel);
        node.Bind(() => node.ScrollState(), Scrolled);
        node.Bind(() => _aligned.Value, (n, a) => Size(n, in a));
        return node;
    }

    /// <summary>Makes a node an arrow pointing at the trigger, shown while the list is below it.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    public Node Arrow(Node node) => _store.Arrow(node).Hidden(() => _aligned.Value.On);

    /// <summary>Makes a node a backdrop that covers the window under the list while it shows.</summary>
    /// <param name="node">The backdrop.</param>
    /// <returns>The node.</returns>
    public Node Backdrop(Node node) => _store.Backdrop(node);

    /// <summary>Makes an option holding a value; give its <see cref="SelectItem{T}.Root"/> a node.</summary>
    /// <param name="value">The value the option holds.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the option is disabled, or <see langword="null"/> if it never is.</param>
    /// <param name="label">The text typing matches and the value part shows, or <see langword="null"/> for the option's own text.</param>
    /// <returns>The option.</returns>
    /// <remarks>A disabled option can still be highlighted, and chooses nothing.</remarks>
    public SelectItem<T> Item(T value, Func<bool>? disabled = null, string? label = null) => new(this, value, disabled, label);

    /// <summary>Makes a node a group of options, named by a label when one is given.</summary>
    /// <param name="node">The group.</param>
    /// <param name="label">The group's heading, or <see langword="default"/> for none.</param>
    /// <returns>The node.</returns>
    public Node Group(Node node, Node label = default)
    {
        node.Role(Role.Group);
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
    /// <param name="node">The separator.</param>
    /// <returns>The node.</returns>
    public Node Separator(Node node) => node.Role(Role.Separator).AccessOrientation(Iodine.CSUI.Orientation.Horizontal);

    /// <summary>Makes a node an arrow at the top of the list, shown while the list can scroll up.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>The pointer resting on it scrolls the list an option at a time. It is hidden from assistive technology.</remarks>
    public Node ScrollUpArrow(Node node) => ScrollArrow(node, -1);

    /// <summary>Makes a node an arrow at the bottom of the list, shown while the list can scroll down.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>The pointer resting on it scrolls the list an option at a time. It is hidden from assistive technology.</remarks>
    public Node ScrollDownArrow(Node node) => ScrollArrow(node, 1);

    /// <summary>Opens the list from code; it takes focus as when pressed.</summary>
    public void Show() => _store.Show(_trigger);

    /// <summary>Closes the list from code.</summary>
    public void Hide() => _store.Hide();

    internal Node AddItem(SelectItem<T> item, Node node)
    {
        item.Node = node;
        _items[node] = item;
        _version.Value = _version.Peek() + 1;
        var off = Disabled is null ? item.Disabled : item.Disabled is null ? Disabled : item.Off;
        _list.Item(node, off, focusableWhenDisabled: true);
        node.Role(Role.Option).Selected(item.IsSelected).OnClick(item.Clicked);
        return Parts.Button(node, off, focusableWhenDisabled: true, inGroup: false);
    }

    internal bool IsSelected(T value) =>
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

    internal bool IsDisabledNow(SelectItem<T> item)
    {
        using (UntrackScope())
        {
            return (item.Disabled is { } d && d()) || (Disabled is { } r && r());
        }
    }

    internal void Activate(SelectItem<T> item, in ClickEvent click)
    {
        if (IsDisabledNow(item))
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.ItemPress, item.Node);
        if (_many is { } many)
        {
            if (IsReadOnly)
            {
                return;
            }

            var now = many.Peek();
            var next = IsSelectedNow(item.Value) ? Without(now, item.Value) : now.IsDefault ? [item.Value] : now.Add(item.Value);
            OnValuesChange?.Invoke(next, ref d);
            if (!d.IsCanceled)
            {
                many.Value = next;
            }

            return;
        }
        if (!IsReadOnly)
        {
            OnChange?.Invoke(item.Value, ref d);
            if (!d.IsCanceled)
            {
                _one!.Value = item.Value;
            }
        }
        var close = ChangeDetails.From(click, ChangeReason.ItemPress, item.Node);
        _store.Request(false, ref close);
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

    SelectItem<T>? ItemFor(T value)
    {
        foreach (var e in _items.Values)
        {
            if (e.Node.IsAlive && Eq.Equals(e.Value, value))
            {
                return e;
            }
        }

        return null;
    }

    string LabelOf(T value) => ItemLabel?.Invoke(value) ?? ItemFor(value)?.LabelNow ?? value?.ToString() ?? "";

    string Shown()
    {
        _ = _version.Value;
        if (_one is { } one)
        {
            var v = one.Value;
            return v is null ? _placeholder ?? "" : LabelOf(v);
        }
        var vs = _many!.Value;
        if (vs.IsDefaultOrEmpty)
        {
            return _placeholder ?? "";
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

    Node ChosenNode()
    {
        _order = _list.Ordered();
        foreach (var n in _order)
        {
            if (_items.TryGetValue(n, out var e) && IsSelectedNow(e.Value))
            {
                return n;
            }
        }

        return default;
    }

    void FocusMoved(Node to)
    {
        if (_items.ContainsKey(to))
        {
            Highlight(to);
            return;
        }
        if (_highlight.Peek().IsAlive)
        {
            Highlight(default);
        }
    }

    void Highlight(Node to)
    {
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

    string? LabelAt(int i) =>
        _order is { } o && i < o.Count && _items.TryGetValue(o[i], out var e) ? e.LabelNow : null;

    int CurrentIndex()
    {
        if (_order is not { } o)
        {
            return -1;
        }

        if (_store.IsOpenNow)
        {
            return o.IndexOf(_highlight.Peek());
        }

        for (int i = 0; i < o.Count; i++)
        {
            if (_items.TryGetValue(o[i], out var e) && IsSelectedNow(e.Value))
            {
                return i;
            }
        }

        return -1;
    }

    void Match(int i)
    {
        if (_order is not { } o || i >= o.Count || !_items.TryGetValue(o[i], out var e))
        {
            return;
        }

        if (_store.IsOpenNow)
        {
            Reveal(e.Node);
            e.Node.Focus();
            e.Node.ScrollIntoView();
            return;
        }
        var d = new ChangeDetails(ChangeReason.None, PointerKind.Keyboard, trigger: _trigger);
        OnChange?.Invoke(e.Value, ref d);
        if (!d.IsCanceled)
        {
            _one!.Value = e.Value;
        }
    }

    Node InitialFocus(PointerKind? method)
    {
        bool last = _openLast;
        _openLast = false;
        var chosen = ChosenNode();
        if (chosen.IsAlive)
        {
            if (!AlignedNow)
            {
                chosen.ScrollIntoView();
            }

            return chosen;
        }
        if (method == PointerKind.Keyboard || (HighlightOnHover && AlignedNow))
        {
            var edge = _list.Edge(last && method == PointerKind.Keyboard);
            if (edge.IsAlive)
            {
                return edge;
            }
        }
        var list = _scroller.Peek();
        return list.IsAlive ? list : _popup;
    }

    ModalMode Layer() => Modal || _aligned.Value.On ? ModalMode.BlockPointer : ModalMode.None;

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        _chooseTimer.Stop();
        _arrowTimer.Stop();
        _pressing = _pressStart = _chooseArmed = _dragArmed = _fellBack = _openLast = _aimed = false;
        _alignTo = default;
        _grow.Value = default;
        _arrow = 0;
        _typeahead.Reset();
        Highlight(default);
        foreach (var (node, e) in _items)
        {
            e.Forget();
            if (!node.IsAlive)
            {
                _items.Remove(node);
            }
        }
    }

    void TriggerDown(MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || d.Pointer == PointerKind.Touch || IsDisabled)
        {
            return;
        }

        _store.StopTimers();
        var details = new ChangeDetails(ChangeReason.TriggerPress, d.Pointer, d.Modifiers, _trigger);
        if (_store.IsOpenNow)
        {
            _store.Request(false, ref details);
            return;
        }
        _openLast = false;
        _store.Request(true, ref details);
        if (!_store.IsOpenNow)
        {
            return;
        }
        _pressing = _pressStart = true;
        _chooseArmed = _dragArmed = false;
        _pressY = d.Position.Y;
        _dragged = 0;
        _chooseTimer.Start(ChooseAfter);
    }

    void TriggerClick(ClickEvent e)
    {
        if (e.Pointer is PointerKind.Mouse or PointerKind.Pen || IsDisabled)
        {
            return;
        }

        _openLast = false;
        var d = ChangeDetails.From(e, ChangeReason.TriggerPress, _trigger);
        _store.Request(!_store.IsOpenNow, ref d);
    }

    bool TriggerKey(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || k.Key is not (Key.Down or Key.Up))
        {
            return false;
        }

        if (IsDisabled)
        {
            return true;
        }

        if (!_store.IsOpenNow)
        {
            _openLast = k.Key == Key.Up;
            _store.Request(true, new ChangeDetails(ChangeReason.ListNavigation, PointerKind.Keyboard, k.Modifiers, _trigger));
            return true;
        }
        var from = _highlight.Peek();
        _list.Move(from.IsAlive ? from : ChosenNode(), k.Key == Key.Down);
        return true;
    }

    bool TriggerText(TextInputEvent text)
    {
        if (IsDisabled)
        {
            return false;
        }

        if (!_store.IsOpenNow && (_many is not null || IsReadOnly))
        {
            return false;
        }

        return _typeahead.Text(in text);
    }

    void TriggerFocus(bool focused)
    {
        if (!focused)
        {
            return;
        }
        _store.KeepMounted();
        if (_store.IsOpenNow && AlignedNow)
        {
            _store.Request(false, new ChangeDetails(ChangeReason.None));
        }
    }

    Func<KeyDownEvent, bool>? _arrowIn, _popupKey;
    Func<KeyUpEvent, bool>? _spaceUp;
    Func<TextInputEvent, bool>? _typed;

    bool ArrowIn(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || k.Key is not (Key.Down or Key.Up))
        {
            return false;
        }

        if (!_items.ContainsKey(_popup.FocusedInWindow()))
        {
            _list.Move(default, k.Key == Key.Down);
        }

        return true;
    }

    bool SpaceUp(KeyUpEvent k) => k.Key == Key.Space && k.Modifiers == Modifiers.None && _items.ContainsKey(_popup.FocusedInWindow());

    bool Typed(TextInputEvent text) => _typeahead.Text(in text);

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
        if (k.Key == Key.Tab && k.Modifiers == Modifiers.Shift)
        {
            var trigger = _trigger;
            _store.Request(false, new ChangeDetails(ChangeReason.FocusOut, PointerKind.Keyboard, k.Modifiers));
            if (trigger.IsAlive)
            {
                trigger.Focus();
            }

            return true;
        }
        return false;
    }

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down:
                if (_pressStart)
                {
                    _pressStart = false;
                }
                else
                {
                    _pressing = false;
                }

                break;
            case PointerPhase.Move:
                if (_pressing)
                {
                    _dragged = MathF.Max(_dragged, MathF.Abs(e.Position.Y - _pressY));
                    if (_dragged >= DragToChoose)
                    {
                        _dragArmed = true;
                    }
                }
                Hover(in e);
                break;
            case PointerPhase.Up:
                if (_pressing)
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
        if (ItemAround(e.Target) is { } item)
        {
            if (_highlight.Peek() != item.Node)
            {
                item.Node.Focus();
            }

            return;
        }
        if (_highlight.Peek().IsAlive && _popup.Contains(e.Target))
        {
            FocusList();
        }
    }

    SelectItem<T>? ItemAround(Node target)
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

    void Release(in WindowPointerEvent e)
    {
        _pressing = false;
        _chooseTimer.Stop();
        if (e.Button != MouseButton.Left || !_store.IsOpenNow)
        {
            return;
        }

        if (ItemAround(e.Target) is { } item)
        {
            if (_chooseArmed || (_dragArmed && !IsSelectedNow(item.Value)))
            {
                Activate(item, new ClickEvent(e.Position, MouseButton.Left, e.Modifiers, 1, e.Pointer));
            }

            return;
        }
        if (_positioner.IsAlive && _positioner.Contains(e.Target))
        {
            return;
        }

        if (_trigger.IsAlive)
        {
            var b = _trigger.WindowBounds().Box;
            if (new Bounds(b.X - ReleaseSlop, b.Y - ReleaseSlop, b.Width + 2 * ReleaseSlop, b.Height + 2 * ReleaseSlop).Contains(e.Position))
            {
                return;
            }
        }
        _store.Request(false, new ChangeDetails(ChangeReason.CancelOpen, e.Pointer, e.Modifiers));
    }

    Overlap Measure()
    {
        if (!AlignItemWithTrigger || !_store.Mounted || _fellBack || _store.OpenMethod == PointerKind.Touch)
        {
            return default;
        }

        var trigger = _trigger;
        var positioner = _positioner;
        var scroller = _scroller.Value;
        if (!trigger.IsAlive || !positioner.IsAlive || !scroller.IsAlive)
        {
            return default;
        }

        var tb = trigger.WindowBounds();
        var size = positioner.BoundsIn(positioner);
        if (tb.Box.Width == 0 || size.Width == 0)
        {
            return default;
        }

        var t = tb.Box;
        var window = tb.Window;
        if (t.Y < Clearance || t.Bottom > window.Height - Clearance)
        {
            return FallBack();
        }

        var v = _value.IsAlive ? _value.WindowBounds().Box : t;
        var inside = scroller.BoundsIn(positioner);
        float content = _content.Value;
        if (content <= 0)
        {
            return default;
        }

        float chromeTop = inside.Y, chromeBottom = size.Height - inside.Bottom;
        if (!_alignTo.IsAlive)
        {
            _alignTo = AlignText();
        }

        var text = _alignTo;
        float listTop, x, originX;
        if (text.IsAlive)
        {
            var tx = text.BoundsIn(scroller);
            listTop = v.Y + v.Height / 2 - (tx.Y + tx.Height / 2);
            x = _rtl ? v.Right - (inside.X + tx.Right) : v.X - (inside.X + tx.X);
            originX = _rtl ? inside.X + tx.Right : inside.X + tx.X;
        }
        else
        {
            listTop = t.Y + chromeTop;
            x = _rtl ? t.Right - size.Width : t.X;
            originX = _rtl ? size.Width : 0;
        }
        float lim1 = Margin + chromeTop, lim2 = window.Height - Margin - chromeBottom;
        float top0 = MathF.Max(listTop, lim1), bottom0 = MathF.Min(listTop + content, lim2);
        if (bottom0 - top0 + chromeTop + chromeBottom + 1 < MathF.Min(content + chromeTop + chromeBottom, MinListHeight))
        {
            return FallBack();
        }

        var g = _grow.Value;
        float top = MathF.Max(top0 - g.Up, lim1), bottom = MathF.Min(bottom0 + g.Down, lim2);
        float at = MathF.Min(MathF.Max(listTop - g.Shift, bottom - content), top);
        x = MathF.Max(Padding, MathF.Min(x, window.Width - Padding - size.Width));
        var origin = new Point(originX, v.Y + v.Height / 2 - (top - chromeTop));
        return new Overlap(true, new Point(x, top - chromeTop), bottom - top, top - at, window, origin,
            listTop, chromeTop, chromeBottom, content);
    }

    Overlap FallBack()
    {
        _fellBack = true;
        return default;
    }

    Node AlignText()
    {
        _ = _version.Value;
        using var _u = UntrackScope();
        if (_one is { } one)
        {
            var v = one.Peek();
            if (v is not null)
            {
                return ItemFor(v) is { } chosen ? chosen.TextNow : default;
            }
        }
        else if (!_many!.Peek().IsDefaultOrEmpty)
        {
            var n = ChosenNode();
            return n.IsAlive ? _items[n].TextNow : default;
        }
        var first = _list.Ordered();
        return first.Count > 0 && _items.TryGetValue(first[0], out var e) ? e.TextNow : default;
    }

    AnchorPlacement? Place(Node positioner)
    {
        var a = _aligned.Value;
        if (!a.On)
        {
            return null;
        }

        return AnchorPlacement.Initial(a.Window) with { Position = a.At, TransformOrigin = a.Origin };
    }

    void Size(Node view, in Overlap a)
    {
        if (a.On)
        {
            if (!_sized)
            {
                _height = view.Style.Height;
                _maxHeight = view.Style.MaxHeight;
                _sized = true;
            }
            ref var s = ref view.StyleRef;
            s.Height = Length.Px(a.View);
            s.MaxHeight = Length.Auto;
            view.ScrollOffset = new Point(view.ScrollOffset.X, a.Scroll);
            if (!_aimed)
            {
                _aimed = true;
                using var _ = UntrackScope();
                if (HighlightOnHover && !_highlight.Peek().IsAlive && !ChosenNode().IsAlive && _list.Edge(false) is { IsAlive: true } first)
                {
                    first.Focus();
                }
            }
        }
        else if (_sized)
        {
            ref var s = ref view.StyleRef;
            s.Height = _height;
            s.MaxHeight = _maxHeight;
            _sized = false;
        }
    }

    bool Scroll(float dy)
    {
        Overlap a;
        using (UntrackScope())
        {
            a = _aligned.Value;
        }

        if (!a.On)
        {
            return false;
        }

        float top = a.At.Y + a.ChromeTop, bottom = top + a.View, at = top - a.Scroll;
        float lim1 = Margin + a.ChromeTop, lim2 = a.Window.Height - Margin - a.ChromeBottom;
        float n = dy > 0 ? MathF.Max(at - dy, bottom - a.Content) : MathF.Min(at - dy, top);
        float newTop = MathF.Min(top, MathF.Max(n, lim1)), newBottom = MathF.Max(bottom, MathF.Min(n + a.Content, lim2));
        float top0 = MathF.Max(a.ListTop, lim1), bottom0 = MathF.Min(a.ListTop + a.Content, lim2);
        _grow.Value = new Grown(a.ListTop - n, top0 - newTop, newBottom - bottom0);
        return true;
    }

    bool Wheel(ScrollWheelEvent e) => Scroll(-e.Delta.Y);

    void Scrolled(Node view, ScrollState state)
    {
        if (!state.ByUser)
        {
            return;
        }

        Overlap a;
        using (UntrackScope())
        {
            a = _aligned.Value;
        }

        if (a.On && MathF.Abs(state.Offset.Y - a.Scroll) > 0.5f)
        {
            Scroll(state.Offset.Y - a.Scroll);
        }
    }

    void Reveal(Node item)
    {
        Overlap a;
        using (UntrackScope())
        {
            a = _aligned.Value;
        }

        if (!a.On)
        {
            return;
        }

        Bounds b;
        using (UntrackScope())
        {
            b = item.BoundsIn(_scroller.Peek());
        }

        float dy = b.Bottom > a.Scroll + a.View ? b.Bottom - (a.Scroll + a.View) : b.Y < a.Scroll ? b.Y - a.Scroll : 0;
        if (dy != 0)
        {
            Scroll(dy);
        }
    }

    void FocusList()
    {
        var list = _scroller.Peek();
        if (list.IsAlive)
        {
            list.Focus();
        }
    }

    Node ScrollArrow(Node node, int way)
    {
        node.AccessibilityHidden().Hidden(way < 0 ? _upHidden ??= () => !CanScroll(-1) : _downHidden ??= () => !CanScroll(1));
        node.OnHover(on =>
        {
            if (on && CanScrollNow(way))
            {
                _arrow = way;
                _arrowTimer.Start(ArrowStep, ArrowStep);
            }
            else if (!on && _arrow == way)
            {
                _arrow = 0;
                _arrowTimer.Stop();
            }
        });
        return node;
    }

    Func<bool>? _upHidden, _downHidden;

    bool CanScroll(int way)
    {
        var view = _scroller.Value;
        if (!view.IsAlive || !_store.Mounted || _store.OpenMethod == PointerKind.Touch)
        {
            return false;
        }

        var s = view.ScrollState();
        return way < 0 ? s.Offset.Y > 1 : s.Offset.Y < s.Range.Height - 1;
    }

    bool CanScrollNow(int way)
    {
        using (UntrackScope())
        {
            return CanScroll(way);
        }
    }

    void ArrowTick()
    {
        if (_arrow == 0 || !CanScrollNow(_arrow))
        {
            _arrowTimer.Stop();
            return;
        }
        if (_highlight.Peek().IsAlive)
        {
            FocusList();
        }

        var view = _scroller.Peek();
        float step = 32;
        using (UntrackScope())
        {
            var order = _list.Ordered();
            if (order.Count > 0)
            {
                step = MathF.Max(1, order[0].BoundsIn(view).Height);
            }
        }
        float dy = _arrow * step;
        if (Scroll(dy))
        {
            return;
        }

        var s = view.ScrollOffset;
        view.ScrollOffset = new Point(s.X, MathF.Max(0, s.Y + dy));
    }
}

/// <summary>An option of a <see cref="Select{T}"/>, holding a value.</summary>
/// <typeparam name="T">The type of the select's values.</typeparam>
/// <remarks>Give <see cref="Root"/> its node, and optionally the node holding its text (<see cref="Text"/>) and a mark
/// shown while it is chosen (<see cref="Indicator"/>).</remarks>
public sealed class SelectItem<T>
{
    readonly Select<T> _select;
    string? _text;
    bool _stale;
    Func<bool>? _off;
    internal readonly Func<bool>? Disabled;
    internal readonly string? Label;
    internal Node Node, TextNode;

    internal SelectItem(Select<T> select, T value, Func<bool>? disabled, string? label)
    {
        _select = select;
        Value = value;
        Disabled = disabled;
        Label = label;
    }

    /// <summary>Gets the value the option holds.</summary>
    /// <value>The value.</value>
    public T Value { get; }

    /// <summary>Makes a node the option, an option to assistive technology.</summary>
    /// <param name="node">The option.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Selected"/> while chosen and <see cref="NodeStates.Highlighted"/> while
    /// highlighted.</remarks>
    public Node Root(Node node) => _select.AddItem(this, node);

    /// <summary>Makes a node the option's text: what typing matches and the value part shows.</summary>
    /// <param name="node">The node holding the text.</param>
    /// <returns>The node.</returns>
    /// <remarks>When the list opens over the trigger, it lines this text up with the value text. Without it, the option's
    /// whole text is used.</remarks>
    public Node Text(Node node)
    {
        TextNode = node;
        return node;
    }

    /// <summary>Makes a node hold a mark while the option is chosen.</summary>
    /// <param name="into">The node to hold the mark.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether the mark is built once and kept, only its states changing, rather than built each time it shows.</param>
    /// <returns>The node.</returns>
    /// <remarks>The mark holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> as it goes.
    /// It is hidden from assistive technology, which hears the option's state.</remarks>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into.AccessibilityHidden(), IsSelected, build, keepMounted, Checked, null);

    NodeStates Checked() => IsSelected() ? NodeStates.Checked : 0;

    /// <summary>Gets a value indicating whether the option is chosen.</summary>
    /// <value><see langword="true"/> if the option is chosen; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Selected => _select.IsSelected(Value);

    /// <summary>Gets a value indicating whether the option is highlighted.</summary>
    /// <value><see langword="true"/> if the option is highlighted; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Highlighted => _select.Highlighted == Node && Node.IsAlive;

    internal bool IsSelected() => _select.IsSelected(Value);

    internal void Clicked(ClickEvent click) => _select.Activate(this, in click);

    internal bool IsDisabledNow => _select.IsDisabledNow(this);

    internal Func<bool> Off => _off ??= () => IsDisabledNow;

    internal string LabelNow
    {
        get
        {
            if (Label is { } label)
            {
                return label;
            }

            var from = TextNode.IsAlive ? TextNode : Node;
            if (_text is null || (_stale && !from.TextContentEquals(_text)))
            {
                _text = from.TextContent();
            }

            _stale = false;
            return _text;
        }
    }

    internal Node TextNow => TextNode.IsAlive ? TextNode : Node;

    internal void Forget() => _stale = true;
}
