using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// Represents a window's accessibility tree as of its last frame: roles, names, values, states and bounds, made from its
/// nodes and what the app said about them.
/// </summary>
/// <remarks>
/// Plain boxes are left out and their children are taken into their parent, so the tree is what a screen reader walks. It
/// is made on request, from <see cref="SignalWindow.Accessibility"/>: it costs nothing while nothing asks.
/// </remarks>
public sealed class AccessTree
{
    readonly Dictionary<Node, AccessNode> _byNode = new();
    readonly List<AccessNode> _all = new();

    internal AccessTree(AccessNode root, AccessNode? focus, int capacity)
    {
        _byNode.EnsureCapacity(capacity);
        _all.EnsureCapacity(capacity);
        Root = root;
        Focus = focus;
        var stack = new Stack<AccessNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            _all.Add(n);
            _byNode[n.Node] = n;
            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }
    }

    /// <summary>
    /// Gets the tree's root, the window.
    /// </summary>
    /// <value>The root node.</value>
    public AccessNode Root { get; }

    /// <summary>
    /// Gets the focused node, if it is in the tree.
    /// </summary>
    /// <value>The focused node, or <see langword="null"/> if focus is nowhere in the tree.</value>
    public AccessNode? Focus { get; }

    /// <summary>
    /// Gets every node of the tree, depth first from the root.
    /// </summary>
    /// <value>The nodes, each before its children.</value>
    public IReadOnlyList<AccessNode> All => _all;

    /// <summary>
    /// Gets the number of nodes in the tree.
    /// </summary>
    /// <value>The node count, the root included.</value>
    public int Count => _byNode.Count;

    /// <summary>
    /// Finds the tree's node for a framework node.
    /// </summary>
    /// <param name="node">The framework node to look up.</param>
    /// <returns>The tree's node for <paramref name="node"/>, or <see langword="null"/> if it is not in the tree.</returns>
    public AccessNode? Find(Node node) => _byNode.GetValueOrDefault(node);

    /// <summary>
    /// Finds the nodes with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching nodes, depth first; empty if none match.</returns>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => Filter(All, role, name, exact);

    /// <summary>
    /// Finds the one node with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node, or <see langword="null"/> if none matches.</returns>
    /// <exception cref="InvalidOperationException">More than one node matches. The message lists the tree.</exception>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: true, Root);

    /// <summary>
    /// Gets the one node with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree.</exception>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: false, Root)!;

    /// <summary>
    /// Gets the one node whose name is a text, whatever its role.
    /// </summary>
    /// <param name="text">The name to find.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find the text within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree.</exception>
    public AccessNode GetByText(string text, bool exact = true) =>
        Single(All.Where(n => Matches(n.Name, text, exact)).ToList(), Role.Unknown, text, allowNone: false, Root)!;

    internal static IReadOnlyList<AccessNode> Filter(IEnumerable<AccessNode> nodes, Role role, string? name, bool exact) =>
        nodes.Where(n => n.Role == role && Matches(n.Name, name, exact)).ToList();

    /// <summary>
    /// Lists the nodes that are new or say something different since an earlier tree: what an adapter sends.
    /// </summary>
    /// <param name="previous">The earlier tree, or <see langword="null"/> to list every node.</param>
    /// <returns>The nodes whose role, name, value, states, bounds or children differ from <paramref name="previous"/>, depth first.</returns>
    public IReadOnlyList<AccessNode> ChangedSince(AccessTree? previous)
    {
        var changed = new List<AccessNode>();
        foreach (var n in _all)
        {
            if (previous?.Find(n.Node) is not { } old || !n.Same(old))
            {
                changed.Add(n);
            }
        }

        return changed;
    }

    /// <summary>
    /// Writes the tree as indented lines, one node each.
    /// </summary>
    /// <returns>The tree as text: each node's role, name, value and states, indented by its depth.</returns>
    public string Dump() => Dump(Root);

    internal static string Dump(AccessNode from)
    {
        var sb = new StringBuilder();
        Write(from, 0);
        return sb.ToString();

        void Write(AccessNode n, int depth)
        {
            sb.Append(' ', depth * 2);
            n.Describe(sb);
            sb.Append('\n');
            foreach (var c in n.Children)
            {
                Write(c, depth + 1);
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Gives the tree as <see cref="Dump()"/> writes it.
    /// </remarks>
    public override string ToString() => Dump();

    static bool Matches(string name, string? want, bool exact) =>
        want == null || (exact ? name == want : name.Contains(want, StringComparison.OrdinalIgnoreCase));

    internal static AccessNode? Single(IReadOnlyList<AccessNode> found, Role role, string? name, bool allowNone, AccessNode within)
    {
        if (found.Count == 1)
        {
            return found[0];
        }

        if (found.Count == 0 && allowNone)
        {
            return null;
        }

        string what = role == Role.Unknown ? $"text \"{name}\"" : name == null ? role.ToString() : $"{role} \"{name}\"";
        throw new InvalidOperationException(
            $"Iodine: {(found.Count == 0 ? "No" : found.Count.ToString())} nodes match {what}{(found.Count == 0 ? "" : "; expected one")} within:\n{Dump(within)}");
    }
}
