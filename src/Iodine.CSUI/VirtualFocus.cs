using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents a highlight that moves through a list's items while focus stays on another node: a combo box's text field
/// keeps focus, and the caret with it, while the arrow keys move through the options below.
/// </summary>
/// <remarks>
/// <para>Give the list's node to <see cref="Root"/>, each item's to <see cref="Item"/> and the node keeping focus to
/// <see cref="Control"/>, which tells assistive technology the highlighted item is its active descendant, so a screen
/// reader reads it as if it had focus.</para>
/// <para>The control's own key handler calls <see cref="Move"/>: the highlight goes through the items in tree order,
/// passing over hidden ones (a filtered list hides the options that don't match) and those <see cref="Shows"/> says no
/// to, but not over disabled ones, which can be highlighted and do nothing. Moving past an end clears the highlight
/// first, as if focus were back on the control, and the next step wraps to the other end
/// (<see cref="StopsBetweenEnds"/>); with <see cref="Loop"/> off it stays at the end. The pointer moving onto an item
/// highlights it, and leaving the list clears it (<see cref="KeepOnPointerLeave"/>). A highlight the keyboard moves is
/// scrolled into view. The highlighted item holds <see cref="NodeStates.Highlighted"/>.</para>
/// </remarks>
public sealed class VirtualFocus
{
    sealed class Entry(VirtualFocus owner, Node node)
    {
        public void Hovered(bool on)
        {
            if (on && owner.HighlightOnHover)
            {
                owner.Highlight(node, PointerKind.Mouse);
            }
        }

        public void Removed()
        {
            owner._entries.Remove(node);
            if (owner._highlight.Peek() == node)
            {
                owner.Highlight(default, null);
            }
        }
    }

    readonly Dictionary<Node, Entry> _entries = new();
    readonly List<Node> _order = new();
    readonly Signal<Node> _highlight = Signal<Node>(default);
    Node _root;
    Action<bool>? _rootHover;

    /// <summary>Initializes a new instance of the <see cref="VirtualFocus"/> class.</summary>
    public VirtualFocus()
    {
    }

    /// <summary>
    /// Gets or sets a value indicating whether moving past the last item comes round to the first, and before the first
    /// to the last.
    /// </summary>
    /// <value><see langword="true"/> if the highlight wraps at the ends; otherwise, <see langword="false"/>. The
    /// default is <see langword="true"/>.</value>
    public bool Loop { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether, looping, the highlight clears between the last item and the first, so
    /// that one step past an end puts focus back on the control as the user sees it.
    /// </summary>
    /// <value><see langword="true"/> if the highlight stops on no item between the ends; otherwise,
    /// <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool StopsBetweenEnds { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the pointer moving onto an item highlights it.</summary>
    /// <value><see langword="true"/> if the pointer highlights items; otherwise, <see langword="false"/>. The default
    /// is <see langword="true"/>.</value>
    public bool HighlightOnHover { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the highlight stays as the pointer leaves the list.</summary>
    /// <value><see langword="true"/> if the highlight stays; otherwise, <see langword="false"/>, the default, and it
    /// clears.</value>
    public bool KeepOnPointerLeave { get; set; }

    /// <summary>
    /// Gets or sets which items can be highlighted now, asked as the highlight moves, in place of whether they are
    /// hidden.
    /// </summary>
    /// <value>A test of an item, or <see langword="null"/> to pass over hidden items only.</value>
    /// <remarks>
    /// A list that hides what doesn't match a query says here what matches, which holds at once, where hidden states
    /// follow when the change that hides them has run its bindings.
    /// </remarks>
    public Func<Node, bool>? Shows { get; set; }

    /// <summary>Gets or initializes the handler told after the highlight moves.</summary>
    /// <value>A handler given the item, or <see langword="default"/> for none, and what moved it:
    /// <see cref="PointerKind.Keyboard"/>, a pointer, or <see langword="null"/> for code.</value>
    public Action<Node, PointerKind?>? Moved { get; init; }

    /// <summary>Gets the item highlighted.</summary>
    /// <value>The item, or <see langword="default"/> for none. Reading it inside a computation subscribes the
    /// computation.</value>
    public Node Highlighted => _highlight.Value;

    /// <summary>
    /// Makes <paramref name="node"/> the list: its items may sit anywhere inside it, and the pointer leaving it clears
    /// the highlight.
    /// </summary>
    /// <param name="node">The list's node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.OnHover(_rootHover ??= RootHover);
        return node;
    }

    /// <summary>Makes <paramref name="node"/> an item: the arrow keys and the pointer highlight it.</summary>
    /// <param name="node">The item's node.</param>
    /// <returns>The node.</returns>
    public Node Item(Node node)
    {
        var entry = new Entry(this, node);
        _entries[node] = entry;
        node.OnHover(entry.Hovered);
        OnCleanup(entry.Removed);
        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> the control that keeps focus: assistive technology reads the highlighted item as
    /// its active descendant.
    /// </summary>
    /// <param name="node">The control's node.</param>
    /// <returns>The node.</returns>
    /// <remarks>The control's key handler is its own: call <see cref="Move"/> from it.</remarks>
    public Node Control(Node node) => node.ActiveDescendant(() => _highlight.Value);

    /// <summary>Returns whether <paramref name="node"/> is one of the items.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if the node was made an item and is alive; otherwise,
    /// <see langword="false"/>.</returns>
    public bool Has(Node node) => node.IsAlive && _entries.ContainsKey(node);

    /// <summary>
    /// Moves the highlight one item on or back, as an arrow key does: from none to the first or last, past an end to
    /// none or round, as <see cref="Loop"/> and <see cref="StopsBetweenEnds"/> say.
    /// </summary>
    /// <param name="forward"><see langword="true"/> to move on; <see langword="false"/> to move back.</param>
    /// <param name="by">What moved it, for <see cref="Moved"/>; the keyboard by default.</param>
    /// <returns><see langword="true"/> if the highlight changed; otherwise, <see langword="false"/>.</returns>
    /// <remarks>The item it moves to is scrolled into view.</remarks>
    public bool Move(bool forward, PointerKind? by = PointerKind.Keyboard)
    {
        Gather();
        int count = _order.Count;
        var from = _highlight.Peek();
        int current = from.IsAlive ? _order.IndexOf(from) : -1;
        if (count == 0)
        {
            return false;
        }

        int next = current < 0 ? (forward ? 0 : count - 1)
            : forward ? (current < count - 1 ? current + 1 : !Loop ? current : StopsBetweenEnds ? -1 : 0)
            : current > 0 ? current - 1 : !Loop ? current : StopsBetweenEnds ? -1 : count - 1;
        if (next == current && from.IsAlive)
        {
            return false;
        }

        Highlight(next < 0 ? default : _order[next], by, reveal: true);
        return true;
    }

    /// <summary>Highlights <paramref name="item"/>.</summary>
    /// <param name="item">The item, or <see langword="default"/> for none.</param>
    /// <param name="by">What moved the highlight, or <see langword="null"/> for code.</param>
    /// <param name="reveal"><see langword="true"/> to scroll the item into view.</param>
    public void Highlight(Node item, PointerKind? by = null, bool reveal = false)
    {
        var from = _highlight.Peek();
        if (from == item)
        {
            if (reveal && item.IsAlive)
            {
                item.ScrollIntoView();
            }

            return;
        }
        if (from.IsAlive)
        {
            from.State(NodeStates.Highlighted, false);
        }

        if (item.IsAlive)
        {
            item.State(NodeStates.Highlighted, true);
        }

        _highlight.Value = item;
        if (reveal && item.IsAlive)
        {
            item.ScrollIntoView();
        }

        Moved?.Invoke(item, by);
    }

    /// <summary>Returns the first or the last item that can be highlighted.</summary>
    /// <param name="last"><see langword="true"/> for the last; <see langword="false"/> for the first.</param>
    /// <returns>The item, or <see langword="default"/> for none.</returns>
    public Node Edge(bool last)
    {
        Gather();
        return _order.Count == 0 ? default : _order[last ? _order.Count - 1 : 0];
    }

    /// <summary>Returns the items that can be highlighted, in tree order, gathered now.</summary>
    /// <returns>The list's own buffer, gathered again at the next call: read it straight away and don't change
    /// it.</returns>
    public List<Node> Ordered()
    {
        Gather();
        return _order;
    }

    void RootHover(bool on)
    {
        if (!on && !KeepOnPointerLeave && _highlight.Peek().IsAlive)
        {
            Highlight(default, PointerKind.Mouse);
        }
    }

    void Gather()
    {
        _order.Clear();
        var root = _root;
        if (!root.IsAlive)
        {
            return;
        }

        var shows = Shows;
        var n = root.FirstChild;
        while (n.IsAlive)
        {
            bool hidden = shows is null && n.Style.Hidden;
            if (!hidden && _entries.ContainsKey(n) && (shows is null || shows(n)))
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
