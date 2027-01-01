using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A box that is checked or not: agreeing to terms, choosing options. Pressing it, or pressing Space while it has
/// focus, asks <see cref="OnChange"/> with the other value, then takes it unless the handler cancels.
/// <code>
/// var terms = new Checkbox();
/// Div().FlexRow().Gap(6).Children(
///     terms.Indicator(terms.Root(Div().W(16).H(16).Border(1)), () => Div().SizeFull().Bg(t => t.Accent)),
///     terms.Label(Text("I accept the terms")));
/// </code>
/// </summary>
/// <remarks>
/// <para>Enter does not press it: Enter is left to the nodes around it, so a form can submit. Its node carries
/// <see cref="NodeStates.Checked"/> while checked and <see cref="NodeStates.Indeterminate"/> while mixed.</para>
/// <para>In a <see cref="CheckboxGroup{T}"/> a check box is made by the group, and is checked while the group's value
/// holds its value.</para>
/// </remarks>
public sealed class Checkbox
{
    readonly Signal<bool>? _checked;
    readonly ICheckboxOwner? _group;
    Node _root, _label;

    /// <summary>Initializes a new instance of the <see cref="Checkbox"/> class that starts unchecked.</summary>
    /// <remarks>The check box keeps its own value.</remarks>
    public Checkbox() : this(false) { }

    /// <summary>Initializes a new instance of the <see cref="Checkbox"/> class.</summary>
    /// <param name="checked">Whether the box starts checked.</param>
    /// <remarks>The check box keeps its own value.</remarks>
    public Checkbox(bool @checked) : this(Signal(@checked)) { }

    /// <summary>Initializes a new instance of the <see cref="Checkbox"/> class.</summary>
    /// <param name="checked">The signal that holds whether the box is checked; the check box reads and sets it.</param>
    public Checkbox(Signal<bool> @checked) => _checked = @checked;

    /// <summary>Initializes a new instance of the <see cref="Checkbox"/> class that shows what the app works out.</summary>
    /// <param name="checked">A function, read as a signal, that says whether the box is checked, or <see langword="null"/> while it is mixed.</param>
    /// <param name="change">What a press does, given whether the box is to be checked: <see langword="true"/> for a mixed one.</param>
    /// <remarks>
    /// The check box keeps no value: it shows what the function says and nothing else, so a press whose <paramref name="change"/>
    /// does nothing leaves it as it was. It is for a box that stands for other state, such as whether a row is selected, or
    /// whether all of them are, some, or none. The function runs once for each change of what it reads, however many parts show it.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="checked"/> or <paramref name="change"/> is <see langword="null"/>.</exception>
    public Checkbox(Func<bool?> @checked, Action<bool> change)
    {
        ArgumentNullException.ThrowIfNull(@checked);
        ArgumentNullException.ThrowIfNull(change);
        _group = new CheckboxMirror(@checked, change);
    }

    internal Checkbox(ICheckboxOwner group) => _group = group;

    /// <summary>Gets a value indicating whether the box is checked, read as a signal.</summary>
    /// <value><see langword="true"/> if the box is checked; otherwise, <see langword="false"/>.</value>
    public bool Checked => _group is { } g ? g.IsChecked(this) : _checked!.Value;

    /// <summary>Gets a value indicating whether the box shows as mixed, neither checked nor not, read as a signal.</summary>
    /// <value><see langword="true"/> if the box is mixed; otherwise, <see langword="false"/>.</value>
    public bool IsIndeterminate => (Indeterminate is { } i && i()) || (_group is { } g && g.IsIndeterminate(this));

    /// <summary>
    /// Gets or initializes a function, read as a signal, that says whether the box shows as mixed, neither checked nor
    /// not: a box standing for several, some of them checked.
    /// </summary>
    /// <value>A function returning <see langword="true"/> while the box shows as mixed, or <see langword="null"/> if it never does.</value>
    /// <remarks>It only changes what shows: pressing still changes <see cref="Checked"/>, and the box stays mixed until
    /// the function returns <see langword="false"/>.</remarks>
    public Func<bool>? Indeterminate { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the box is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the box is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled box takes no presses or keys, and Tab passes it by. A box in a disabled group is disabled
    /// too.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the box is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the box is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>A read-only box keeps its value but can still take focus.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the box must be checked for its form to submit.</summary>
    /// <value>A function returning <see langword="true"/> while the box is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology, and the box and its parts hold <see cref="NodeStates.Required"/>.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Gets or initializes the handler asked before the box changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>In a group it is asked before the group's handler. Canceling the details keeps the box as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get; init; }

    /// <summary>What disables the parts, or nothing where nothing can.</summary>
    Func<bool>? Off => Disabled is null && _group is null or CheckboxMirror ? null : IsDisabled;

    bool IsDisabled() => (Disabled is { } d && d()) || (_group is { } g && g.IsDisabled());

    bool? Shown() => IsIndeterminate ? null : Checked;

    /// <summary>Makes a node the check box.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.CheckBox).Checked(Shown).ActivateOnEnter(false).OnClick(e => Press(ChangeDetails.From(e)));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        Parts.Button(node, Off, focusableWhenDisabled: false, inGroup: false);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        _group?.Register(this, Disabled);
        return node;
    }

    /// <summary>Adds the mark to a node, usually the root: built while the box is checked or mixed, with the box's states.</summary>
    /// <param name="into">The node to add the mark to.</param>
    /// <param name="build">The function that builds the mark.</param>
    /// <param name="keepMounted">Whether the mark is built once and kept, for styles that show and hide it.</param>
    /// <returns>The node the mark was added to.</returns>
    /// <remarks>The mark holds <see cref="NodeStates.Starting"/> as it comes and <see cref="NodeStates.Ending"/> until its
    /// transitions finish as it goes.</remarks>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into, () => Checked || IsIndeterminate, build, keepMounted, PartStates, Off);

    /// <summary>Makes a node the box's label: pressing it presses the box, and its text names it.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    /// <summary>Presses the box from code, as a click does.</summary>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel. A disabled or read-only box doesn't change.</remarks>
    public void Toggle() => Press(new ChangeDetails(ChangeReason.None));

    NodeStates PartStates() =>
        (IsIndeterminate ? NodeStates.Indeterminate : Checked ? NodeStates.Checked : 0) | Parts.Flags(ReadOnly, Required);

    void Press(ChangeDetails details)
    {
        bool next;
        using (UntrackScope())
        {
            if (IsDisabled() || (ReadOnly is { } r && r()))
            {
                return;
            }

            next = !Checked;
        }
        OnChange?.Invoke(next, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        if (_group is { } g)
        {
            g.Request(this, next, ref details);
        }
        else
        {
            _checked!.Set(next);
        }
    }
}

interface ICheckboxOwner
{
    bool IsChecked(Checkbox box);
    bool IsIndeterminate(Checkbox box);
    bool IsDisabled();
    void Register(Checkbox box, Func<bool>? disabled);
    void Request(Checkbox box, bool @checked, ref ChangeDetails details);
}

/// <summary>What a check box without a value of its own shows and does, as the app says.</summary>
sealed class CheckboxMirror(Func<bool?> @checked, Action<bool> change) : ICheckboxOwner
{
    readonly Memo<bool?> _shown = Memo(@checked);

    public bool IsChecked(Checkbox box) => _shown.Value == true;

    public bool IsIndeterminate(Checkbox box) => _shown.Value is null;

    public bool IsDisabled() => false;

    public void Register(Checkbox box, Func<bool>? disabled) { }

    public void Request(Checkbox box, bool @checked, ref ChangeDetails details) => change(@checked);
}

/// <summary>
/// Check boxes that share a value: the options of a filter, the permissions of a role. The value holds the values of
/// the checked boxes, in the order they were checked.
/// <code>
/// var apples = new CheckboxGroup&lt;string&gt; { AllValues = ["fuji", "gala", "honeycrisp"] };
/// var all = apples.Parent();
/// var fuji = apples.Checkbox("fuji");
/// </code>
/// </summary>
/// <typeparam name="T">The type of the boxes' values.</typeparam>
/// <remarks>
/// <para>Each box is a Tab stop of its own; the group moves no focus.</para>
/// <para>With <see cref="AllValues"/> set, the group can have a <see cref="Parent"/> box that stands for all of them:
/// checked when all are, mixed when some are. Pressing it checks them all, then none, then goes back to the boxes
/// that were checked by hand, if some were; disabled boxes keep their state throughout.</para>
/// </remarks>
public sealed class CheckboxGroup<T> : ICheckboxOwner where T : notnull
{
    readonly Dictionary<Checkbox, T> _boxes = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<T, Func<bool>?> _disabled = new();
    readonly SetSelector<T> _checked;
    Checkbox? _parent;
    ImmutableArray<T> _snapshot;
    ParentStep _step;

    enum ParentStep : byte { Mixed, On, Off }

    /// <summary>Initializes a new instance of the <see cref="CheckboxGroup{T}"/> class.</summary>
    /// <param name="checked">The values of the boxes checked at first.</param>
    /// <remarks>The group keeps its own value.</remarks>
    public CheckboxGroup(params ReadOnlySpan<T> @checked) : this(Signal(ImmutableArray.Create(@checked))) { }

    /// <summary>Initializes a new instance of the <see cref="CheckboxGroup{T}"/> class.</summary>
    /// <param name="value">The signal that holds the values of the checked boxes; the group reads and sets it.</param>
    public CheckboxGroup(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        _checked = new SetSelector<T>(value);
        _snapshot = value.Peek();
    }

    /// <summary>Gets the signal that holds the values of the checked boxes, in the order they were checked.</summary>
    /// <value>The values of the checked boxes.</value>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Gets or initializes every value a box of the group can have: what the <see cref="Parent"/> box checks and counts.</summary>
    /// <value>Every value a box can have. The default is empty, for a group with no parent box.</value>
    /// <remarks>The parent box is checked when the value holds as many values as this does.</remarks>
    public ImmutableArray<T> AllValues { get; init; } = ImmutableArray<T>.Empty;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the whole group is disabled, its boxes and parent with it.</summary>
    /// <value>A function returning <see langword="true"/> while the group is disabled, or <see langword="null"/> if it never is.</value>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before the value changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>It is asked after the pressed box's own handler, and not at all if that one cancels. Canceling the
    /// details keeps the value as it is.</remarks>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    /// <summary>Makes a node the group's root, holding its boxes.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        node.Role(Role.Group);
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>Makes a box of the group, checked while the group's value holds a value.</summary>
    /// <param name="value">The box's value.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the box is disabled, or <see langword="null"/> if it never is.</param>
    /// <param name="readOnly">A function, read as a signal, that says whether the box is read-only, or <see langword="null"/> if it never is.</param>
    /// <param name="onChange">The box's own handler, asked before the group's, or <see langword="null"/> for none.</param>
    /// <returns>The check box; give it its node with <see cref="Checkbox.Root(Node)"/>.</returns>
    public Checkbox Checkbox(T value, Func<bool>? disabled = null, Func<bool>? readOnly = null, ChangeHandler<bool>? onChange = null)
    {
        var box = new Checkbox(this) { Disabled = disabled, ReadOnly = readOnly, OnChange = onChange };
        _boxes[box] = value;
        return box;
    }

    /// <summary>Makes the box that stands for all of <see cref="AllValues"/>.</summary>
    /// <param name="onChange">The parent box's own handler, asked before the group's, or <see langword="null"/> for none.</param>
    /// <returns>The parent check box; give it its node with <see cref="Checkbox.Root(Node)"/>.</returns>
    /// <remarks>The parent is checked when the value holds as many values as there are, and mixed when it holds some.
    /// Pressing it checks all, then none, then the boxes checked by hand. A disabled box keeps its state: it is in
    /// "all" and in "none" only if it was checked.</remarks>
    public Checkbox Parent(ChangeHandler<bool>? onChange = null) => _parent = new Checkbox(this) { OnChange = onChange };

    bool ICheckboxOwner.IsChecked(Checkbox box) => box == _parent
        ? Value.Value.Length == AllValues.Length
        : _checked.Contains(_boxes[box]);

    bool ICheckboxOwner.IsIndeterminate(Checkbox box)
    {
        if (box != _parent)
        {
            return false;
        }

        int length = Value.Value.Length;
        return length > 0 && length != AllValues.Length;
    }

    bool ICheckboxOwner.IsDisabled() => Disabled is { } d && d();

    void ICheckboxOwner.Register(Checkbox box, Func<bool>? disabled)
    {
        if (box == _parent)
        {
            return;
        }

        var value = _boxes[box];
        _disabled[value] = disabled;
        OnCleanup(() =>
        {
            _boxes.Remove(box);
            _disabled.Remove(value);
        });
    }

    void ICheckboxOwner.Request(Checkbox box, bool @checked, ref ChangeDetails details)
    {
        if (box == _parent)
        {
            PressParent(ref details);
            return;
        }
        var value = _boxes[box];
        var current = Value.Peek();
        var next = @checked ? current.Add(value) : current.Remove(value);
        OnChange?.Invoke(next, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        Value.Set(next);
        _snapshot = next;
        _step = ParentStep.Mixed;
    }

    (ImmutableArray<T> All, ImmutableArray<T> None) Extremes()
    {
        bool anyOff = false;
        foreach (var v in AllValues)
        {
            if (_disabled.TryGetValue(v, out var d) && d is not null && d()) { anyOff = true; break; }
        }

        if (!anyOff)
        {
            return (AllValues, ImmutableArray<T>.Empty);
        }

        var all = ImmutableArray.CreateBuilder<T>(AllValues.Length);
        var none = ImmutableArray.CreateBuilder<T>();
        foreach (var v in AllValues)
        {
            bool off = _disabled.TryGetValue(v, out var d) && d is not null && d();
            bool was = off && _snapshot.Contains(v);
            if (!off || was)
            {
                all.Add(v);
            }

            if (was)
            {
                none.Add(v);
            }
        }
        return (all.ToImmutable(), none.ToImmutable());
    }

    void PressParent(ref ChangeDetails details)
    {
        if (AllValues.IsDefaultOrEmpty)
        {
            return;
        }

        var (all, none) = Extremes();
        var current = Value.Peek();
        ImmutableArray<T> next;
        var step = _step;
        if (_snapshot.Length == all.Length || _snapshot.Length == 0)
        {
            next = current.Length == all.Length ? none : all;
        }
        else
        {
            (next, step) = _step switch
            {
                ParentStep.Mixed => (all, ParentStep.On),
                ParentStep.On => (none, ParentStep.Off),
                _ => (_snapshot, ParentStep.Mixed),
            };
        }
        OnChange?.Invoke(next, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        _step = step;
        Value.Set(next);
    }
}
