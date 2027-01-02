using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A list of options from data, one or many of which are chosen, as a native list box. It is the framework's
/// <see cref="SelectableList{TKey}"/> with a list box's parts: a label, sections under headers, and what shows while it
/// is empty.
/// <code>
/// var fruit = new ListCollection&lt;Fruit, int&gt;(() =&gt; fruits.Value, f =&gt; f.Id, f =&gt; f.Name);
/// var box = new ListBox&lt;int&gt;(fruit, new SelectionModel&lt;int&gt;(SelectionMode.Multiple));
/// box.Root(Div().FlexCol().For(() =&gt; fruit.Items, f =&gt; box.Item(Div().Child(Text(f.Name)), f.Id)));
/// </code>
/// </summary>
/// <remarks>Rows can be made with <c>For</c> or by a <see cref="VirtualList{T}"/>, which it pages through.</remarks>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
public sealed class ListBox<TKey>
    where TKey : notnull
{
    readonly SelectedKeys<TKey> _selected;
    SelectableList<TKey>? _list;
    Node _root;
    Node _label;

    /// <summary>Initializes a new instance of the <see cref="ListBox{TKey}"/> class.</summary>
    /// <param name="items">The options.</param>
    /// <param name="selection">The selection, or <see langword="null"/> for a single selection of its own.</param>
    public ListBox(IKeyedCollection<TKey> items, SelectionModel<TKey>? selection = null)
    {
        Items = items;
        Selection = selection ?? new SelectionModel<TKey>(SelectionMode.Single);
        _selected = new SelectedKeys<TKey>(Selection, items);
    }

    /// <summary>Gets the options.</summary>
    /// <value>The options, by key.</value>
    public IKeyedCollection<TKey> Items { get; }

    /// <summary>Gets the selection.</summary>
    /// <value>The keys of the options chosen.</value>
    public SelectionModel<TKey> Selection { get; }

    /// <summary>Gets or initializes which way the options run.</summary>
    /// <value>The orientation. The default is <see cref="Orientation.Vertical"/>.</value>
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    /// <summary>Gets or initializes a value indicating whether moving past either end comes round to the other.</summary>
    /// <value><see langword="true"/> if moving past an end comes round; otherwise, <see langword="false"/>.</value>
    public bool Loop { get; init; }

    /// <summary>Gets or initializes a value indicating whether focus stays on the list while a highlight moves.</summary>
    /// <value><see langword="true"/> if focus stays on the list; otherwise, <see langword="false"/>, and focus moves to each option.</value>
    public bool UsesVirtualFocus { get; init; }

    /// <summary>Gets or initializes a value indicating whether moving with the keys selects.</summary>
    /// <value>
    /// <see langword="true"/> if moving selects; <see langword="false"/> if it doesn't; <see langword="null"/> to select
    /// where a press replaces the selection, as <see cref="SelectableList{TKey}.SelectOnFocus"/> does.
    /// </value>
    public bool? SelectOnFocus { get; init; }

    /// <summary>Gets or initializes what Enter, or a double press where the platform acts on one, does with an option.</summary>
    /// <value>The action, given the option's key, or <see langword="null"/> for none.</value>
    public Action<TKey>? OnAction { get; init; }

    /// <summary>Gets or initializes a value indicating whether Escape clears the selection, where several can be chosen.</summary>
    /// <value><see langword="true"/>, the default, if Escape clears it; otherwise, <see langword="false"/>.</value>
    /// <remarks>In a popup or dialog that Escape closes, the list box leaves Escape to it either way.</remarks>
    public bool EscapeClears { get; init; } = true;

    /// <summary>Gets or initializes the context menu of an option, which the system draws, or a skin where the system has none: one function for them all.</summary>
    /// <value>Makes the menu as it opens, given the option's key, or gives <see langword="null"/> for none now; or <see langword="null"/>,
    /// the default, for no menus.</value>
    /// <remarks>A secondary press selects the option first, unless it is selected, and the menu key opens the menu of the one that
    /// has focus, as <see cref="SelectableList{TKey}.RowMenu"/> says.</remarks>
    public Func<TKey, NativeMenu?>? RowMenu { get; init; }

    /// <summary>Gets or initializes a value indicating whether an option that is removed leaves the selection, and another is selected if it was the last, as in a mail or file list after a delete.</summary>
    /// <value><see langword="true"/> to select the one in its place then; otherwise, <see langword="false"/>, the default, and the
    /// selection keeps the keys that went. See <see cref="SelectableList{TKey}.SelectOnRemoval"/>.</value>
    public bool SelectOnRemoval { get; init; }

    /// <summary>Gets the behavior the list box is made of.</summary>
    /// <value>The selectable list, made the first time it is read with the options set by then.</value>
    public SelectableList<TKey> List => _list ??= new SelectableList<TKey>(Items, Selection)
    {
        Role = Role.ListBox,
        Selected = _selected,
        Orientation = Orientation,
        Loop = Loop,
        UsesVirtualFocus = UsesVirtualFocus,
        SelectOnFocus = SelectOnFocus,
        OnAction = OnAction,
        EscapeClears = EscapeClears,
        RowMenu = RowMenu,
        SelectOnRemoval = SelectOnRemoval,
    };

    /// <summary>Gets or sets where the options lie, for paging: the virtual list they are rows of.</summary>
    /// <value>The layout, or <see langword="null"/> when the options aren't in a virtual list.</value>
    public IListLayout? Layout
    {
        get => List.Layout;
        set => List.Layout = value;
    }

    /// <summary>Makes a node the list box: its role, keys, typing and focus.</summary>
    /// <param name="node">The node, often the scroll view the options are in.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = List.Root(node);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node.AccessOrientation(Orientation);
    }

    /// <summary>Makes a node the list box's label, naming it.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        _label = node;
        if (_root.IsAlive)
        {
            _root.LabelledBy(node);
        }

        return node;
    }

    /// <summary>Makes a node an option whose key doesn't change.</summary>
    /// <param name="node">The option.</param>
    /// <param name="key">Its key.</param>
    /// <returns>The node.</returns>
    public Node Item(Node node, TKey key) => List.Row(node, key);

    /// <summary>Makes a node the option a virtual list gives one item and then another.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The option.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node Item<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => List.Row(node, row, key);

    /// <summary>Makes a node the check box of an option whose key doesn't change: it is checked while the option is selected, and pressing it selects or deselects that option alone.</summary>
    /// <param name="node">The box, inside the option.</param>
    /// <param name="key">The option's key.</param>
    /// <returns>The node.</returns>
    /// <remarks>Shift with a press gives the options from the one pressed last the same state. It isn't a Tab stop: the keys select
    /// on the option itself. It is named "Select" unless the app names it.</remarks>
    public Node SelectionBox(Node node, TKey key) => List.SelectionBox(node, key);

    /// <summary>Makes a node the check box of the option a virtual list gives one item and then another, as <see cref="SelectionBox(Node, TKey)"/> does for one.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The box, inside the option.</param>
    /// <param name="row">The virtual list's row.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The node.</returns>
    public Node SelectionBox<T>(Node node, VirtualRow<T> row, Func<T, TKey> key) => List.SelectionBox(node, row, key);

    /// <summary>Makes a node the check box over all of the options: checked while every one is selected, mixed while some are. Pressing it selects them all, or none once they all are.</summary>
    /// <param name="node">The box, outside the options.</param>
    /// <returns>The node.</returns>
    /// <remarks>It counts the options in the list now and turns only those over, so one that was filtered out stays selected, or
    /// not, as it was. It is a Tab stop of its own, and is named "Select all" unless the app names it.</remarks>
    public Node SelectAllBox(Node node) => List.SelectAllBox(node);

    /// <summary>Makes a node a section of options, named by its header.</summary>
    /// <param name="node">The section, holding its header and its options.</param>
    /// <param name="header">The header.</param>
    /// <returns>The node.</returns>
    public Node Section(Node node, Node header) => node.Role(Role.Group).LabelledBy(header);

    /// <summary>Makes a node show only while there are no options.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Empty(Node node) => node.PartHidden(() => Items.Count > 0);
}
