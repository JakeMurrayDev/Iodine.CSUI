using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// Represents one node of an accessibility tree: a snapshot of what assistive technology is told about it.
/// </summary>
/// <remarks>
/// <see cref="SignalWindow.Accessibility"/> makes these from the records a window keeps. A node's rarer fields (a
/// description, a placeholder, a level, a range, an active descendant) sit in an object made only for a node that has
/// one.
/// </remarks>
public sealed class AccessNode
{
    List<AccessNode>? _children;
    More? _more;

    sealed class More
    {
        public string? Description, Placeholder;
        public int Level;
        public bool Current, Multiselectable;
        public AccessRange? Range;
        public AccessNode? ActiveDescendant, Controls;
        public IReadOnlyList<string>? Actions;

        /// <summary>Whether two nodes' rarer fields say the same; nodes with none of them have none, and agree.</summary>
        public static bool Same(More? a, More? b)
        {
            if (a == b)
            {
                return true;
            }

            a ??= Empty;
            b ??= Empty;
            return a.Description == b.Description && a.Placeholder == b.Placeholder && a.Level == b.Level && a.Current == b.Current
                && a.Multiselectable == b.Multiselectable && a.Range == b.Range && a.ActiveDescendant?.Node == b.ActiveDescendant?.Node
                && a.Controls?.Node == b.Controls?.Node;
        }

        static readonly More Empty = new();
    }

    /// <summary>The rarer fields at once, as a record gives them: the side object is made only if one of them is set.</summary>
    internal void SetRare(string? description, string? placeholder, int level, bool current, bool multiselectable, AccessRange? range)
    {
        if (description is null && placeholder is null && level == 0 && !current && !multiselectable && range is null)
        {
            return;
        }

        _more = new More
        {
            Description = description,
            Placeholder = placeholder,
            Level = level,
            Current = current,
            Multiselectable = multiselectable,
            Range = range,
        };
    }

    internal AccessNode(Node node, Role role, AccessNode? parent, int children = 0)
    {
        Node = node;
        Role = role;
        Parent = parent;
        if (children > 0)
        {
            _children = new(children);
        }
    }

    /// <summary>
    /// Gets the framework node this node describes.
    /// </summary>
    /// <value>The node it describes.</value>
    public Node Node { get; }

    /// <summary>
    /// Gets what the node is to assistive technology.
    /// </summary>
    /// <value>The node's role.</value>
    public Role Role { get; }

    /// <summary>
    /// Gets what a screen reader calls the node.
    /// </summary>
    /// <value>The node's name; empty when it has none.</value>
    public string Name { get; internal set; } = "";

    /// <summary>
    /// Gets what a screen reader says about the node after its name.
    /// </summary>
    /// <value>The description, or <see langword="null"/> for none.</value>
    public string? Description { get => _more?.Description; internal set { if (value is not null || _more is not null) { (_more ??= new()).Description = value; } } }

    /// <summary>
    /// Gets the node's value: a text field's text, or a value the app set.
    /// </summary>
    /// <value>The value, or <see langword="null"/> for none.</value>
    public string? Value { get; internal set; }

    /// <summary>
    /// Gets a text field's placeholder.
    /// </summary>
    /// <value>The placeholder, or <see langword="null"/> for none.</value>
    public string? Placeholder { get => _more?.Placeholder; internal set { if (value is not null || _more is not null) { (_more ??= new()).Placeholder = value; } } }

    /// <summary>
    /// Gets the states assistive technology reports with the node.
    /// </summary>
    /// <value>The node's states.</value>
    public AccessStates States { get; internal set; }

    /// <summary>
    /// Gets the node's level: a heading's, or a tree item's depth.
    /// </summary>
    /// <value>The level, from 1 at the top; 0 for none.</value>
    public int Level { get => _more?.Level ?? 0; internal set { if (value != 0 || _more is not null) { (_more ??= new()).Level = value; } } }

    /// <summary>
    /// Gets what pressing the node opens, if it says.
    /// </summary>
    /// <value>What the node opens; <see cref="AccessPopup.None"/> if it says nothing.</value>
    public AccessPopup Popup { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the node is the current one of its set, such as the link to the page shown.
    /// </summary>
    /// <value><see langword="true"/> if the node is current; otherwise, <see langword="false"/>.</value>
    public bool Current { get => _more?.Current ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Current = value; } } }

    /// <summary>
    /// Gets a value indicating whether several of a list box's options can be chosen at once.
    /// </summary>
    /// <value><see langword="true"/> if several options can be chosen; otherwise, <see langword="false"/>.</value>
    public bool Multiselectable { get => _more?.Multiselectable ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Multiselectable = value; } } }

    /// <summary>
    /// Gets the option the node has highlighted while it keeps focus, as a combo box's text field does.
    /// </summary>
    /// <value>The highlighted option, or <see langword="null"/> if the node says none or that option is not in the tree.</value>
    public AccessNode? ActiveDescendant { get => _more?.ActiveDescendant; internal set { if (value is not null || _more is not null) { (_more ??= new()).ActiveDescendant = value; } } }

    /// <summary>Gets the node this node controls, as a trigger controls the popup it opened.</summary>
    /// <value>The node controlled, or <see langword="null"/> if the node says none or that node is not in the tree.</value>
    public AccessNode? Controls { get => _more?.Controls; internal set { if (value is not null || _more is not null) { (_more ??= new()).Controls = value; } } }

    /// <summary>
    /// Gets the node's value within its range, for a slider, progress bar or meter.
    /// </summary>
    /// <value>The value and its range, or <see langword="null"/> for none.</value>
    public AccessRange? Range { get => _more?.Range; internal set { if (value is not null || _more is not null) { (_more ??= new()).Range = value; } } }

    /// <summary>
    /// Gets the names of the actions the node offers besides the usual ones.
    /// </summary>
    /// <value>The names <see cref="NodeExtensions.OnAccessAction(Iodine.CSUI.Node, string, Action)"/> gave, in order; empty for none.</value>
    public IReadOnlyList<string> Actions { get => _more?.Actions ?? []; internal set { if (value.Count > 0 || _more is not null) { (_more ??= new()).Actions = value; } } }

    /// <summary>
    /// Gets how changes to the node are announced.
    /// </summary>
    /// <value>How changes are announced; <see cref="LiveRegion.Off"/> for not at all.</value>
    public LiveRegion Live { get; internal set; }

    /// <summary>
    /// Gets where the node is drawn in the window: scrolled, and moved, scaled and turned by the transforms on it and around it.
    /// What a transition, a first state or a stack of screens moves is where that takes it, from the start.
    /// </summary>
    /// <value>The node's bounds, in logical px; for a node that is turned or skewed, the box around it.</value>
    public Bounds Bounds { get; internal set; }

    /// <summary>
    /// Gets the node this one is a child of.
    /// </summary>
    /// <value>The parent, or <see langword="null"/> for the root.</value>
    public AccessNode? Parent { get; }

    /// <summary>
    /// Gets the node's children, in order.
    /// </summary>
    /// <value>The children; empty for a leaf.</value>
    public IReadOnlyList<AccessNode> Children => (IReadOnlyList<AccessNode>?)_children ?? [];

    internal void Add(AccessNode child) => (_children ??= new()).Add(child);

    /// <summary>
    /// Finds the nodes below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching nodes, depth first; empty if none match.</returns>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => AccessTree.Filter(Descendants(), role, name, exact);
    /// <summary>
    /// Finds the one node below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node, or <see langword="null"/> if none matches.</returns>
    /// <exception cref="InvalidOperationException">More than one node matches. The message lists the tree below this node.</exception>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: true, this);
    /// <summary>
    /// Gets the one node below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree below this node.</exception>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: false, this)!;

    /// <summary>
    /// Returns whether the node has all of the given states.
    /// </summary>
    /// <param name="states">The states to look for.</param>
    /// <returns><see langword="true"/> if the node has every one of <paramref name="states"/>; otherwise, <see langword="false"/>.</returns>
    public bool Has(AccessStates states) => (States & states) == states;

    /// <summary>
    /// Returns everything below this node, depth first.
    /// </summary>
    /// <returns>The nodes below this one, each before its children.</returns>
    public IEnumerable<AccessNode> Descendants()
    {
        if (_children == null)
        {
            yield break;
        }

        foreach (var c in _children)
        {
            yield return c;
            foreach (var d in c.Descendants())
            {
                yield return d;
            }
        }
    }

    /// <summary>Whether this and <paramref name="other"/> say the same about the same node, children by id included.</summary>
    internal bool Same(AccessNode other)
    {
        if (Node != other.Node || Role != other.Role || Name != other.Name || Value != other.Value || States != other.States
            || Popup != other.Popup || Live != other.Live || Bounds != other.Bounds || Children.Count != other.Children.Count
            || !More.Same(_more, other._more))
        {
            return false;
        }

        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].Node != other.Children[i].Node)
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Gives one line: the node's role, name, value and states, as in <see cref="AccessTree.Dump()"/>.
    /// </remarks>
    public override string ToString()
    {
        var sb = new StringBuilder();
        Describe(sb);
        return sb.ToString();
    }

    internal void Describe(StringBuilder sb)
    {
        sb.Append(RoleName(Role));
        if (Name.Length > 0)
        {
            sb.Append(" \"").Append(Name).Append('"');
        }

        if (Level > 0)
        {
            sb.Append(" level ").Append(Level);
        }

        if (Popup != AccessPopup.None)
        {
            sb.Append(" haspopup=").Append(Popup.ToString().ToLowerInvariant());
        }

        if (Current)
        {
            sb.Append(" current");
        }

        if (Multiselectable)
        {
            sb.Append(" multiselectable");
        }

        if (ActiveDescendant is { } active)
        {
            sb.Append(" activedescendant=\"").Append(active.Name).Append('"');
        }

        if (Controls is { } controlled)
        {
            sb.Append(" controls=\"").Append(controlled.Name).Append('"');
        }

        if (Value != null)
        {
            sb.Append(" value=\"").Append(Value).Append('"');
        }

        if (Placeholder != null)
        {
            sb.Append(" placeholder=\"").Append(Placeholder).Append('"');
        }

        if (Range is { } r)
        {
            sb.Append(" range=").Append(r.Value).Append(" (").Append(r.Min).Append("..").Append(r.Max).Append(')');
        }

        if (Description != null)
        {
            sb.Append(" description=\"").Append(Description).Append('"');
        }

        for (var s = AccessStates.Focusable; s <= AccessStates.Busy; s = (AccessStates)((int)s << 1))
        {
            if ((States & s) != 0)
            {
                sb.Append(' ').Append(StateName(s));
            }
        }

        if ((States & AccessStates.Modal) != 0)
        {
            sb.Append(" modal");
        }

        if (Live != LiveRegion.Off)
        {
            sb.Append(" live=").Append(Live == LiveRegion.Polite ? "polite" : "assertive");
        }
    }

    static string RoleName(Role r) => r switch
    {
        Role.CheckBox => "checkbox",
        Role.RadioButton => "radio",
        Role.MenuItem => "menuitem",
        Role.MenuItemCheckBox => "menuitemcheckbox",
        Role.MenuItemRadio => "menuitemradio",
        Role.TextField => "textbox",
        Role.TextArea => "textbox multiline",
        Role.PasswordField => "password",
        Role.ListItem => "listitem",
        Role.TabList => "tablist",
        Role.TabPanel => "tabpanel",
        Role.ScrollView => "scrollview",
        Role.ColumnHeader => "columnheader",
        Role.ProgressBar => "progressbar",
        _ => r.ToString().ToLowerInvariant(),
    };

    static string StateName(AccessStates s) => s switch
    {
        AccessStates.Multiline => "",
        _ => s.ToString().ToLowerInvariant(),
    };
}
