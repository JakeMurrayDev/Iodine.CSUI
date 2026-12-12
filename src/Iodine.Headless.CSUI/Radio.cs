using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// One choice of a <see cref="RadioGroup{T}"/>, made by the group (<see cref="RadioGroup{T}.Radio"/>). It is checked
/// while the group's value is its value.
/// </summary>
/// <remarks>Pressing it, or pressing Space while it has focus, chooses it; Enter does not. The arrow keys move through
/// the group and choose as they move.</remarks>
public sealed class Radio
{
    readonly IRadioOwner _group;
    Node _root, _label;

    internal Radio(IRadioOwner group) => _group = group;

    /// <summary>Gets a value indicating whether the radio is the chosen one, read as a signal.</summary>
    /// <value><see langword="true"/> if the radio is chosen; otherwise, <see langword="false"/>.</value>
    public bool Checked => _group.IsChecked(this);

    /// <summary>Gets or initializes a function, read as a signal, that says whether the radio is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the radio is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>The arrow keys pass a disabled radio by, and it can't be chosen. A radio in a disabled group is
    /// disabled too.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the radio is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the radio is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>A read-only radio can take focus but can't be chosen.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    internal bool IsDisabled() => (Disabled is { } d && d()) || _group.IsDisabled();

    internal bool IsReadOnly() => (ReadOnly is { } r && r()) || _group.IsReadOnly();

    /// <summary>Makes a node the radio button.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.RadioButton).Checked(() => Checked).ActivateOnEnter(false).OnClick(e => Press(ChangeDetails.From(e)));
        node.State(NodeStates.ReadOnly | NodeStates.Required, Flags);
        Parts.Button(node, IsDisabled, focusableWhenDisabled: false, inGroup: false);
        _group.Register(this, node, IsDisabled);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Adds the dot to a node, usually the root: built while the radio is chosen, with the radio's states.</summary>
    /// <param name="into">The node to add the dot to.</param>
    /// <param name="build">The function that builds the dot.</param>
    /// <param name="keepMounted">Whether the dot is built once and kept, rather than built each time the radio is chosen.</param>
    /// <returns>The node the dot was added to.</returns>
    /// <remarks>The dot holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> until its
    /// transitions finish as it goes.</remarks>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into, () => Checked, build, keepMounted, PartStates, IsDisabled);

    /// <summary>Makes a node the radio's label: pressing it chooses the radio, and its text names it.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    NodeStates PartStates() => (Checked ? NodeStates.Checked : 0) | Flags();

    NodeStates Flags() => (IsReadOnly() ? NodeStates.ReadOnly : 0) | Parts.Flags(null, _group.Required);

    internal void Press(ChangeDetails details)
    {
        using (UntrackScope())
        {
            if (IsDisabled() || IsReadOnly() || Checked)
            {
                return;
            }
        }

        _group.Choose(this, ref details);
    }
}

interface IRadioOwner
{
    Func<bool>? Required { get; }
    bool IsChecked(Radio radio);
    bool IsDisabled();
    bool IsReadOnly();
    void Register(Radio radio, Node node, Func<bool> disabled);
    void Choose(Radio radio, ref ChangeDetails details);
}

/// <summary>
/// Radio buttons of which one is chosen: a size, a plan, a shipping speed. The value is the chosen radio's value.
/// <code>
/// var size = new RadioGroup&lt;string&gt;("m");
/// Node Choice(Radio radio, string label) => Div().FlexRow().Gap(6).Children(
///     radio.Indicator(radio.Root(Div().W(16).H(16).Rounded(8).Border(1)), () => Div().W(8).H(8).Rounded(4)),
///     radio.Label(Text(label)));
/// size.Root(Div().Children(Choice(size.Radio("s"), "Small"), Choice(size.Radio("m"), "Medium")));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the radios' values.</typeparam>
/// <remarks>
/// <para>A value no radio has (<see langword="null"/>, for a reference type) chooses none.</para>
/// <para>The group is one Tab stop, on the chosen radio until focus moves within it. The arrow keys (Up and Down, Left
/// and Right) move to the next or previous radio that isn't disabled, wrapping at the ends, and choose it as they go,
/// with Shift held too.</para>
/// </remarks>
public sealed class RadioGroup<T> : IRadioOwner
{
    readonly Dictionary<Radio, T> _radios = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Node, Radio> _nodes = new();
    readonly Selector<ValueKey<T>> _chosen;
    readonly Composite _composite;

    /// <summary>Initializes a new instance of the <see cref="RadioGroup{T}"/> class.</summary>
    /// <param name="value">The value of the radio chosen at first.</param>
    /// <remarks>The group keeps its own value.</remarks>
    public RadioGroup(T value = default!) : this(Signal(value)) { }

    /// <summary>Initializes a new instance of the <see cref="RadioGroup{T}"/> class.</summary>
    /// <param name="value">The signal that holds the chosen radio's value; the group reads and sets it.</param>
    public RadioGroup(Signal<T> value)
    {
        Value = value;
        _chosen = new Selector<ValueKey<T>>(() => new ValueKey<T>(Value.Value));
        _composite = new Composite { AllowedModifiers = Modifiers.Shift, Moved = OnMoved };
    }

    /// <summary>Gets the signal that holds the chosen radio's value.</summary>
    /// <value>The chosen radio's value.</value>
    /// <remarks>Each radio reads whether its own value is chosen, so a change runs again only the bindings of the two
    /// radios that changed.</remarks>
    public Signal<T> Value { get; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the whole group is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the group is disabled, or <see langword="null"/> if it never is.</value>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the group is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the group is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>Focus moves through a read-only group, but nothing can be chosen.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether a radio must be chosen for its form to submit.</summary>
    /// <value>A function returning <see langword="true"/> while a choice is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology, and the group and its radios hold <see cref="NodeStates.Required"/>.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes the axis whose arrow keys move through the radios.</summary>
    /// <value>The orientation, or <see langword="null"/> for both axes. The default is <see langword="null"/>.</value>
    public Orientation? Orientation { get => _composite.Orientation; init => _composite.Orientation = value; }

    /// <summary>Gets or initializes which way the layout reads: Left and Right swap when right to left.</summary>
    /// <value>The reading direction, by default the <see cref="UI.ReadingDirection"/> where the group is made.</value>
    public TextDirection Direction { get => _composite.Direction; init => _composite.Direction = value; }

    /// <summary>Gets or initializes the handler asked before the value changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the value as it is. Choosing the radio that is chosen already asks
    /// nothing.</remarks>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>Makes a node the group's root, holding its radios.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        node.Role(Role.RadioGroup);
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        return _composite.Root(node);
    }

    /// <summary>Makes a radio of the group, chosen while the group's value is a value.</summary>
    /// <param name="value">The radio's value.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the radio is disabled, or <see langword="null"/> if it never is.</param>
    /// <param name="readOnly">A function, read as a signal, that says whether the radio is read-only, or <see langword="null"/> if it never is.</param>
    /// <returns>The radio; give it its node with <see cref="Radio.Root(Node)"/>.</returns>
    public Radio Radio(T value, Func<bool>? disabled = null, Func<bool>? readOnly = null)
    {
        var radio = new Radio(this) { Disabled = disabled, ReadOnly = readOnly };
        _radios[radio] = value;
        return radio;
    }

    bool IRadioOwner.IsChecked(Radio radio) => _chosen.IsSelected(new ValueKey<T>(_radios[radio]));

    bool IRadioOwner.IsDisabled() => Disabled is { } d && d();

    bool IRadioOwner.IsReadOnly() => ReadOnly is { } r && r();

    void IRadioOwner.Register(Radio radio, Node node, Func<bool> disabled)
    {
        _composite.Item(node, disabled, active: () => radio.Checked);
        _nodes[node] = radio;
        OnCleanup(() =>
        {
            _radios.Remove(radio);
            _nodes.Remove(node);
        });
    }

    void IRadioOwner.Choose(Radio radio, ref ChangeDetails details)
    {
        var value = _radios[radio];
        OnChange?.Invoke(value, ref details);
        if (!details.IsCanceled)
        {
            Value.Set(value);
        }
    }

    void OnMoved(Node target)
    {
        if (_nodes.TryGetValue(target, out var radio))
        {
            radio.Press(new ChangeDetails(ChangeReason.None, PointerKind.Keyboard, trigger: target));
        }
    }
}
