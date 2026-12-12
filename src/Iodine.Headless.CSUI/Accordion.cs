using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Headed panels that open and close, one at a time or several (<see cref="Multiple"/>): settings sections, a FAQ.
/// Its value is the open items' values, in the order they opened. Each item is a <see cref="Collapsible"/> whose open
/// state is whether the accordion's value holds it: make one with <see cref="Item"/>, then its root, header, trigger
/// and panel. Each trigger is its own Tab stop, and Enter (on key down) or Space (on key up) opens and closes its item;
/// the arrow keys do nothing here. A panel slides as a collapsible's does.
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
public sealed class Accordion<T> where T : notnull
{
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    /// <summary>An accordion that keeps its own value, starting with <paramref name="open"/> open.</summary>
    public Accordion(params ReadOnlySpan<T> open) : this(Signal(ImmutableArray.Create(open))) { }

    /// <summary>An accordion whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public Accordion(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        // Each item reads whether its own value is open, so a press re-runs the items that changed, not all.
        _open = new SetSelector<T>(value);
    }

    readonly SetSelector<T> _open;

    /// <summary>The open items' values, in the order they opened.</summary>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Whether several items can be open at once. Off by default: opening one closes the other.</summary>
    public bool Multiple { get; init; }

    /// <summary>Whether every item is disabled: its trigger takes no presses. Open items stay open. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether panels are built once and hidden while closed, unless a panel says otherwise. Off by default.</summary>
    public bool KeepMounted { get; init; }

    /// <summary>Which way the items are laid out, for styles and assistive technology. Vertical by default.</summary>
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    /// <summary>
    /// Asked after the item's own handler, with the value a press would give (the same details: cancelling in either
    /// keeps the value). Called even when that value holds what the current one does.
    /// </summary>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    internal bool IsDisabled => Disabled is { } d && d();

    /// <summary>
    /// Make <paramref name="node"/> the accordion's root. Only the triggers take <see cref="NodeStates.Disabled"/>
    /// (which would stop the panels' content too): style the rest by <see cref="Disabled"/>.
    /// </summary>
    public Node Root(Node node) => node.AccessOrientation(Orientation);

    /// <summary>An item whose value is <paramref name="value"/>: open while the accordion's value holds it.</summary>
    public AccordionItem<T> Item(T value, Func<bool>? disabled = null, ChangeHandler<bool>? onOpenChange = null) =>
        new(this, value, disabled, onOpenChange);

    internal bool Holds(T value) => _open.Contains(value);

    // What a press on the item asks for. One at a time: nothing when it is the first open, else just it. Several: it
    // added at the end, or every copy of it taken out.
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

    /// <summary>The item's value: what the accordion's value holds while it is open.</summary>
    public T Value { get; }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _accordion.Holds(Value);

    /// <summary>Whether it is disabled, by itself or by the accordion. Read as a signal.</summary>
    public bool Disabled => _accordion.IsDisabled || (_disabled is { } d && d());

    /// <summary>Where its panel is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _motion.Status;

    /// <summary>Its panel's size while held for an animation, else NaN in both. Read as a signal.</summary>
    public Size PanelSize => _motion.Held;

    // The value when it is the only one open, made once, so opening one at a time allocates nothing.
    internal ImmutableArray<T> Alone => _alone.IsDefault ? _alone = ImmutableArray.Create(Value) : _alone;

    bool IsOpen() => _accordion.Holds(Value);

    /// <summary>Make <paramref name="node"/> the item's root: it holds <see cref="NodeStates.Open"/> while open.</summary>
    public Node Root(Node node) => node.State(NodeStates.Open, IsOpen);

    /// <summary>Make <paramref name="node"/> the item's header: a heading at <paramref name="level"/>, holding <see cref="NodeStates.Open"/> while open.</summary>
    public Node Header(Node node, int level = 3) => node.Heading(level).State(NodeStates.Open, IsOpen);

    /// <summary>
    /// Make <paramref name="node"/> the item's trigger: a button that opens and closes it, expanded or collapsed to
    /// assistive technology, holding <see cref="NodeStates.Open"/> while open. Its own <paramref name="disabled"/>
    /// adds to the item's.
    /// </summary>
    public Node Trigger(Node node, Func<bool>? disabled = null)
    {
        _trigger = node;
        Func<bool> off = disabled is null ? () => Disabled : () => Disabled || disabled();
        node.Role(Role.Button).Expanded(() => Open)
            .State(NodeStates.Open, IsOpen)
            .OnClick(e => Press(ChangeDetails.From(e, ChangeReason.TriggerPress, node), off));
        if (_panel.IsAlive)
        {
            _panel.LabelledBy(node);
        }

        return Parts.Button(node, off, focusableWhenDisabled: false, inGroup: false);
    }

    /// <summary>
    /// Add the item's panel to <paramref name="into"/>: a region named by the trigger, built when the item opens and
    /// removed once it has closed and its transitions have finished. <paramref name="keepMounted"/>, or the
    /// accordion's when null, builds it once and hides it while closed. Returns <paramref name="into"/>.
    /// </summary>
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

    /// <summary>Open or close it from code, as a press does: the handlers are asked, and can cancel.</summary>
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
