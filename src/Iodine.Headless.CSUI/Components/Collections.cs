using Iodine.CSUI;

using Core = Iodine.CSUI.Components;
using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a list box and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class ListBox<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest list box being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.ListBox<TKey>? Current => CollectionScopes.ListBox.Value as H.ListBox<TKey>;

    static H.ListBox<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build ListBox parts inside a matching ListBox.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null) =>
        Root(new H.ListBox<TKey>(items, selection), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.ListBox<TKey> component, Func<Node> build) =>
        component.Root(UI.Provide(CollectionScopes.ListBox, component, build));

    /// <inheritdoc cref="H.ListBox{TKey}.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.ListBox{TKey}.Item(Node, TKey)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.ListBox{TKey}.Section"/>
    public static Node Section(Node node, Node header) => Required.Section(node, header);

    /// <inheritdoc cref="H.ListBox{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.ListBox{TKey}.SelectionBox(Node, TKey)"/>
    public static Node SelectionBox(Node node, TKey key) => Required.SelectionBox(node, key);

    /// <summary>Makes a node the check box of the option being built by a virtual list.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The box.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The box.</returns>
    public static Node SelectionBox<T>(Node node, Func<T, TKey> key) => Required.SelectionBox(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.ListBox{TKey}.SelectAllBox"/>
    public static Node SelectAllBox(Node node) => Required.SelectAllBox(node);
}

/// <summary>Declares a table and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Table<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest table being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Table<TKey>? Current => CollectionScopes.Table.Value as H.Table<TKey>;

    static H.Table<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Table parts inside a matching Table.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <param name="sort">The current sort order.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null,
        Signal<SortDescriptor?>? sort = null) =>
        Root(new H.Table<TKey>(items, selection, sort), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Table<TKey> component, Func<Node> build) =>
        component.Root(UI.Provide(CollectionScopes.Table, component, build));

    /// <inheritdoc cref="H.Table{TKey}.Header"/>
    public static Node Header(Node node) => Required.Header(node);

    /// <inheritdoc cref="H.Table{TKey}.Column"/>
    public static Node Column(Node node, string id, bool sortable = false) => Required.Column(node, id, sortable);

    /// <inheritdoc cref="H.Table{TKey}.Row(Node, TKey)"/>
    public static Node Row(Node node, TKey key) => Required.Row(node, key);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Row<T>(Node node, Func<T, TKey> key) => Required.Row(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.Table{TKey}.Cell(Node)"/>
    public static Node Cell(Node node) => Required.Cell(node);

    /// <inheritdoc cref="H.Table{TKey}.Cell(Node, string)"/>
    public static Node Cell(Node node, string column) => Required.Cell(node, column);

    /// <inheritdoc cref="H.Table{TKey}.RowHeader(Node)"/>
    public static Node RowHeader(Node node) => Required.RowHeader(node);

    /// <inheritdoc cref="H.Table{TKey}.RowHeader(Node, string)"/>
    public static Node RowHeader(Node node, string column) => Required.RowHeader(node, column);

    /// <inheritdoc cref="H.Table{TKey}.SelectionBox(Node, TKey)"/>
    public static Node SelectionBox(Node node, TKey key) => Required.SelectionBox(node, key);

    /// <summary>Makes a node the check box of the row being built by a virtual list.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The box.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The box.</returns>
    public static Node SelectionBox<T>(Node node, Func<T, TKey> key) => Required.SelectionBox(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.Table{TKey}.SelectAllBox"/>
    public static Node SelectAllBox(Node node) => Required.SelectAllBox(node);

    /// <inheritdoc cref="H.Table{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.Table{TKey}.Editor"/>
    public static Node Editor(Func<Node> surface, Func<Node> problem) => Required.Editor(surface, problem);
}

/// <summary>Declares a tree and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Tree<T, TKey> where TKey : notnull
{
    /// <summary>Gets the nearest tree being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Tree<T, TKey>? Current => CollectionScopes.Tree.Value as H.Tree<T, TKey>;

    static H.Tree<T, TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Tree parts inside a matching Tree.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(TreeCollection<T, TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null) =>
        Root(new H.Tree<T, TKey>(items, selection), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Tree<T, TKey> component, Func<Node> build) =>
        component.Root(UI.Provide(CollectionScopes.Tree, component, build));

    /// <inheritdoc cref="H.Tree{T, TKey}.Item(Node, TKey)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <summary>Connects a node to the tree item shown by the current virtual row.</summary>
    /// <param name="node">The row.</param>
    /// <returns>The row.</returns>
    public static Node Item(Node node) => Required.Item(node, Core.VirtualList<T>.Required);

    /// <inheritdoc cref="H.Tree{T, TKey}.Toggle(Node, TKey)"/>
    public static Node Toggle(Node node, TKey key) => Required.Toggle(node, key);
}

/// <summary>Declares a select and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Select<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest select being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Select<TKey>? Current => CollectionScopes.Select.Value as H.Select<TKey>;

    static H.Select<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Select parts inside a matching Select.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <param name="alignItemWithTrigger">Whether to position the selected item on the trigger.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null,
        bool alignItemWithTrigger = true) =>
        Root(new H.Select<TKey>(items, selection) { AlignItemWithTrigger = alignItemWithTrigger }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Select<TKey> component, Func<Node> build) => UI.Provide(CollectionScopes.Select, component, build);

    /// <inheritdoc cref="H.Select{TKey}.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.Select{TKey}.Trigger"/>
    public static Node Trigger(Node node) => Required.Trigger(node);

    /// <inheritdoc cref="H.Select{TKey}.ValueText"/>
    public static Node ValueText(Node into, string? placeholder = null) => Required.ValueText(into, placeholder);

    /// <inheritdoc cref="H.Select{TKey}.Icon"/>
    public static Node Icon(Node node) => Required.Icon(node);

    /// <inheritdoc cref="H.Select{TKey}.Popover"/>
    public static Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false) =>
        Required.Popover(build, options, keepMounted);

    /// <inheritdoc cref="H.Select{TKey}.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.Select{TKey}.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.Select{TKey}.Item(Node, TKey)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.Select{TKey}.ItemText"/>
    public static Node ItemText(Node node) => Required.ItemText(node);

    /// <inheritdoc cref="H.Select{TKey}.ItemIndicator(Node, TKey, Func{Node}, bool)"/>
    public static Node ItemIndicator(Node into, TKey key, Func<Node> build) => Required.ItemIndicator(into, key, build);

    /// <inheritdoc cref="H.Select{TKey}.ItemIndicator(Node, TKey, Func{Node}, bool)"/>
    public static Node ItemIndicator(Node into, TKey key, Func<Node> build, bool keepMounted) =>
        Required.ItemIndicator(into, key, build, keepMounted);

    /// <inheritdoc cref="H.Select{TKey}.ItemIndicator(Node, Func{TKey}, Func{Node}, bool)"/>
    public static Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build) => Required.ItemIndicator(into, key, build);

    /// <inheritdoc cref="H.Select{TKey}.ItemIndicator(Node, Func{TKey}, Func{Node}, bool)"/>
    public static Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build, bool keepMounted) =>
        Required.ItemIndicator(into, key, build, keepMounted);

    /// <inheritdoc cref="H.Select{TKey}.Group"/>
    public static Node Group(Node node, Node label = default) => Required.Group(node, label);

    /// <inheritdoc cref="H.Select{TKey}.GroupLabel"/>
    public static Node GroupLabel(Node node) => Required.GroupLabel(node);

    /// <inheritdoc cref="H.Select{TKey}.Separator"/>
    public static Node Separator(Node node) => Required.Separator(node);

    /// <inheritdoc cref="H.Select{TKey}.ScrollUpArrow"/>
    public static Node ScrollUpArrow(Node node) => Required.ScrollUpArrow(node);

    /// <inheritdoc cref="H.Select{TKey}.ScrollDownArrow"/>
    public static Node ScrollDownArrow(Node node) => Required.ScrollDownArrow(node);
}

/// <summary>Declares a combo box and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Combobox<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest combo box being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Combobox<TKey>? Current => CollectionScopes.Combobox.Value as H.Combobox<TKey>;

    static H.Combobox<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Combobox parts inside a matching Combobox.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="selection">The selection, or null for single selection.</param>
    /// <param name="autoHighlight">Whether to highlight the first match.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, SelectionModel<TKey>? selection = null,
        bool autoHighlight = false) =>
        Root(new H.Combobox<TKey>(items, selection) { AutoHighlight = autoHighlight }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Combobox<TKey> component, Func<Node> build) =>
        UI.Provide(CollectionScopes.Combobox, component, build);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.InputGroup"/>
    public static Node InputGroup(Node node) => Required.InputGroup(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Input"/>
    public static Node Input(Node field) => Required.Input(field);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Trigger"/>
    public static Node Trigger(Node node) => Required.Trigger(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Icon"/>
    public static Node Icon(Node node) => Required.Icon(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Clear"/>
    public static Node Clear(Node node) => Required.Clear(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Popover"/>
    public static Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false) =>
        Required.Popover(build, options, keepMounted);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Item(Node, TKey)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.ItemIndicator"/>
    public static Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build, bool keepMounted = false) =>
        Required.ItemIndicator(into, key, build, keepMounted);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Group"/>
    public static Node Group(Node node, Node label = default) => Required.Group(node, label);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.GroupLabel"/>
    public static Node GroupLabel(Node node) => Required.GroupLabel(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Separator"/>
    public static Node Separator(Node node) => Required.Separator(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Status"/>
    public static Node Status(Node node) => Required.Status(node);

    /// <inheritdoc cref="H.Combobox{TKey}.ValueText"/>
    public static Node ValueText(Node into, string? placeholder = null) => Required.ValueText(into, placeholder);

    /// <inheritdoc cref="H.Combobox{TKey}.Chips"/>
    public static Node Chips(Node node) => Required.Chips(node);

    /// <inheritdoc cref="H.Combobox{TKey}.Chip"/>
    public static Node Chip(Node node, TKey key) => Required.Chip(node, key);

    /// <inheritdoc cref="H.Combobox{TKey}.ChipRemove"/>
    public static Node ChipRemove(Node node, TKey key) => Required.ChipRemove(node, key);
}

/// <summary>Declares an autocomplete and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Autocomplete<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest autocomplete being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Autocomplete<TKey>? Current => CollectionScopes.Autocomplete.Value as H.Autocomplete<TKey>;

    static H.Autocomplete<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Autocomplete parts inside a matching Autocomplete.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="text">The input text, initially empty by default.</param>
    /// <param name="mode">How to narrow the list and complete text.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build, Signal<string>? text = null,
        H.AutocompleteMode mode = H.AutocompleteMode.List) =>
        Root(new H.Autocomplete<TKey>(items, text ?? UI.Signal("")) { Mode = mode }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Autocomplete<TKey> component, Func<Node> build) =>
        UI.Provide(CollectionScopes.Autocomplete, component, build);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Label"/>
    public static Node Label(Node node) => Required.Label(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.InputGroup"/>
    public static Node InputGroup(Node node) => Required.InputGroup(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Input"/>
    public static Node Input(Node field) => Required.Input(field);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Trigger"/>
    public static Node Trigger(Node node) => Required.Trigger(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Icon"/>
    public static Node Icon(Node node) => Required.Icon(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Clear"/>
    public static Node Clear(Node node) => Required.Clear(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Popover"/>
    public static Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false) =>
        Required.Popover(build, options, keepMounted);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Item(Node, TKey)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.ItemIndicator"/>
    public static Node ItemIndicator(Node into, Func<TKey> key, Func<Node> build, bool keepMounted = false) =>
        Required.ItemIndicator(into, key, build, keepMounted);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Group"/>
    public static Node Group(Node node, Node label = default) => Required.Group(node, label);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.GroupLabel"/>
    public static Node GroupLabel(Node node) => Required.GroupLabel(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Separator"/>
    public static Node Separator(Node node) => Required.Separator(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.ComboboxBase{TKey}.Status"/>
    public static Node Status(Node node) => Required.Status(node);
}

/// <summary>Declares a menu and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class Menu<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest menu being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Menu<TKey>? Current => CollectionScopes.Menu.Value as H.Menu<TKey>;

    static H.Menu<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Menu parts inside a matching Menu.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onAction">The handler for the chosen item.</param>
    /// <param name="open">Whether the menu is open.</param>
    /// <param name="parent">The parent menu for a submenu.</param>
    /// <param name="bar">The bar for a menu in a menubar.</param>
    /// <param name="filter">The filter for a menu with a text field.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build,
        Action<TKey, ChangeDetails>? onAction = null, Signal<bool>? open = null, H.Menu? parent = null, H.Menubar? bar = null,
        H.MenuFilter? filter = null) =>
        Root(new H.Menu<TKey>(items, open ?? UI.Signal(false))
        {
            OnAction = onAction, Parent = parent, Bar = bar, Filter = filter,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Menu<TKey> component, Func<Node> build) => UI.Provide(CollectionScopes.Menu, component, build);

    /// <inheritdoc cref="H.Menu.Trigger"/>
    public static Node Trigger(Node node, bool? openOnHover = null, TimeSpan? delay = null,
        TimeSpan? closeDelay = null, Func<bool>? disabled = null) =>
        Required.Trigger(node, openOnHover, delay, closeDelay, disabled);

    /// <inheritdoc cref="H.Menu.Popover"/>
    public static Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false) =>
        Required.Popover(build, options, keepMounted);

    /// <inheritdoc cref="H.Menu.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.Menu.Indicator"/>
    public static Node Indicator(Node into, Func<bool> shown, Func<Node> build, bool keepMounted = false) =>
        Required.Indicator(into, shown, build, keepMounted);

    /// <inheritdoc cref="H.Menu.GroupLabel"/>
    public static Node GroupLabel(Node node) => Required.GroupLabel(node);

    /// <inheritdoc cref="H.Menu.Separator"/>
    public static Node Separator(Node node) => Required.Separator(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Input"/>
    public static Node Input(Node field) => Required.Input(field);

    /// <inheritdoc cref="H.MenuBase{TKey}.Clear"/>
    public static Node Clear(Node node) => Required.Clear(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Item(Node, TKey, bool)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <inheritdoc cref="H.MenuBase{TKey}.Item(Node, TKey, bool)"/>
    public static Node Item(Node node, TKey key, bool closeOnClick) => Required.Item(node, key, closeOnClick);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.MenuBase{TKey}.LinkItem"/>
    public static Node LinkItem(Node node, TKey key, bool closeOnClick = false) => Required.LinkItem(node, key, closeOnClick);

    /// <inheritdoc cref="H.MenuBase{TKey}.CheckboxItem"/>
    public static Node CheckboxItem(Node node, TKey key, Signal<bool> isChecked, ChangeHandler<bool>? onChange = null,
        bool closeOnClick = false) =>
        Required.CheckboxItem(node, key, isChecked, onChange, closeOnClick);

    /// <inheritdoc cref="H.MenuBase{TKey}.Group"/>
    public static Node Group(Node node, Node label = default) => Required.Group(node, label);

    /// <summary>Builds a group of radio items.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="value">The signal the component reads and updates.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The node built by the function.</returns>
    public static Node RadioGroup<T>(Signal<T> value, Func<Node> build, ChangeHandler<T>? onChange = null) =>
        MenuRadioGroup<TKey, T>.Root(Required.RadioGroup(value, onChange), build);
}

/// <summary>Declares a context menu and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
public static class ContextMenu<TKey> where TKey : notnull
{
    /// <summary>Gets the nearest context menu being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.ContextMenu<TKey>? Current => CollectionScopes.Menu.Value as H.ContextMenu<TKey>;

    static H.ContextMenu<TKey> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build ContextMenu parts inside a matching ContextMenu.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="items">The items of the collection.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onAction">The handler for the chosen item.</param>
    /// <param name="open">Whether the menu is open.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(IKeyedCollection<TKey> items, Func<Node> build,
        Action<TKey, ChangeDetails>? onAction = null, Signal<bool>? open = null) =>
        Root(new H.ContextMenu<TKey>(items, open ?? UI.Signal(false)) { OnAction = onAction }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.ContextMenu<TKey> component, Func<Node> build) =>
        UI.Provide(CollectionScopes.Menu, component, build);

    /// <inheritdoc cref="H.Menu.Trigger"/>
    public static Node Trigger(Node node, bool? openOnHover = null, TimeSpan? delay = null,
        TimeSpan? closeDelay = null, Func<bool>? disabled = null) =>
        Required.Trigger(node, openOnHover, delay, closeDelay, disabled);

    /// <inheritdoc cref="H.Menu.Popover"/>
    public static Node Popover(Func<Node> build, PositionerOptions? options = null, bool keepMounted = false) =>
        Required.Popover(build, options, keepMounted);

    /// <inheritdoc cref="H.Menu.Arrow"/>
    public static Node Arrow(Node node) => Required.Arrow(node);

    /// <inheritdoc cref="H.Menu.Indicator"/>
    public static Node Indicator(Node into, Func<bool> shown, Func<Node> build, bool keepMounted = false) =>
        Required.Indicator(into, shown, build, keepMounted);

    /// <inheritdoc cref="H.Menu.GroupLabel"/>
    public static Node GroupLabel(Node node) => Required.GroupLabel(node);

    /// <inheritdoc cref="H.Menu.Separator"/>
    public static Node Separator(Node node) => Required.Separator(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Input"/>
    public static Node Input(Node field) => Required.Input(field);

    /// <inheritdoc cref="H.MenuBase{TKey}.Clear"/>
    public static Node Clear(Node node) => Required.Clear(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Empty"/>
    public static Node Empty(Node node) => Required.Empty(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.List"/>
    public static Node List(Node node) => Required.List(node);

    /// <inheritdoc cref="H.MenuBase{TKey}.Item(Node, TKey, bool)"/>
    public static Node Item(Node node, TKey key) => Required.Item(node, key);

    /// <inheritdoc cref="H.MenuBase{TKey}.Item(Node, TKey, bool)"/>
    public static Node Item(Node node, TKey key, bool closeOnClick) => Required.Item(node, key, closeOnClick);

    /// <summary>Connects the row being built by a virtual list to the collection.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="node">The row.</param>
    /// <param name="key">Reads the key of an item.</param>
    /// <returns>The row.</returns>
    public static Node Item<T>(Node node, Func<T, TKey> key) => Required.Item(node, Core.VirtualList<T>.Required, key);

    /// <inheritdoc cref="H.MenuBase{TKey}.LinkItem"/>
    public static Node LinkItem(Node node, TKey key, bool closeOnClick = false) => Required.LinkItem(node, key, closeOnClick);

    /// <inheritdoc cref="H.MenuBase{TKey}.CheckboxItem"/>
    public static Node CheckboxItem(Node node, TKey key, Signal<bool> isChecked, ChangeHandler<bool>? onChange = null,
        bool closeOnClick = false) =>
        Required.CheckboxItem(node, key, isChecked, onChange, closeOnClick);

    /// <inheritdoc cref="H.MenuBase{TKey}.Group"/>
    public static Node Group(Node node, Node label = default) => Required.Group(node, label);

    /// <summary>Builds a group of radio items.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="value">The signal the component reads and updates.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <returns>The node built by the function.</returns>
    public static Node RadioGroup<T>(Signal<T> value, Func<Node> build, ChangeHandler<T>? onChange = null) =>
        MenuRadioGroup<TKey, T>.Root(Required.RadioGroup(value, onChange), build);
}

/// <summary>Declares a menu radio group and connects its parts to the nearest root.</summary>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <typeparam name="T">The type of the values.</typeparam>
public static class MenuRadioGroup<TKey, T> where TKey : notnull
{
    /// <summary>Gets the nearest menu radio group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.MenuRadioGroup<TKey, T>? Current => CollectionScopes.MenuRadioGroup.Value as H.MenuRadioGroup<TKey, T>;

    static H.MenuRadioGroup<TKey, T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build MenuRadioGroup parts inside a matching MenuRadioGroup.Root.");

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.MenuRadioGroup<TKey, T> component, Func<Node> build) =>
        component.Root(UI.Provide(CollectionScopes.MenuRadioGroup, component, build));

    /// <inheritdoc cref="H.MenuRadioGroup{TKey, T}.Item"/>
    public static Node Item(Node node, TKey key, T value, bool closeOnClick = false) =>
        Required.Item(node, key, value, closeOnClick);
}

/// <summary>All key types in a family share one key so a nested list always hides the outer one.</summary>
internal static class CollectionScopes
{
    internal static readonly Context<object?> ListBox = new();
    internal static readonly Context<object?> Table = new();
    internal static readonly Context<object?> Tree = new();
    internal static readonly Context<object?> Select = new();
    internal static readonly Context<object?> Combobox = new();
    internal static readonly Context<object?> Autocomplete = new();
    internal static readonly Context<object?> Menu = new();
    internal static readonly Context<object?> MenuRadioGroup = new();
}
