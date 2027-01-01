using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies which way the selected tab moved on screen at the last change.</summary>
public enum ActivationDirection : byte
{
    /// <summary>
    /// Specifies a change not along the list: nothing was selected before or after, the old tab is gone, or the tabs chose
    /// for themselves.
    /// </summary>
    None,

    /// <summary>Specifies that the new tab lies to the left of the old one.</summary>
    Left,

    /// <summary>Specifies that the new tab lies to the right of the old one.</summary>
    Right,

    /// <summary>Specifies that the new tab lies above the old one.</summary>
    Up,

    /// <summary>Specifies that the new tab lies below the old one.</summary>
    Down,
}

/// <summary>Specifies when a tab's panel is built, and how long it stays.</summary>
public enum PanelMount : byte
{
    /// <summary>Specifies a panel built each time its tab is selected and removed when another is.</summary>
    WhileSelected,

    /// <summary>Specifies a panel built the first time its tab is selected and kept, hidden while another is.</summary>
    OnceSelected,

    /// <summary>Specifies a panel built with the tabs and kept, hidden while its tab isn't selected.</summary>
    Always,
}

/// <summary>
/// Tabs: a list of tabs, one selected, and a panel for each that shows while its tab is selected.
/// <code>
/// var tabs = new Tabs&lt;string&gt;("overview");
/// tabs.Root(Div().Children(
///     tabs.List(Div().FlexRow().Children(
///         tabs.Tab(Div().Child(Text("Overview")), "overview"),
///         tabs.Tab(Div().Child(Text("Projects")), "projects"),
///         tabs.Indicator(Div().Bottom(0).H(2).Bg(accent).Transition(StyleProps.Transform | StyleProps.Width, 150)))),
///     tabs.Panel(Div(), "overview", () => Text("…")),
///     tabs.Panel(Div(), "projects", () => Text("…"))));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the tabs' values.</typeparam>
/// <remarks>
/// <para>The list is one Tab stop; the arrow keys of its <see cref="Orientation"/> move between tabs (disabled ones too,
/// which can't be selected) and Home and End go to the first and last. Moving focus selects nothing unless
/// <see cref="ActivateOnFocus"/>: Enter, Space or a click selects. The open panel is the next Tab stop. Focus inside a
/// panel whose tab stops being selected goes to the tab selected instead.</para>
/// <para>A tab list that keeps its own value selects for itself: the first enabled tab when made with no value, and
/// again when the selected tab is disabled or taken away, telling <see cref="OnChange"/> afterwards with
/// <see cref="ChangeReason.Initial"/>, <see cref="ChangeReason.Disabled"/> or <see cref="ChangeReason.Missing"/>.
/// It does this at the start of the next frame, once every tab has been made. A value given at a disabled tab stays
/// until that tab is seen enabled.</para>
/// </remarks>
public sealed class Tabs<T> : Components.ITabParts
{
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    sealed class TabEntry(Node node, T value, Func<bool>? disabled)
    {
        public readonly Node Node = node;
        public readonly T Value = value;
        public readonly Func<bool>? Disabled = disabled;
        public bool IsDisabled => Disabled is { } d && d();
    }

    readonly List<TabEntry> _tabs = new();
    readonly Dictionary<Node, TabEntry> _entries = new();
    readonly Dictionary<ValueKey<T>, Node> _panels = new();
    readonly Composite _composite;
    readonly Selector<ValueKey<T>> _selected;
    readonly Signal<int> _version = Signal(0);
    readonly Signal<int> _panelsVersion = Signal(0);
    readonly Signal<ActivationDirection> _direction = Signal(ActivationDirection.None);
    FrameCallback _check = null!;
    Node _list;
    T _previous;
    bool _initialPending, _honorInitial, _hadTabs, _choosing;

    /// <summary>Initializes a new instance of the <see cref="Tabs{T}"/> class.</summary>
    /// <remarks>The tab list keeps its own value and selects its first enabled tab.</remarks>
    public Tabs() : this(Signal<T>(default!), explicitValue: false) { }

    /// <summary>Initializes a new instance of the <see cref="Tabs{T}"/> class.</summary>
    /// <param name="value">The value of the tab selected at first, or <c>default</c> for none.</param>
    /// <remarks>The tab list keeps its own value.</remarks>
    public Tabs(T value) : this(Signal(value), explicitValue: true) { }

    /// <summary>Initializes a new instance of the <see cref="Tabs{T}"/> class.</summary>
    /// <param name="value">The signal that holds the selected tab's value; the tab list reads and sets it.</param>
    public Tabs(Signal<T> value) : this(value, explicitValue: true) { }

    Tabs(Signal<T> value, bool explicitValue)
    {
        Value = value;
        _initialPending = !explicitValue;
        _honorInitial = explicitValue;
        _previous = value.Peek();
        _selected = new Selector<ValueKey<T>>(() => new ValueKey<T>(Value.Value));
        _composite = new Composite { HomeAndEnd = true };
        _composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
        _start = new LateStart(() =>
        {
            _check = EveryFrame(_ => { _check.Pause(); Choose(); });
            Effect(Watch);
            Effect(Follow);
        });
    }

    readonly LateStart _start;

    /// <summary>Gets the signal that holds the selected tab's value.</summary>
    /// <value>The selected tab's value, or <c>default</c> (<see langword="null"/>) when none is.</value>
    public Signal<T> Value { get; }

    /// <summary>Gets or initializes the axis the tabs are laid out on, whose arrow keys move between them.</summary>
    /// <value>The orientation. The default is <see cref="Iodine.CSUI.Orientation.Horizontal"/>.</value>
    public Orientation Orientation { get => _composite.Orientation!.Value; init => _composite.Orientation = value; }

    /// <summary>Gets or initializes a value indicating whether moving past the last tab goes to the first, and back.</summary>
    /// <value><see langword="true"/> if moving past either end comes round to the other; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Loop { get => _composite.Loop; init => _composite.Loop = value; }

    /// <summary>Gets or initializes which way the layout reads: Left and Right swap when right to left.</summary>
    /// <value>The reading direction, by default the <see cref="UI.ReadingDirection"/> where the tabs are made.</value>
    public TextDirection Direction { get => _composite.Direction; init => _composite.Direction = value; }

    /// <summary>Gets or initializes a value indicating whether a tab is selected as it takes focus, by the arrow keys or otherwise.</summary>
    /// <value><see langword="true"/> if focus selects; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool ActivateOnFocus { get; init; }

    /// <summary>Gets or initializes the handler asked before a person selects a tab, with its value.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// Canceling the details keeps the tab that is selected. The handler is also told, after, of a tab the list selected
    /// for itself; canceling that does nothing.
    /// </remarks>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>Gets which way the selected tab moved on screen at the last change, read as a signal.</summary>
    /// <value>The direction, or <see cref="ActivationDirection.None"/> if it moved along neither axis.</value>
    public ActivationDirection ActivationDirection => _direction.Value;

    /// <summary>Tells whether the tab with a value is selected, read as a signal.</summary>
    /// <param name="value">The tab's value.</param>
    /// <returns><see langword="true"/> if that tab is selected; otherwise, <see langword="false"/>.</returns>
    /// <remarks>Only the bindings of tabs whose selection changed run again.</remarks>
    public bool IsSelected(T value) => _selected.IsSelected(new ValueKey<T>(value));

    /// <summary>Gets where the selected tab was laid out, relative to the list, read as a signal.</summary>
    /// <value>The tab's box in the list, or <see langword="null"/> while none is selected or the list isn't made.</value>
    /// <remarks>It follows the tab as the selection, the list or the tab's size changes.</remarks>
    public Bounds? SelectedTabBounds
    {
        get
        {
            var tab = TabFor(Value.Value);
            if (tab.IsAlive && _list.IsAlive)
            {
                return tab.BoundsIn(_list);
            }

            _ = _version.Value;
            return null;
        }
    }

    /// <summary>Makes a node the tabs' root: it holds the list and the panels.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _start.Ensure();
        return node;
    }

    /// <summary>Makes a node the tab list: a tab list to assistive technology, whose arrow keys move between its tabs.</summary>
    /// <param name="node">The list.</param>
    /// <returns>The node.</returns>
    public Node List(Node node)
    {
        _start.Ensure();
        _list = node;
        _version.Set(_version.Peek() + 1);
        node.Role(Role.TabList);
        if (Orientation == Iodine.CSUI.Orientation.Vertical)
        {
            node.AccessOrientation(Iodine.CSUI.Orientation.Vertical);
        }

        return _composite.Root(node);
    }

    /// <summary>Makes a node the tab for a value, inside the list: selected while the value is the tabs', holding <see cref="NodeStates.Selected"/> then.</summary>
    /// <param name="node">The tab.</param>
    /// <param name="value">The tab's value.</param>
    /// <param name="disabled">
    /// A function, read as a signal, that says whether the tab is disabled, or <see langword="null"/> if it never is. A
    /// disabled tab can't be selected but can still take focus.
    /// </param>
    /// <returns>The node.</returns>
    public Node Tab(Node node, T value, Func<bool>? disabled = null)
    {
        _start.Ensure();
        var entry = new TabEntry(node, value, disabled);
        _tabs.Add(entry);
        _entries[node] = entry;
        Func<bool> selected = () => IsSelected(value);
        node.Role(Role.Tab).Selected(selected).State(NodeStates.Selected, selected).Controls(() => PanelFor(value))
            .OnClick(e => Activate(entry, ChangeDetails.From(e)));
        if (ActivateOnFocus)
        {
            node.OnFocus(focused => { if (focused) { Activate(entry, new ChangeDetails(ChangeReason.None, PointerKind.Keyboard)); } });
        }

        Parts.Button(node, disabled, focusableWhenDisabled: true, inGroup: true);
        _composite.Item(node, disabled, focusableWhenDisabled: true, active: selected);
        if (_panels.TryGetValue(new ValueKey<T>(value), out var panel) && panel.IsAlive)
        {
            panel.LabelledBy(node);
        }

        OnCleanup(() =>
        {
            _tabs.Remove(entry);
            _entries.Remove(node);
            _version.Set(_version.Peek() + 1);
        });
        _version.Set(_version.Peek() + 1);
        return node;
    }

    /// <summary>Makes a node the selection indicator, inside the list: it is moved over the selected tab and sized to it along the list's axis.</summary>
    /// <param name="node">The indicator.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is placed absolutely at the list's start and moved by a translation, sized to the tab on the list's axis (its
    /// width, or its height when vertical), and hidden while no tab is selected. Give it the other axis yourself (an
    /// underline's bottom and height). It follows the tab; transitions on <see cref="StyleProps.Transform"/> and the size
    /// slide it, the first without layout. For anything else, read <see cref="SelectedTabBounds"/>.
    /// </remarks>
    public Node Indicator(Node node)
    {
        _start.Ensure();
        ref var st = ref node.StyleRef;
        st.Position = Position.Absolute;
        bool vertical = Orientation == Iodine.CSUI.Orientation.Vertical;
        if (vertical)
        {
            st.Inset.Top = 0;
        }
        else
        {
            st.Inset.Left = 0;
        }

        node.Bind(() => SelectedTabBounds ?? default, vertical
            ? static (n, b) => { n.StyleRef.Height = Length.Px(b.Height); n.Transform(Transform.Translate(0, b.Y)); }
        : static (n, b) => { n.StyleRef.Width = Length.Px(b.Width); n.Transform(Transform.Translate(b.X, 0)); });
        return node.PartHidden(() => SelectedTabBounds is not { Width: > 0, Height: > 0 });
    }

    /// <summary>Adds the panel for a value to a node: a tab panel named by its tab, built when <paramref name="mount"/> says.</summary>
    /// <param name="into">The node to add the panel to.</param>
    /// <param name="value">The value of the panel's tab.</param>
    /// <param name="build">The function that builds the panel.</param>
    /// <param name="mount">When the panel is built, and whether it stays while another tab is selected.</param>
    /// <returns><paramref name="into"/>.</returns>
    /// <remarks>
    /// When another tab is selected the panel leaves in the frame that shows the new one. One with a transition stays until
    /// it has run, holding <see cref="NodeStates.Ending"/>. The panel is a Tab stop while shown.
    /// </remarks>
    public Node Panel(Node into, T value, Func<Node> build, PanelMount mount = PanelMount.WhileSelected)
    {
        _start.Ensure();
        var presence = new Presence(() => IsSelected(value)) { LeavesAtOnce = true };
        Node Make()
        {
            var node = build();
            _panels[new ValueKey<T>(value)] = node;
            _panelsVersion.Value = _panelsVersion.Peek() + 1;
            node.Role(Role.TabPanel).Focusable();
            var tab = TabFor(value, tracked: false);
            if (tab.IsAlive)
            {
                node.LabelledBy(tab);
            }

            OnCleanup(() => { if (_panels.TryGetValue(new ValueKey<T>(value), out var p) && p == node) { _panels.Remove(new ValueKey<T>(value)); } });
            return presence.Part(node);
        }
        Node Kept() => Make().PartHidden(() => !presence.Mounted);
        bool selected = false;
        return mount switch
        {
            PanelMount.Always => into.Child(Kept()),
            PanelMount.OnceSelected => into.Show(() => selected || (selected = presence.Mounted), Kept),
            _ => into.Show(() => presence.Mounted, Make),
        };
    }

    /// <summary>Selects the tab with a value from code, as a person would.</summary>
    /// <param name="value">The tab's value.</param>
    /// <remarks>It asks <see cref="OnChange"/>, and does nothing if that tab is disabled.</remarks>
    public void Select(T value)
    {
        foreach (var e in _tabs)
        {
            if (Eq.Equals(e.Value, value)) { Activate(e, new ChangeDetails(ChangeReason.None)); return; }
        }
    }

    Node PanelFor(T value)
    {
        _ = _panelsVersion.Value;
        return _panels.TryGetValue(new ValueKey<T>(value), out var panel) && panel.IsAlive ? panel : default;
    }

    Node TabFor(T value, bool tracked = true)
    {
        if (tracked)
        {
            _ = _version.Value;
        }

        foreach (var e in _tabs)
        {
            if (e.Node.IsAlive && Eq.Equals(e.Value, value))
            {
                return e.Node;
            }
        }

        return default;
    }

    void Activate(TabEntry entry, ChangeDetails details)
    {
        using (UntrackScope())
        {
            if (entry.IsDisabled || Eq.Equals(Value.Value, entry.Value))
            {
                return;
            }
        }

        OnChange?.Invoke(entry.Value, ref details);
        if (!details.IsCanceled)
        {
            Value.Set(entry.Value);
        }
    }

    void Watch()
    {
        _ = _version.Value;
        _ = Value.Value;
        foreach (var e in _tabs)
        {
            _ = e.IsDisabled;
        }

        using (UntrackScope())
        {
            if (!_check.IsRunning)
            {
                _check.Resume();
            }
        }
    }

    void Choose()
    {
        var value = Value.Peek();
        if (_tabs.Count == 0)
        {
            if (_hadTabs && value is not null)
            {
                Commit(default!, ChangeReason.Missing);
            }

            return;
        }
        _hadTabs = true;
        TabEntry? match = null, first = null;
        foreach (var e in _tabs)
        {
            if (!e.Node.IsAlive)
            {
                continue;
            }

            bool off = e.IsDisabled;
            if (match is null && Eq.Equals(e.Value, value))
            {
                match = e;
            }

            if (first is null && !off)
            {
                first = e;
            }
        }
        ChangeReason reason;
        if (match is not null)
        {
            if (!match.IsDisabled)
            {
                _honorInitial = false;
                if (_initialPending)
                {
                    _initialPending = false;
                    Tell(value, ChangeReason.Initial);
                }
                return;
            }
            if (_honorInitial)
            {
                return;
            }

            reason = ChangeReason.Disabled;
        }
        else
        {
            if (value is null && !_initialPending)
            {
                return;
            }

            _honorInitial = false;
            reason = ChangeReason.Missing;
        }
        if (_initialPending)
        {
            reason = ChangeReason.Initial;
        }

        _initialPending = false;
        var next = first is null ? default! : first.Value;
        if (Eq.Equals(next, value))
        {
            return;
        }

        Commit(next, reason);
    }

    void Commit(T value, ChangeReason reason)
    {
        _choosing = true;
        Value.Set(value);
        _choosing = false;
        Tell(value, reason);
    }

    void Tell(T value, ChangeReason reason)
    {
        var details = new ChangeDetails(reason);
        OnChange?.Invoke(value, ref details);
    }

    void Follow()
    {
        var value = Value.Value;
        using (UntrackScope())
        {
            var was = _previous;
            _previous = value;
            if (Eq.Equals(was, value))
            {
                return;
            }

            _direction.Set(_choosing ? ActivationDirection.None : DirectionBetween(was, value));
            if (!_list.IsAlive || (_list.States & NodeStates.FocusWithin) != 0)
            {
                return;
            }

            var tab = TabFor(value, tracked: false);
            if (tab.IsAlive && _entries.TryGetValue(tab, out var e) && !e.IsDisabled)
            {
                _composite.MakeTabStop(tab);
                if (was is not null && _panels.TryGetValue(new ValueKey<T>(was), out var left) && left.IsAlive && (left.States & NodeStates.FocusWithin) != 0)
                {
                    tab.Focus();
                }
            }
        }
    }

    ActivationDirection DirectionBetween(T from, T to)
    {
        if (from is null || to is null || !_list.IsAlive)
        {
            return ActivationDirection.None;
        }

        Node a = TabFor(from, tracked: false), b = TabFor(to, tracked: false);
        if (!a.IsAlive || !b.IsAlive)
        {
            return ActivationDirection.None;
        }

        var pa = _list.ToLocal(a.ToWindow(Point.Zero));
        var pb = _list.ToLocal(b.ToWindow(Point.Zero));
        if (Orientation == Iodine.CSUI.Orientation.Vertical)
        {
            return pb.Y < pa.Y ? ActivationDirection.Up : pb.Y > pa.Y ? ActivationDirection.Down : ActivationDirection.None;
        }

        return pb.X < pa.X ? ActivationDirection.Left : pb.X > pa.X ? ActivationDirection.Right : ActivationDirection.None;
    }
}
