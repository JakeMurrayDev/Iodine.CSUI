using System.Collections.Immutable;

using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares an accordion and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
public static class Accordion<T> where T : notnull
{
    /// <summary>Gets the nearest accordion being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Accordion<T>? Current => ChoiceScopes.Accordion.Value as H.Accordion<T>;

    static H.Accordion<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Accordion parts inside a matching Accordion.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The value signal, or null for the default selection.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="multiple">Whether several items can be active.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<ImmutableArray<T>>? value = null,
        ChangeHandler<ImmutableArray<T>>? onChange = null, bool multiple = false) =>
        Root(new H.Accordion<T>(value ?? UI.Signal(ImmutableArray<T>.Empty)) { OnChange = onChange, Multiple = multiple }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Accordion<T> component, Func<Node> build) =>
        component.Root(UI.Provide(ChoiceScopes.Accordion, component, build));

    /// <summary>Builds an accordion item and its parts.</summary>
    /// <param name="value">The value of this item.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="disabled">Whether the item is disabled.</param>
    /// <param name="onOpenChange">The handler asked before the item opens or closes.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Item(T value, Func<Node> build, Func<bool>? disabled = null, ChangeHandler<bool>? onOpenChange = null) =>
        AccordionItem<T>.Root(Required.Item(value, disabled, onOpenChange), build);
}

/// <summary>Declares a toggle group and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
public static class ToggleGroup<T> where T : notnull
{
    /// <summary>Gets the nearest toggle group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.ToggleGroup<T>? Current => ChoiceScopes.ToggleGroup.Value as H.ToggleGroup<T>;

    static H.ToggleGroup<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build ToggleGroup parts inside a matching ToggleGroup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The value signal, or null for the default selection.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="multiple">Whether several items can be active.</param>
    /// <param name="toolbar">The toolbar this group joins, if any.</param>
    /// <param name="orientation">The axis the arrow keys move along.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<ImmutableArray<T>>? value = null,
        ChangeHandler<ImmutableArray<T>>? onChange = null, bool multiple = false, H.Toolbar? toolbar = null,
        Orientation orientation = Orientation.Horizontal) =>
        Root(new H.ToggleGroup<T>(value ?? UI.Signal(ImmutableArray<T>.Empty))
        {
            OnChange = onChange, Multiple = multiple, Orientation = orientation, Toolbar = toolbar,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.ToggleGroup<T> component, Func<Node> build) =>
        component.Root(UI.Provide(ChoiceScopes.ToggleGroup, component, build));

    /// <summary>Makes a node a toggle in this group.</summary>
    /// <param name="node">The button.</param>
    /// <param name="value">The value of this item.</param>
    /// <param name="disabled">Whether the item is disabled.</param>
    /// <param name="onChange">The handler asked before the toggle changes.</param>
    /// <returns>The button.</returns>
    public static Node Toggle(Node node, T value, Func<bool>? disabled = null, ChangeHandler<bool>? onChange = null) =>
        Required.Toggle(value, disabled, onChange).Root(node);
}

/// <summary>Declares a check box group and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
public static class CheckboxGroup<T> where T : notnull
{
    /// <summary>Gets the nearest check box group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.CheckboxGroup<T>? Current => ChoiceScopes.CheckboxGroup.Value as H.CheckboxGroup<T>;

    static H.CheckboxGroup<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build CheckboxGroup parts inside a matching CheckboxGroup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The value signal, or null for the default selection.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="allValues">The values selected by the parent check box.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<ImmutableArray<T>>? value = null,
        ChangeHandler<ImmutableArray<T>>? onChange = null, ImmutableArray<T> allValues = default) =>
        Root(new H.CheckboxGroup<T>(value ?? UI.Signal(ImmutableArray<T>.Empty))
        {
            OnChange = onChange,
            AllValues = allValues.IsDefault ? ImmutableArray<T>.Empty : allValues,
        }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.CheckboxGroup<T> component, Func<Node> build) =>
        component.Root(UI.Provide(ChoiceScopes.CheckboxGroup, component, build));

    /// <summary>Builds a check box and its parts.</summary>
    /// <param name="value">The value of this item.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="disabled">Whether the item is disabled.</param>
    /// <param name="readOnly">Whether the box is read-only.</param>
    /// <param name="onChange">The handler asked before the box changes.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Checkbox(T value, Func<Node> build, Func<bool>? disabled = null,
        Func<bool>? readOnly = null, ChangeHandler<bool>? onChange = null) =>
        Components.Checkbox.Root(Required.Checkbox(value, disabled, readOnly, onChange), build);

    /// <summary>Builds the check box for the whole group.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="onChange">The handler asked before the box changes.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Parent(Func<Node> build, ChangeHandler<bool>? onChange = null) =>
        Components.Checkbox.Root(Required.Parent(onChange), build);
}

/// <summary>Declares a radio group and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
public static class RadioGroup<T>
{
    /// <summary>Gets the nearest radio group being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.RadioGroup<T>? Current => ChoiceScopes.RadioGroup.Value as H.RadioGroup<T>;

    static H.RadioGroup<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build RadioGroup parts inside a matching RadioGroup.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="value">The value signal, or null for the default selection.</param>
    /// <param name="onChange">The handler asked before a change.</param>
    /// <param name="orientation">The axis the arrow keys move along, or null for either.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Func<Node> build, Signal<T>? value = null, ChangeHandler<T>? onChange = null,
        Orientation? orientation = null) =>
        Root(new H.RadioGroup<T>(value ?? UI.Signal<T>(default!)) { OnChange = onChange, Orientation = orientation }, build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.RadioGroup<T> component, Func<Node> build) =>
        component.Root(UI.Provide(ChoiceScopes.RadioGroup, component, build));

    /// <summary>Makes a node a radio with no separate parts.</summary>
    /// <param name="value">The value of the radio.</param>
    /// <param name="node">The radio.</param>
    /// <returns>The radio.</returns>
    public static Node Radio(T value, Node node) => Required.Radio(value).Root(node);

    /// <summary>Builds a radio and its parts.</summary>
    /// <param name="value">The value of this item.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="disabled">Whether the item is disabled.</param>
    /// <param name="readOnly">Whether the radio is read-only.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Radio(T value, Func<Node> build, Func<bool>? disabled = null, Func<bool>? readOnly = null) =>
        Components.Radio.Root(Required.Radio(value, disabled, readOnly), build);
}

/// <summary>Declares a radio button and connects its parts to the nearest root.</summary>
public static class Radio
{
    static readonly Context<H.Radio?> Scope = new();

    /// <summary>Gets the nearest radio button being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Radio? Current => Scope.Value;

    static H.Radio Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Radio parts inside a matching Radio.Root.");

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Radio component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Radio.Indicator"/>
    public static Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Required.Indicator(into, build, keepMounted);

    /// <inheritdoc cref="H.Radio.Label"/>
    public static Node Label(Node node) => Required.Label(node);
}

/// <summary>Declares an accordion item and connects its parts to the nearest root.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
public static class AccordionItem<T> where T : notnull
{
    /// <summary>Gets the nearest accordion item being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.AccordionItem<T>? Current => ChoiceScopes.AccordionItem.Value as H.AccordionItem<T>;

    static H.AccordionItem<T> Required => Current
        ?? throw new InvalidOperationException("Iodine: Build AccordionItem parts inside a matching AccordionItem.Root.");

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.AccordionItem<T> component, Func<Node> build) =>
        component.Root(UI.Provide(ChoiceScopes.AccordionItem, component, build));

    /// <inheritdoc cref="H.AccordionItem{T}.Header"/>
    public static Node Header(Node node, int level = 3) => Required.Header(node, level);

    /// <inheritdoc cref="H.AccordionItem{T}.Trigger"/>
    public static Node Trigger(Node node, Func<bool>? disabled = null) => Required.Trigger(node, disabled);

    /// <inheritdoc cref="H.AccordionItem{T}.Panel"/>
    public static Node Panel(Node into, Func<Node> build, bool? keepMounted = null) => Required.Panel(into, build, keepMounted);
}

internal static class ChoiceScopes
{
    internal static readonly Context<object?> Accordion = new();
    internal static readonly Context<object?> ToggleGroup = new();
    internal static readonly Context<object?> CheckboxGroup = new();
    internal static readonly Context<object?> RadioGroup = new();
    internal static readonly Context<object?> AccordionItem = new();
}
