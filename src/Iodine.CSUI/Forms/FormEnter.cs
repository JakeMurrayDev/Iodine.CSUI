namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    Dictionary<int, Form>? _forms, _submits;

    /// <summary><paramref name="root"/> holds the fields of <paramref name="form"/>.</summary>
    internal void HoldForm(Node root, Form form) => (_forms ??= new())[Check(root)] = form;

    /// <summary>The nearest form around a node, or null.</summary>
    internal Form? FormAround(int id)
    {
        Form? form = null;
        for (int n = _forms is null ? 0 : id; n != 0 && !_forms!.TryGetValue(n, out form); n = Tree.Parent(n))
        {
        }

        return form;
    }

    /// <summary>Makes a node the submit button of <paramref name="form"/>.</summary>
    internal void SetSubmit(Node button, Form form)
    {
        InputRef(button).DialogRole = DialogButtonRole.Submit;
        (_submits ??= new())[button.Id] = form;
    }

    /// <summary>
    /// What Enter does where nothing that has focus took it, in the window rooted at <paramref name="root"/>: presses the
    /// button returned, or submits <paramref name="self"/>.
    /// </summary>
    /// <param name="focused">The node that has focus, or 0.</param>
    /// <param name="root">The window's root.</param>
    /// <param name="scope">The modal dialog in front, or <paramref name="root"/> when there is none.</param>
    /// <param name="self">The form to submit, which has no button for it; otherwise, <see langword="null"/>.</param>
    /// <returns>The button's node id, or 0 for none.</returns>
    /// <remarks>
    /// The submit button of the form around focus goes first, then the default button of the dialog or window, then the form
    /// itself when focus is in its only text field. One that is disabled is there all the same: the form doesn't submit itself
    /// then, or Enter would do what the button may not, such as save again while it waits for the first to end. A popup is a
    /// place of its own: a field in one opened from a form isn't the form's. In a modal dialog a submit button also answers
    /// from outside its form.
    /// </remarks>
    internal int EnterButton(int focused, int root, int scope, out Form? self)
    {
        self = null;
        int place = 0, popup = 0;
        Form? form = null;
        if (_forms is { Count: > 0 } || _submits is { Count: > 0 })
        {
            for (place = focused; place != 0; place = Tree.Parent(place))
            {
                if (_forms is not null && _forms.TryGetValue(place, out form))
                {
                    break;
                }

                if (popup == 0 && IsPopupHost(place))
                {
                    popup = place;
                }
            }
        }

        if (form is not null)
        {
            int own = SubmitIn(popup != 0 ? popup : root, form, out bool disabled);
            if (own != 0 || disabled)
            {
                return own;
            }
        }

        int button = DialogButtonIn(scope, DialogButtonRole.Default);
        if (form is not null && popup == 0)
        {
            int around = PlaceAround(place);
            if ((button == 0 || !Within(button, around)) && IsOnlyField(focused, place))
            {
                self = IsDialogButtonOff(around, DialogButtonRole.Default) ? null : form;
                return 0;
            }

            return button;
        }

        return button == 0 && scope != root ? SubmitIn(scope, null, out _) : button;
    }

    /// <summary>
    /// The first submit button on the page that shows in <paramref name="scope"/>, of one form or of any. One made a default
    /// button too answers as that, and here only says that it is disabled.
    /// </summary>
    int SubmitIn(int scope, Form? form, out bool disabled)
    {
        disabled = false;
        int first = 0;
        if (_submits is null)
        {
            return 0;
        }

        foreach (var (id, of) in _submits)
        {
            if ((form is not null && of != form) || !ShownWithin(id, scope))
            {
                continue;
            }

            if (IsDisabled(id))
            {
                disabled = true;
            }
            else if (InputOf(id).DialogRole == DialogButtonRole.Submit && (first == 0 || Precedes(id, first)))
            {
                first = id;
            }
        }

        return first;
    }

    bool IsPopupHost(int id) => _popups is not null && _popups.TryGetValue(id, out var held) && held.Host.IsAlive;

    /// <summary>The popup around a node, or the root it is under.</summary>
    int PlaceAround(int id)
    {
        while (Tree.Parent(id) is var up and not 0)
        {
            id = up;
            if (IsPopupHost(id))
            {
                break;
            }
        }

        return id;
    }

    /// <summary>Whether a node is a field of one line, and the only one that shows in the form at <paramref name="root"/>.</summary>
    bool IsOnlyField(int id, int root)
    {
        if ((Ui[id].Flags & UiFlags.Editor) == 0 || EditorRef(id).Multiline)
        {
            return false;
        }

        foreach (var (other, editor) in _editors)
        {
            if (other != id && !editor.Multiline && IsFieldOf(other, root))
            {
                return false;
            }
        }

        return true;
    }

    bool IsFieldOf(int id, int root)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden)
            {
                return false;
            }

            if (n == root)
            {
                return true;
            }

            if (_forms!.ContainsKey(n) || IsPopupHost(n))
            {
                return false;
            }
        }

        return false;
    }
}
