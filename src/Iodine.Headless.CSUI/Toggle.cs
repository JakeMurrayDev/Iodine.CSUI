using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A button that is pressed or not: bold in a text toolbar, a pin, a mute. Pressing it asks <see cref="OnChange"/>
/// with the other value, then takes it unless the handler cancels.
/// <code>
/// var bold = new Toggle();
/// bold.Root(Div().P(6).Label("Bold").Child(Text("B")));
/// </code>
/// </summary>
/// <remarks>
/// <para>Its node carries the <see cref="NodeStates.Checked"/> state while pressed, for its styles, and an assistive
/// technology reads it as a toggle button that is pressed or not.</para>
/// <para>In a <see cref="ToggleGroup{T}"/> a toggle is made by the group (<see cref="ToggleGroup{T}.Toggle"/>), and is
/// pressed while the group's value holds its value.</para>
/// </remarks>
public sealed class Toggle
{
    readonly Signal<bool>? _pressed;
    readonly IToggleOwner? _group;

    /// <summary>Initializes a new instance of the <see cref="Toggle"/> class.</summary>
    /// <param name="pressed">Whether the toggle starts pressed.</param>
    /// <remarks>The toggle keeps its own value.</remarks>
    public Toggle(bool pressed = false) : this(Signal(pressed)) { }

    /// <summary>Initializes a new instance of the <see cref="Toggle"/> class.</summary>
    /// <param name="pressed">The signal that holds whether the toggle is pressed; the toggle reads and sets it.</param>
    public Toggle(Signal<bool> pressed) => _pressed = pressed;

    internal Toggle(IToggleOwner group) => _group = group;

    /// <summary>Gets a value indicating whether the toggle is pressed, read as a signal.</summary>
    /// <value><see langword="true"/> if the toggle is pressed; otherwise, <see langword="false"/>.</value>
    public bool Pressed => _group is { } g ? g.IsPressed(this) : _pressed!.Value;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the toggle is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the toggle is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A toggle in a disabled group is disabled too.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before the toggle changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the toggle as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get; init; }

    bool IsDisabled() => (Disabled is { } d && d()) || (_group is { } g && g.IsDisabled());

    /// <summary>Makes a node the toggle.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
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

    /// <summary>Presses the toggle from code, as a click does.</summary>
    /// <remarks><see cref="OnChange"/> is asked, and can cancel. A disabled toggle doesn't change.</remarks>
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
/// toggles.
/// <code>
/// var align = new ToggleGroup&lt;TextAlign&gt;(TextAlign.Left);
/// align.Root(Div().FlexRow().Children(
///     align.Toggle(TextAlign.Left).Root(Div().P(6).Label("Left").Child(Text("L"))),
///     align.Toggle(TextAlign.Center).Root(Div().P(6).Label("Center").Child(Text("C")))));
/// </code>
/// </summary>
/// <typeparam name="T">The type of the toggles' values.</typeparam>
/// <remarks>
/// <para>With <see cref="Multiple"/> off (the default) pressing one toggle lets go of the others, and pressing the
/// pressed one lets go of it, leaving none.</para>
/// <para>The group is one Tab stop: the arrow keys of its <see cref="Orientation"/> move through its toggles, Home and
/// End go to the first and last, Space and Enter press.</para>
/// </remarks>
public sealed class ToggleGroup<T> : IToggleOwner where T : notnull
{
    readonly Dictionary<Toggle, (T Value, ImmutableArray<T> Alone)> _toggles = new(ReferenceEqualityComparer.Instance);
    readonly Composite _composite;
    readonly SetSelector<T> _pressed;
    readonly Toolbar? _toolbar;

    /// <summary>Initializes a new instance of the <see cref="ToggleGroup{T}"/> class.</summary>
    /// <param name="pressed">The values of the toggles pressed at first.</param>
    /// <remarks>The group keeps its own value.</remarks>
    public ToggleGroup(params ReadOnlySpan<T> pressed) : this(Signal(ImmutableArray.Create(pressed))) { }

    /// <summary>Initializes a new instance of the <see cref="ToggleGroup{T}"/> class.</summary>
    /// <param name="value">The signal that holds the values of the pressed toggles; the group reads and sets it.</param>
    public ToggleGroup(Signal<ImmutableArray<T>> value)
    {
        Value = value;
        _pressed = new SetSelector<T>(value);
        _composite = new Composite { HomeAndEnd = true };
        _composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
    }

    /// <summary>Gets the signal that holds the values of the pressed toggles, in the order they were pressed.</summary>
    /// <value>The values of the pressed toggles.</value>
    /// <remarks>Each toggle reads whether its own value is pressed, so a press runs again only the bindings of the
    /// toggles that changed.</remarks>
    public Signal<ImmutableArray<T>> Value { get; }

    /// <summary>Gets or initializes a value indicating whether several toggles can be pressed at once.</summary>
    /// <value><see langword="true"/> if several can be pressed; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool Multiple { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the whole group is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the group is disabled, or <see langword="null"/> if it never is.</value>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the toolbar the group sits in, if any.</summary>
    /// <value>The toolbar, or <see langword="null"/> for a group of its own.</value>
    /// <remarks>
    /// In a toolbar the group's toggles become the toolbar's controls, moved through with the toolbar's arrow keys as
    /// one Tab stop with the rest, and disabled with it. A disabled toggle is passed over. The group's own
    /// <see cref="Orientation"/>, <see cref="Loop"/> and <see cref="Direction"/> are then the toolbar's.
    /// </remarks>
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

    /// <summary>Gets or initializes the axis whose arrow keys move through the toggles.</summary>
    /// <value>The orientation. The default is <see cref="Iodine.CSUI.Orientation.Horizontal"/>.</value>
    public Orientation Orientation { get => _composite.Orientation!.Value; init { if (_toolbar is null) { _composite.Orientation = value; } } }

    /// <summary>Gets or initializes a value indicating whether moving past the last toggle goes to the first, and back.</summary>
    /// <value><see langword="true"/> if moving past either end comes round to the other; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Loop { get => _composite.Loop; init { if (_toolbar is null) { _composite.Loop = value; } } }

    /// <summary>Gets or initializes which way the layout reads: Left and Right swap when right to left.</summary>
    /// <value>The reading direction, by default the <see cref="UI.ReadingDirection"/> where the group is made.</value>
    public TextDirection Direction { get => _composite.Direction; init { if (_toolbar is null) { _composite.Direction = value; } } }

    /// <summary>Gets or initializes the handler asked before the value changes, with the value it would take.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>It is asked after the pressed toggle's own handler, and not at all if that one cancels. Canceling the
    /// details keeps the value as it is.</remarks>
    public ChangeHandler<ImmutableArray<T>>? OnChange { get; init; }

    /// <summary>Makes a node the group's root, holding its toggles.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => _toolbar is null ? _composite.Root(node.Role(Role.Group)) : node.Role(Role.Group);

    /// <summary>Makes a toggle of the group, pressed while the group's value holds a value.</summary>
    /// <param name="value">The toggle's value.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the toggle is disabled, or <see langword="null"/> if it never is.</param>
    /// <param name="onChange">The toggle's own handler, asked before the group's, or <see langword="null"/> for none.</param>
    /// <returns>The toggle; give it its node with <see cref="Toggle.Root(Node)"/>.</returns>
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
        var next = !Multiple ? (pressed ? alone : ImmutableArray<T>.Empty)
            : pressed ? current.Add(value) : current.Remove(value);
        OnChange?.Invoke(next, ref details);
        if (!details.IsCanceled)
        {
            Value.Set(next);
        }
    }
}
