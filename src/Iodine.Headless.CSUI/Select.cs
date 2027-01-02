using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button showing a value chosen from a list it opens: a form's country, a toolbar's font size. The options come from
/// data, by key, as a <see cref="ListBox{TKey}"/>'s do, and can lie in a <see cref="Iodine.CSUI.VirtualList{T}"/>.
/// <code>
/// var fruits = new ListCollection&lt;Fruit, int&gt;(() =&gt; all.Value, f =&gt; f.Id, f =&gt; f.Name);
/// var fruit = new Select&lt;int&gt;(fruits);
/// Div().Children(
///     fruit.Trigger(Div().Children(fruit.ValueText(Div(), placeholder: "Fruit"), Text("▾"))),
///     fruit.Popover(() =&gt; Div().For(() =&gt; fruits.Items, f =&gt; fruit.Item(Div().Child(Text(f.Name)), f.Id))));
/// </code>
/// </summary>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
/// <remarks>
/// <para>Pressing the trigger opens the list; the pointer held from the trigger and let go over an option chooses it in
/// one gesture. The arrow keys move the highlight (the highlighted option holds focus) past disabled options, Home and
/// End go to the ends, Page Up and Page Down by a page, typing jumps to an option by its text, and Enter and Space
/// choose. Typing on the closed trigger chooses the option it matches without opening the list.</para>
/// <para>The list opens over the trigger, the chosen option's text where the trigger's value text is, as a native
/// select's does (<see cref="AlignItemWithTrigger"/>); where there isn't room, or for a touch, it opens below the trigger
/// as a popover would. Lying over the trigger, it grows as its list is scrolled, up to the window's edges, before it
/// scrolls.</para>
/// <para>Several values are chosen with a <see cref="SelectionModel{TKey}"/> of <see cref="SelectionMode.Multiple"/>:
/// choosing an option turns it on or off, and the list stays open. The selection's
/// <see cref="SelectionModel{TKey}.OnChange"/> can refuse a choice.</para>
/// </remarks>
public sealed class Select<TKey>
    where TKey : notnull
{
    static readonly TimeSpan ChooseAfter = TimeSpan.FromMilliseconds(400), ArrowStep = TimeSpan.FromMilliseconds(40);
    /// <summary>The tallest content laid over the trigger. Further down, a single's digits no longer place text over text.</summary>
    const float Exact = 1 << 21;

    const float Margin = 10, Padding = 5, Clearance = 20, MinListHeight = 100, DragToChoose = 8, ReleaseSlop = 5;

    readonly record struct Overlap(bool On, Point At, float View, float Scroll, Bounds Room, Point Origin,
        float ListTop, float Top, float Bottom, float ChromeTop, float ChromeBottom, float Content);

    readonly record struct Grown(float Shift, float Up, float Down);

    readonly Popup _store;
    readonly SelectableList<TKey> _list;
    readonly Typeahead _typeahead;
    readonly LateStart _start;
    PositionerOptions _options = new();
    Memo<Overlap> _aligned;
    Memo<float> _content;

    Memo<Overlap> Aligns
    {
        get
        {
            _start.Ensure();
            return _aligned;
        }
    }

    Memo<float> ContentHeight
    {
        get
        {
            _start.Ensure();
            return _content;
        }
    }
    readonly Signal<Grown> _grow = Signal(default(Grown));
    readonly Signal<Node> _scroller = Signal<Node>(default);
    readonly List<Node> _texts = new();
    readonly Ticker _chooseTimer, _arrowTimer;
    readonly bool _rtl;
    Node _trigger, _value, _widest, _label, _popup;
    string? _placeholder;
    bool _openLast;
    bool _pressing, _pressStart;
    readonly HeldFinger _finger;
    bool _chooseArmed, _dragArmed;
    bool _fellBack;
    bool _sized;
    bool _aimed, _userScrolled;
    Node _alignTo;
    TKey _alignKey = default!;
    /// <summary>The last box of the text that opened the list, and where its row was then. A recycled row may now show another key.</summary>
    Bounds _alignBounds;
    float _alignRowAt;
    float _pressY, _dragged;
    float _contentHeight, _viewHeight;
    Point _lastMove;
    int _arrow;
    Length _height, _maxHeight;
    Func<bool>? _upHidden, _downHidden;
    Func<Length>? _tallest;

    /// <summary>Whether the list's own style has a greatest height, which it has back once it no longer lies over the trigger.</summary>
    bool _capped;

    /// <summary>Initializes a new instance of the <see cref="Select{TKey}"/> class.</summary>
    /// <param name="items">The options: their keys, their text (what typing matches and the value part shows) and
    /// which are disabled.</param>
    /// <param name="selection">The keys chosen, or <see langword="null"/> for a single choice of its own.</param>
    public Select(IKeyedCollection<TKey> items, SelectionModel<TKey>? selection = null)
    {
        Items = items;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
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
        _list = new SelectableList<TKey>(items, Selection)
        {
            SelectOnFocus = false,
            EscapeClears = false,
            RootHoldsFocus = true,
            HighlightFocused = true,
            OnChoose = Choose,
        };
        _typeahead = new Typeahead(() => Items.Count, i => Items.TextAt(i))
        {
            Available = i => !Items.IsDisabled(i),
            Current = ChosenIndex,
            Matched = TriggerMatched,
            ResetAfter = PlatformConventions.Current.TypeaheadTimeout,
        };
        _chooseTimer = Ticker(() => _chooseArmed = true);
        _finger = new HeldFinger(OpenHeld);
        _arrowTimer = Ticker(ArrowTick);
        _start = new LateStart(() =>
        {
            _content = Memo(() => _scroller.Value is { IsAlive: true } view ? view.ScrollState().Content.Height : 0f);
            _aligned = Memo(Measure);
        });
    }

    /// <summary>Gets the options.</summary>
    /// <value>The options, by key.</value>
    public IKeyedCollection<TKey> Items { get; }

    /// <summary>Gets the keys chosen.</summary>
    /// <value>The selection; several keys when its mode is <see cref="SelectionMode.Multiple"/>.</value>
    public SelectionModel<TKey> Selection { get; }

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
    /// always keeps the pointer. A list opened by touch keeps it only while it is about as wide as the window
    /// (<see cref="Popup.SpansWindow"/>), so a narrow one leaves the page to scroll under the finger. Focus isn't
    /// trapped.</remarks>
    public bool Modal { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the list opens over the trigger, the chosen option's text where the value text is.</summary>
    /// <value><see langword="true"/> if the list opens over the trigger; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>Where the list doesn't fit over the trigger, or when a touch opens it, it opens below the trigger instead.</remarks>
    public bool AlignItemWithTrigger { get; init; } = true;

    /// <summary>Gets or initializes the greatest height of the list's box.</summary>
    /// <value>The height, in pixels. By default there is none but the room the box has.</value>
    /// <remarks>
    /// The box is as tall as what it holds, up to this height and to the room beside the trigger or, lying over it, in the
    /// window, and then its list scrolls. In a box that holds more than the list, lay them out in a column, so that the list
    /// is what gives way. Below the trigger, a box or a list given a greatest height by its own style keeps to that one alone.
    /// </remarks>
    public float MaxHeight { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// Gets or sets where the options lie, for Page Up and Page Down and for bringing an option into view before its row
    /// is made: the <see cref="Iodine.CSUI.VirtualList{T}"/> they are in.
    /// </summary>
    /// <value>The layout, or <see langword="null"/> to measure the rows as they lie.</value>
    public IListLayout? Layout
    {
        get => _list.Layout;
        set => _list.Layout = value;
    }

    /// <summary>Gets a value indicating whether the select chooses several values.</summary>
    /// <value><see langword="true"/> if it chooses several values; otherwise, <see langword="false"/>.</value>
    public bool Multiple => Selection.Mode == SelectionMode.Multiple;

    /// <summary>Gets a value indicating whether the list is open.</summary>
    /// <value><see langword="true"/> if the list is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Open => _store.Open;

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
    public bool Aligned => Aligns.Value.On;

    /// <summary>Gets why the list last opened or closed.</summary>
    /// <value>The reason.</value>
    /// <remarks>It is read as a signal.</remarks>
    public ChangeReason Reason => _store.Reason;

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
                return Aligns.Value.On;
            }
        }
    }

    /// <summary>Returns a value indicating whether an option is highlighted, holding focus. Read in a binding, it follows that key alone.</summary>
    /// <param name="key">The option's key.</param>
    /// <returns><see langword="true"/> when it is highlighted.</returns>
    public bool IsHighlighted(TKey key) => _list.IsFocused(key);

    /// <summary>Returns the key of the option highlighted, when one is. Read in a binding, it follows the highlight.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when an option is highlighted.</returns>
    public bool TryGetHighlighted(out TKey key) => _list.TryGetFocused(out key);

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
            .Controls(() => _store.Open ? _scroller.Value : default)
            .State(NodeStates.Filled | Parts.Given(ReadOnly, Required), TriggerStates);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        node.OnMouseDown(TriggerDown).OnPan(_ => _pressing || _finger.Holds).OnClick(TriggerClick).OnKeyDown(TriggerKey).OnTextInput(TriggerText, keyboard: false).OnFocus(TriggerFocus);
        _finger.Keep(node);
        return Parts.Button(node, Disabled, focusableWhenDisabled: false, inGroup: false);
    }

    NodeStates TriggerStates() => (!Selection.IsEmpty ? NodeStates.Filled : 0) | Parts.Flags(ReadOnly, Required);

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
        into.State(NodeStates.Filled, () => !Selection.IsEmpty);
        return into.Child(Text(Shown));
    }

    /// <summary>
    /// Makes a node that is as wide as the widest option's text, where there is room for it, and has no height: put under the
    /// value's text, it keeps the trigger's width as the choice changes.
    /// </summary>
    /// <param name="into">The node to hold the options' texts, in the same text style as the value's.</param>
    /// <returns>The node, hidden from assistive technology.</returns>
    /// <remarks>
    /// Of more than 32 options, it holds only the 32 whose texts look widest from their letters. In a trigger that is a row, give
    /// the node around it and the value's text a <c>MinW(0)</c>, so that the texts wrap where the trigger is narrow and what is
    /// beside them, such as an arrow, keeps its place.
    /// </remarks>
    public Node ValueWidth(Node into)
    {
        _widest = Text(WriteWidest).NoWrap();
        return into.FlexCol().ItemsStart().H(0).OverflowHidden().AccessibilityHidden().Children(Text(WriteWidest), _widest.Absolute());
    }

    /// <summary>Gets the width of the widest option's text on one line, however narrow the trigger is, once <see cref="ValueWidth"/> has been laid out.</summary>
    /// <value>The width, in pixels, read as a signal, or 0 without a <see cref="ValueWidth"/>. A list of rows made as they come into view can start as wide as its widest with it.</value>
    public float WidestText => _widest.IsAlive ? _widest.BoundsIn().Width : 0;

    /// <summary>Writes the texts of the options that are the widest, as far as their letters tell, or of all of a few, each on a line of its own.</summary>
    void WriteWidest(TextBuilder text)
    {
        const int Most = 32;
        int count = Items.Count, held = 0;
        Span<int> at = stackalloc int[Most];
        Span<float> widths = stackalloc float[Most];
        int narrowest = 0;
        for (int i = 0; i < count; i++)
        {
            float width = count <= Most ? 0 : WidthOf(Items.TextAt(i));
            if (held < Most)
            {
                (at[held], widths[held]) = (i, width);
                if (width < widths[narrowest])
                {
                    narrowest = held;
                }

                held++;
            }
            else if (width > widths[narrowest])
            {
                (at[narrowest], widths[narrowest]) = (i, width);
                for (int k = 0; k < Most; k++)
                {
                    narrowest = widths[k] < widths[narrowest] ? k : narrowest;
                }
            }
        }

        for (int k = 0; k < held; k++)
        {
            text.Append(k == 0 ? "" : "\n").Append(Items.TextAt(at[k]) ?? Items.KeyAt(at[k]).ToString() ?? "");
        }
    }

    /// <summary>About how wide a text is, in the widths of a capital M: near enough to tell which of many are the widest.</summary>
    static float WidthOf(ReadOnlySpan<char> text)
    {
        float width = 0;
        foreach (char c in text)
        {
            width += c switch
            {
                'i' or 'j' or 'l' or 'I' or ' ' or '.' or ',' or ':' or ';' or '\'' or '|' or '!' => 0.3f,
                'f' or 't' or 'r' or '(' or ')' or '-' or '/' => 0.4f,
                'm' or 'w' or 'M' or 'W' or '@' or '%' => 0.95f,
                >= 'A' and <= 'Z' => 0.72f,
                >= '\u1100' => 1.1f,
                _ => 0.6f,
            };
        }

        return width;
    }

    /// <summary>Makes a node an icon beside the value, an arrow say, hidden from assistive technology.</summary>
    /// <param name="node">The icon.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Open"/> while the list is open.</remarks>
    public Node Icon(Node node) => node.AccessibilityHidden().State(NodeStates.Open, () => _store.Open);

    /// <summary>
    /// Makes the list's one box, placed over the trigger or beside it: what a function builds, held where the select is
    /// in the tree, taking no space there.
    /// </summary>
    /// <param name="build">The function that builds the box and the options in it.</param>
    /// <param name="options">How it is placed below the trigger, or <see langword="null"/> for the defaults.</param>
    /// <param name="keepMounted">Whether to build the list at once and keep it, rather than when the trigger first takes focus.</param>
    /// <returns>The node holding the box.</returns>
    /// <remarks>
    /// <para>Place it just after the trigger. The box holds <see cref="NodeStates.Open"/>,
    /// <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/>, and without a <see cref="List"/> part it is
    /// the list box itself, and scrolls. It lies over the trigger while the list fits there, and else below it, centered,
    /// flipping above to stay in the window (or as <paramref name="options"/> say).</para>
    /// <para>It is built as the trigger first takes focus, and kept from then on, hidden while closed.</para>
    /// </remarks>
    public Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false)
    {
        var host = _store.Portal(() => MakePopover(build(), options), keepMounted);
        host.OnWindowPointer(Pointer).OnWindowFocus(FocusMoved);
        return host;
    }

    Node MakePopover(Node node, PositionerOptions? options)
    {
        _popup = node;
        _options = options ?? new PositionerOptions();
        bool own = !_scroller.Peek().IsAlive;
        if (own)
        {
            ListBox(node);
        }
        else
        {
            KeepInRoom(node);
        }

        return _store.Popover(node, own ? Role.ListBox : Role.Unknown, options);
    }

    /// <summary>Makes a node the list box holding the options, the part that scrolls.</summary>
    /// <param name="node">The list box.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is a list box to assistive technology, named by the label or, by default, by what names the
    /// trigger. Without this part the popover is the list box. For a <see cref="Iodine.CSUI.VirtualList{T}"/>,
    /// give it the list's node, and the list to <see cref="Layout"/>.</remarks>
    public Node List(Node node) => ListBox(node);

    /// <summary>Keep a box below the trigger within its room, unless its own style says how tall it may be. Returns whether it is.</summary>
    bool KeepInRoom(Node node)
    {
        if (node.Style.MaxHeight != Length.Auto)
        {
            return false;
        }

        node.MaxH(_tallest ??= () => Aligns.Value.On ? Length.Auto : Parts.Tallest(_store, _trigger, MaxHeight));
        return true;
    }

    Node ListBox(Node node)
    {
        _scroller.Value = node;
        if (node.Style.OverflowY != Overflow.Scroll)
        {
            node.OverflowYScroll();
        }

        _capped = !KeepInRoom(node);
        _list.Root(node).TabStop(false);
        node.OnKeyDown(ListKey);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }
        else
        {
            _store.NameAsTrigger(node);
        }

        if (ReadOnly is not null)
        {
            node.State(NodeStates.ReadOnly, ReadOnly);
        }

        node.OnWheel(Wheel);
        node.Bind(() => node.ScrollState(), Scrolled);
        node.Bind(() => Aligns.Value, (n, a) => Size(n, in a));
        return node;
    }

    /// <summary>Makes a node an arrow pointing at the trigger, shown while the list is below it.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    public Node Arrow(Node node) => _store.Arrow(node).PartHidden(() => Aligns.Value.On);

    /// <summary>Makes a node the option with a key.</summary>
    /// <param name="node">The option.</param>
    /// <param name="key">The option's key.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Selected"/> while chosen, <see cref="NodeStates.Highlighted"/> while
    /// highlighted and <see cref="NodeStates.Disabled"/> while the collection says it is disabled.</remarks>
    public Node Item(Node node, TKey key) => _list.Row(node, key);

    /// <summary>Makes a node the option a virtual list's row shows, one item and then another.</summary>
    /// <typeparam name="T">The type of the virtual list's items.</typeparam>
    /// <param name="node">The option.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node Item<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => _list.Row(node, row, key);

    /// <summary>Makes a node an option's text, which the value text lines up with when the list opens over the trigger.</summary>
    /// <param name="node">The node holding the text.</param>
    /// <returns>The node.</returns>
    /// <remarks>Without it, the option's whole box is lined up.</remarks>
    public Node ItemText(Node node)
    {
        _texts.Add(node);
        return node;
    }

    /// <summary>Makes a node hold a mark while an option is chosen.</summary>
    /// <param name="into">The node to hold the mark.</param>
    /// <param name="key">The option's key.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether the mark is built once and kept, only its states changing, rather than built each time it shows.</param>
    /// <returns>The node.</returns>
    /// <remarks>The mark holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> as it goes.
    /// It is hidden from assistive technology, which hears the option's state.</remarks>
    public Node ItemIndicator(Node into, TKey key, Func<Node> build, bool keepMounted = false) =>
        ItemIndicator(into, () => key, build, keepMounted);

    /// <summary>Makes a node hold a mark while the option a function names is chosen, as in a virtual list's row.</summary>
    /// <param name="into">The node to hold the mark.</param>
    /// <param name="key">The option's key, read as a signal.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether the mark is built once and kept, only its states changing, rather than built each time it shows.</param>
    /// <returns>The node.</returns>
    public Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build, bool keepMounted = false)
    {
        Func<bool> on = () => Selection.IsSelected(key());
        return Parts.Indicator(into.AccessibilityHidden(), on, build, keepMounted, () => on() ? NodeStates.Checked : 0, null);
    }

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
    /// <remarks>
    /// The pointer resting on it scrolls the list an option at a time. It is hidden from assistive technology. Lay it over
    /// the list (<c>Absolute().Top(0)</c>): in the list's flow, the other arrow showing would move it from under the pointer,
    /// which stops it.
    /// </remarks>
    public Node ScrollUpArrow(Node node) => ScrollArrow(node, -1);

    /// <summary>Makes a node an arrow at the bottom of the list, shown while the list can scroll down.</summary>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The pointer resting on it scrolls the list an option at a time. It is hidden from assistive technology. Lay it over
    /// the list (<c>Absolute().Bottom(0)</c>): in the list's flow, the other arrow showing would move it from under the
    /// pointer, which stops it.
    /// </remarks>
    public Node ScrollDownArrow(Node node) => ScrollArrow(node, 1);

    /// <summary>Opens the list from code; it takes focus as when pressed.</summary>
    public void Show() => _store.Show(_trigger);

    /// <summary>Closes the list from code.</summary>
    public void Hide() => _store.Hide();

    bool IsSelectedNow(TKey key)
    {
        using (UntrackScope())
        {
            return Selection.IsSelected(key);
        }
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

        if (Multiple)
        {
            if (!IsReadOnly)
            {
                Selection.Toggle(key, ref d);
            }

            return;
        }

        if (!IsReadOnly)
        {
            Selection.Replace(key, ref d);
        }

        var close = new ChangeDetails(ChangeReason.ItemPress, d.Pointer, d.Modifiers, d.Trigger);
        _store.Request(false, ref close);
    }

    string TextOf(TKey key)
    {
        int i = Items.IndexOf(key);
        return (i >= 0 ? Items.TextAt(i) : null) ?? key.ToString() ?? "";
    }

    string Shown()
    {
        int count = Selection.Count;
        if (count == 0)
        {
            return _placeholder ?? "";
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

    int ChosenIndex()
    {
        using (UntrackScope())
        {
            if (!Multiple)
            {
                return Selection.TryGetFirst(out var key) ? Items.IndexOf(key) : -1;
            }

            if (Selection.IsEmpty)
            {
                return -1;
            }

            for (int i = 0, n = Items.Count; i < n; i++)
            {
                if (Selection.IsSelected(Items.KeyAt(i)))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    int EdgeIndex(bool last)
    {
        using (UntrackScope())
        {
            int n = Items.Count;
            for (int k = 0; k < n; k++)
            {
                int i = last ? n - 1 - k : k;
                if (!Items.IsDisabled(i))
                {
                    return i;
                }
            }

            return -1;
        }
    }

    void FocusMoved(Node to)
    {
        if (to.IsAlive && _popup.IsAlive && _popup.Contains(to) && _list.TryGetKey(to, out _))
        {
            _userScrolled = false;
            Reveal(to);
            return;
        }

        _list.ClearFocus();
    }

    void TriggerMatched(int i)
    {
        var key = Items.KeyAt(i);
        if (_store.IsOpenNow)
        {
            _list.SetCurrent(key);
            return;
        }

        var d = new ChangeDetails(ChangeReason.None, PointerKind.Keyboard, trigger: _trigger);
        Selection.Replace(key, ref d);
    }

    Node InitialFocus(PointerKind? method)
    {
        bool last = _openLast;
        _openLast = false;
        var root = _scroller.Peek();
        if (!root.IsAlive)
        {
            return _popup;
        }

        root.Focus();
        int chosen = ChosenIndex();
        if (chosen >= 0)
        {
            _list.SetCurrent(Items.KeyAt(chosen), reveal: !AlignedNow);
            return default;
        }

        if (method == PointerKind.Keyboard || (HighlightOnHover && AlignedNow))
        {
            int edge = EdgeIndex(last && method == PointerKind.Keyboard);
            if (edge >= 0)
            {
                _list.SetCurrent(Items.KeyAt(edge));
            }
        }

        return default;
    }

    ModalMode Layer() => (Modal || Aligns.Value.On) && (!Pointers.Taps(_store.OpenMethod) || _store.SpansWindow)
        ? ModalMode.BlockPointer : ModalMode.None;

    void Settled(bool opened)
    {
        if (opened)
        {
            return;
        }

        _chooseTimer.Stop();
        _arrowTimer.Stop();
        _pressing = _pressStart = _chooseArmed = _dragArmed = _fellBack = _openLast = _aimed = false;
        _finger.LetGo();
        _alignTo = default;
        _alignKey = default!;
        _alignBounds = default;
        _alignRowAt = 0;
        _grow.Value = default;
        _arrow = 0;
        _typeahead.Reset();
        _list.ClearFocus();
        _texts.RemoveAll(static n => !n.IsAlive);
    }

    void TriggerDown(MouseDownEvent d)
    {
        _finger.Lands(d.PointerId);
        if (d.Button != MouseButton.Left || IsDisabled)
        {
            return;
        }

        if (Pointers.Taps(d.Pointer))
        {
            if (!_store.IsOpenNow)
            {
                _finger.Press(_trigger, in d);
            }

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

    void OpenHeld(PointerKind pointer)
    {
        if (_store.IsOpenNow || IsDisabled)
        {
            return;
        }

        _openLast = false;
        _store.Request(true, new ChangeDetails(ChangeReason.TriggerPress, pointer, trigger: _trigger));
    }

    void TriggerClick(ClickEvent e)
    {
        if (Pointers.Clicks(e.Pointer) || IsDisabled || _finger.Takes(in e))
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

        _list.HandleKey(k);
        if (_list.TryGetFocused(out var key) && _list.RowOf(key) is { IsAlive: true } row)
        {
            row.Focus();
        }

        return true;
    }

    bool TriggerText(TextInputEvent text)
    {
        if (IsDisabled)
        {
            return false;
        }

        if (!_store.IsOpenNow && (Multiple || IsReadOnly))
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

    bool ListKey(KeyDownEvent k)
    {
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

        if (k.Modifiers != Modifiers.None && IsReadOnly && Multiple)
        {
            return k.Key is Key.A
                || (k.Key is Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Space
                    && _list.HandleKey(k with { Modifiers = Modifiers.None }));
        }

        return false;
    }

    /// <summary>What the finger that opened the list by resting on the trigger does until it lifts.</summary>
    void Finger(in WindowPointerEvent e)
    {
        if (e.Phase == PointerPhase.Move && _finger.Slides(in e))
        {
            Hover(in e, slides: true);
        }
        else if (e.Phase == PointerPhase.Up && _finger.Lifts(in e) && _store.IsOpenNow && OptionAt(e.Target, out var key))
        {
            Choose(key, new ChangeDetails(ChangeReason.ItemPress, e.Pointer, e.Modifiers, _list.RowOf(key)));
        }
    }

    /// <summary>What the pointer that pressed the trigger does until it lets go. Fingers tap the options and the trigger instead.</summary>
    void Pointer(WindowPointerEvent e)
    {
        Finger(in e);
        if (e.PointerId != 0)
        {
            return;
        }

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

                Hover(in e, slides: false);
                break;
            case PointerPhase.Up:
                if (_pressing)
                {
                    Release(in e);
                }

                break;
        }
    }

    bool OptionAt(Node target, out TKey key)
    {
        if (_popup.IsAlive && target.IsAlive && _popup.Contains(target) && _list.TryGetKey(target, out key))
        {
            int i = Items.IndexOf(key);
            if (i >= 0 && !Items.IsDisabled(i))
            {
                return true;
            }
        }

        key = default!;
        return false;
    }

    void Hover(in WindowPointerEvent e, bool slides)
    {
        if (!HighlightOnHover || !slides && !Pointers.Hovers(e.Pointer) || !_store.IsOpenNow || !_popup.IsAlive)
        {
            return;
        }

        if (e.Position == _lastMove)
        {
            return;
        }

        _lastMove = e.Position;
        if (OptionAt(e.Target, out var key))
        {
            if (!_list.IsFocused(key) && _list.RowOf(key) is { IsAlive: true } row)
            {
                if (slides)
                {
                    Haptics.Answer(e.Pointer, Haptic.Selection);
                }

                row.Focus();
            }

            return;
        }

        if (_list.TryGetFocused(out _) && _popup.Contains(e.Target))
        {
            FocusList();
        }
    }

    void Release(in WindowPointerEvent e)
    {
        _pressing = false;
        _chooseTimer.Stop();
        if (e.Button != MouseButton.Left || e.IsCanceled || !_store.IsOpenNow)
        {
            return;
        }

        if (_popup.IsAlive && _popup.Contains(e.Target) && _list.TryGetKey(e.Target, out var key))
        {
            if (_chooseArmed || (_dragArmed && !IsSelectedNow(key)))
            {
                Choose(key, new ChangeDetails(ChangeReason.ItemPress, e.Pointer, e.Modifiers, _list.RowOf(key)));
            }

            return;
        }

        if (_popup.IsAlive && _popup.Contains(e.Target))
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
        if (!AlignItemWithTrigger || !_store.Mounted || _fellBack || Pointers.Taps(_store.OpenMethod))
        {
            return default;
        }

        var trigger = _trigger;
        var positioner = _popup;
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
        var room = _options.BoundaryIn(in tb);
        if (t.Y < room.Y + Clearance || t.Bottom > room.Bottom - Clearance)
        {
            return FallBack();
        }

        var v = _value.IsAlive ? _value.WindowBounds().Box : t;
        var inside = scroller.BoundsIn(positioner);
        float content = ContentHeight.Value;
        if (content <= 0)
        {
            return default;
        }

        if (content > Exact)
        {
            return FallBack();
        }

        float chromeTop = inside.Y, chromeBottom = size.Height - inside.Bottom;
        bool shown = FindAlignText();
        var text = _alignTo;
        float listTop, x, originX;
        if (text.IsAlive)
        {
            float rowAt = Layout is { } rows ? rows.OffsetOf(Items.IndexOf(_alignKey)) : 0;
            _alignBounds = shown ? text.BoundsIn(scroller) : _alignBounds with { Y = _alignBounds.Y + rowAt - _alignRowAt };
            _alignRowAt = rowAt;
            var tx = _alignBounds;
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

        float lim1 = room.Y + Margin + chromeTop, lim2 = room.Bottom - Margin - chromeBottom;
        float top0 = MathF.Max(listTop, lim1), bottom0 = MathF.Min(listTop + content, lim2);
        float most = MaxHeight - chromeTop - chromeBottom;
        if (bottom0 - top0 > most)
        {
            top0 = MathF.Max(top0, MathF.Min(v.Y + v.Height / 2 - most / 2, bottom0 - most));
            bottom0 = top0 + most;
        }

        if (bottom0 - top0 + chromeTop + chromeBottom + 1 < MathF.Min(content + chromeTop + chromeBottom, MathF.Min(MinListHeight, MaxHeight)))
        {
            return FallBack();
        }

        var g = _grow.Value;
        float spare = MathF.Max(0, content - (bottom0 - top0)), up = MathF.Min(g.Up, spare), down = MathF.Min(g.Down, spare - up);
        float top = MathF.Max(top0 - up, lim1), bottom = MathF.Min(bottom0 + down, lim2);
        float at = MathF.Min(MathF.Max(listTop - g.Shift, bottom - content), top);
        x = MathF.Max(room.X + Padding, MathF.Min(x, room.Right - Padding - size.Width));
        var origin = new Point(originX, v.Y + v.Height / 2 - (top - chromeTop));
        return new Overlap(true, new Point(x, top - chromeTop), bottom - top, top - at, room, origin,
            listTop, top0, bottom0, chromeTop, chromeBottom, content);
    }

    Overlap FallBack()
    {
        _fellBack = true;
        return default;
    }

    /// <summary>
    /// Find the text the list lies by: that of the option chosen as it opened, or of the first. Returns whether it shows now: a
    /// virtual list gives the rows out of view to other options, and may later make another for this one.
    /// </summary>
    bool FindAlignText()
    {
        using var _u = UntrackScope();
        if (!_alignTo.IsAlive)
        {
            if (Items.Count == 0)
            {
                return false;
            }

            _alignKey = Items.KeyAt(Math.Max(0, ChosenIndex()));
        }
        else if (Layout is null)
        {
            return true;
        }

        var row = _list.RowOf(_alignKey);
        if (!row.IsAlive)
        {
            return false;
        }

        if (!_alignTo.IsAlive || !row.Contains(_alignTo))
        {
            _alignTo = TextIn(row);
        }

        return true;
    }

    Node TextIn(Node row)
    {
        foreach (var text in _texts)
        {
            if (text.IsAlive && row.Contains(text))
            {
                return text;
            }
        }

        return row;
    }

    AnchorPlacement? Place(Node positioner)
    {
        var a = Aligns.Value;
        if (!a.On)
        {
            return null;
        }

        return AnchorPlacement.Initial(new Size(a.Room.Width, a.Room.Height)) with { Position = a.At, TransformOrigin = a.Origin };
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
            if (_capped)
            {
                s.MaxHeight = Length.Auto;
            }

            view.ScrollOffset = new Point(view.ScrollOffset.X, a.Scroll);
            if (!_aimed)
            {
                _aimed = true;
                using var untracked = UntrackScope();
                if (HighlightOnHover && !_list.TryGetFocused(out _) && ChosenIndex() < 0 && EdgeIndex(last: false) is >= 0 and var first)
                {
                    _list.SetCurrent(Items.KeyAt(first), reveal: false);
                }
            }
        }
        else if (_sized)
        {
            ref var s = ref view.StyleRef;
            s.Height = _height;
            if (_capped)
            {
                s.MaxHeight = _maxHeight;
            }

            _sized = false;
        }
    }

    bool Scroll(float dy)
    {
        Overlap a;
        using (UntrackScope())
        {
            a = Aligns.Value;
        }

        if (!a.On)
        {
            return false;
        }

        float top = a.At.Y + a.ChromeTop, bottom = top + a.View, at = top - a.Scroll;
        float lim1 = a.Room.Y + Margin + a.ChromeTop, lim2 = a.Room.Bottom - Margin - a.ChromeBottom;
        float n = dy > 0 ? MathF.Max(at - dy, bottom - a.Content) : MathF.Min(at - dy, top);
        float newTop = MathF.Min(top, MathF.Max(n, lim1)), newBottom = MathF.Max(bottom, MathF.Min(n + a.Content, lim2));
        float most = MathF.Max(bottom - top, MaxHeight - a.ChromeTop - a.ChromeBottom);
        if (newBottom - newTop > most)
        {
            (newTop, newBottom) = dy > 0 ? (MathF.Max(newTop, bottom - most), bottom) : (top, MathF.Min(newBottom, top + most));
        }

        _grow.Value = new Grown(a.ListTop - n, a.Top - newTop, newBottom - a.Bottom);
        return true;
    }

    bool Wheel(ScrollWheelEvent e)
    {
        if (!Scroll(-e.Delta.Y))
        {
            return false;
        }

        _userScrolled = true;
        return true;
    }

    void Scrolled(Node view, ScrollState state)
    {
        bool resized = _contentHeight != state.Content.Height || _viewHeight != state.View.Height;
        _contentHeight = state.Content.Height;
        _viewHeight = state.View.Height;
        if (!state.ByUser)
        {
            if (resized && !_userScrolled && _store.IsOpenNow && _list.TryGetFocused(out var key)
                && _list.RowOf(key) is { IsAlive: true, IsFocused: true } row)
            {
                Reveal(row);
                row.ScrollIntoView();
            }
            return;
        }

        _userScrolled = true;
        Overlap a;
        using (UntrackScope())
        {
            a = Aligns.Value;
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
            a = Aligns.Value;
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
        _list.ClearFocus();
        var list = _scroller.Peek();
        if (list.IsAlive)
        {
            list.Focus();
        }
    }

    Node ScrollArrow(Node node, int way)
    {
        node.AccessibilityHidden().PartHidden(way < 0 ? _upHidden ??= () => !CanScroll(-1) : _downHidden ??= () => !CanScroll(1));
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

    /// <summary>
    /// Whether there is more of the list that way. Over the trigger that is worked out with the list's size, which an
    /// arrow showing or hiding changes: waiting for the layout to say it would take one more layout.
    /// </summary>
    bool CanScroll(int way)
    {
        var view = _scroller.Value;
        if (!view.IsAlive || !_store.Mounted || Pointers.Taps(_store.OpenMethod))
        {
            return false;
        }

        if (Aligns.Value is { On: true } over)
        {
            return way < 0 ? over.Scroll > 1 : over.Scroll < over.Content - over.View - 1;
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

        if (_list.TryGetFocused(out _))
        {
            FocusList();
        }

        var view = _scroller.Peek();
        float step = 32;
        using (UntrackScope())
        {
            if (Items.Count > 0 && _list.RowOf(Items.KeyAt(0)) is { IsAlive: true } first)
            {
                step = MathF.Max(1, first.BoundsIn(view).Height);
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
