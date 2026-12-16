using System.Collections.Immutable;

namespace Iodine.CSUI;

/// <summary>
/// Represents fields of a <see cref="Form"/> that belong together, such as a section of a long form or the parts of an
/// address: one group to assistive technology, named by its legend, and what is wrong in it.
/// </summary>
/// <remarks>Groups can hold groups: an outer one's errors include the inner ones'.</remarks>
public sealed class FormGroup
{
    static readonly Context<FormGroup?> Scope = new(null);
    readonly Form? _form;
    readonly FormGroup? _parent;
    Node _root, _legend, _description;

    /// <summary>Initializes a new instance of the <see cref="FormGroup"/> class.</summary>
    /// <remarks>The group joins the form being built around it, and the group around it if there is one.</remarks>
    public FormGroup()
    {
        _form = Form.Current;
        _parent = Current;
    }

    /// <summary>Gets the group being built around the code that reads it.</summary>
    /// <value>The innermost group, or <see langword="null"/> outside one.</value>
    public static FormGroup? Current => Scope.Value;

    /// <summary>Gets what is wrong with the group's fields, each field's first error in the order they have on the page.</summary>
    /// <value>The errors, read as a signal.</value>
    public ImmutableArray<FormError> Errors => _form is null ? ImmutableArray<FormError>.Empty : _form.ErrorsWithin(this);

    /// <summary>Gets a value indicating whether a field of the group has an error.</summary>
    /// <value><see langword="true"/> if a field has an error; otherwise, <see langword="false"/>.</value>
    public bool IsInvalid => !Errors.IsEmpty;

    /// <summary>Gets or initializes what shows the group's fields where something can hide them, such as a closed section.</summary>
    /// <value>An action that shows them, or <see langword="null"/> if they always show.</value>
    /// <remarks>
    /// It runs before focus goes to a field of the group, as when a link of the form's error summary is pressed. An outer
    /// group's runs before an inner one's.
    /// </remarks>
    public Action? Reveal { get; init; }

    /// <summary>Makes a node the group: the fields built inside it join the group, and its legend names it.</summary>
    /// <param name="node">The node.</param>
    /// <param name="content">Builds what the group holds, inside its scope.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Root(Node node, Func<Node> content)
    {
        _root = node;
        Connect();
        return node.Role(Role.Group).Child(UI.Provide(Scope, this, content));
    }

    /// <summary>Makes a node the group's legend, naming it.</summary>
    /// <param name="node">The legend.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Legend(Node node)
    {
        _legend = node;
        Connect();
        return node;
    }

    /// <summary>Makes a node the group's description, read after its name.</summary>
    /// <param name="node">The description.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Description(Node node)
    {
        _description = node;
        Connect();
        return node;
    }

    void Connect()
    {
        if (!_root.IsAlive)
        {
            return;
        }

        if (_legend.IsAlive)
        {
            _root.LabelledBy(_legend);
        }

        if (_description.IsAlive)
        {
            _root.DescribedBy(_description);
        }
    }

    /// <summary>Ask the groups around a field, the outermost first, to show what they hold. Returns whether any could.</summary>
    internal bool ShowContent()
    {
        bool outer = _parent?.ShowContent() ?? false;
        Reveal?.Invoke();
        return outer || Reveal is not null;
    }

    internal bool Holds(FormField field)
    {
        for (var group = field.Group; group is not null; group = group._parent)
        {
            if (ReferenceEquals(group, this))
            {
                return true;
            }
        }

        return false;
    }
}
