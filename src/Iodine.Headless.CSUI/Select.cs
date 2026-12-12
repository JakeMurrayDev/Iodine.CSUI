using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button showing a value chosen from a list it opens: a form's country, a toolbar's font size. Pressing the trigger
/// opens the list; the pointer held from the trigger and let go over an option chooses it in one gesture. The arrow keys
/// move the highlight (the highlighted option holds focus), Home and End go to the ends, typing jumps to an option by its
/// text, Enter and Space choose. Typing on the closed trigger chooses the option it matches without opening the list.
/// <para>The list opens over the trigger, the chosen option's text where the trigger's value text is, as a native
/// select's does (<see cref="AlignItemWithTrigger"/>); where there isn't room, or for a touch, it opens below the trigger
/// as a popover would. Lying over the trigger, it grows as its list is scrolled, up to the window's edges, before it
/// scrolls.</para>
/// <para>Several values are chosen with the constructor taking an <see cref="ImmutableArray{T}"/>: choosing an option
/// turns it on or off, and the list stays open.</para>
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
public sealed class Select<T>
{
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;
    static readonly TimeSpan ChooseAfter = TimeSpan.FromMilliseconds(400), ArrowStep = TimeSpan.FromMilliseconds(40);
    // px: the window's margin an aligned list keeps; the window edge a list keeps off sideways; how near a window edge
    // the trigger may be and still have the list over it; the least an aligned list is tall; how far the pointer drags,
    // held, before letting go over an option chooses it; and around the trigger, where letting go keeps the list open.
    const float Margin = 10, Padding = 5, Clearance = 20, MinListHeight = 100, DragToChoose = 8, ReleaseSlop = 5;

    // Where the list lies over the trigger, worked out as the trigger, the value text, the chosen option or the window
    // move: its corner, its scroll view's height and how far that is scrolled.
    // The view's height and how far it is scrolled, the options' top before any scrolling (ListTop), the list's chrome
    // above and below its view, and the options' height.
    readonly record struct Overlap(bool On, Point At, float View, float Scroll, Size Window, Point Origin,
        float ListTop, float ChromeTop, float ChromeBottom, float Content);

    // How far the options have scrolled past where they opened, and how far the view has grown up and down.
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
    readonly Signal<int> _version = Signal(0);   // options came: a value's text may now be an option's
    readonly Dictionary<Node, SelectItem<T>> _items = new();
    readonly Ticker _chooseTimer, _arrowTimer;
    readonly bool _rtl;
    Node _trigger, _value, _label, _popup, _positioner;
    string? _placeholder;
    List<Node>? _order;            // the options in tree order, as typeahead last gathered them
    bool _openLast;                // a keyboard opening highlights the last option (Up), not the first
    bool _pressing, _pressStart;   // the press that opened it is held
    bool _chooseArmed, _dragArmed; // letting go over an option chooses it: after a moment, or a drag
    bool _fellBack;                // no room over the trigger this time: it anchors below it until it closes
    bool _sized;                   // the scroll view's height is the aligned list's
    bool _aimed;                   // over the trigger this opening: its first highlight is given
    Node _alignTo;                 // the option text it is aligned by this opening
    float _pressY, _dragged;
    Point _lastMove;
    int _arrow;                    // the scroll arrow hovered: -1 up, 1 down
    Length _height, _maxHeight;    // the scroll view's own, put back when it stops being aligned

    /// <summary>A select of one value that keeps its own, starting at <paramref name="value"/> (none, for null).</summary>
    public Select(T value = default!) : this(Signal(value)) { }

    /// <summary>A select of one value, <paramref name="value"/>: it reads and sets that signal. Null is none chosen.</summary>
    public Select(Signal<T> value) : this(value, null) { }

    /// <summary>A select of several values, <paramref name="values"/>, in the order they were chosen.</summary>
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

    // ------------------------------------------------------------------ options

    /// <summary>Asked before an option chosen becomes the value; <see cref="ChangeDetails.Cancel"/> refuses it.</summary>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>For a select of several values: asked with the values an option chosen would leave.</summary>
    public ChangeHandler<ImmutableArray<T>>? OnValuesChange { get; init; }

    /// <summary>Asked before the list opens or closes, with why; <see cref="ChangeDetails.Cancel"/> keeps it as it is.</summary>
    public ChangeHandler<bool>? OnOpenChange { get; init; }

    /// <summary>Told once the list has finished opening or closing, its transitions run.</summary>
    public Action<bool>? OnOpenChangeComplete { get; init; }

    /// <summary>Whether it takes no input: its trigger isn't a Tab stop and its options choose nothing.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether its value is fixed: the list still opens and can be browsed, but nothing chosen changes it.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether a value must be chosen, said to assistive technology and held as <see cref="NodeStates.Required"/>.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>Whether the pointer moving over an option highlights it. On by default.</summary>
    public bool HighlightOnHover { get; init; } = true;

    /// <summary>
    /// Whether the open list keeps the pointer from the rest of the window, so the views behind it don't scroll and a
    /// press elsewhere only closes it. On by default; a list over its trigger always does. Focus isn't trapped.
    /// </summary>
    public bool Modal { get; init; } = true;

    /// <summary>
    /// Whether the list opens over the trigger, the chosen option's text where the value text is. On by default; where
    /// it doesn't fit, or when a touch opens it, it opens below the trigger instead.
    /// </summary>
    public bool AlignItemWithTrigger { get; init; } = true;

    /// <summary>
    /// The text the value part shows for a value, when it isn't the text of the option with that value: the options
    /// aren't built until the trigger first takes focus.
    /// </summary>
    public Func<T, string>? ItemLabel { get; init; }

    // ------------------------------------------------------------------ state

    /// <summary>The value chosen (a select of one value). Read as a signal.</summary>
    public T Value => _one is { } one ? one.Value : throw new InvalidOperationException("Iodine: This select holds several values: read Values.");

    /// <summary>The values chosen, in the order they were chosen (a select of several). Read as a signal.</summary>
    public ImmutableArray<T> Values => _many is { } many ? many.Value : _one is { } one && one.Value is { } v ? [v] : [];

    /// <summary>Whether it chooses several values.</summary>
    public bool Multiple => _many is not null;

    /// <summary>Whether the list is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The option highlighted, holding focus; default for none. Read as a signal.</summary>
    public Node Highlighted => _highlight.Value;

    /// <summary>Where the list is in its opening or closing transition. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>Where the list was placed when it opened below the trigger. Read as a signal.</summary>
    public AnchorPlacement Placement => _store.Placement;

    /// <summary>Whether the open list lies over the trigger, not below it. Read as a signal.</summary>
    public bool Aligned => _aligned.Value.On;

    /// <summary>Why it last opened or closed. Read as a signal.</summary>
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
                return false;   // a branch on the box, which the JIT removes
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

    // ------------------------------------------------------------------ parts

    /// <summary>
    /// Make <paramref name="node"/> the select's label: its text names the trigger and the list, and pressing it focuses
    /// the trigger without opening the list.
    /// </summary>
    public Node Label(Node node)
    {
        _label = Parts.Label(node, () => _trigger, static _ => { });
        return _label;
    }

    /// <summary>
    /// Make <paramref name="node"/> the trigger: a button, a combo box to assistive technology whose value is the chosen
    /// option's text. Pressed, it opens the list as the button goes down (held, the pointer can be let go over an option to
    /// choose it), and a second press closes it. Down and Up, Enter and Space open it on the chosen option, or else on the
    /// first option (Up: the last). It holds <see cref="NodeStates.Open"/>, and <see cref="NodeStates.Filled"/> while a
    /// value is chosen.
    /// </summary>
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
    /// Make <paramref name="into"/> show the value: the chosen option's text (several, joined by commas), or
    /// <paramref name="placeholder"/> while none is chosen. It holds <see cref="NodeStates.Filled"/> while one is. The
    /// list opens with the chosen option's text over this text.
    /// </summary>
    public Node ValueText(Node into, string? placeholder = null)
    {
        _value = into;
        _placeholder = placeholder;
        into.State(NodeStates.Filled, () => HasValue);
        return into.Child(Text(Shown));
    }

    /// <summary>Make <paramref name="node"/> an icon beside the value, an arrow say: hidden from assistive technology.</summary>
    public Node Icon(Node node) => node.AccessibilityHidden().State(NodeStates.Open, () => _store.Open);

    /// <summary>
    /// Where the list lives in the tree: a node taking no space that holds what <paramref name="build"/> makes. Place it
    /// just after the trigger. It is built as the trigger first takes focus, so typing on the closed trigger finds the
    /// options, and kept from then on, hidden while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = _store.Portal(build, keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        return host;
    }

    /// <summary>
    /// Make <paramref name="node"/> the box the list is placed by: over the trigger while it fits there, else below it,
    /// centred, flipping above to stay in the window (or as <paramref name="options"/> say).
    /// </summary>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        _positioner = node;
        return _store.Positioner(node, options);
    }

    /// <summary>
    /// Make <paramref name="node"/> the list's surface, holding <see cref="NodeStates.Open"/>, Starting and Ending. Without
    /// a <see cref="List"/> part it is the list box itself, and scrolls. It holds focus while no option is highlighted.
    /// </summary>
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

    /// <summary>
    /// Make <paramref name="node"/> the list box holding the options, the part that scrolls: a list box to assistive
    /// technology, named by the label. Optional: the popup is the list box without it.
    /// </summary>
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
        // Over the trigger, the scroll view takes the aligned list's height and offset; elsewhere its own.
        node.Bind(() => _aligned.Value, (n, a) => Size(n, in a));
        return node;
    }

    /// <summary>Make <paramref name="node"/> an arrow pointing at the trigger, shown while the list is below it.</summary>
    public Node Arrow(Node node) => _store.Arrow(node).Hidden(() => _aligned.Value.On);

    /// <summary>Make <paramref name="node"/> a backdrop: it covers the window under the list while it shows.</summary>
    public Node Backdrop(Node node) => _store.Backdrop(node);

    /// <summary>
    /// An option holding <paramref name="value"/>: give its <see cref="SelectItem{T}.Root"/> a node. A disabled option can
    /// still be highlighted, and chooses nothing. <paramref name="label"/> is what typing matches and the value part shows,
    /// when its text isn't.
    /// </summary>
    public SelectItem<T> Item(T value, Func<bool>? disabled = null, string? label = null) => new(this, value, disabled, label);

    /// <summary>Make <paramref name="node"/> a group of options, named by <paramref name="label"/> when given.</summary>
    public Node Group(Node node, Node label = default)
    {
        node.Role(Role.Group);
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
    /// Make <paramref name="node"/> an arrow at the top of the list, shown while the list can scroll up: the pointer
    /// resting on it scrolls the list an option at a time. Hidden from assistive technology.
    /// </summary>
    public Node ScrollUpArrow(Node node) => ScrollArrow(node, -1);

    /// <summary>Make <paramref name="node"/> an arrow at the bottom of the list, shown while it can scroll down.</summary>
    public Node ScrollDownArrow(Node node) => ScrollArrow(node, 1);

    /// <summary>Open the list from code: it takes focus as when pressed.</summary>
    public void Show() => _store.Show(_trigger);

    /// <summary>Close the list from code.</summary>
    public void Hide() => _store.Hide();

    // ------------------------------------------------------------------ options of the list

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

    // An option was clicked, pressed with Enter or Space, or let go over after the press that opened the list.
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
        // Chosen or not (refused, read-only), the list closes.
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

    // The option a value lies on (the first in tree order), and the text it shows.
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
        _ = _version.Value;   // an option built since may give the value its text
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

    // The chosen option first in tree order (several chosen: the first of them), default for none.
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

    // Focus moved somewhere in the window: the highlight follows it onto an option, and lets go when it leaves the list.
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

    // ------------------------------------------------------------------ typeahead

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
        // Typed on the closed trigger: the option it matches becomes the value, and the list stays closed.
        var d = new ChangeDetails(ChangeReason.None, PointerKind.Keyboard, trigger: _trigger);
        OnChange?.Invoke(e.Value, ref d);
        if (!d.IsCanceled)
        {
            _one!.Value = e.Value;
        }
    }

    // ------------------------------------------------------------------ opening and closing

    // Where focus goes as it opens: the chosen option; without one, from the keyboard the first option (Up: the last),
    // over the trigger the first, and otherwise the list itself, nothing highlighted.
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
        // Typing reads the labels afresh next time, and the options removed since go (a dictionary may lose entries
        // as it is walked).
        foreach (var (node, e) in _items)
        {
            e.Forget();
            if (!node.IsAlive)
            {
                _items.Remove(node);
            }
        }
    }

    // ------------------------------------------------------------------ the trigger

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
        // Held, the pointer can go to an option and choose it by letting go: after a moment, so the release of a click
        // over an option the list opened under it chooses nothing, or once it has been dragged.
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
            return;   // the press did it as it went down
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
        // Open, focus back on the trigger: the arrows go on through the list from the option highlighted or chosen.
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
        // Build the options now, so typing on the closed trigger finds their text.
        _store.KeepMounted();
        // The list over the trigger hides it: the trigger taking focus closes it.
        if (_store.IsOpenNow && AlignedNow)
        {
            _store.Request(false, new ChangeDetails(ChangeReason.None));
        }
    }

    // ------------------------------------------------------------------ keys in the list

    Func<KeyDownEvent, bool>? _arrowIn, _popupKey;
    Func<KeyUpEvent, bool>? _spaceUp;
    Func<TextInputEvent, bool>? _typed;

    // An arrow pressed in the list but on no option goes to the first option, or the last going back.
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

    // Space chose the option as it went down: its coming up is taken too, so the window doesn't click it again.
    bool SpaceUp(KeyUpEvent k) => k.Key == Key.Space && k.Modifiers == Modifiers.None && _items.ContainsKey(_popup.FocusedInWindow());

    bool Typed(TextInputEvent text) => _typeahead.Text(in text);

    bool PopupKey(KeyDownEvent k)
    {
        if (k.Key == Key.Space && k.Modifiers == Modifiers.None)
        {
            // Space is part of a word being typed, or chooses the highlighted option as it goes down.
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
            // Back out of the list: it closes, focus on the trigger.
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

    // ------------------------------------------------------------------ the pointer, anywhere in the window

    void Pointer(WindowPointerEvent e)
    {
        switch (e.Phase)
        {
            case PointerPhase.Down:
                if (_pressStart)
                {
                    _pressStart = false;   // the press that opened it: it is still held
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

    // The pointer moving over an option highlights it (it takes focus); moving off the options onto the list lets the
    // highlight go. Not while it closes, nor for a move that isn't one (the view moved under a still pointer).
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

    // The press that opened the list is let go: over an option, after a moment or a drag, it chooses it; outside the
    // list and the trigger it closes the list.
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

    // ------------------------------------------------------------------ the list over the trigger

    // Where the list lies over the trigger. The options are placed so the chosen option's text (else the first option's)
    // is where the value text is; the scroll view shows as much of them as the window's margin lets it, scrolled by
    // what is cut above. Scrolling moves the options, and the view grows to follow them, toward the window's margins,
    // before it scrolls (_grow). Worked out again when the trigger, the value text, the window, the options' height or
    // _grow change; the text it aligns by is the one it found as it opened.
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
            return default;   // not laid out yet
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
            return default;   // the options aren't laid out yet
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
        // The view's edges in the window: as it opens, then grown.
        float lim1 = Margin + chromeTop, lim2 = window.Height - Margin - chromeBottom;
        float top0 = MathF.Max(listTop, lim1), bottom0 = MathF.Min(listTop + content, lim2);
        if (bottom0 - top0 + chromeTop + chromeBottom + 1 < MathF.Min(content + chromeTop + chromeBottom, MinListHeight))
        {
            return FallBack();
        }

        var g = _grow.Value;
        float top = MathF.Max(top0 - g.Up, lim1), bottom = MathF.Min(bottom0 + g.Down, lim2);
        float at = MathF.Min(MathF.Max(listTop - g.Shift, bottom - content), top);   // the options' top
        x = MathF.Max(Padding, MathF.Min(x, window.Width - Padding - size.Width));
        var origin = new Point(originX, v.Y + v.Height / 2 - (top - chromeTop));
        return new Overlap(true, new Point(x, top - chromeTop), bottom - top, top - at, window, origin,
            listTop, chromeTop, chromeBottom, content);
    }

    // No room over the trigger: it opens below it, as anchored, until it closes.
    Overlap FallBack()
    {
        _fellBack = true;
        return default;
    }

    // The text the list is aligned by: the chosen option's text, or the first option's while none is chosen.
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

    // The scroll view's height and offset, the aligned list's; its own put back when it stops being aligned. Opening
    // over the trigger with nothing chosen highlights the first option.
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

    // The list over the trigger scrolls its options by dy (down for more than 0): they move, kept covering the view,
    // and the view grows to follow them toward the window's margin; past that it scrolls. Returns whether it is over
    // the trigger (it took the scroll).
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

    // Something else scrolled the view over the trigger (its bars, a key): the options moved that far.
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

    // The highlight moves to an option by key or typing: over the trigger, the list grows to show it before it scrolls.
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

    // What holds focus while no option is highlighted: the list box.
    void FocusList()
    {
        var list = _scroller.Peek();
        if (list.IsAlive)
        {
            list.Focus();
        }
    }

    // ------------------------------------------------------------------ scroll arrows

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

    // The pointer rests on a scroll arrow: the list scrolls an option's height that way, the highlight let go.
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

/// <summary>
/// An option of a <see cref="Select{T}"/>, holding a value: give <see cref="Root"/> its node, and optionally the node
/// holding its text (<see cref="Text"/>) and a mark shown while it is chosen (<see cref="Indicator"/>).
/// </summary>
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

    /// <summary>The value it holds.</summary>
    public T Value { get; }

    /// <summary>
    /// Make <paramref name="node"/> the option: an option to assistive technology, holding
    /// <see cref="NodeStates.Selected"/> while chosen and <see cref="NodeStates.Highlighted"/> while highlighted.
    /// </summary>
    public Node Root(Node node) => _select.AddItem(this, node);

    /// <summary>
    /// Make <paramref name="node"/> the option's text: what typing matches and the value part shows, and what the list
    /// lines up with the value text when it opens over the trigger. The option's whole text without it.
    /// </summary>
    public Node Text(Node node)
    {
        TextNode = node;
        return node;
    }

    /// <summary>
    /// Make <paramref name="into"/> hold a mark built by <paramref name="build"/> while the option is chosen, with
    /// Starting as it comes and Ending as it goes; hidden from assistive technology, which hears the option's state.
    /// </summary>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into.AccessibilityHidden(), IsSelected, build, keepMounted, Checked, null);

    NodeStates Checked() => IsSelected() ? NodeStates.Checked : 0;

    /// <summary>Whether it is chosen. Read as a signal.</summary>
    public bool Selected => _select.IsSelected(Value);

    /// <summary>Whether it is highlighted. Read as a signal.</summary>
    public bool Highlighted => _select.Highlighted == Node && Node.IsAlive;

    internal bool IsSelected() => _select.IsSelected(Value);

    internal void Clicked(ClickEvent click) => _select.Activate(this, in click);

    internal bool IsDisabledNow => _select.IsDisabledNow(this);

    // Disabled by its own option or the select's.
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

    // The text is checked next time it is read: it may have changed while closed.
    internal void Forget() => _stale = true;
}
