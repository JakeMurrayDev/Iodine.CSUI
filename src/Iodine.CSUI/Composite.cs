using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// A group the arrow keys move focus through, which Tab sees as one stop: a toolbar, a tab list, a radio group, a
/// toggle group. Make one where the group is built, give its root node to <see cref="Root"/> and each item's node to
/// <see cref="Item"/>. Items can sit anywhere inside the root, and come and go.
/// <para>One item is the Tab stop: the one focused last, and before any is, the item marked active (the selected tab),
/// else the first that isn't disabled. The arrow keys of the group's <see cref="Orientation"/> move focus to the next
/// or previous item that can take focus, in tree order, passing over disabled and hidden ones, and wrap at the ends
/// unless <see cref="Loop"/> is off. Home and End go to the first and last when <see cref="HomeAndEnd"/> is on. In a
/// right-to-left layout (<see cref="UI.ReadingDirection"/>) Left and Right swap. A key held with Shift, Control, Alt or
/// the platform key (unless <see cref="AllowedModifiers"/> lets it), or one the group can't act on (an arrow of the other axis, or past an end without wrapping), goes
/// on to the nodes around the group.</para>
/// </summary>
public sealed class Composite
{
    sealed class Entry(Composite group, Node node, Func<bool>? disabled, bool focusableWhenDisabled, Func<bool>? active)
    {
        public readonly Composite Group = group;
        public readonly Node Node = node;
        public readonly Func<bool>? Disabled = disabled;
        public readonly bool FocusableWhenDisabled = focusableWhenDisabled;
        public readonly Func<bool>? Active = active;

        // Its focus and its removal: methods, so an item costs these two delegates and no closures.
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
    readonly List<Node> _order = new();   // the items in tree order, gathered for a key press
    readonly Signal<Node> _focused = Signal<Node>(default);   // the item focused last
    readonly Signal<int> _version = Signal(0);                // items came or went
    Node _root, _stop;
    Func<KeyDownEvent, bool>? _onKey;
    int _marked;   // items that can be marked active

    /// <summary>Make a group. Build it where its items are built, so it reads the <see cref="UI.ReadingDirection"/> there.</summary>
    public Composite()
    {
        _direction = ReadingDirection.Value;
        Effect(PlaceTabStop);
    }

    // Read at each key press; a control that holds a group may set them from its own options.
    Orientation? _orientation;
    bool _loop = true, _homeAndEnd, _oneTabStop = true;
    TextDirection _direction;
    Modifiers _allowedModifiers;

    /// <summary>The axis whose arrow keys move through the group: horizontal (Left and Right), vertical (Up and Down), or null for both (the default).</summary>
    public Orientation? Orientation { get => _orientation; set => _orientation = value; }

    /// <summary>Whether moving past the last item goes to the first, and before the first to the last. On by default.</summary>
    public bool Loop { get => _loop; set => _loop = value; }

    /// <summary>Whether Home and End go to the first and last item. Off by default.</summary>
    public bool HomeAndEnd { get => _homeAndEnd; set => _homeAndEnd = value; }

    /// <summary>Which way the layout reads; Left and Right swap when right to left. Read from <see cref="UI.ReadingDirection"/> where the group is made.</summary>
    public TextDirection Direction { get => _direction; set => _direction = value; }

    /// <summary>Modifier keys that may be held while the arrow keys still move (a radio group allows Shift). None by default.</summary>
    public Modifiers AllowedModifiers { get => _allowedModifiers; set => _allowedModifiers = value; }

    /// <summary>The item that is the group's Tab stop now; <c>default</c> while it has none.</summary>
    public Node TabStop => _stop;

    /// <summary>
    /// Whether the group is one Tab stop. On by default; off, each item stays a Tab stop of its own and the arrow keys
    /// still move between them, as a navigation menu's triggers do. Set it before the items are made.
    /// </summary>
    public bool OneTabStop { get => _oneTabStop; init => _oneTabStop = value; }

    /// <summary>Called with the item the arrow keys moved focus to, before it takes focus.</summary>
    public Action<Node>? Moved { get; init; }

    /// <summary>Make <paramref name="node"/> the group's root: arrow keys pressed in it move through its items.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.OnKeyDown(_onKey ??= OnKey);
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> an item of the group. It takes focus with the arrow keys and is the Tab stop when it
    /// was focused last. <paramref name="disabled"/> passes it over (and it isn't the Tab stop) unless
    /// <paramref name="focusableWhenDisabled"/>; <paramref name="active"/> marks the item that is the Tab stop before
    /// any is focused, such as the selected tab or the checked radio button. The node itself should be focusable (a
    /// click handler makes it so) and disabled the same way, for the window.
    /// </summary>
    public Node Item(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = false, Func<bool>? active = null)
    {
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
        OnCleanup(entry.Removed);
        _version.Set(_version.Peek() + 1);
        return node;
    }

    /// <summary>Move the Tab stop to <paramref name="item"/>, as if it was focused last, without focusing it.</summary>
    public void MakeTabStop(Node item) => _focused.Value = item;

    bool Reachable(Entry e) => e.Node.IsAlive && (e.FocusableWhenDisabled || e.Disabled is not { } d || !d());

    // One item is a Tab stop, the rest aren't: the item focused last while it can be reached, else the one marked
    // active, else the first that can be reached, else the first. Runs again as items come and go, focus moves
    // between them or one is disabled, reading those signals. Only the old and new stop are written, and the scan
    // ends at the first item that can be reached unless some item can be marked active, so building a group item by
    // item stays cheap. "First" is the first made, which is the first in the tree unless a Show or For inserted an
    // item before the others later: finding it in the tree here would walk the group each time an item is made.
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
        // An arrow pressed in something the group holds that isn't one of its items (a field, a dialog opened from an
        // item) isn't for the group: it goes on out, and the window may scroll with it. Tested once the key is one the
        // group moves by, so the keys it never uses (Enter, Space, letters) pay nothing for it. One pressed on the root
        // itself (a menu holding focus with nothing highlighted) enters at the first item, or the last going back.
        var focused = _root.FocusedInWindow();
        if (focused != _root && !_entries.ContainsKey(focused))
        {
            return false;
        }

        var from = focused == _root ? default : _focused.Peek().IsAlive ? _focused.Peek() : _stop;
        return Move(from, forward, home, end);
    }

    /// <summary>Whether <paramref name="node"/> is one of the group's items.</summary>
    public bool Has(Node node) => node.IsAlive && _entries.ContainsKey(node);

    /// <summary>Whether <paramref name="key"/> is one of the arrows that move forward through the group, in its orientation and direction.</summary>
    public bool IsForward(Key key) =>
        (Orientation != Iodine.CSUI.Orientation.Vertical && key == (Direction == TextDirection.RightToLeft ? Key.Left : Key.Right))
        || (Orientation != Iodine.CSUI.Orientation.Horizontal && key == Key.Down);

    /// <summary>Whether <paramref name="key"/> is one of the arrows that move back through the group, in its orientation and direction.</summary>
    public bool IsBackward(Key key) =>
        (Orientation != Iodine.CSUI.Orientation.Vertical && key == (Direction == TextDirection.RightToLeft ? Key.Right : Key.Left))
        || (Orientation != Iodine.CSUI.Orientation.Horizontal && key == Key.Up);

    /// <summary>
    /// Move focus from <paramref name="from"/> (default for none: entering at an end) one item on, or back, or to the
    /// first (<paramref name="home"/>) or last (<paramref name="end"/>). Returns whether focus moved.
    /// </summary>
    public bool Move(Node from, bool forward, bool home = false, bool end = false)
    {
        Gather();
        int count = _order.Count;
        int current = from.IsAlive ? _order.IndexOf(from) : -1;
        int min = Step(-1, 1), max = Step(count, -1);
        if (min >= count)
        {
            return false;   // nothing can take focus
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

    /// <summary>The first item, or the last, that can take focus and isn't disabled; default for none.</summary>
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

    /// <summary>
    /// The items in tree order, hidden ones left out, gathered now: the group's own list, gathered again at the next call
    /// or key press, so read it straight away and don't change it.
    /// </summary>
    public List<Node> Ordered()
    {
        Gather();
        return _order;
    }

    // The next index from `from` in direction `by` whose item can take focus; past an end when none does.
    int Step(int from, int by)
    {
        int i = from + by;
        while (i >= 0 && i < _order.Count && !_order[i].CanFocus)
        {
            i += by;
        }

        return i;
    }

    // The group's items in tree order, passing over hidden subtrees. A key press walks the root's subtree.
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
