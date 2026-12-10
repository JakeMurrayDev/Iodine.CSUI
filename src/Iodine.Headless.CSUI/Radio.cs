using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// One choice of a <see cref="RadioGroup{T}"/>, made by the group (<see cref="RadioGroup{T}.Radio"/>). It is checked
/// while the group's value is its value. Pressing it, or pressing Space while it has focus, chooses it; Enter does not.
/// The arrow keys move through the group and choose as they move.
/// </summary>
public sealed class Radio
{
    readonly IRadioOwner _group;
    Node _root, _label;

    internal Radio(IRadioOwner group) => _group = group;

    /// <summary>Whether it is the chosen one. Read as a signal.</summary>
    public bool Checked => _group.IsChecked(this);

    /// <summary>Whether it is disabled: the arrow keys pass it by and it can't be chosen. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether it is read-only: it can take focus but not be chosen. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    internal bool IsDisabled() => (Disabled is { } d && d()) || _group.IsDisabled();

    internal bool IsReadOnly() => (ReadOnly is { } r && r()) || _group.IsReadOnly();

    /// <summary>Make <paramref name="node"/> the radio button.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.RadioButton).Checked(() => Checked).ActivateOnEnter(false).OnClick(e => Press(ChangeDetails.From(e)));
        node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(IsReadOnly, _group.Required));
        ButtonBehavior.Apply(node, IsDisabled, focusableWhenDisabled: false, inComposite: false);
        _group.Register(this, node, IsDisabled);
        if (_label.IsAlive) node.LabelledBy(_label);
        return node;
    }

    /// <summary>
    /// Add the dot to <paramref name="into"/> (usually the root): built from <paramref name="build"/> while chosen, with
    /// the radio's states, <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> until its
    /// transitions finish as it goes. <paramref name="keepMounted"/> builds it once and keeps it. Returns <paramref name="into"/>.
    /// </summary>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into, () => Checked, build, keepMounted, PartStates, IsDisabled);

    /// <summary>Make <paramref name="node"/> the radio's label: pressing it chooses the radio, and its text names it.</summary>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    NodeStates PartStates() => (Checked ? NodeStates.Checked : 0) | Parts.Flags(IsReadOnly, _group.Required);

    // Choosing the radio that is chosen already asks nothing.
    internal void Press(ChangeDetails details)
    {
        using (UntrackScope())
            if (IsDisabled() || IsReadOnly() || Checked) return;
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
/// Radio buttons of which one is chosen: a size, a plan, a shipping speed. The value is the chosen radio's value; a
/// value no radio has (null, for a reference type) chooses none. The group is one Tab stop, on the chosen radio until
/// focus moves within it; the arrow keys (Up and Down, Left and Right) move to the next or previous radio that isn't
/// disabled, wrapping at the ends, and choose it as they go, with Shift held too.
/// <code>
/// var size = new RadioGroup&lt;string&gt;("m");
/// Node Choice(Radio radio, string label) => Div().FlexRow().Gap(6).Children(
///     radio.Indicator(radio.Root(Div().W(16).H(16).Rounded(8).Border(1)), () => Div().W(8).H(8).Rounded(4)),
///     radio.Label(Text(label)));
/// size.Root(Div().Children(Choice(size.Radio("s"), "Small"), Choice(size.Radio("m"), "Medium")));
/// </code>
/// </summary>
public sealed class RadioGroup<T> : IRadioOwner
{
    // A value the selector can hold, null included, compared as T compares. Written out, not a record struct: a
    // record's generated ToString boxes the value.
    readonly struct Pick(T value) : IEquatable<Pick>
    {
        readonly T _value = value;
        public bool Equals(Pick other) => EqualityComparer<T>.Default.Equals(_value, other._value);
        public override bool Equals(object? obj) => obj is Pick other && Equals(other);
        public override int GetHashCode() => _value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(_value);
    }

    readonly Dictionary<Radio, T> _radios = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<Node, Radio> _nodes = new();
    readonly Selector<Pick> _chosen;
    readonly Composite _composite;

    /// <summary>A group that keeps its own value, starting at <paramref name="value"/>.</summary>
    public RadioGroup(T value = default!) : this(Signal(value)) { }

    /// <summary>A group whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public RadioGroup(Signal<T> value)
    {
        Value = value;
        // Each radio reads whether its own value is chosen, so a change re-runs the two radios that changed.
        _chosen = new Selector<Pick>(() => new Pick(Value.Value));
        _composite = new Composite { AllowedModifiers = Modifiers.Shift, Moved = OnMoved };
    }

    /// <summary>The chosen radio's value.</summary>
    public Signal<T> Value { get; }

    /// <summary>Whether the whole group is disabled. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether the group is read-only: focus moves through it, but nothing can be chosen. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether a radio must be chosen for its form to submit; said to assistive technology. Read as a signal.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>The axis whose arrow keys move through the radios, or null for both (the default).</summary>
    public Orientation? Orientation { get => _composite._orientation; init => _composite._orientation = value; }

    /// <summary>Which way the layout reads; read from <see cref="Primitives.Direction"/> where the group is made.</summary>
    public TextDirection Direction { get => _composite._direction; init => _composite._direction = value; }

    /// <summary>Asked before the value changes, with the value it would take. Cancel to keep it.</summary>
    public ChangeHandler<T>? OnChange { get; init; }

    /// <summary>Make <paramref name="node"/> the group's root, holding its radios.</summary>
    public Node Root(Node node)
    {
        node.Role(Role.RadioGroup);
        if (Disabled is not null) node.Disabled(Disabled);
        if (ReadOnly is not null || Required is not null)
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        return _composite.Root(node);
    }

    /// <summary>A radio of the group, chosen while the group's value is <paramref name="value"/>.</summary>
    public Radio Radio(T value, Func<bool>? disabled = null, Func<bool>? readOnly = null)
    {
        var radio = new Radio(this) { Disabled = disabled, ReadOnly = readOnly };
        _radios[radio] = value;
        return radio;
    }

    bool IRadioOwner.IsChecked(Radio radio) => _chosen.IsSelected(new Pick(_radios[radio]));

    bool IRadioOwner.IsDisabled() => Disabled is { } d && d();

    bool IRadioOwner.IsReadOnly() => ReadOnly is { } r && r();

    void IRadioOwner.Register(Radio radio, Node node, Func<bool> disabled)
    {
        // The chosen radio is the Tab stop until focus moves within the group.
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
        if (!details.IsCanceled) Value.Set(value);
    }

    // An arrow key moved focus to a radio: choose it, as a press would.
    void OnMoved(Node target)
    {
        if (_nodes.TryGetValue(target, out var radio))
            radio.Press(new ChangeDetails(ChangeReason.None, PointerKind.Keyboard, trigger: target));
    }
}
