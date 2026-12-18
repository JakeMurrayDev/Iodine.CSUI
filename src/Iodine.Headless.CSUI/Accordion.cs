using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Headed panels that open and close, one at a time or several (<see cref="Multiple"/>): settings sections, a FAQ.
/// Its value is the open items' values, in the order they opened.
/// <code>
/// var faq = new Accordion&lt;string&gt;();
/// Node Section(string value, string title, string body)
/// {
///     var item = faq.Item(value);
///     return item.Root(Div().Children(
///         item.Header(Div().Child(item.Trigger(Div().Child(Text(title))))),
///         item.Panel(Div(), () => Div().OverflowHidden().Child(Text(body))
///             .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
///             .Transition(StyleProps.Height, 200))));
/// }
/// faq.Root(Div().Children(Section("a", "What is it?", "…"), Section("b", "How much?", "…")));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the items' values.</typeparam>
/// <remarks>
/// <para>Each item is a <see cref="Collapsible"/> whose open state is whether the accordion's value holds it: make one
/// with <see cref="Item"/>, then its root, header, trigger and panel.</para>
/// <para>Each trigger is its own Tab stop, and Enter (on key down) or Space (on key up) opens and closes its item; the
/// arrow keys do nothing here. A panel slides as a collapsible's does.</para>
/// </remarks>
public sealed class Accordion<T> where T : notnull
{
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    /// <summary>Initializes a new instance of the <see cref="Accordion{T}"/> class.</summary>
    /// <param name="open">The values of the items open at first.</param>
    /// <remarks>The accordion keeps its own value.</remarks>
    public Accordion(params ReadOnlySpan<T> open) : this(Signal(ImmutableArray.Create(open))) { }

    /// <summary>Initializes a new instance of the <see cref="Accordion{T}"/> class.</summary>
    /// <param name="value">The signal that holds the open items' values; the accordion reads and sets it.</param>
    public Accordion(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        _open = new SetSelector<T>(value);
    }

    readonly SetSelector<T> _open;

    /// <summary>Gets the signal that holds the open items' values, in the order they opened.</summary>
    /// <value>The open items' values.</value>
    /// <remarks>Each item reads whether its own value is open, so a press runs again only the bindings of the items
    /// that changed.</remarks>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Gets or initializes a value indicating whether several items can be open at once.</summary>
    /// <value><see langword="true"/> if several can be open; otherwise, <see langword="false"/>, and opening one closes
    /// the other. The default is <see langword="false"/>.</value>
    public bool Multiple { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether every item is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the accordion is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled item's trigger takes no presses. Open items stay open.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a value indicating whether panels are built once and hidden while closed, unless a panel says otherwise.</summary>
    /// <value><see langword="true"/> if panels are kept; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool KeepMounted { get; init; }

    /// <summary>Gets or initializes which way the items are laid out, for styles and assistive technology.</summary>
    /// <value>The orientation. The default is <see cref="Iodine.CSUI.Orientation.Vertical"/>.</value>
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    /// <summary>Gets or initializes the handler asked before the value changes, with the value a press would give.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>It is asked after the item's own handler, with the same details: canceling in either keeps the value.
    /// It is called even when the new value holds what the current one does.</remarks>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    internal bool IsDisabled => Disabled is { } d && d();

    /// <summary>Makes a node the accordion's root.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>Only the triggers take <see cref="NodeStates.Disabled"/> (which would stop the panels' content too):
    /// style the rest by <see cref="Disabled"/>.</remarks>
    public Node Root(Node node) => node.AccessOrientation(Orientation);

    /// <summary>Makes an item, open while the accordion's value holds its value.</summary>
    /// <param name="value">The item's value.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the item is disabled, or <see langword="null"/> if it never is.</param>
    /// <param name="onOpenChange">The item's own handler, asked before the accordion's with whether the item would open, or <see langword="null"/> for none.</param>
    /// <returns>The item; give it its parts with its methods.</returns>
    public AccordionItem<T> Item(T value, Func<bool>? disabled = null, ChangeHandler<bool>? onOpenChange = null) =>
        new(this, value, disabled, onOpenChange);

    internal bool Holds(T value) => _open.Contains(value);

    internal ImmutableArray<T> Next(AccordionItem<T> item, bool open)
    {
        var now = Value.Peek();
        if (!Multiple)
        {
            return now.Length > 0 && Eq.Equals(now[0], item.Value) ? ImmutableArray<T>.Empty : item.Alone;
        }

        if (open)
        {
            return now.Add(item.Value);
        }

        var b = ImmutableArray.CreateBuilder<T>(now.Length);
        foreach (var v in now)
        {
            if (!Eq.Equals(v, item.Value))
            {
                b.Add(v);
            }
        }

        return b.Count == now.Length ? now : b.ToImmutable();
    }
}

/// <summary>One item of an <see cref="Accordion{T}"/>: a header with its trigger, and a panel.</summary>
/// <typeparam name="T">The type of the items' values.</typeparam>
public sealed class AccordionItem<T> where T : notnull
{
    readonly Accordion<T> _accordion;
    readonly Func<bool>? _disabled;
    readonly ChangeHandler<bool>? _onOpenChange;
    readonly PanelMotion _motion;
    ImmutableArray<T> _alone;
    Node _trigger, _panel;

    internal AccordionItem(Accordion<T> accordion, T value, Func<bool>? disabled, ChangeHandler<bool>? onOpenChange)
    {
        _accordion = accordion;
        Value = value;
        _disabled = disabled;
        _onOpenChange = onOpenChange;
        _motion = new PanelMotion(IsOpen);
    }

    /// <summary>Gets the item's value: what the accordion's value holds while it is open.</summary>
    /// <value>The item's value.</value>
    public T Value { get; }

    /// <summary>Gets a value indicating whether the item is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the item is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _accordion.Holds(Value);

    /// <summary>Gets a value indicating whether the item is disabled, by itself or by the accordion, read as a signal.</summary>
    /// <value><see langword="true"/> if the item is disabled; otherwise, <see langword="false"/>.</value>
    public bool Disabled => _accordion.IsDisabled || (_disabled is { } d && d());

    /// <summary>Gets where the item's panel is in opening or closing, read as a signal.</summary>
    /// <value>The panel's transition status.</value>
    public TransitionStatus Status => _motion.Status;

    /// <summary>Gets the panel's size while it is held for an animation, read as a signal.</summary>
    /// <value>The held size, or <see cref="float.NaN"/> in both dimensions while the panel isn't held.</value>
    public Size PanelSize => _motion.Held;

    internal ImmutableArray<T> Alone => _alone.IsDefault ? _alone = ImmutableArray.Create(Value) : _alone;

    bool IsOpen() => _accordion.Holds(Value);

    /// <summary>Makes a node the item's root: it holds <see cref="NodeStates.Open"/> while open.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => node.State(NodeStates.Open, IsOpen);

    /// <summary>Makes a node the item's header: a heading holding <see cref="NodeStates.Open"/> while the item is open.</summary>
    /// <param name="node">The node.</param>
    /// <param name="level">The heading's level.</param>
    /// <returns>The node.</returns>
    public Node Header(Node node, int level = 3) => node.Heading(level).State(NodeStates.Open, IsOpen);

    /// <summary>Makes a node the item's trigger: a button that opens and closes it.</summary>
    /// <param name="node">The node.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger is disabled on top of the item, or <see langword="null"/> if only the item's state counts.</param>
    /// <returns>The node.</returns>
    /// <remarks>The trigger is expanded or collapsed to assistive technology, controls the panel while the item is open,
    /// and holds <see cref="NodeStates.Open"/> then.</remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null)
    {
        _trigger = node;
        Func<bool> off = disabled is null ? () => Disabled : () => Disabled || disabled();
        node.Role(Role.Button).Expanded(() => Open).Controls(() => _motion.Controlled)
            .State(NodeStates.Open, IsOpen)
            .OnClick(e => Press(ChangeDetails.From(e, ChangeReason.TriggerPress, node), off));
        if (_panel.IsAlive)
        {
            _panel.LabelledBy(node);
        }

        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>Adds the item's panel to a node: a region named by the trigger, there while the item is open.</summary>
    /// <param name="into">The node to add the panel to.</param>
    /// <param name="build">The function that builds the panel.</param>
    /// <param name="keepMounted">Whether the panel is built once and hidden while closed, or <see langword="null"/> for the accordion's <see cref="Accordion{T}.KeepMounted"/>.</param>
    /// <returns>The node the panel was added to.</returns>
    /// <remarks>The panel is built when the item opens and removed once it has closed and its transitions have
    /// finished.</remarks>
    public Node Panel(Node into, Func<Node> build, bool? keepMounted = null) =>
        _motion.Panel(into, () =>
        {
            var node = build();
            _panel = node;
            if (_trigger.IsAlive)
            {
                node.LabelledBy(_trigger);
            }

            return node;
        }, keepMounted ?? _accordion.KeepMounted, Role.Region);

    /// <summary>Opens or closes the item from code, as a press does.</summary>
    /// <remarks>The handlers are asked, and can cancel. A disabled item doesn't change.</remarks>
    public void Toggle() => Press(new ChangeDetails(ChangeReason.None), () => Disabled);

    void Press(ChangeDetails details, Func<bool> disabled)
    {
        bool open;
        ImmutableArray<T> next;
        using (UntrackScope())
        {
            if (disabled())
            {
                return;
            }

            open = !IsOpen();
            next = _accordion.Next(this, open);
        }
        _onOpenChange?.Invoke(open, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        _accordion.OnChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            _accordion.Value.Set(next);
        }
    }
}
