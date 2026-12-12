using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A tree of items from data whose branches expand and collapse, as a file browser's: the framework's
/// <see cref="SelectableList{TKey}"/> over a <see cref="TreeCollection{T, TKey}"/>. Up and Down move through the rows
/// that show; Right expands a branch, then moves into it; Left collapses it, then moves to its parent (mirrored right to
/// left). Each item says its level and whether it is expanded.
/// <code>
/// var files = new TreeCollection&lt;Entry, string&gt;(() =&gt; root.Value, e =&gt; e.Children, e =&gt; e.Path, e =&gt; e.Name);
/// var tree = new Tree&lt;Entry, string&gt;(files);
/// tree.Root(Div().FlexCol().For(() =&gt; files.Items, e =&gt; tree.Item(Div().Children(
///     tree.Toggle(Div(), e.Path), Text(e.Name)), e.Path)));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of their keys.</typeparam>
public sealed class Tree<T, TKey>
    where TKey : notnull
{
    SelectableList<TKey>? _list;
    TextDirection _direction;

    /// <summary>Initializes a new instance of the <see cref="Tree{T, TKey}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    public Tree(TreeCollection<T, TKey> items, SelectionModel<TKey>? selection = null)
    {
        Items = items;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
    }

    /// <summary>Gets the items.</summary>
    public TreeCollection<T, TKey> Items { get; }

    /// <summary>Gets the selection.</summary>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets or initializes what Enter, or a double press where the platform acts on one, does with an item.</summary>
    public Action<TKey>? OnAction { get; init; }

    /// <summary>Gets or initializes a value indicating whether focus stays on the tree while a highlight moves.</summary>
    public bool UsesVirtualFocus { get; init; }

    /// <summary>Gets the behaviour the tree is made of.</summary>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Items, Selection)
    {
        Role = Role.Tree,
        UsesVirtualFocus = UsesVirtualFocus,
        OnAction = OnAction,
    };

    /// <summary>Gets or sets where the rows lie, for paging: the virtual list they are rows of.</summary>
    public IListLayout? Layout
    {
        get => List.Layout;
        set => List.Layout = value;
    }

    /// <summary>Makes a node the tree: its role, keys, typing and focus.</summary>
    /// <param name="node">The node, often the scroll view the rows are in.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _direction = UI.ReadingDirection.Value;
        List.Root(node);
        return node.OnKeyDown(Keys);
    }

    /// <summary>Makes a node the row of an item whose key doesn't change.</summary>
    /// <param name="node">The row.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The node.</returns>
    public Node Item(Node node, TKey key) => Wire(List.Row(node, key), () => key);

    /// <summary>Makes a node the row a virtual list gives one item and then another.</summary>
    /// <param name="node">The row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <returns>The node.</returns>
    public Node Item(Node node, VirtualRow<T> row) => Wire(List.Row(node, row, Items.KeyOf), () => Items.KeyOf(row.Item));

    /// <summary>
    /// Makes a node the button that expands and collapses an item: pressing it leaves focus where it is, and it shows
    /// only for an item with children.
    /// </summary>
    /// <param name="node">The button.</param>
    /// <param name="key">The item's key.</param>
    /// <returns>The node.</returns>
    public Node Toggle(Node node, TKey key) => node
        .OnClick(_ => Items.Expanded.Toggle(key))
        .Focusable(false)
        .KeepsFocus()
        .AccessibilityHidden()
        .State(NodeStates.Open, () => Items.IsExpanded(key))
        .Hidden(() => Items.IndexOf(key) is var i && (i < 0 || !Items.HasChildrenAt(i)));

    /// <summary>Expands an item.</summary>
    /// <param name="key">The item's key.</param>
    public void Expand(TKey key) => Items.Expanded.Add(key);

    /// <summary>Collapses an item.</summary>
    /// <param name="key">The item's key.</param>
    public void Collapse(TKey key) => Items.Expanded.Remove(key);

    Node Wire(Node node, Func<TKey> key) => node
        .Expandable(() => Items.IndexOf(key()) is var i && i >= 0 && Items.HasChildrenAt(i) ? Items.IsExpanded(key()) : null)
        .AccessLevel(() => Items.IndexOf(key()) is var i && i >= 0 ? Items.LevelAt(i) + 1 : 0);

    bool Keys(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || k.Key is not (Key.Left or Key.Right))
        {
            return false;
        }

        int i = List.FocusedIndex;
        if (i < 0)
        {
            return false;
        }

        var key = Items.KeyAt(i);
        bool inward = (k.Key == Key.Right) != (_direction == TextDirection.RightToLeft);
        bool branch = Items.HasChildrenAt(i), open = branch && Items.Expanded.Contains(key);
        if (inward)
        {
            if (branch && !open)
            {
                Expand(key);
            }
            else if (open)
            {
                List.MoveFocus(i + 1);
            }

            return true;
        }

        if (open)
        {
            Collapse(key);
        }
        else if (Items.ParentAt(i) is var parent and >= 0)
        {
            List.MoveFocus(parent);
        }

        return true;
    }
}
