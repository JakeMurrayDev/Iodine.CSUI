using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A row (or column) of controls that Tab sees as one stop: buttons, links, toggles, a text field. The arrow keys of
/// its <see cref="Orientation"/> move between them; the other axis's arrows, and Home and End, are left to the controls
/// (a select opens on Down, a field moves its caret). A disabled button stays reachable, unless made otherwise, so
/// it can be found and explained. A text field gives up the arrow that would go past the end of its text.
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
public sealed class Toolbar
{
    internal readonly Composite Composite;

    /// <summary>Make a toolbar. Make it where its controls are made, so it reads the <see cref="UI.ReadingDirection"/> there.</summary>
    public Toolbar()
    {
        Composite = new Composite();
        Composite.Orientation = Iodine.CSUI.Orientation.Horizontal;
    }

    /// <summary>The axis its controls are laid out on, whose arrow keys move between them. Horizontal by default.</summary>
    public Orientation Orientation { get => Composite.Orientation!.Value; init => Composite.Orientation = value; }

    /// <summary>Whether moving past the last control goes to the first, and back. On by default.</summary>
    public bool Loop { get => Composite.Loop; init => Composite.Loop = value; }

    /// <summary>Which way the layout reads; Left and Right swap when right to left. Read from <see cref="UI.ReadingDirection"/> where it is made.</summary>
    public TextDirection Direction { get => Composite.Direction; init => Composite.Direction = value; }

    /// <summary>Whether every button, field and toggle in it is disabled (links are not). Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    internal bool IsDisabled() => Disabled is { } d && d();

    /// <summary>Make <paramref name="node"/> the toolbar: a toolbar to assistive technology, whose arrow keys move between its controls.</summary>
    public Node Root(Node node) => Composite.Root(node.Role(Role.Toolbar).AccessOrientation(Orientation));

    /// <summary>
    /// Make <paramref name="node"/> a button of the toolbar: Enter and Space (on key down) click it. Disabled by
    /// <paramref name="disabled"/> or the toolbar, it takes no clicks or keys but stays in the arrow keys' path unless
    /// <paramref name="focusableWhenDisabled"/> is off. A popup's trigger, a switch or a lone toggle made on the node
    /// keeps its own role and states.
    /// </summary>
    public Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        AddButton(node, Cascade(null, disabled), focusableWhenDisabled);

    internal Node AddButton(Node node, Func<bool>? off, bool focusableWhenDisabled)
    {
        node.Focusable();
        Parts.Button(node, off, focusableWhenDisabled, inGroup: true);
        Composite.Item(node, off, focusableWhenDisabled);
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> a link of the toolbar: Enter follows it (its click handler), Space doesn't, and it
    /// is never disabled.
    /// </summary>
    public Node Link(Node node)
    {
        node.Role(Role.Link).Focusable();
        Composite.Item(node, focusableWhenDisabled: true);
        return node;
    }

    /// <summary>
    /// Make <paramref name="field"/>, a text field, a control of the toolbar. Arriving selects all its text. Its caret
    /// keeps the arrow keys until it is at the end the key moves toward, with nothing selected (or the field is empty):
    /// then the key moves on through the toolbar. Disabled, it takes no clicks or keys, and the keys move on.
    /// </summary>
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

    /// <summary>A group of the toolbar's controls, which it disables together.</summary>
    public ToolbarGroup Group(Func<bool>? disabled = null) => new(this, disabled);

    /// <summary>Make <paramref name="node"/> a separator of the toolbar, across its axis unless <paramref name="orientation"/> says otherwise.</summary>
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

    // A field gives up the toolbar's own arrow keys at the end of its text they point past, nothing selected.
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

    /// <summary>Whether the group's buttons and fields are disabled. Read as a signal.</summary>
    public Func<bool>? Disabled { get; }

    /// <summary>Make <paramref name="node"/> the group: a group to assistive technology, holding its controls.</summary>
    public Node Root(Node node) => node.Role(Role.Group).AccessOrientation(_toolbar.Orientation);

    /// <summary>A button of the group (see <see cref="Toolbar.Button(Node, Func{bool}?, bool)"/>), disabled with it too.</summary>
    public Node Button(Node node, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        _toolbar.AddButton(node, _toolbar.Cascade(Disabled, disabled), focusableWhenDisabled);

    /// <summary>A text field of the group (see <see cref="Toolbar.Input(Node, Func{bool}?, bool)"/>), disabled with it too.</summary>
    public Node Input(Node field, Func<bool>? disabled = null, bool focusableWhenDisabled = true) =>
        _toolbar.AddInput(field, _toolbar.Cascade(Disabled, disabled), focusableWhenDisabled);
}
