using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A row (or column) of controls that Tab sees as one stop: buttons, links, toggles, a text field. The arrow keys of
/// its <see cref="Orientation"/> move between them.
/// <code>
/// var bar = new Toolbar();
/// var format = new ToggleGroup&lt;string&gt; { Toolbar = bar, Multiple = true };
/// bar.Root(Div().FlexRow().Children(
///     format.Root(Div().FlexRow().Children(
///         format.Toggle("bold").Root(Div().Label("Bold")),
///         format.Toggle("italic").Root(Div().Label("Italic")))),
///     bar.Separator(Div().W(1)),
///     bar.Button(Div().Label("Share").OnClick(_ => Share())),
///     bar.Input(TextField(zoom))));
/// </code>
/// </summary>
/// <remarks>
/// The other axis's arrows, and Home and End, are left to the controls (a select opens on Down, a field moves its
/// caret). A disabled button stays reachable, unless made otherwise, so it can be found and explained. A text field
/// gives up the arrow that would go past the end of its text.
/// </remarks>
public sealed class Toolbar
{
    internal readonly Composite Composite;

    /// <summary>Initializes a new instance of the <see cref="Toolbar"/> class.</summary>
    /// <remarks>Make it where its controls are made, so it reads the <see cref="UI.ReadingDirection"/> there.</remarks>
    public Toolbar()
    {
        Composite = new Composite();
        Composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
    }

    /// <summary>Gets or initializes the axis the controls are laid out on, whose arrow keys move between them.</summary>
    /// <value>The orientation. The default is <see cref="Iodine.CSUI.Orientation.Horizontal"/>.</value>
    public Orientation Orientation { get => Composite.Orientation!.Value; init => Composite.Orientation = value; }

    /// <summary>Gets or initializes a value indicating whether moving past the last control goes to the first, and back.</summary>
    /// <value><see langword="true"/> if moving past either end comes round to the other; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Loop { get => Composite.Loop; init => Composite.Loop = value; }

    /// <summary>Gets or initializes which way the layout reads: Left and Right swap when right to left.</summary>
    /// <value>The reading direction, by default the <see cref="UI.ReadingDirection"/> where the toolbar is made.</value>
    public TextDirection Direction { get => Composite.Direction; init => Composite.Direction = value; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether every button, field and toggle in the toolbar is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the toolbar is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>Links are never disabled.</remarks>
    public Func<bool>? Disabled { get; init; }

    internal bool IsDisabled() => Disabled is { } d && d();

    /// <summary>Makes a node the toolbar: a toolbar to assistive technology, whose arrow keys move between its controls.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => Composite.Root(node.Role(Role.Toolbar).AccessOrientation(Orientation));

    /// <summary>Makes a node a button of the toolbar: Enter and Space (on key down) click it.</summary>
    /// <param name="node">The node.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if only the toolbar's state counts.</param>
    /// <param name="focusableWhenDisabled">Whether the button stays in the arrow keys' path while disabled.</param>
    /// <returns>The node.</returns>
    /// <remarks>Disabled by <paramref name="disabled"/> or the toolbar, the button takes no clicks or keys. A popup's
    /// trigger, a switch or a lone toggle made on the node keeps its own role and states.</remarks>
    public Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        AddButton(node, Cascade(null, disabled), focusableWhenDisabled);

    internal Node AddButton(Node node, Func<bool>? off, bool focusableWhenDisabled)
    {
        node.Focusable();
        Parts.Button(node, off, focusableWhenDisabled, inGroup: true);
        Composite.Item(node, off, focusableWhenDisabled);
        return node;
    }

    /// <summary>Makes a node a link of the toolbar: Enter follows it (its click handler), and Space doesn't.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>A link is never disabled.</remarks>
    public Node Link(Node node)
    {
        node.Role(Role.Link).Focusable();
        Composite.Item(node, focusableWhenDisabled: true);
        return node;
    }

    /// <summary>Makes a text field a control of the toolbar; arriving at it selects all its text.</summary>
    /// <param name="field">The text field.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the field is disabled, or <see langword="null"/> if only the toolbar's state counts.</param>
    /// <param name="focusableWhenDisabled">Whether the field stays in the arrow keys' path while disabled.</param>
    /// <returns>The field.</returns>
    /// <remarks>The field's caret keeps the arrow keys until it is at the end the key moves toward, with nothing
    /// selected (or the field is empty): then the key moves on through the toolbar. Disabled, the field takes no clicks
    /// or keys, and the keys move on.</remarks>
    public Node Input(Node field, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        AddInput(field, Cascade(null, disabled), focusableWhenDisabled);

    internal Node AddInput(Node field, Func<bool>? off, bool focusableWhenDisabled)
    {
        if (off is not null)
        {
            field.Disabled(off);
        }

        if (focusableWhenDisabled)
        {
            field.FocusableWhenDisabled();
        }

        Composite.Item(field, off, focusableWhenDisabled);
        field.PassKeys(PassesFromField);
        field.OnFocus(focused => { if (focused) { field.Select(0, int.MaxValue); } });
        return field;
    }

    /// <summary>Makes a group of the toolbar's controls, which it disables together.</summary>
    /// <param name="disabled">A function, read as a signal, that says whether the group's controls are disabled, or <see langword="null"/> if only the toolbar's state counts.</param>
    /// <returns>The group; give it its node with <see cref="ToolbarGroup.Root(Node)"/>.</returns>
    public ToolbarGroup Group(Func<bool>? disabled = null) => new(this, disabled);

    /// <summary>Makes a node a separator of the toolbar.</summary>
    /// <param name="node">The node.</param>
    /// <param name="orientation">The separator's orientation, or <see langword="null"/> for across the toolbar's axis.</param>
    /// <returns>The node.</returns>
    public Node Separator(Node node, Orientation? orientation = null) =>
        Iodine.Headless.CSUI.Separator.Root(node, orientation ?? (Orientation == Iodine.CSUI.Orientation.Horizontal
            ? Iodine.CSUI.Orientation.Vertical : Iodine.CSUI.Orientation.Horizontal));

    internal Func<bool>? Cascade(Func<bool>? group, Func<bool>? own)
    {
        if (Disabled is null && group is null && own is null)
        {
            return null;
        }

        return () => IsDisabled() || (group is { } g && g()) || (own is { } o && o());
    }

    bool PassesFromField(in KeyDownEvent k, int anchor, int caret, int length)
    {
        if (k.Modifiers != Modifiers.None)
        {
            return false;
        }

        bool vertical = Orientation == Iodine.CSUI.Orientation.Vertical, rtl = Direction == TextDirection.RightToLeft;
        var forwardKey = vertical ? Key.Down : rtl ? Key.Left : Key.Right;
        var backwardKey = vertical ? Key.Up : rtl ? Key.Right : Key.Left;
        bool forward = k.Key == forwardKey, backward = k.Key == backwardKey;
        if (!forward && !backward || anchor != caret)
        {
            return false;
        }

        return length == 0 || (forward ? caret == length : caret == 0);
    }
}

/// <summary>Controls of a <see cref="Toolbar"/> grouped together, for assistive technology and to disable them as one.</summary>
public sealed class ToolbarGroup
{
    readonly Toolbar _toolbar;

    internal ToolbarGroup(Toolbar toolbar, Func<bool>? disabled)
    {
        _toolbar = toolbar;
        Disabled = disabled;
    }

    /// <summary>Gets a function, read as a signal, that says whether the group's buttons and fields are disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the group is disabled, or <see langword="null"/> if only the toolbar's state counts.</value>
    public Func<bool>? Disabled { get; }

    /// <summary>Makes a node the group: a group to assistive technology, holding its controls.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => node.Role(Role.Group).AccessOrientation(_toolbar.Orientation);

    /// <summary>Makes a node a button of the group, disabled with the group too.</summary>
    /// <param name="node">The node.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if only the group's and toolbar's states count.</param>
    /// <param name="focusableWhenDisabled">Whether the button stays in the arrow keys' path while disabled.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Toolbar.Button(Node, Func{bool}?, bool)"/> does.</remarks>
    public Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        _toolbar.AddButton(node, _toolbar.Cascade(Disabled, disabled), focusableWhenDisabled);

    /// <summary>Makes a text field a control of the group, disabled with the group too.</summary>
    /// <param name="field">The text field.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the field is disabled, or <see langword="null"/> if only the group's and toolbar's states count.</param>
    /// <param name="focusableWhenDisabled">Whether the field stays in the arrow keys' path while disabled.</param>
    /// <returns>The field.</returns>
    /// <remarks>It works as <see cref="Toolbar.Input(Node, Func{bool}?, bool)"/> does.</remarks>
    public Node Input(Node field, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        _toolbar.AddInput(field, _toolbar.Cascade(Disabled, disabled), focusableWhenDisabled);
}
