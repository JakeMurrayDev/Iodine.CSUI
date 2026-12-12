using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A box that is checked or not: agreeing to terms, choosing options. Pressing it, or pressing Space while it has
/// focus, asks <see cref="OnChange"/> with the other value, then takes it unless the handler cancels. Enter does not
/// press it: Enter is left to the nodes around it, so a form can submit. Its node carries
/// <see cref="NodeStates.Checked"/> while checked and <see cref="NodeStates.Indeterminate"/> while mixed.
/// <code>
/// var terms = new Checkbox();
/// Div().FlexRow().Gap(6).Children(
///     terms.Indicator(terms.Root(Div().W(16).H(16).Border(1)), () => Div().SizeFull().Bg(t => t.Accent)),
///     terms.Label(Text("I accept the terms")));
/// </code>
/// In a <see cref="CheckboxGroup{T}"/> a check box is made by the group, and is checked while the group's value holds
/// its value.
/// </summary>
public sealed class Checkbox
{
    readonly Signal<bool>? _checked;
    readonly ICheckboxOwner? _group;
    Node _root, _label;

    /// <summary>A check box that keeps its own value, starting at <paramref name="checked"/>.</summary>
    public Checkbox(bool @checked = false) : this(Signal(@checked)) { }

    /// <summary>A check box whose value is <paramref name="checked"/>: it reads and sets that signal.</summary>
    public Checkbox(Signal<bool> @checked) => _checked = @checked;

    internal Checkbox(ICheckboxOwner group) => _group = group;

    /// <summary>Whether it is checked. Read as a signal.</summary>
    public bool Checked => _group is { } g ? g.IsChecked(this) : _checked!.Value;

    /// <summary>
    /// Whether it shows as mixed, neither checked nor not: a box standing for several, some of them checked. It only
    /// changes what shows: pressing still changes <see cref="Checked"/>, and it stays mixed until this turns false.
    /// Read as a signal.
    /// </summary>
    public Func<bool>? Indeterminate { get; init; }

    /// <summary>Whether it is disabled: it takes no presses or keys, and Tab passes it by. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether it is read-only: it keeps its value but can still take focus. Read as a signal.</summary>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>Whether it must be checked for its form to submit; said to assistive technology. Read as a signal.</summary>
    public Func<bool>? Required { get; init; }

    /// <summary>Asked before it changes, with the value it would take, before its group's handler. Cancel to keep it.</summary>
    public ChangeHandler<bool>? OnChange { get; init; }

    bool IsIndeterminate() => (Indeterminate is { } i && i()) || (_group is { } g && g.IsIndeterminate(this));

    bool IsDisabled() => (Disabled is { } d && d()) || (_group is { } g && g.IsDisabled());

    bool? Shown() => IsIndeterminate() ? null : Checked;

    /// <summary>Make <paramref name="node"/> the check box.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.CheckBox).Checked(Shown).ActivateOnEnter(false).OnClick(e => Press(ChangeDetails.From(e)));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        Parts.Button(node, Disabled is null && _group is null ? null : IsDisabled, focusableWhenDisabled: false, inGroup: false);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        _group?.Register(this, Disabled);
        return node;
    }

    /// <summary>
    /// Add the mark to <paramref name="into"/> (usually the root): built from <paramref name="build"/> while the box is
    /// checked or mixed, with the box's states, <see cref="NodeStates.Starting"/> as it comes and
    /// <see cref="NodeStates.Ending"/> until its transitions finish as it goes. <paramref name="keepMounted"/> builds it
    /// once and keeps it, for styles that show and hide it. Returns <paramref name="into"/>.
    /// </summary>
    public Node Indicator(Node into, Func<Node> build, bool keepMounted = false) =>
        Parts.Indicator(into, () => Checked || IsIndeterminate(), build, keepMounted, PartStates,
            Disabled is null && _group is null ? null : IsDisabled);

    /// <summary>Make <paramref name="node"/> the box's label: pressing it presses the box, and its text names it.</summary>
    public Node Label(Node node) => _label = Parts.Label(node, () => _root, Press);

    /// <summary>Press it from code, as a click does: <see cref="OnChange"/> is asked, and can cancel.</summary>
    public void Toggle() => Press(new ChangeDetails(ChangeReason.None));

    NodeStates PartStates() =>
        (IsIndeterminate() ? NodeStates.Indeterminate : Checked ? NodeStates.Checked : 0) | Parts.Flags(ReadOnly, Required);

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

/// <summary>
/// Check boxes that share a value: the options of a filter, the permissions of a role. The value holds the values of
/// the checked boxes, in the order they were checked. Each box is a Tab stop of its own; the group moves no focus.
/// <para>With <see cref="AllValues"/> set, the group can have a <see cref="Parent"/> box that stands for all of them:
/// checked when all are, mixed when some are. Pressing it checks them all, then none, then goes back to the boxes
/// that were checked by hand, if some were; disabled boxes keep their state throughout.</para>
/// <code>
/// var apples = new CheckboxGroup&lt;string&gt; { AllValues = ["fuji", "gala", "honeycrisp"] };
/// var all = apples.Parent();
/// var fuji = apples.Checkbox("fuji");
/// </code>
/// </summary>
public sealed class CheckboxGroup<T> : ICheckboxOwner where T : notnull
{
    readonly Dictionary<Checkbox, T> _boxes = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<T, Func<bool>?> _disabled = new();   // each mounted box's own disabled option, by value
    readonly SetSelector<T> _checked;
    Checkbox? _parent;
    ImmutableArray<T> _snapshot;   // the value as boxes last left it, which the parent goes back to
    ParentStep _step;              // where the parent is in its cycle when boxes were left mixed

    enum ParentStep : byte { Mixed, On, Off }

    /// <summary>A group that keeps its own value, starting with <paramref name="checked"/> checked.</summary>
    public CheckboxGroup(params ReadOnlySpan<T> @checked) : this(Signal(ImmutableArray.Create(@checked))) { }

    /// <summary>A group whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public CheckboxGroup(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        _checked = new SetSelector<T>(value);
        _snapshot = value.Peek();
    }

    /// <summary>The values of the checked boxes, in the order they were checked.</summary>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Every value a box of the group can have: what the <see cref="Parent"/> box checks and counts.</summary>
    public ImmutableArray<T> AllValues { get; init; } = ImmutableArray<T>.Empty;

    /// <summary>Whether the whole group is disabled, its boxes and parent with it. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Asked before the value changes, with the value it would take, after the pressed box's own handler. Cancel to keep it.</summary>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    /// <summary>Make <paramref name="node"/> the group's root, holding its boxes.</summary>
    public Node Root(Node node)
    {
        node.Role(Role.Group);
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        return node;
    }

    /// <summary>A box of the group, checked while the group's value holds <paramref name="value"/>.</summary>
    public Checkbox Checkbox(T value, Func<bool>? disabled = null, Func<bool>? readOnly = null, ChangeHandler<bool>? onChange = null)
    {
        var box = new Checkbox(this) { Disabled = disabled, ReadOnly = readOnly, OnChange = onChange };
        _boxes[box] = value;
        return box;
    }

    /// <summary>
    /// The box that stands for all of <see cref="AllValues"/>: checked when the value holds as many values as there
    /// are, mixed when it holds some, and pressing it checks all, none, or the boxes checked by hand.
    /// </summary>
    public Checkbox Parent(ChangeHandler<bool>? onChange = null) => _parent = new Checkbox(this) { OnChange = onChange };

    // The parent counts, as the value's length: it is checked when the value is as long as AllValues.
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

    // What "all" and "none" are: every value and no value, unless a box is disabled, when it keeps the state it was
    // left in. With none disabled, nothing is built: "all" is AllValues itself.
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

    // All, then none, then the boxes as they were left. A box that is disabled keeps its state: it is in "all" only if
    // it was checked, and in "none" if it was checked.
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
