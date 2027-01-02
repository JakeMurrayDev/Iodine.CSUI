using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A tree of items from data whose branches expand and collapse, as a file browser's: the framework's
/// <see cref="SelectableList{TKey}"/> over a <see cref="TreeCollection{T, TKey}"/>.
/// <code>
/// var files = new TreeCollection&lt;Entry, string&gt;(() =&gt; root.Value, e =&gt; e.Children, e =&gt; e.Path, e =&gt; e.Name);
/// var tree = new Tree&lt;Entry, string&gt;(files);
/// tree.Root(Div().FlexCol().For(() =&gt; files.Items, e =&gt; tree.Item(Div().Children(
///     tree.Toggle(Div(), e.Path), Text(e.Name)), e.Path)));
/// </code>
/// </summary>
/// <remarks>
/// Up and Down move through the rows that show; Right expands a branch, then moves into it; Left collapses it, then
/// moves to its parent (mirrored right to left). Each item says its level and whether it is expanded.
/// </remarks>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of their keys.</typeparam>
public sealed class Tree<T, TKey>
    where TKey : notnull
{
    readonly SelectedKeys<TKey> _selected;
    SelectableList<TKey>? _list;
    TextDirection _direction;

    /// <summary>Initializes a new instance of the <see cref="Tree{T, TKey}"/> class.</summary>
    /// <param name="items">The items.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    public Tree(TreeCollection<T, TKey> items, SelectionModel<TKey>? selection = null)
    {
        Items = items;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        _selected = new SelectedKeys<TKey>(Selection, items);
    }

    /// <summary>Gets the items.</summary>
    /// <value>The items, with their keys, children and which branches are expanded.</value>
    public TreeCollection<T, TKey> Items { get; }

    /// <summary>Gets the selection.</summary>
    /// <value>The keys of the items chosen.</value>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets or initializes what Enter, or a double press where the platform acts on one, does with an item.</summary>
    /// <value>The action, given the item's key, or <see langword="null"/> for none.</value>
    public Action<TKey>? OnAction { get; init; }

    /// <summary>Gets or initializes a value indicating whether focus stays on the tree while a highlight moves.</summary>
    /// <value><see langword="true"/> if focus stays on the tree; otherwise, <see langword="false"/>, and focus moves to each row.</value>
    public bool UsesVirtualFocus { get; init; }

    /// <summary>Gets or initializes a value indicating whether Escape clears the selection, where several can be chosen.</summary>
    /// <value><see langword="true"/>, the default, if Escape clears it; otherwise, <see langword="false"/>.</value>
    /// <remarks>In a popup or dialog that Escape closes, the tree leaves Escape to it either way.</remarks>
    public bool EscapeClears { get; init; } = true;

    /// <summary>Gets or initializes the context menu of an item, which the system draws, or a skin where the system has none: one function for them all.</summary>
    /// <value>Makes the menu as it opens, given the item's key, or gives <see langword="null"/> for none now; or <see langword="null"/>,
    /// the default, for no menus.</value>
    /// <remarks>A secondary press selects the item first, unless it is selected, and the menu key opens the menu of the one that
    /// has focus, as <see cref="SelectableList{TKey}.RowMenu"/> says.</remarks>
    public Func<TKey, NativeMenu?>? RowMenu { get; init; }

    /// <summary>Gets or initializes a value indicating whether an item that is removed leaves the selection, and another is selected if it was the last, as in a mail or file list after a delete.</summary>
    /// <value><see langword="true"/> to select the one in its place then; otherwise, <see langword="false"/>, the default, and the
    /// selection keeps the keys that went. See <see cref="SelectableList{TKey}.SelectOnRemoval"/>.</value>
    public bool SelectOnRemoval { get; init; }

    /// <summary>Gets the behavior the tree is made of.</summary>
    /// <value>The selectable list, made the first time it is read with the options set by then.</value>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Items, Selection)
    {
        Role = Role.Tree,
        Selected = _selected,
        UsesVirtualFocus = UsesVirtualFocus,
        OnAction = OnAction,
        EscapeClears = EscapeClears,
        RowMenu = RowMenu,
        SelectOnRemoval = SelectOnRemoval,
    };

    /// <summary>Gets or sets where the rows lie, for paging: the virtual list they are rows of.</summary>
    /// <value>The layout, or <see langword="null"/> when the rows aren't in a virtual list.</value>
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
    public Node Item(Node node, TKey key) => List.Row(node, key);

    /// <summary>Makes a node the row a virtual list gives one item and then another.</summary>
    /// <param name="node">The row.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <returns>The node.</returns>
    public Node Item(Node node, VirtualRow<T> row) => List.Row(node, row, Items.KeyOf);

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
        .PartHidden(() => Items.IndexOf(key) is var i && (i < 0 || !Items.HasChildrenAt(i)));

    /// <summary>
    /// Makes a node the button that expands and collapses the item of a row a virtual list gives one item and then
    /// another, as <see cref="Toggle(Node, TKey)"/> does for one item.
    /// </summary>
    /// <param name="node">The button.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <returns>The node.</returns>
    public Node Toggle(Node node, VirtualRow<T> row) => node
        .OnClick(_ => Items.Expanded.Toggle(Items.KeyOf(row.Item)))
        .Focusable(false)
        .KeepsFocus()
        .AccessibilityHidden()
        .State(NodeStates.Open, () => Items.IsExpanded(Items.KeyOf(row.Item)))
        .PartHidden(() => Items.IndexOf(Items.KeyOf(row.Item)) is var i && (i < 0 || !Items.HasChildrenAt(i)));

    /// <summary>Expands an item.</summary>
    /// <param name="key">The item's key.</param>
    public void Expand(TKey key) => Items.Expanded.Add(key);

    /// <summary>Collapses an item.</summary>
    /// <param name="key">The item's key.</param>
    public void Collapse(TKey key) => Items.Expanded.Remove(key);

    bool Keys(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || k.Key is not (Key.Left or Key.Right) || List.LeavesToControl(k))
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
