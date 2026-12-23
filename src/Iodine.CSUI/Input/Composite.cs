using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents a group the arrow keys move focus through, which Tab sees as one stop: a toolbar, a tab list, a radio
/// group, a toggle group.
/// </summary>
/// <remarks>
/// <para>Make one where the group is built, give its root node to <see cref="Root"/> and each item's node to
/// <see cref="Item"/>. Items can sit anywhere inside the root, and come and go.</para>
/// <para>One item is the Tab stop: the one focused last, and before any is, the item marked active (the selected tab),
/// else the first that isn't disabled. The arrow keys of the group's <see cref="Orientation"/> move focus to the next
/// or previous item that can take focus, in tree order, passing over disabled and hidden ones, and wrap at the ends
/// unless <see cref="Loop"/> is off. Home and End go to the first and last when <see cref="HomeAndEnd"/> is on. In a
/// right-to-left layout (<see cref="UI.ReadingDirection"/>) Left and Right swap.</para>
/// <para>A key held with Shift, Control, Alt or the platform key (unless <see cref="AllowedModifiers"/> lets it), or
/// one the group can't act on (an arrow of the other axis, or past an end without wrapping), goes on to the nodes
/// around the group. So does an arrow pressed in something the group holds that isn't one of its items, such as a
/// field or a dialog opened from an item; one pressed on the root itself enters at the first item, or the last going
/// back.</para>
/// </remarks>
public sealed class Composite
{
    sealed class Entry(Composite group, Node node, Func<bool>? disabled, bool focusableWhenDisabled, Func<bool>? active)
    {
        public readonly Composite Group = group;
        public readonly Node Node = node;
        public readonly Func<bool>? Disabled = disabled;
        public readonly bool FocusableWhenDisabled = focusableWhenDisabled;
        public readonly Func<bool>? Active = active;

        public void Focused(bool focused)
        {
            if (focused)
            {
                Group._focused.Value = Node;
            }
        }

        public void Removed()
        {
            var g = Group;
            g._items.Remove(this);
            g._entries.Remove(Node);
            if (Active is not null)
            {
                g._marked--;
            }

            if (g._stop == Node)
            {
                g._stop = default;
            }

            g._version.Set(g._version.Peek() + 1);
        }
    }

    readonly List<Entry> _items = new();
    readonly Dictionary<Node, Entry> _entries = new();
    readonly List<Node> _order = new();
    readonly Signal<Node> _focused = Signal<Node>(default);
    readonly Signal<int> _version = Signal(0);
    Node _root, _stop;
    Func<KeyDownEvent, bool>? _onKey;
    int _marked;

    /// <summary>Initializes a new instance of the <see cref="Composite"/> class.</summary>
    /// <remarks>Make it where its items are built, so it reads the <see cref="UI.ReadingDirection"/> there.</remarks>
    public Composite()
    {
        _direction = ReadingDirection.Value;
        _start = new LateStart(() => Effect(PlaceTabStop));
    }

    readonly LateStart _start;

    Orientation? _orientation;
    bool _loop = true, _homeAndEnd, _oneTabStop = true;
    TextDirection _direction;
    Modifiers _allowedModifiers;

    /// <summary>Gets or sets the axis whose arrow keys move through the group.</summary>
    /// <value>
    /// Horizontal (Left and Right), vertical (Up and Down), or <see langword="null"/> for both (the default).
    /// </value>
    /// <remarks>It is read at each key press, so a control that holds a group may set it from its own options.</remarks>
    public Orientation? Orientation { get => _orientation; set => _orientation = value; }

    /// <summary>Gets or sets a value indicating whether moving past the last item goes to the first, and before the first to the last.</summary>
    /// <value><see langword="true"/> if the arrow keys wrap at the ends (the default); otherwise, <see langword="false"/>.</value>
    public bool Loop { get => _loop; set => _loop = value; }

    /// <summary>Gets or sets a value indicating whether Home and End go to the first and last item.</summary>
    /// <value><see langword="true"/> if Home and End move through the group; otherwise, <see langword="false"/> (the default).</value>
    public bool HomeAndEnd { get => _homeAndEnd; set => _homeAndEnd = value; }

    /// <summary>Gets or sets which way the layout reads; Left and Right swap when it reads right to left.</summary>
    /// <value>The reading direction, read from <see cref="UI.ReadingDirection"/> where the group is made.</value>
    public TextDirection Direction { get => _direction; set => _direction = value; }

    /// <summary>Gets or sets the modifier keys that may be held while the arrow keys still move.</summary>
    /// <value>The modifier keys allowed; none by default. A radio group allows Shift.</value>
    public Modifiers AllowedModifiers { get => _allowedModifiers; set => _allowedModifiers = value; }

    /// <summary>Gets the item that is the group's Tab stop now.</summary>
    /// <value>The item, or <see langword="default"/> while the group has none.</value>
    public Node TabStop => _stop;

    /// <summary>Gets or initializes a value indicating whether the group is one Tab stop.</summary>
    /// <value>
    /// <see langword="true"/> if Tab sees the group as one stop (the default); otherwise, <see langword="false"/>, and
    /// each item stays a Tab stop of its own while the arrow keys still move between them, as a navigation menu's
    /// triggers do.
    /// </value>
    /// <remarks>Set it before the items are made.</remarks>
    public bool OneTabStop { get => _oneTabStop; init => _oneTabStop = value; }

    /// <summary>Gets or initializes the function called with the item the arrow keys moved focus to, before it takes focus.</summary>
    /// <value>The function, or <see langword="null"/> for none.</value>
    public Action<Node>? Moved { get; init; }

    /// <summary>Makes <paramref name="node"/> the group's root: arrow keys pressed in it move through its items.</summary>
    /// <param name="node">The node that holds the items.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Root(Node node)
    {
        _start.Ensure();
        _root = node;
        node.OnKeyDown(_onKey ??= OnKey);
        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> an item of the group: it takes focus with the arrow keys and is the Tab stop when
    /// it was focused last.
    /// </summary>
    /// <remarks>
    /// The node itself should be focusable (a click handler makes it so) and disabled the same way, for the window.
    /// The item leaves the group when the owner it was made in is disposed.
    /// </remarks>
    /// <param name="node">The item's node.</param>
    /// <param name="disabled">
    /// A function that returns <see langword="true"/> while the item is disabled: the arrow keys pass it over and it
    /// isn't the Tab stop, unless <paramref name="focusableWhenDisabled"/>. <see langword="null"/> for never.
    /// </param>
    /// <param name="focusableWhenDisabled">Whether the item still takes focus while disabled.</param>
    /// <param name="active">
    /// A function that returns <see langword="true"/> for the item that is the Tab stop before any is focused, such as
    /// the selected tab or the checked radio button; <see langword="null"/> for none.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Item(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = false, Func<bool>? active = null)
    {
        _start.Ensure();
        var entry = new Entry(this, node, disabled, focusableWhenDisabled, active);
        _items.Add(entry);
        _entries[node] = entry;
        if (active is not null)
        {
            _marked++;
        }

        if (_oneTabStop)
        {
            node.TabStop(false);
        }

        node.OnFocus(entry.Focused);
        Reactive.OnCleanup(entry, static e => ((Entry)e).Removed());
        _version.Set(_version.Peek() + 1);
        return node;
    }

    /// <summary>Moves the Tab stop to <paramref name="item"/>, as if it was focused last, without focusing it.</summary>
    /// <param name="item">The item to make the Tab stop.</param>
    public void MakeTabStop(Node item) => _focused.Value = item;

    bool Reachable(Entry e) => e.Node.IsAlive && (e.FocusableWhenDisabled || e.Disabled is not { } d || !d());

    void PlaceTabStop()
    {
        if (!_oneTabStop)
        {
            return;
        }

        _ = _version.Value;
        var focused = _focused.Value;
        Node stop = default, first = default, any = default;
        if (focused.IsAlive && _entries.TryGetValue(focused, out var f) && Reachable(f))
        {
            stop = focused;
        }
        else
        {
            foreach (var e in _items)
            {
                if (!e.Node.IsAlive)
                {
                    continue;
                }

                if (!any.IsAlive)
                {
                    any = e.Node;
                }

                if (!Reachable(e))
                {
                    continue;
                }

                if (e.Active is { } active && active()) { stop = e.Node; break; }
                if (!first.IsAlive)
                {
                    first = e.Node;
                    if (_marked == 0)
                    {
                        break;
                    }
                }
            }
            if (!stop.IsAlive)
            {
                stop = first.IsAlive ? first : any;
            }
        }
        if (stop == _stop)
        {
            return;
        }

        if (_stop.IsAlive)
        {
            _stop.TabStop(false);
        }

        _stop = stop;
        if (stop.IsAlive)
        {
            stop.TabStop(true);
        }
    }

    internal bool OnKey(KeyDownEvent k)
    {
        if ((k.Modifiers & ~_allowedModifiers) != 0 || !_root.IsAlive)
        {
            return false;
        }

        bool home = k.Key == Key.Home, end = k.Key == Key.End;
        if ((home || end) && !HomeAndEnd)
        {
            return false;
        }

        bool forward = IsForward(k.Key), backward = IsBackward(k.Key);
        if (!forward && !backward && !home && !end)
        {
            return false;
        }
        var focused = _root.FocusedInWindow();
        if (focused != _root && !_entries.ContainsKey(focused))
        {
            return false;
        }

        var from = focused == _root ? default : _focused.Peek().IsAlive ? _focused.Peek() : _stop;
        return Move(from, forward, home, end);
    }

    /// <summary>Returns whether <paramref name="node"/> is one of the group's items.</summary>
    /// <param name="node">The node to look for.</param>
    /// <returns><see langword="true"/> if <paramref name="node"/> is alive and an item of the group; otherwise, <see langword="false"/>.</returns>
    public bool Has(Node node) => node.IsAlive && _entries.ContainsKey(node);

    /// <summary>Returns whether <paramref name="key"/> is one of the arrows that move forward through the group, in its orientation and direction.</summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if the key moves forward; otherwise, <see langword="false"/>.</returns>
    public bool IsForward(Key key) =>
        (Orientation != Iodine.CSUI.Orientation.Vertical && key == (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right))
        || (Orientation != Iodine.CSUI.Orientation.Horizontal && key == Key.Down);

    /// <summary>Returns whether <paramref name="key"/> is one of the arrows that move back through the group, in its orientation and direction.</summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> if the key moves back; otherwise, <see langword="false"/>.</returns>
    public bool IsBackward(Key key) =>
        (Orientation != Iodine.CSUI.Orientation.Vertical && key == (Direction == TextDirection.RightToLeft ? Key.Right : Key.Left))
        || (Orientation != Iodine.CSUI.Orientation.Horizontal && key == Key.Up);

    /// <summary>
    /// Moves focus from <paramref name="from"/> one item on or back, or to the first or last item, and scrolls the item
    /// into view.
    /// </summary>
    /// <param name="from">The item to move from, or <see langword="default"/> to enter at an end.</param>
    /// <param name="forward">Whether to move forward rather than back.</param>
    /// <param name="home">Whether to move to the first item.</param>
    /// <param name="end">Whether to move to the last item.</param>
    /// <returns><see langword="true"/> if focus moved; otherwise, <see langword="false"/>.</returns>
    public bool Move(Node from, bool forward, bool home = false, bool end = false)
    {
        Gather();
        int count = _order.Count;
        int current = from.IsAlive ? _order.IndexOf(from) : -1;
        int min = Step(-1, 1), max = Step(count, -1);
        if (min >= count)
        {
            return false;
        }

        int next = home ? min
            : end ? max
            : current < 0 ? (forward ? min : max)
            : forward ? (current >= max ? (Loop ? min : current) : Step(current, 1))
            : current <= min ? (Loop ? max : current) : Step(current, -1);
        if (next == current || next < 0 || next >= count)
        {
            return false;
        }

        var target = _order[next];
        Moved?.Invoke(target);
        _focused.Value = target;
        target.Focus();
        target.ScrollIntoView();
        return true;
    }

    /// <summary>Returns the first item, or the last, that can take focus and isn't disabled.</summary>
    /// <param name="last">Whether to look from the end.</param>
    /// <returns>The item, or <see langword="default"/> for none.</returns>
    public Node Edge(bool last)
    {
        Gather();
        for (int k = 0; k < _order.Count; k++)
        {
            var n = _order[last ? _order.Count - 1 - k : k];
            if (n.CanFocus && _entries.TryGetValue(n, out var e) && (e.Disabled is not { } d || !d()))
            {
                return n;
            }
        }
        return default;
    }

    /// <summary>Returns the group's items in tree order, hidden ones left out, gathered now.</summary>
    /// <remarks>
    /// The list is the group's own, gathered again at the next call or key press, so read it straight away and don't
    /// change it.
    /// </remarks>
    /// <returns>The items in tree order.</returns>
    public List<Node> Ordered()
    {
        Gather();
        return _order;
    }

    int Step(int from, int by)
    {
        int i = from + by;
        while (i >= 0 && i < _order.Count && !_order[i].CanFocus)
        {
            i += by;
        }

        return i;
    }

    void Gather()
    {
        _order.Clear();
        var root = _root;
        var n = root.FirstChild;
        while (n.IsAlive)
        {
            bool hidden = n.Style.Hidden;
            if (!hidden && _entries.ContainsKey(n))
            {
                _order.Add(n);
            }

            var down = hidden ? default : n.FirstChild;
            if (down.IsAlive) { n = down; continue; }
            while (n.IsAlive && n != root && !n.NextSibling.IsAlive)
            {
                n = n.Parent;
            }

            if (!n.IsAlive || n == root)
            {
                break;
            }

            n = n.NextSibling;
        }
    }
}
