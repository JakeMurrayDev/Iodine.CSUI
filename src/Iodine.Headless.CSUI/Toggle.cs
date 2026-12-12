using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button that is pressed or not: bold in a text toolbar, a pin, a mute. Pressing it asks <see cref="OnChange"/>
/// with the other value, then takes it unless the handler cancels. Its node carries the <see cref="NodeStates.Checked"/>
/// state while pressed, for its styles, and an assistive technology reads it as a toggle button that is pressed or not.
/// <code>
/// var bold = new Toggle();
/// bold.Root(Div().P(6).Label("Bold").Child(Text("B")));
/// </code>
/// In a <see cref="ToggleGroup{T}"/> a toggle is made by the group (<see cref="ToggleGroup{T}.Toggle"/>), and is
/// pressed while the group's value holds its value.
/// </summary>
public sealed class Toggle
{
    readonly Signal<bool>? _pressed;
    readonly IToggleOwner? _group;

    /// <summary>A toggle that keeps its own value, starting at <paramref name="pressed"/>.</summary>
    public Toggle(bool pressed = false) : this(Signal(pressed)) { }

    /// <summary>A toggle whose value is <paramref name="pressed"/>: it reads and sets that signal.</summary>
    public Toggle(Signal<bool> pressed) => _pressed = pressed;

    internal Toggle(IToggleOwner group) => _group = group;

    /// <summary>Whether it is pressed. Read as a signal.</summary>
    public bool Pressed => _group is { } g ? g.IsPressed(this) : _pressed!.Value;

    /// <summary>Whether it is disabled; a toggle in a disabled group is too. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Asked before the toggle changes, with the value it would take. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get; init; }

    bool IsDisabled() => (Disabled is { } d && d()) || (_group is { } g && g.IsDisabled());

    /// <summary>Make <paramref name="node"/> the toggle.</summary>
    public Node Root(Node node)
    {
        node.Role(Role.Button)
            .Checked(() => Pressed)
            .OnClick(e => Press(ChangeDetails.From(e)));
        Func<bool>? disabled = Disabled is null && _group is null ? null : IsDisabled;
        Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: _group is not null);
        _group?.Register(this, node, disabled);
        return node;
    }

    /// <summary>Press it from code, as a click does: <see cref="OnChange"/> is asked, and can cancel.</summary>
    public void Press() => Press(new ChangeDetails(ChangeReason.None));

    void Press(ChangeDetails details)
    {
        bool next;
        using (UntrackScope())
        {
            if (IsDisabled())
            {
                return;
            }

            next = !Pressed;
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
            _pressed!.Set(next);
        }
    }
}

interface IToggleOwner
{
    bool IsPressed(Toggle toggle);
    bool IsDisabled();
    void Register(Toggle toggle, Node node, Func<bool>? disabled);
    void Request(Toggle toggle, bool pressed, ref ChangeDetails details);
}

/// <summary>
/// Toggles that share a value: text alignment, a view switcher, filters. The value holds the values of the pressed
/// toggles; with <see cref="Multiple"/> off (the default) pressing one lets go of the others, and pressing the pressed
/// one lets go of it, leaving none. The group is one Tab stop: the arrow keys of its <see cref="Orientation"/> move
/// through its toggles, Home and End go to the first and last, Space and Enter press.
/// <code>
/// var align = new ToggleGroup&lt;TextAlign&gt;(TextAlign.Left);
/// align.Root(Div().FlexRow().Children(
///     align.Toggle(TextAlign.Left).Root(Div().P(6).Label("Left").Child(Text("L"))),
///     align.Toggle(TextAlign.Center).Root(Div().P(6).Label("Center").Child(Text("C")))));
/// </code>
/// </summary>
public sealed class ToggleGroup<T> : IToggleOwner where T : notnull
{
    readonly Dictionary<Toggle, (T Value, ImmutableArray<T> Alone)> _toggles = new(ReferenceEqualityComparer.Instance);
    readonly Composite _composite;
    readonly SetSelector<T> _pressed;
    readonly Toolbar? _toolbar;

    /// <summary>A group that keeps its own value, starting with <paramref name="pressed"/> pressed.</summary>
    public ToggleGroup(params ReadOnlySpan<T> pressed) : this(Signal(ImmutableArray.Create(pressed))) { }

    /// <summary>A group whose value is <paramref name="value"/>: it reads and sets that signal.</summary>
    public ToggleGroup(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        // Each toggle reads whether its own value is pressed, so a press re-runs the toggles that changed, not all.
        _pressed = new SetSelector<T>(value);
        // Made with the group, so its work belongs to where the group was made, not to the first toggle built.
        _composite = new Composite { HomeAndEnd = true };
        _composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
    }

    /// <summary>The values of the pressed toggles, in the order they were pressed.</summary>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Whether several can be pressed at once. Off by default.</summary>
    public bool Multiple { get; init; }

    /// <summary>Whether the whole group is disabled. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>
    /// The toolbar the group sits in, if any: its toggles become the toolbar's controls, moved through with the
    /// toolbar's arrow keys as one Tab stop with the rest, and disabled with it. A disabled toggle is passed over.
    /// </summary>
    public Toolbar? Toolbar
    {
        get => _toolbar;
        init
        {
            _toolbar = value;
            if (value is not null)
            {
                _composite = value.Composite;
            }
        }
    }

    /// <summary>The axis whose arrow keys move through the toggles. Horizontal by default.</summary>
    public Orientation Orientation { get => _composite.Orientation!.Value; init { if (_toolbar is null) { _composite.Orientation = value; } } }

    /// <summary>Whether moving past the last toggle goes to the first, and back. On by default.</summary>
    public bool Loop { get => _composite.Loop; init { if (_toolbar is null) { _composite.Loop = value; } } }

    /// <summary>Which way the layout reads; read from <see cref="UI.ReadingDirection"/> where the group is made.</summary>
    public TextDirection Direction { get => _composite.Direction; init { if (_toolbar is null) { _composite.Direction = value; } } }

    /// <summary>Asked before the value changes, with the value it would take, after the pressed toggle's own handler. Cancel to keep it.</summary>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    /// <summary>Make <paramref name="node"/> the group's root, holding its toggles.</summary>
    public Node Root(Node node) => _toolbar is null ? _composite.Root(node.Role(Role.Group)) : node.Role(Role.Group);

    /// <summary>A toggle of the group, pressed while the group's value holds <paramref name="value"/>.</summary>
    public Toggle Toggle(T value, Func<bool>? disabled = null, ChangeHandler<bool>? onChange = null)
    {
        var toggle = new Toggle(this) { Disabled = disabled, OnChange = onChange };
        _toggles[toggle] = (value, ImmutableArray.Create(value));
        return toggle;
    }

    bool IToggleOwner.IsPressed(Toggle toggle) => _pressed.Contains(_toggles[toggle].Value);

    bool IToggleOwner.IsDisabled() => (Disabled is { } d && d()) || (_toolbar is { } t && t.IsDisabled());

    void IToggleOwner.Register(Toggle toggle, Node node, Func<bool>? disabled)
    {
        _composite.Item(node, disabled);
        OnCleanup(() => _toggles.Remove(toggle));
    }

    void IToggleOwner.Request(Toggle toggle, bool pressed, ref ChangeDetails details)
    {
        var (value, alone) = _toggles[toggle];
        var current = Value.Peek();
        // One pressed: the toggle's own one-value array, made once, so pressing allocates nothing.
        var next = !Multiple ? (pressed ? alone : ImmutableArray<T>.Empty)
            : pressed ? current.Add(value) : current.Remove(value);
        OnChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            Value.Set(next);
        }
    }
}
