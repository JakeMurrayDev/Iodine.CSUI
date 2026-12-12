using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Which way the selected tab moved on screen at the last change.</summary>
public enum ActivationDirection : byte
{
    /// <summary>Not along the list: nothing was selected before or after, the old tab is gone, or the tabs chose for themselves.</summary>
    None,
    Left,
    Right,
    Up,
    Down,
}

/// <summary>
/// Tabs: a list of tabs, one selected, and a panel for each that shows while its tab is selected. The list is one Tab
/// stop; the arrow keys of its <see cref="Orientation"/> move between tabs (disabled ones too, which can't be selected)
/// and Home and End go to the first and last. Moving focus selects nothing unless <see cref="ActivateOnFocus"/>: Enter,
/// Space or a click selects. The open panel is the next Tab stop.
/// <para>A tab list that keeps its own value selects for itself: the first enabled tab when made with no value, and
/// again when the selected tab is disabled or taken away, telling <see cref="OnChange"/> afterwards with
/// <see cref="ChangeReason.Initial"/>, <see cref="ChangeReason.Disabled"/> or <see cref="ChangeReason.Missing"/>.
/// It does this at the start of the next frame, once every tab has been made.</para>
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
public sealed class Tabs<T>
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
    readonly Signal<ActivationDirection> _direction = Signal(ActivationDirection.None);
    readonly FrameCallback _check;
    Node _list;
    T _previous;
    bool _initialPending, _honorInitial, _hadTabs, _choosing;

    /// <summary>A tab list that keeps its own value and selects its first enabled tab.</summary>
    public Tabs() : this(Signal<T>(default!), explicitValue: false) { }

    /// <summary>A tab list that keeps its own value, starting at <paramref name="value"/> (<c>default</c> for none).</summary>
    public Tabs(T value) : this(Signal(value), explicitValue: true) { }

    /// <summary>A tab list whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public Tabs(Signal<T> value) : this(value, explicitValue: true) { }

    Tabs(Signal<T> value, bool explicitValue)
    {
        Value = value;
        _initialPending = !explicitValue;
        _honorInitial = explicitValue;   // a value given at a disabled tab stays until that tab is seen enabled
        _previous = value.Peek();
        _selected = new Selector<ValueKey<T>>(() => new ValueKey<T>(Value.Value));
        _composite = new Composite { HomeAndEnd = true };
        _composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
        _check = EveryFrame(_ => { _check!.Pause(); Choose(); });
        Effect(Watch);
        Effect(Follow);
    }

    /// <summary>The selected tab's value; <c>default</c> (null) when none is.</summary>
    public Signal<T> Value { get; }

    /// <summary>The axis the tabs are laid out on, whose arrow keys move between them. Horizontal by default.</summary>
    public Orientation Orientation { get => _composite.Orientation!.Value; init => _composite.Orientation = value; }

    /// <summary>Whether moving past the last tab goes to the first, and back. On by default.</summary>
    public bool Loop { get => _composite.Loop; init => _composite.Loop = value; }

    /// <summary>Which way the layout reads; Left and Right swap when right to left. Read from <see cref="UI.ReadingDirection"/> where the tabs are made.</summary>
    public TextDirection Direction { get => _composite.Direction; init => _composite.Direction = value; }

    /// <summary>Whether a tab is selected as it takes focus, by the arrow keys or otherwise. Off by default.</summary>
    public bool ActivateOnFocus { get; init; }

    /// <summary>
    /// Asked before a person selects a tab, with its value: cancel to keep the one selected. Told, after, of a tab the
    /// list selected for itself (cancelling that does nothing).
    /// </summary>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>Which way the selected tab moved on screen at the last change. Read as a signal.</summary>
    public ActivationDirection ActivationDirection => _direction.Value;

    /// <summary>Whether the tab with <paramref name="value"/> is selected. Read as a signal: only the tabs that changed are told.</summary>
    public bool IsSelected(T value) => _selected.IsSelected(new ValueKey<T>(value));

    /// <summary>
    /// Where the selected tab was laid out, relative to the list, or null while none is (or the list isn't made). Read
    /// as a signal: it follows the tab as the selection, the list or the tab's size changes.
    /// </summary>
    public Bounds? SelectedTabBounds
    {
        get
        {
            var tab = TabFor(Value.Value);
            if (tab.IsAlive && _list.IsAlive)
            {
                return tab.BoundsIn(_list);
            }
            // Not made yet: an indicator nested in the list is made before the list is named, and maybe before its
            // tabs. Naming the list or making a tab moves the version, so a binding reading this runs again then.
            _ = _version.Value;
            return null;
        }
    }

    /// <summary>Make <paramref name="node"/> the tabs' root: it holds the list and the panels.</summary>
    public Node Root(Node node) => node;

    /// <summary>Make <paramref name="node"/> the tab list: a tab list to assistive technology, whose arrow keys move between its tabs.</summary>
    public Node List(Node node)
    {
        _list = node;
        _version.Set(_version.Peek() + 1);
        node.Role(Role.TabList);
        if (Orientation == Iodine.CSUI.Orientation.Vertical)
        {
            node.AccessOrientation(Iodine.CSUI.Orientation.Vertical);
        }

        return _composite.Root(node);
    }

    /// <summary>
    /// Make <paramref name="node"/> the tab for <paramref name="value"/>, inside the list: selected while the value is
    /// the tabs', holding <see cref="NodeStates.Selected"/> then. <paramref name="disabled"/> keeps it from being
    /// selected; it can still take focus.
    /// </summary>
    public Node Tab(Node node, T value, Func<bool>? disabled = null)
    {
        var entry = new TabEntry(node, value, disabled);
        _tabs.Add(entry);
        _entries[node] = entry;
        Func<bool> selected = () => IsSelected(value);
        node.Role(Role.Tab).Selected(selected).State(NodeStates.Selected, selected)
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

    /// <summary>
    /// Make <paramref name="node"/> the selection indicator, inside the list: placed absolutely at the list's start and
    /// moved over the selected tab along the list's axis by a translation, sized to it on that axis (its width, or its
    /// height when vertical), and hidden while no tab is selected. Give it the other axis yourself (an underline's
    /// bottom and height). It follows the tab; transitions on <see cref="StyleProps.Transform"/> and the size slide it,
    /// the first without layout. For anything else, read <see cref="SelectedTabBounds"/>.
    /// </summary>
    public Node Indicator(Node node)
    {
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
        return node.Hidden(() => SelectedTabBounds is not { Width: > 0, Height: > 0 });
    }

    /// <summary>
    /// Add the panel for <paramref name="value"/> to <paramref name="into"/>: a tab panel named by its tab, built when
    /// its tab is selected and removed when another is and its transitions have finished. It is a Tab stop while
    /// shown. <paramref name="keepMounted"/> builds it once and hides it meanwhile. Returns <paramref name="into"/>.
    /// </summary>
    public Node Panel(Node into, T value, Func<Node> build, bool keepMounted = false)
    {
        var presence = new Presence(() => IsSelected(value));
        Node Make()
        {
            var node = build();
            _panels[new ValueKey<T>(value)] = node;
            node.Role(Role.TabPanel).Focusable();
            var tab = TabFor(value, tracked: false);
            if (tab.IsAlive)
            {
                node.LabelledBy(tab);
            }

            OnCleanup(() => { if (_panels.TryGetValue(new ValueKey<T>(value), out var p) && p == node) { _panels.Remove(new ValueKey<T>(value)); } });
            return presence.Part(node);
        }
        if (keepMounted)
        {
            into.Child(Make().Hidden(() => !presence.Mounted));
        }
        else
        {
            into.Show(() => presence.Mounted, Make);
        }

        return into;
    }

    /// <summary>Select the tab with <paramref name="value"/> from code, as a person would: it asks <see cref="OnChange"/>, and does nothing if that tab is disabled.</summary>
    public void Select(T value)
    {
        foreach (var e in _tabs)
        {
            if (Eq.Equals(e.Value, value)) { Activate(e, new ChangeDetails(ChangeReason.None)); return; }
        }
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

    // As the tabs, the value or a tab's being disabled change, look again at the start of the next frame.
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

    // Selecting for itself: the selected tab disabled or gone, or none given. Ends at the first enabled tab, or none.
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
                    Tell(value, ChangeReason.Initial);   // made with no value, and its default is a tab's: told, not changed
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
                return;   // none selected stays so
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

    // As the value changes: which way it moved, and, while focus is outside the list, the Tab stop to the new tab.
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

        var pa = a.WindowPosition;
        var pb = b.WindowPosition;
        if (Orientation == Iodine.CSUI.Orientation.Vertical)
        {
            return pb.Y < pa.Y ? ActivationDirection.Up : pb.Y > pa.Y ? ActivationDirection.Down : ActivationDirection.None;
        }

        return pb.X < pa.X ? ActivationDirection.Left : pb.X > pa.X ? ActivationDirection.Right : ActivationDirection.None;
    }
}
